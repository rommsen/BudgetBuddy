/// Der Schreib- und Lesepfad des Kassenbuchs: append-only Ereignis-Log plus das
/// synchron gefuehrte Zustandsmodell (ADR 0013).
///
/// `appendAndApply` ist die eine Operation, die beides schreibt: eine frische
/// Connection (ADR 0008), eine SQLite-Transaktion (ADR 0013, Punkt 5). Das Log ist die
/// Quelle der Wahrheit, der Zustand ist ableitbar; `replayAll` baut ihn aus dem Log neu.
/// Payload liegt als JSON-Text, Queries benutzen keine SQLite-JSON-Funktionen
/// (ADR 0013, Punkt 8).
module Ledger.Persistence

open System
open System.Globalization
open Microsoft.Data.Sqlite
open Dapper
open Shared.Domain
open Server.Users
open Ledger.Events
open Ledger.Domain

/// Der Kern-Persistenz-Modul mit `getConnection`. Alias, weil der einfache Name
/// `Persistence` hier auf dieses Modul zeigen wuerde.
module Core = global.Persistence

// ============================================
// Text-Konvertierungen
// ============================================
// Betraege liegen als exakter Dezimal-Text, nicht als REAL: ein Kassenbuch, dessen
// Zahlen auditierbar sein sollen, darf keine Rundungsdrift durch Gleitkomma zeigen.

let private decimalToText (d: decimal) = d.ToString(CultureInfo.InvariantCulture)

let private decimalFromText (s: string) =
    Decimal.Parse(s, NumberStyles.Number, CultureInfo.InvariantCulture)

let private dateToText (d: DateTime) = d.ToString("o", CultureInfo.InvariantCulture)

let private dateFromText (s: string) =
    DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)

let private orNull (s: string option) : obj =
    match s with
    | Some v -> box v
    | None -> null

let private toOption (s: string) = if isNull s then None else Some s

let private clearedToText =
    function
    | Uncleared -> "Uncleared"
    | Cleared -> "Cleared"
    | Reconciled -> "Reconciled"

let private clearedFromText =
    function
    | "Uncleared" -> Uncleared
    | "Cleared" -> Cleared
    | "Reconciled" -> Reconciled
    | other -> failwith $"Unbekannter Cleared-Status in der Zustandstabelle: {other}"

let private accountKindToText =
    function
    | BankAccount -> "BankAccount"
    | CashAccount -> "CashAccount"
    | SecuritiesAccount -> "SecuritiesAccount"

let private accountKindFromText =
    function
    | "BankAccount" -> BankAccount
    | "CashAccount" -> CashAccount
    | "SecuritiesAccount" -> SecuritiesAccount
    | other -> failwith $"Unbekannte Kontoart: {other}"

/// Die Budget-Achse in der Spalte `on_budget` (ADR 0117 Punkt 1): 1 im Budget, 0 außerhalb.
let private budgetAxisToInt =
    function
    | InBudget -> 1L
    | OutsideBudget -> 0L

let internal budgetAxisFromInt =
    function
    | 1L -> InBudget
    | 0L -> OutsideBudget
    | other -> failwith $"Unbekannte Budget-Achse in on_budget: {other}"

// ============================================
// Schema
// ============================================

// ============================================
// Kassenbuch-Streams in `events` (ADR 0083)
// ============================================

/// Kontextname des Kassenbuchs in `events`. Das Kassenbuch hat dort nur das Aggregat
/// `entry` (Konten und Kategorien sind Zustand, ADR 0083), deshalb filtern die Ladepfade nur
/// auf den Kontext. Ein zweites Kassenbuch-Aggregat braucht zusätzlich einen Filter auf den
/// Stream-Präfix, sonst wirft `entryGuidOfStream` bei seinen Streams.
let private ledgerContext = "ledger"

/// Aggregat einer Buchung im Stream-Namen `ledger:entry:<entryId>`.
let private entryAggregate = "entry"

/// Der Stream einer Buchung. Den Text baut nur `EventStore.streamIdOf`.
let private entryStreamId (entryGuid: Guid) =
    EventStore.streamIdOf ledgerContext entryAggregate (EventStore.GuidId entryGuid)

/// Die Buchung zu einem Kassenbuch-Stream. Ein Stream, der nicht genau so gebaut ist, wie
/// `entryStreamId` ihn baut, ist ein Fehler im Log und wird gemeldet.
let private entryGuidOfStream (streamId: string) : Guid =
    let idText = streamId.Substring(streamId.LastIndexOf ':' + 1)

    match Guid.TryParse idText with
    | true, g when entryStreamId g = streamId -> g
    | _ -> failwith $"Kein Kassenbuch-Stream: {streamId}"

/// Die Zeile von `events` aus `EventStore`, unter ihrem eigenen Namen.
type private StoredEventRow = EventStore.StoredEventRow

[<CLIMutable>]
type private ObservedPayloadRow = { stream_id: string; schema_version: int64; payload: string }

/// Ein gespiegeltes Konto als Paar aus Kassenbuch-Konto und YNAB-Konto-Id (ADR 0118).
[<CLIMutable>]
type private YnabAccountMappingRow = { id: string; ynab_account_id: string }

/// Die Abbildung YNAB-Konto zu Kassenbuch-Konto aus `ledger_accounts` (ADR 0118 Punkt 2), mit der der Decoder die
/// Übertragsziele alter Schema-Versionen auflöst. Gelesen höchstens einmal je Ladevorgang, und erst, wenn ein altes
/// Übertragsziel sie braucht. Die Abbildung wächst nur (Punkt 3), ein Ladevorgang sieht deshalb nie eine veraltete.
let private readYnabAccountMapping (conn: SqliteConnection) (tx: SqliteTransaction) : Map<YnabAccountId, LedgerAccountId> =
    conn.Query<YnabAccountMappingRow>(
        "SELECT id, ynab_account_id FROM ledger_accounts WHERE ynab_account_id IS NOT NULL",
        transaction = tx
    )
    |> Seq.map (fun r -> YnabAccountId (Guid.Parse r.ynab_account_id), LedgerAccountId (Guid.Parse r.id))
    |> Map.ofSeq

let private ynabAccountResolutionOn (conn: SqliteConnection) (tx: SqliteTransaction) : YnabAccountResolution =
    let mapping = lazy (readYnabAccountMapping conn tx)
    fun ynabAccount -> Map.tryFind ynabAccount mapping.Value

/// Wie `ynabAccountResolutionOn`, für Ladevorgänge ohne eigene Connection: liest die Abbildung bei Bedarf über eine
/// frische Standard-Verbindung.
let private ynabAccountResolution () : YnabAccountResolution =
    let mapping =
        lazy (
            use conn = Core.getConnection ()
            conn.Open()
            readYnabAccountMapping conn null
        )

    fun ynabAccount -> Map.tryFind ynabAccount mapping.Value

/// Der Grund, warum eine Buchung nicht mehr zählt, als Text der Spalte `removal_reason` (ledger-k2p9w).
let internal removalToText (removal: EntryRemoval) : string =
    match removal with
    | DeletedInBb -> "deleted_in_bb"
    | DiscardedInBb -> "discarded_in_bb"
    | DiscardedAsDuplicateInBb -> "discarded_as_duplicate_in_bb"
    | MergedIntoOtherInYnab -> "merged_into_other_in_ynab"
    | DeletionObservedInYnab -> "deletion_observed_in_ynab"
    | CounterpartRemovedInBb PartnerDeleted -> "counterpart_partner_deleted"
    | CounterpartRemovedInBb PartnerDiscarded -> "counterpart_partner_discarded"
    | CounterpartRemovedInBb TransferCleared -> "counterpart_transfer_cleared"
    | CounterpartRemovedInBb ReplacedByImport -> "counterpart_replaced_by_import"

/// Liest `removal_reason`. Ein unbekannter Text ist ein Fehler.
let internal removalFromText (text: string) : EntryRemoval =
    match text with
    | "deleted_in_bb" -> DeletedInBb
    | "discarded_in_bb" -> DiscardedInBb
    | "discarded_as_duplicate_in_bb" -> DiscardedAsDuplicateInBb
    | "merged_into_other_in_ynab" -> MergedIntoOtherInYnab
    | "deletion_observed_in_ynab" -> DeletionObservedInYnab
    | "counterpart_partner_deleted" -> CounterpartRemovedInBb PartnerDeleted
    | "counterpart_partner_discarded" -> CounterpartRemovedInBb PartnerDiscarded
    | "counterpart_transfer_cleared" -> CounterpartRemovedInBb TransferCleared
    | "counterpart_replaced_by_import" -> CounterpartRemovedInBb ReplacedByImport
    | other -> failwith $"Unbekannter Grund einer weggenommenen Buchung: {other}"

/// Backfill von `ledger_entries.removal_reason` (ledger-k2p9w, Muster ADR 0048 Punkt 5): faltet das
/// Kassenbuch-Log in `events` mit `apply` zum Zustand und trägt je Buchung, die nicht mehr zählt, den Grund ein. Das Log
/// wird nur gelesen (ADR 0013). Ohne Ereignis-Log (isolierte Teil-Schemata) gibt es nichts nachzutragen.
let private backfillRemovalReason (conn: SqliteConnection) =
    let hasEventLog =
        use cmd =
            new SqliteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'events'", conn)

        Convert.ToInt64(cmd.ExecuteScalar()) > 0L

    let readRemovals () =
        let resolve = ynabAccountResolutionOn conn null
        conn.Query<StoredEventRow>(
            """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                      actor_ref, event_type, schema_version, payload, command_id
               FROM events WHERE context = @context ORDER BY stream_id, stream_version""",
            {| context = ledgerContext |}
        )
        |> Seq.map EventStore.toRecordedEvent
        |> Seq.groupBy (fun r -> r.StreamId)
        |> Seq.choose (fun (streamId, recorded) ->
            let entryGuid = entryGuidOfStream streamId
            let state =
                recorded
                |> Seq.fold
                    (fun state r ->
                        let actor =
                            match actorFromColumns r.ActorKind r.ActorRef with
                            | Ok a -> a
                            | Error e -> failwith $"Actor von Ereignis {entryGuid} nicht lesbar beim Backfill: {e}"
                        let body =
                            match decodePayload resolve r.EventType r.SchemaVersion r.Payload with
                            | Ok b -> b
                            | Error e -> failwith $"Ereignis {entryGuid} nicht lesbar beim Backfill: {e}"
                        Some (apply state { EntryId = EntryId entryGuid; OccurredAt = r.OccurredAt; Actor = actor; Body = body }))
                    None
            state
            |> Option.bind (fun e -> e.Removal)
            |> Option.map (fun removal -> entryGuid.ToString(), removalToText removal))
        |> Seq.toList

    let pairs = if hasEventLog then readRemovals () else []

    use tx = conn.BeginTransaction()

    for entryId, reason in pairs do
        conn.Execute(
            "UPDATE ledger_entries SET removal_reason = @reason WHERE id = @entryId",
            {| reason = reason; entryId = entryId |},
            tx
        )
        |> ignore

    tx.Commit()

/// Einmaliger Backfill von `ledger_entries.transfer_account_id` (ADR 0048, Punkt 5):
/// liest jedes `EntryObservedInYnab`-Ereignis über den bestehenden Decoder und trägt
/// sein `TransferAccountId` (seit ADR 0118 das Kassenbuch-Konto) in die Zustandszeile ein. Es ändert sich nach der
/// Entstehung nie, ein Entstehungs-Ereignis je Buchung reicht als Quelle. Liest das
/// Kassenbuch-Log in `events` (ledger-k9tm2); beim Start läuft er nach der Migration.
let private backfillTransferAccountId (conn: SqliteConnection) =
    let hasEventLog =
        use cmd =
            new SqliteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'events'", conn)

        Convert.ToInt64(cmd.ExecuteScalar()) > 0L

    // Ohne Ereignis-Log (nur in isolierten Teil-Schemata denkbar) gibt es nichts nachzutragen.
    let readPairs () =
        let resolve = ynabAccountResolutionOn conn null
        conn.Query<ObservedPayloadRow>(
            "SELECT stream_id, schema_version, payload FROM events WHERE context = @context AND event_type = 'EntryObservedInYnab'",
            {| context = ledgerContext |}
        )
        |> Seq.choose (fun row ->
            let entryId = (entryGuidOfStream row.stream_id).ToString()

            match decodePayload resolve "EntryObservedInYnab" (int row.schema_version) row.payload with
            | Ok (EntryObservedInYnab p) ->
                match p.TransferAccountId with
                | Some (LedgerAccountId a) -> Some (entryId, a.ToString())
                | None -> None
            | Ok _ -> None
            | Error e -> failwith $"Ereignis {entryId} nicht lesbar beim Backfill: {e}")
        |> Seq.toList

    let pairs = if hasEventLog then readPairs () else []

    use tx = conn.BeginTransaction()

    for entryId, accountId in pairs do
        conn.Execute(
            "UPDATE ledger_entries SET transfer_account_id = @accountId WHERE id = @entryId",
            {| accountId = accountId; entryId = entryId |},
            tx
        )
        |> ignore

    tx.Commit()

/// Einmaliger Backfill von `ledger_entries.linked_to_ynab` (ledger-rynk5): jede Buchung
/// mit einer `ynab`-Verknüpfung in der Fremd-Id-Tabelle (ADR 0015) gilt als verknüpft.
/// Ohne diese Tabelle (isolierte Teil-Schemata) gibt es nichts nachzutragen.
let private backfillLinkedToYnab (conn: SqliteConnection) =
    let hasLinks =
        use cmd =
            new SqliteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'ledger_entry_links'", conn)

        Convert.ToInt64(cmd.ExecuteScalar()) > 0L

    if hasLinks then
        use cmd =
            new SqliteCommand(
                "UPDATE ledger_entries SET linked_to_ynab = 1 WHERE id IN (SELECT entry_id FROM ledger_entry_links WHERE system = 'ynab')",
                conn
            )

        cmd.ExecuteNonQuery() |> ignore

/// Migration: `approved`/`flag_color`/`flag_name` (ADR 0032) für Zustandstabellen,
/// die vor diesen Spalten angelegt wurden. Das `CREATE TABLE IF NOT EXISTS` in
/// `initializeLedgerSchema` deckt frische Datenbanken bereits ab; SQLite kennt kein
/// "ADD COLUMN IF NOT EXISTS", deshalb je Spalte ein eigener Versuch nach dem Muster
/// von `Persistence.initializeDatabase` (`review_steps`-Migration). Bestehende Zeilen
/// bekommen dabei den SQL-Standardwert `1` für `approved`, kein Flag: genau die
/// Vorgabe für den Bestand (ADR 0032, Punkt 3). Nimmt die Connection als Parameter,
/// damit Tests sie gegen eine eigene, isolierte Verbindung ausführen können, statt
/// eine Kopie der SQL-Anweisungen zu wiederholen.
let migrateLedgerEntryColumns (conn: SqliteConnection) =
    // Liefert `true`, wenn das ALTER TABLE tatsächlich gegriffen hat (Spalte neu),
    // `false`, wenn sie schon da war.
    let migrateColumn (sql: string) : bool =
        try
            use migrateCmd = new SqliteCommand(sql, conn)
            migrateCmd.ExecuteNonQuery() |> ignore
            true
        with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
            false

    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN approved INTEGER NOT NULL DEFAULT 1" |> ignore
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN flag_color TEXT" |> ignore
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN flag_name TEXT" |> ignore
    // ledger-p2hd0: die offene Rückfrage, alle vier NULL ohne Frage. Den Bestand füllt `migrateLenaFlagsToQuestionsOn`.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN question_id TEXT" |> ignore
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN question_asked_user_id TEXT" |> ignore
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN question_asked_by_user_id TEXT" |> ignore
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN question_asked_at TEXT" |> ignore

    // `transfer_account_id` (ADR 0048): ein NULL-Default wäre für jeden Bestands-Übertrag
    // die falsche Seite, deshalb einmaliger Backfill aus dem Log, nur wenn die Spalte
    // gerade neu angelegt wurde. Das Log wird nur gelesen, nie umgeschrieben (ADR 0013).
    if migrateColumn "ALTER TABLE ledger_entries ADD COLUMN transfer_account_id TEXT" then
        backfillTransferAccountId conn
    // ADR 0046: JSON-Liste der Übertrags-Split-Verknüpfungen, NULL liest sich als leer.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN split_transfer_counterparts TEXT" |> ignore
    // ADR 0050: Grund des offenen Fehlschlags beim Zurückschreiben des Prüfvermerks,
    // NULL heißt kein offener Fehlschlag.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN review_mark_write_back_failure TEXT" |> ignore
    // ADR 0055: offener Fehlschlag beim Zurückschreiben der Kategorie als JSON
    // (Grund, Baseline-Kategorie, Baseline-Splits), NULL heißt kein offener Fehlschlag.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN categorization_write_back_failure TEXT" |> ignore
    // ADR 0056: offener Fehlschlag beim Zurückschreiben des Flags als JSON
    // (Grund, Baseline-Farbe, Baseline-Name), NULL heißt kein offener Fehlschlag.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN flag_write_back_failure TEXT" |> ignore
    // ADR 0062: offener Fehlschlag beim Zurückschreiben des Memos als JSON (Grund,
    // Baseline-Memo), NULL heißt kein offener Fehlschlag.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN memo_write_back_failure TEXT" |> ignore
    // ADR 0092: offener Fehlschlag beim Zurückschreiben des Betrags als JSON (Grund,
    // Baseline-Betrag), NULL heißt kein offener Fehlschlag.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN amount_write_back_failure TEXT" |> ignore
    // ledger-fxt09: offener Fehlschlag beim Zurückschreiben des Payees als JSON (Grund,
    // Baseline-Payee), NULL heißt kein offener Fehlschlag.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN payee_write_back_failure TEXT" |> ignore
    // ledger-rynk5: offener Push-Fehlschlag (Grund, Zeitpunkt) und Spiegelung der
    // YNAB-Verknüpfung im Zustand. Beim Anlegen von `linked_to_ynab` trägt ein einmaliger
    // Backfill aus der Fremd-Id-Tabelle die bestehenden Verknüpfungen nach.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN push_failure_reason TEXT" |> ignore
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN push_failure_at TEXT" |> ignore
    if migrateColumn "ALTER TABLE ledger_entries ADD COLUMN linked_to_ynab INTEGER NOT NULL DEFAULT 0" then
        backfillLinkedToYnab conn
    // ledger-qvjvs: der Payee aus BB vor einem in BB gesetzten Übertrag. NULL ist für jede
    // Bestandsbuchung richtig, vor dieser Spalte gab es keinen in BB gesetzten Übertrag.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN payee_before_transfer TEXT" |> ignore
    // banking-import-d0fey (ADR 0093 Punkt 3): das Payload von `EntryHeldAsPossibleDuplicate` als
    // JSON, NULL heißt: die Buchung wartet nicht. Vor dieser Spalte gab es keine wartende Buchung.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN possible_duplicate TEXT" |> ignore
    // ledger-f8bjm: der offene Ersatz als JSON (Art, abgelöste YNAB-Id, Ersatz-import_id), NULL
    // heißt: keiner offen. Vor dieser Spalte gab es kein Ereignis, das einen offen hielt.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN pending_replacement TEXT" |> ignore
    // ledger-nkwqb (ADR 0015, Nachtrag 2026-11-13): die bleibende Buchung, wenn YNAB diese mit
    // einer anderen zusammengelegt hat. NULL heißt: nicht aufgenommen. Vor dieser Spalte gab es
    // keine Zusammenlegung.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN merged_into_entry_id TEXT NULL" |> ignore
    // ledger-g6x1m: die Buchung wartet als Gegenbuchung aus BB auf YNABs Gegenbuchung. 0 ist für jede
    // Bestandsbuchung richtig, vor dieser Spalte legte BB keine Gegenbuchung an.
    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN awaits_counterpart_link INTEGER NOT NULL DEFAULT 0" |> ignore
    // ledger-k2p9w: `deleted_in_ynab` trug jede Art von „zählt nicht mehr“ und heißt deshalb `removed`. Der Grund steht
    // in `removal_reason`; NULL wäre für jede weggenommene Bestandsbuchung falsch (ohne Grund zählt sie im Befehlsweg
    // wieder). Deshalb Backfill aus dem Log bei jedem Start, an dem eine Zeile mit `removed = 1` noch keinen Grund hat,
    // nicht nur beim Anlegen der Spalte: ADD COLUMN schreibt sofort fest, ein beim ersten Start abgebrochener Backfill
    // würde sonst nie nachgeholt. Ergibt das Replay für eine solche Zeile keinen Grund, bricht der Start ab und nennt
    // die Buchungen; ein erfundener Grund wäre falsch.
    let hasOldRemovedColumn =
        use cmd =
            new SqliteCommand(
                "SELECT COUNT(*) FROM pragma_table_info('ledger_entries') WHERE name = 'deleted_in_ynab'",
                conn
            )

        Convert.ToInt64(cmd.ExecuteScalar()) > 0L

    if hasOldRemovedColumn then
        use renameCmd =
            new SqliteCommand("ALTER TABLE ledger_entries RENAME COLUMN deleted_in_ynab TO removed", conn)

        renameCmd.ExecuteNonQuery() |> ignore

    migrateColumn "ALTER TABLE ledger_entries ADD COLUMN removal_reason TEXT NULL" |> ignore

    let removedWithoutReason () =
        conn.Query<string>("SELECT id FROM ledger_entries WHERE removed = 1 AND removal_reason IS NULL ORDER BY id")
        |> Seq.toList

    if not (List.isEmpty (removedWithoutReason ())) then
        backfillRemovalReason conn

        match removedWithoutReason () with
        | [] -> ()
        | ids ->
            let joined = String.Join(", ", ids)
            failwith $"Weggenommene Buchungen ohne Grund, das Log ergibt keinen (removal_reason): {joined}"

// ============================================
// Übergang des Kassenbuch-Logs nach `events` (ADR 0083 Abschnitt 6, ledger-k9tm2)
// ============================================

/// Eine Zeile der früheren Log-Tabelle `ledger_entry_events` samt ihrer rowid. Die Spalten
/// bleiben Text, damit die Kopie sie unverändert übernimmt.
[<CLIMutable>]
type private LegacyEventRow = {
    row_id: int64
    entry_id: string
    sequence: int64
    occurred_at: string
    actor_kind: string
    actor_rule_id: string
    event_type: string
    schema_version: int64
    payload: string
}

let private hasLegacyEventLog (conn: SqliteConnection) (tx: SqliteTransaction) =
    conn.ExecuteScalar<int64>(
        "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'ledger_entry_events'",
        transaction = tx
    ) > 0L

/// Das frühere Log in rowid-Reihenfolge, der echten Einfügereihenfolge.
let private loadLegacyEventsOn (conn: SqliteConnection) (tx: SqliteTransaction) : LegacyEventRow list =
    conn.Query<LegacyEventRow>(
        """SELECT rowid AS row_id, entry_id, sequence, occurred_at, actor_kind, actor_rule_id,
                  event_type, schema_version, payload
           FROM ledger_entry_events ORDER BY rowid""",
        transaction = tx
    )
    |> Seq.toList

/// Abbruchprüfung (ADR 0083 Abschnitt 6): je Buchung muss `sequence` in rowid-Reihenfolge
/// bei 1 beginnen und um genau 1 steigen, und die Buchungs-Id muss eine Guid im Format `D`
/// sein. Sonst ist die rowid keine Einfügereihenfolge (ein früheres VACUUM kann die verdeckte
/// rowid neu nummeriert haben) oder der Stream-Name wiche vom Zustand ab. Liefert die erste
/// Abweichung als Meldung.
let private firstLegacyLogBreak (rows: LegacyEventRow list) : string option =
    let rec check (last: Map<string, int64>) (rest: LegacyEventRow list) =
        match rest with
        | [] -> None
        | row :: tail ->
            match Guid.TryParse row.entry_id with
            | true, g when g.ToString("D") = row.entry_id ->
                let expected = (Map.tryFind row.entry_id last |> Option.defaultValue 0L) + 1L

                if row.sequence <> expected then
                    Some
                        $"Buchung {row.entry_id}: erwartet laufende Nummer {expected}, gefunden {row.sequence} (rowid {row.row_id})"
                else
                    check (Map.add row.entry_id row.sequence last) tail
            | _ -> Some $"Buchung '{row.entry_id}' hat keine Guid-Id im Format D (rowid {row.row_id})"

    check Map.empty rows

/// Startmigration (ADR 0083 Abschnitt 6, ledger-k9tm2): überführt `ledger_entry_events` nach
/// `events` und entfernt die alte Tabelle, alles in einer Transaktion. Läuft nur, wenn die
/// alte Tabelle existiert; sonst ändert sie nichts. Liefert die Zahl der kopierten Ereignisse.
///
/// Die Kopie läuft per SQL-Parameter und bewusst nicht über `EventStore.appendOn`: dessen
/// Prüfung verlangt einen Zeitpunkt in UTC, und Parsen plus Formatieren änderte den Text.
/// `occurred_at`, `actor_kind`, `event_type`, `schema_version` und `payload` gehen als
/// unveränderter Wert hinüber, `actor_rule_id` wird zu `actor_ref`, `sequence` zu
/// `stream_version`. Eingefügt wird in rowid-Reihenfolge, so vergibt SQLite `position` in
/// der echten Einfügereihenfolge. Schlägt die Abbruchprüfung an, wirft sie, BB startet
/// nicht, und das Dispose der nicht bestätigten Transaktion lässt beide Tabellen unverändert.
let internal migrateLedgerEventsOn (conn: SqliteConnection) : int =
    if conn.State <> System.Data.ConnectionState.Open then
        conn.Open()

    // Erst ohne Transaktion nachsehen: nach der Migration ist das der Normalfall, und eine
    // Schreibtransaktion je Start (und je Testaufruf auf der geteilten DB) wäre unnötig.
    if not (hasLegacyEventLog conn null) then
        0
    else
        use tx = conn.BeginTransaction()

        if not (hasLegacyEventLog conn tx) then
            0
        else
            let rows = loadLegacyEventsOn conn tx

            match firstLegacyLogBreak rows with
            | Some message -> failwith $"Kassenbuch-Migration abgebrochen: {message}"
            | None -> ()

            let copies =
                rows
                |> List.map (fun row -> {|
                    event_id = Guid.NewGuid().ToString("D")
                    context = ledgerContext
                    stream_id = entryStreamId (Guid.Parse row.entry_id)
                    stream_version = row.sequence
                    occurred_at = row.occurred_at
                    actor_kind = row.actor_kind
                    actor_ref = row.actor_rule_id
                    event_type = row.event_type
                    schema_version = row.schema_version
                    payload = row.payload
                |})
                |> List.toArray

            if copies.Length > 0 then
                conn.Execute(
                    """INSERT INTO events
                         (event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id)
                       VALUES
                         (@event_id, @context, @stream_id, @stream_version, @occurred_at, @actor_kind,
                          @actor_ref, @event_type, @schema_version, @payload, NULL)""",
                    copies,
                    tx
                )
                |> ignore

            conn.Execute("DROP INDEX IF EXISTS idx_ledger_entry_events_entry", transaction = tx) |> ignore
            conn.Execute("DROP TABLE ledger_entry_events", transaction = tx) |> ignore
            tx.Commit()
            rows.Length

// ============================================
// Übertragsziel auf Kassenbuch-Konto-Id (ADR 0118, ledger-bvrw9)
// ============================================

/// Die Marke der einmaligen Umschlüsselung in `ledger_migrations`.
let internal transferTargetMigrationName = "transfer-target-ledger-account-id"

/// Der Name eines Platzhalter-Kontos, wenn das Log für das YNAB-Ziel keinen Namen kennt (ADR 0118 Punkt 4).
let internal unknownYnabAccountName = "Unbekanntes YNAB-Konto"

// Reiht gleichzeitige Läufe im Prozess ein (parallele Tests auf der geteilten In-Memory-DB), wie bei
// `rebuildSplitIndexes`.
let private transferTargetMigrationGate = obj ()

[<CLIMutable>]
type private TransferTargetRow = { id: string; transfer_account_id: string }

[<CLIMutable>]
type private CategorizationFailureRow = { id: string; categorization_write_back_failure: string }

/// Alle Split-Zeilen einer Payload (`splits`, `oldSplits`/`newSplits`, `baselineSplits`).
let private splitsOfBody (body: LedgerEventBody) : TransactionSplit list =
    match body with
    | EntryObservedInYnab p -> p.Splits
    | EntryCategorizationChangeObservedInYnab p -> p.OldSplits @ p.NewSplits
    | EntryCategorizedByRule p -> p.Splits
    | EntryRecategorized p -> p.OldSplits @ p.NewSplits
    | EntryCategorizationWriteBackFailed p -> p.BaselineSplits
    | EntryDeletedInBb p -> p.Splits
    | _ -> []

/// Die Ziele der Übertragszeilen mit ihrem Namen, leere Namen ausgenommen.
let private transferLineNamesOf (splits: TransactionSplit list) : Map<Guid, string> =
    splits
    |> List.choose (fun s ->
        match s.Target with
        | ToTransfer (LedgerAccountId id, name) when not (String.IsNullOrWhiteSpace name) -> Some (id, name)
        | _ -> None)
    |> Map.ofList

/// Die YNAB-Konto-Ids, die alte Schema-Versionen im Log als Übertragsziel tragen, je mit dem Kontonamen aus dem Log,
/// falls eines der Ereignisse ihn nennt (ADR 0118 Punkt 4). Liest jedes Ereignis mit einer Abbildung, die jede
/// angefragte YNAB-Konto-Id festhält und als gleichnamige Konto-Id zurückgibt; so stehen Id und Name im selben Ereignis
/// beieinander. Neue Schema-Versionen fragen die Abbildung nie und tragen nichts bei.
let private legacyTransferTargetsOf (rows: StoredEventRow list) : Map<Guid, string option> =
    let named = Collections.Generic.Dictionary<Guid, string option>()
    for row in rows do
        let requested = Collections.Generic.HashSet<Guid>()
        let collect (YnabAccountId id) =
            requested.Add id |> ignore
            Some (LedgerAccountId id)
        let body =
            match decodePayload collect row.event_type (int row.schema_version) row.payload with
            | Ok b -> b
            | Error e -> failwith $"Ereignis {row.stream_id}/{row.stream_version} nicht lesbar bei der Umschlüsselung: {e}"
        let nameOf =
            match body with
            | EntryTransferTargetSetInBb p -> Some (p.NewTransferAccountId, p.NewTransferAccountName)
            | TransferCounterpartAddedInBb p -> p.PartnerAccountId |> Option.map (fun a -> a, p.PartnerAccountName)
            | TransferCounterpartLinkedInBb p -> p.PartnerAccountId |> Option.map (fun a -> a, p.PartnerAccountName)
            | EntryTookOverTransferCounterpartOnImport p -> p.PartnerAccountId |> Option.map (fun a -> a, p.PartnerAccountName)
            | _ -> None
        // Eine Split-Übertragszeile nennt ihr Ziel samt Namen (ledger-pjqs6).
        let splitNames = transferLineNamesOf (splitsOfBody body)
        for id in requested do
            let name =
                match nameOf with
                | Some (LedgerAccountId named', name) when named' = id && not (String.IsNullOrWhiteSpace name) -> Some name
                | _ -> Map.tryFind id splitNames
            match named.TryGetValue id with
            | true, Some _ -> ()
            | _ -> named[id] <- name
    named |> Seq.map (fun kv -> kv.Key, kv.Value) |> Map.ofSeq

/// Legt je verwaistem YNAB-Ziel ein geschlossenes gespiegeltes Platzhalter-Konto im Budget an (ADR 0118 Punkt 4), Name
/// aus dem Log, sonst `unknownYnabAccountName`. `orphans`: YNAB-Konto-Id als Text, Name.
let private insertPlaceholderAccountsOn (conn: SqliteConnection) (tx: SqliteTransaction) (orphans: (string * string option) list) =
    for ynabId, name in orphans do
        let (LedgerAccountId placeholder) = newLedgerAccountId ()
        conn.Execute(
            """INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed, on_budget)
               VALUES (@id, @name, @kind, 'YnabMirrored', @ynab_account_id, 1, @on_budget)""",
            {| id = placeholder.ToString()
               name = name |> Option.defaultValue unknownYnabAccountName
               kind = accountKindToText BankAccount
               ynab_account_id = ynabId
               on_budget = budgetAxisToInt InBudget |},
            tx
        )
        |> ignore

/// Einmalige Umschlüsselung der Übertragsziele auf das Kassenbuch-Konto (ADR 0118 Punkt 4 und 5), beim Start hinter der
/// Marke `transferTargetMigrationName` in `ledger_migrations`, alles in einer Transaktion:
/// 1. Jedes YNAB-Ziel aus alten Ereignissen, aus `ledger_entries.transfer_account_id` und aus dem offenen
///    Kategorie-Fehlschlag, das kein Kassenbuch-Konto trägt, bekommt ein geschlossenes gespiegeltes Platzhalter-Konto
///    (Name aus dem Log, sonst `unknownYnabAccountName`).
/// 2. `transfer_account_id` trägt danach die Kassenbuch-Konto-Id (per Join über `ynab_account_id`), der offene
///    Kategorie-Fehlschlag ebenso (in F# gelesen und neu geschrieben). Ein Wert, der schon ein Kassenbuch-Konto ist,
///    bleibt.
/// 3. Steht danach ein Ziel ohne Kassenbuch-Konto in der Spalte, bricht der Start laut ab.
/// Das Log wird nur gelesen (ADR 0013 Punkt 7). Die Split-Zeilen schlüsselt `migrateSplitTransferTargetsOn` danach um. Fehlt
/// eine der Spalten (sehr alte Tabelle), legt `migrateLedgerEntryColumns` sie danach an; ihr Backfill liest das Log dann
/// schon mit der Abbildung. Liefert die Zahl der angelegten Platzhalter-Konten, ohne Lauf 0.
let internal migrateTransferTargetsOn (conn: SqliteConnection) : int =
    if conn.State <> System.Data.ConnectionState.Open then
        conn.Open()

    conn.Execute(
        "CREATE TABLE IF NOT EXISTS ledger_migrations (name TEXT PRIMARY KEY, applied_at TEXT NOT NULL)"
    )
    |> ignore

    let isDone (tx: SqliteTransaction) =
        conn.ExecuteScalar<int64>(
            "SELECT COUNT(*) FROM ledger_migrations WHERE name = @name",
            {| name = transferTargetMigrationName |},
            tx
        ) > 0L

    // Erst ohne Transaktion nachsehen: nach dem ersten Lauf ist das der Normalfall.
    if isDone null then
        0
    else
      lock transferTargetMigrationGate (fun () ->
        use tx = conn.BeginTransaction()

        if isDone tx then
            0
        else
            let hasColumn (name: string) =
                conn.ExecuteScalar<int64>(
                    "SELECT COUNT(*) FROM pragma_table_info('ledger_entries') WHERE name = @name",
                    {| name = name |},
                    tx
                ) > 0L

            let hasTransferColumn = hasColumn "transfer_account_id"
            let hasFailureColumn = hasColumn "categorization_write_back_failure"

            // Als Text verglichen, wie die Spalten ihn tragen (`Guid.ToString()`).
            let ledgerAccountIds = conn.Query<string>("SELECT id FROM ledger_accounts", transaction = tx) |> Set.ofSeq

            let readMapping () =
                conn.Query<YnabAccountMappingRow>(
                    "SELECT id, ynab_account_id FROM ledger_accounts WHERE ynab_account_id IS NOT NULL",
                    transaction = tx
                )
                |> Seq.map (fun r -> r.ynab_account_id, r.id)
                |> Map.ofSeq

            let fromLog =
                conn.Query<StoredEventRow>(
                    """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                              actor_ref, event_type, schema_version, payload, command_id
                       FROM events WHERE context = @context ORDER BY position""",
                    {| context = ledgerContext |},
                    tx
                )
                |> Seq.toList
                |> legacyTransferTargetsOf

            let transferRows =
                if hasTransferColumn then
                    conn.Query<TransferTargetRow>(
                        "SELECT id, transfer_account_id FROM ledger_entries WHERE transfer_account_id IS NOT NULL",
                        transaction = tx
                    )
                    |> Seq.toList
                else
                    []

            let failureRows =
                if hasFailureColumn then
                    conn.Query<CategorizationFailureRow>(
                        "SELECT id, categorization_write_back_failure FROM ledger_entries WHERE categorization_write_back_failure IS NOT NULL",
                        transaction = tx
                    )
                    |> Seq.toList
                else
                    []

            // Ein Wert im Zustand, der schon ein Kassenbuch-Konto ist, bleibt; alles andere ist eine YNAB-Konto-Id.
            let asLedgerOrYnab (mapping: Map<string, string>) : YnabAccountResolution =
                fun (YnabAccountId id) ->
                    if ledgerAccountIds.Contains (id.ToString()) then Some (LedgerAccountId id)
                    else Map.tryFind (id.ToString()) mapping |> Option.map (Guid.Parse >> LedgerAccountId)

            let failureTargets =
                failureRows
                |> List.choose (fun row ->
                    let collect (YnabAccountId id) = Some (LedgerAccountId id)
                    match Thoth.Json.Net.Decode.fromString (Codec.decodeCategorizationWriteBackFailedV1 collect) row.categorization_write_back_failure with
                    | Ok p -> p.BaselineTransferAccountId |> Option.map (fun (LedgerAccountId id) -> id.ToString())
                    | Error e -> failwith $"Kategorie-Fehlschlag der Buchung {row.id} nicht lesbar bei der Umschlüsselung: {e}")

            let stateTargets =
                (transferRows |> List.map (fun r -> r.transfer_account_id)) @ failureTargets
                |> List.filter (fun id -> not (ledgerAccountIds.Contains id))

            let mappingBefore = readMapping ()

            let orphans =
                ((Map.toList fromLog |> List.map (fun (id, name) -> id.ToString(), name))
                 @ (stateTargets |> List.map (fun id -> id, None)))
                |> List.filter (fun (id, _) -> not (mappingBefore.ContainsKey id))
                |> List.groupBy fst
                |> List.map (fun (id, named) -> id, named |> List.tryPick snd)
                |> List.sortBy fst

            insertPlaceholderAccountsOn conn tx orphans

            let resolve = asLedgerOrYnab (readMapping ())

            if hasTransferColumn then
                conn.Execute(
                    """UPDATE ledger_entries
                       SET transfer_account_id =
                           (SELECT a.id FROM ledger_accounts a WHERE a.ynab_account_id = ledger_entries.transfer_account_id)
                       WHERE transfer_account_id IN
                           (SELECT ynab_account_id FROM ledger_accounts WHERE ynab_account_id IS NOT NULL)""",
                    transaction = tx
                )
                |> ignore

                let unresolved =
                    conn.Query<string>(
                        """SELECT id FROM ledger_entries
                           WHERE transfer_account_id IS NOT NULL
                             AND transfer_account_id NOT IN (SELECT id FROM ledger_accounts)
                           ORDER BY id""",
                        transaction = tx
                    )
                    |> Seq.toList

                if not (List.isEmpty unresolved) then
                    let joined = String.Join(", ", unresolved)
                    failwith $"Übertragsziel ohne Kassenbuch-Konto nach der Umschlüsselung (ADR 0118): {joined}"

            // Ein UPDATE je Zeile mit Absicht: das JSON wird in F# gelesen und neu geschrieben, und es sind nur die
            // wenigen Buchungen mit offenem Kategorie-Fehlschlag, alle in derselben Transaktion.
            for row in failureRows do
                match Thoth.Json.Net.Decode.fromString (Codec.decodeCategorizationWriteBackFailedV1 resolve) row.categorization_write_back_failure with
                | Ok p when p.BaselineTransferAccountId.IsSome ->
                    conn.Execute(
                        "UPDATE ledger_entries SET categorization_write_back_failure = @json WHERE id = @id",
                        {| json = Thoth.Json.Net.Encode.toString 0 (Codec.encodeCategorizationWriteBackFailed p); id = row.id |},
                        tx
                    )
                    |> ignore
                | Ok _ -> ()
                | Error e -> failwith $"Kategorie-Fehlschlag der Buchung {row.id} ohne Kassenbuch-Konto (ADR 0118): {e}"

            conn.Execute(
                "INSERT INTO ledger_migrations (name, applied_at) VALUES (@name, @at)",
                {| name = transferTargetMigrationName; at = dateToText DateTime.UtcNow |},
                tx
            )
            |> ignore

            tx.Commit()
            List.length orphans)

// ============================================
// Split-Übertragszeile auf Kassenbuch-Konto-Id (ADR 0118 Punkt 6, ledger-pjqs6)
// ============================================

/// Die Marke der einmaligen Umschlüsselung der Split-Zeilen in `ledger_migrations`.
let internal splitTransferTargetMigrationName = "split-transfer-ledger-account-id"

[<CLIMutable>]
type private SplitsRow = { id: string; splits: string }

/// Einmalige Umschlüsselung der Split-Übertragszeilen auf das Kassenbuch-Konto (ADR 0118 Punkt 4 bis 6), beim Start
/// hinter der Marke `splitTransferTargetMigrationName`, nach `migrateTransferTargetsOn`, alles in einer Transaktion:
/// 1. Jedes YNAB-Ziel einer Übertragszeile der alten Form `transfer` aus dem Log, aus `ledger_entries.splits` und aus
///    den `baselineSplits` des gespeicherten Kategorie-Fehlschlags, das kein Kassenbuch-Konto trägt, bekommt ein
///    Platzhalter-Konto (Name aus der Zeile, sonst `unknownYnabAccountName`).
/// 2. Beide JSON-Spalten werden in F# gelesen und mit `ledgerTransfer` neu geschrieben; eine Zeile ohne alte Form
///    bleibt unberührt. Fehlt danach eine Abbildung, bricht der Start laut ab.
/// 3. `ledger_entry_split_transfers` trägt danach die Kassenbuch-Konto-Id (per Join über `ynab_account_id`), wie nach
///    `rebuildSplitIndexes`.
/// Das Log wird nur gelesen (ADR 0013 Punkt 7). Liefert die Zahl der umgeschriebenen Zeilen, ohne Lauf 0.
let internal migrateSplitTransferTargetsOn (conn: SqliteConnection) : int =
    if conn.State <> System.Data.ConnectionState.Open then
        conn.Open()

    conn.Execute(
        "CREATE TABLE IF NOT EXISTS ledger_migrations (name TEXT PRIMARY KEY, applied_at TEXT NOT NULL)"
    )
    |> ignore

    let isDone (tx: SqliteTransaction) =
        conn.ExecuteScalar<int64>(
            "SELECT COUNT(*) FROM ledger_migrations WHERE name = @name",
            {| name = splitTransferTargetMigrationName |},
            tx
        ) > 0L

    if isDone null then
        0
    else
      lock transferTargetMigrationGate (fun () ->
        use tx = conn.BeginTransaction()

        if isDone tx then
            0
        else
            let hasColumn (name: string) =
                conn.ExecuteScalar<int64>(
                    "SELECT COUNT(*) FROM pragma_table_info('ledger_entries') WHERE name = @name",
                    {| name = name |},
                    tx
                ) > 0L

            let splitRows =
                if hasColumn "splits" then
                    conn.Query<SplitsRow>("SELECT id, splits FROM ledger_entries WHERE splits <> '[]'", transaction = tx)
                    |> Seq.toList
                else
                    []

            let failureRows =
                if hasColumn "categorization_write_back_failure" then
                    conn.Query<CategorizationFailureRow>(
                        "SELECT id, categorization_write_back_failure FROM ledger_entries WHERE categorization_write_back_failure IS NOT NULL",
                        transaction = tx
                    )
                    |> Seq.toList
                else
                    []

            let readMapping () =
                conn.Query<YnabAccountMappingRow>(
                    "SELECT id, ynab_account_id FROM ledger_accounts WHERE ynab_account_id IS NOT NULL",
                    transaction = tx
                )
                |> Seq.map (fun r -> r.ynab_account_id, r.id)
                |> Map.ofSeq

            // Die alten Ziele im Zustand, je mit dem Namen aus der Zeile: eine Abbildung, die jede angefragte YNAB-Id
            // festhält und als gleichnamige Konto-Id zurückgibt (wie `legacyTransferTargetsOf`).
            let legacyInState (splits: TransactionSplit list) (requested: Collections.Generic.HashSet<Guid>) =
                let names = transferLineNamesOf splits
                requested |> Seq.map (fun id -> id.ToString(), Map.tryFind id names) |> Seq.toList

            let collecting () =
                let requested = Collections.Generic.HashSet<Guid>()
                requested, (fun (YnabAccountId id) -> requested.Add id |> ignore; Some (LedgerAccountId id))

            let fromSplitsColumn =
                splitRows
                |> List.collect (fun row ->
                    let requested, collect = collecting ()
                    match Thoth.Json.Net.Decode.fromString (Codec.decodeSplits collect) row.splits with
                    | Ok splits -> legacyInState splits requested
                    | Error e -> failwith $"Splits der Buchung {row.id} nicht lesbar bei der Umschlüsselung: {e}")

            let fromFailureColumn =
                failureRows
                |> List.collect (fun row ->
                    let requested, collect = collecting ()
                    match Thoth.Json.Net.Decode.fromString (Codec.decodeCategorizationWriteBackFailed collect) row.categorization_write_back_failure with
                    | Ok p -> legacyInState p.BaselineSplits requested
                    | Error e -> failwith $"Kategorie-Fehlschlag der Buchung {row.id} nicht lesbar bei der Umschlüsselung: {e}")

            let fromLog =
                conn.Query<StoredEventRow>(
                    """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                              actor_ref, event_type, schema_version, payload, command_id
                       FROM events WHERE context = @context ORDER BY position""",
                    {| context = ledgerContext |},
                    tx
                )
                |> Seq.toList
                |> legacyTransferTargetsOf
                |> Map.toList
                |> List.map (fun (id, name) -> id.ToString(), name)

            let mappingBefore = readMapping ()

            let orphans =
                fromLog @ fromSplitsColumn @ fromFailureColumn
                |> List.filter (fun (id, _) -> not (mappingBefore.ContainsKey id))
                |> List.groupBy fst
                |> List.map (fun (id, named) -> id, named |> List.tryPick snd)
                |> List.sortBy fst

            insertPlaceholderAccountsOn conn tx orphans

            let mapping = readMapping ()
            let resolve : YnabAccountResolution =
                fun (YnabAccountId id) -> Map.tryFind (id.ToString()) mapping |> Option.map (Guid.Parse >> LedgerAccountId)

            // Ein UPDATE je Zeile mit Absicht: das JSON wird in F# gelesen und neu geschrieben, es sind nur die wenigen
            // aufgeteilten Buchungen, alle in derselben Transaktion.
            let mutable rewritten = 0

            for row in splitRows do
                match Thoth.Json.Net.Decode.fromString (Codec.decodeSplits resolve) row.splits with
                | Ok splits ->
                    let json = Thoth.Json.Net.Encode.toString 0 (Codec.encodeSplits splits)
                    if json <> row.splits then
                        conn.Execute("UPDATE ledger_entries SET splits = @json WHERE id = @id", {| json = json; id = row.id |}, tx)
                        |> ignore
                        rewritten <- rewritten + 1
                | Error e -> failwith $"Split-Übertragsziel der Buchung {row.id} ohne Kassenbuch-Konto (ADR 0118): {e}"

            for row in failureRows do
                match Thoth.Json.Net.Decode.fromString (Codec.decodeCategorizationWriteBackFailed resolve) row.categorization_write_back_failure with
                | Ok p ->
                    let json = Thoth.Json.Net.Encode.toString 0 (Codec.encodeCategorizationWriteBackFailed p)
                    if json <> row.categorization_write_back_failure then
                        conn.Execute(
                            "UPDATE ledger_entries SET categorization_write_back_failure = @json WHERE id = @id",
                            {| json = json; id = row.id |},
                            tx
                        )
                        |> ignore
                        rewritten <- rewritten + 1
                | Error e -> failwith $"Kategorie-Fehlschlag der Buchung {row.id} ohne Kassenbuch-Konto (ADR 0118): {e}"

            conn.Execute(
                """UPDATE ledger_entry_split_transfers
                   SET transfer_account_id =
                       (SELECT a.id FROM ledger_accounts a WHERE a.ynab_account_id = ledger_entry_split_transfers.transfer_account_id)
                   WHERE transfer_account_id IN
                       (SELECT ynab_account_id FROM ledger_accounts WHERE ynab_account_id IS NOT NULL)""",
                transaction = tx
            )
            |> ignore

            conn.Execute(
                "INSERT INTO ledger_migrations (name, applied_at) VALUES (@name, @at)",
                {| name = splitTransferTargetMigrationName; at = dateToText DateTime.UtcNow |},
                tx
            )
            |> ignore

            tx.Commit()
            rewritten)

/// Legt die Kassenbuch-Tabellen an, auf der übergebenen Connection. Bestehende
/// Tabellen bleiben unangetastet (`CREATE TABLE IF NOT EXISTS`); der Aufruf ist
/// idempotent, auch auf einer bestehenden Datenbank, die einzelne dieser Tabellen
/// (z. B. `ledger_categories`, ADR 0039) noch nicht hat. Connection als Parameter wie
/// bei `migrateLedgerEntryColumns`, damit Tests sie gegen eine eigene, isolierte
/// Verbindung ausführen können.
let internal createLedgerSchemaOn (conn: SqliteConnection) =
    if conn.State <> System.Data.ConnectionState.Open then conn.Open()

    use cmd =
        new SqliteCommand(
            """
        CREATE TABLE IF NOT EXISTS ledger_accounts (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            kind TEXT NOT NULL,
            link_kind TEXT NOT NULL,
            ynab_account_id TEXT,
            closed INTEGER NOT NULL DEFAULT 0,
            transfer_payee_id TEXT,
            ynab_position INTEGER,
            on_budget INTEGER NOT NULL DEFAULT 1
        );

        CREATE UNIQUE INDEX IF NOT EXISTS idx_ledger_accounts_ynab
            ON ledger_accounts(ynab_account_id) WHERE ynab_account_id IS NOT NULL;

        CREATE TABLE IF NOT EXISTS ledger_account_comparisons (
            recorded_at TEXT NOT NULL,
            ynab_account_id TEXT NOT NULL,
            class TEXT NOT NULL,
            bb_value TEXT,
            ynab_value TEXT
        );

        CREATE INDEX IF NOT EXISTS idx_ledger_account_comparisons_recorded_at
            ON ledger_account_comparisons(recorded_at);

        CREATE TABLE IF NOT EXISTS ledger_account_comparison_runs (
            recorded_at TEXT NOT NULL,
            deviations INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS ledger_entries (
            id TEXT PRIMARY KEY,
            account_id TEXT NOT NULL,
            date TEXT NOT NULL,
            amount TEXT NOT NULL,
            currency TEXT NOT NULL,
            payee TEXT,
            memo TEXT,
            category_id TEXT,
            category_name TEXT,
            splits TEXT NOT NULL,
            cleared TEXT NOT NULL,
            transfer_entry_id TEXT,
            removed INTEGER NOT NULL DEFAULT 0,
            removal_reason TEXT NULL,
            approved INTEGER NOT NULL DEFAULT 1,
            flag_color TEXT,
            flag_name TEXT,
            question_id TEXT,
            question_asked_user_id TEXT,
            question_asked_by_user_id TEXT,
            question_asked_at TEXT,
            transfer_account_id TEXT,
            split_transfer_counterparts TEXT,
            review_mark_write_back_failure TEXT,
            categorization_write_back_failure TEXT,
            flag_write_back_failure TEXT,
            memo_write_back_failure TEXT,
            amount_write_back_failure TEXT,
            payee_write_back_failure TEXT,
            push_failure_reason TEXT,
            push_failure_at TEXT,
            linked_to_ynab INTEGER NOT NULL DEFAULT 0,
            payee_before_transfer TEXT,
            possible_duplicate TEXT,
            pending_replacement TEXT,
            merged_into_entry_id TEXT NULL,
            awaits_counterpart_link INTEGER NOT NULL DEFAULT 0
        );

        CREATE INDEX IF NOT EXISTS idx_ledger_entries_account ON ledger_entries(account_id);
        CREATE INDEX IF NOT EXISTS idx_ledger_entries_category ON ledger_entries(category_id);
        CREATE INDEX IF NOT EXISTS idx_ledger_entries_date ON ledger_entries(date);

        CREATE TABLE IF NOT EXISTS ledger_entry_links (
            entry_id TEXT NOT NULL,
            system TEXT NOT NULL,
            value TEXT NOT NULL,
            PRIMARY KEY (system, value)
        );

        CREATE INDEX IF NOT EXISTS idx_ledger_entry_links_entry ON ledger_entry_links(entry_id);

        CREATE TABLE IF NOT EXISTS ledger_categories (
            ynab_category_id TEXT PRIMARY KEY,
            name             TEXT NOT NULL,
            group_name       TEXT NOT NULL,
            updated_at       TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS ledger_entry_split_categories (
            category_id TEXT NOT NULL,
            entry_id TEXT NOT NULL,
            PRIMARY KEY (category_id, entry_id)
        );

        CREATE INDEX IF NOT EXISTS idx_ledger_entry_split_categories_entry
            ON ledger_entry_split_categories(entry_id);

        CREATE TABLE IF NOT EXISTS ledger_entry_split_transfers (
            entry_id TEXT NOT NULL,
            transfer_account_id TEXT NOT NULL,
            PRIMARY KEY (entry_id, transfer_account_id)
        );

        CREATE INDEX IF NOT EXISTS idx_ledger_entry_split_transfers_entry
            ON ledger_entry_split_transfers(entry_id);

        CREATE TABLE IF NOT EXISTS ledger_bank_balances (
            account_id TEXT PRIMARY KEY,
            amount TEXT NOT NULL,
            currency TEXT NOT NULL,
            observed_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS ledger_depots (
            id TEXT PRIMARY KEY,
            bank TEXT NOT NULL,
            depot_number TEXT NOT NULL,
            name TEXT NOT NULL,
            catch_all_account_id TEXT NOT NULL,
            UNIQUE (bank, depot_number)
        );

        CREATE TABLE IF NOT EXISTS ledger_depot_securities (
            depot_id TEXT NOT NULL,
            isin TEXT NOT NULL,
            account_id TEXT NOT NULL,
            security_name TEXT NOT NULL,
            is_new INTEGER NOT NULL,
            PRIMARY KEY (depot_id, isin)
        );

        CREATE TABLE IF NOT EXISTS depot_snapshots (
            depot_id TEXT NOT NULL,
            day TEXT NOT NULL,
            observed_at TEXT NOT NULL,
            statement_time TEXT NULL,
            total_amount TEXT NULL,
            total_currency TEXT NULL,
            PRIMARY KEY (depot_id, day)
        );

        CREATE TABLE IF NOT EXISTS depot_positions (
            depot_id TEXT NOT NULL,
            day TEXT NOT NULL,
            position INTEGER NOT NULL,
            isin TEXT NOT NULL,
            wkn TEXT NULL,
            name TEXT NOT NULL,
            quantity TEXT NOT NULL,
            price_kind TEXT NULL,
            price TEXT NULL,
            price_currency TEXT NULL,
            price_time TEXT NULL,
            value_amount TEXT NULL,
            value_currency TEXT NULL,
            cost_price TEXT NULL,
            cost_currency TEXT NULL,
            PRIMARY KEY (depot_id, day, position)
        );
    """,
            conn
        )

    cmd.ExecuteNonQuery() |> ignore

    // ledger-a7k4t (ADR 0111 Punkt 11): YNABs `transfer_payee_id` je gespiegeltem Konto, geschrieben vom Spiegel,
    // gelesen vom Push eines Übertrags. NULL heißt: seit dieser Spalte noch nicht gespiegelt. Für Tabellen von vor
    // dieser Spalte; SQLite kennt kein "ADD COLUMN IF NOT EXISTS".
    // Ebenso `ynab_position`: die Stelle des Kontos in YNABs Kontenliste beim letzten Spiegel-Lauf, nach der die
    // Kontenwahl sortiert (ledger-a7k4t, Iteration 2). NULL heißt: seit dieser Spalte noch nicht gespiegelt.
    // ledger-r1w23 (ADR 0117 Punkt 1): die Budget-Achse, 1 im Budget, 0 außerhalb. Der Standard 1 setzt jedes
    // bestehende Konto auf „im Budget“.
    for sql in [ "ALTER TABLE ledger_accounts ADD COLUMN transfer_payee_id TEXT NULL"
                 "ALTER TABLE ledger_accounts ADD COLUMN ynab_position INTEGER NULL"
                 "ALTER TABLE ledger_accounts ADD COLUMN on_budget INTEGER NOT NULL DEFAULT 1" ] do
        try
            use migrateCmd = new SqliteCommand(sql, conn)
            migrateCmd.ExecuteNonQuery() |> ignore
        with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
            ()

    // Das Kassenbuch-Log liegt in `events` (ADR 0083). Reihenfolge: Schema, Migration des
    // früheren Logs, Umschlüsselung der Übertragsziele, dann die Spalten-Migrationen mit ihren Backfills, die das Log
    // lesen.
    EventStore.createSchemaOn conn
    migrateLedgerEventsOn conn |> ignore
    // ADR 0118: vor den Backfills, die das Log lesen; sie brauchen für alte Übertragsziele die Abbildung samt
    // Platzhalter-Konten.
    migrateTransferTargetsOn conn |> ignore
    // ADR 0118 Punkt 6 (ledger-pjqs6): die Split-Zeilen danach, ebenfalls vor den Backfills.
    migrateSplitTransferTargetsOn conn |> ignore
    migrateLedgerEntryColumns conn

// ============================================
// Zeilen-Typen
// ============================================

[<CLIMutable>]
type private EntryRow = {
    id: string
    account_id: string
    date: string
    amount: string
    currency: string
    payee: string
    memo: string
    category_id: string
    category_name: string
    splits: string
    cleared: string
    transfer_entry_id: string
    removed: int64
    removal_reason: string
    approved: int64
    flag_color: string
    flag_name: string
    question_id: string
    question_asked_user_id: string
    question_asked_by_user_id: string
    question_asked_at: string
    transfer_account_id: string
    split_transfer_counterparts: string
    review_mark_write_back_failure: string
    categorization_write_back_failure: string
    flag_write_back_failure: string
    memo_write_back_failure: string
    amount_write_back_failure: string
    payee_write_back_failure: string
    push_failure_reason: string
    push_failure_at: string
    linked_to_ynab: int64
    payee_before_transfer: string
    possible_duplicate: string
    pending_replacement: string
    merged_into_entry_id: string
    awaits_counterpart_link: int64
}

[<CLIMutable>]
type private AccountRow = {
    id: string
    name: string
    kind: string
    link_kind: string
    ynab_account_id: string
    closed: int64
    transfer_payee_id: string
    on_budget: int64
}

[<CLIMutable>]
type private LinkRow = { entry_id: string; system: string; value: string }

[<CLIMutable>]
type private CategoryRow = {
    ynab_category_id: string
    name: string
    group_name: string
    updated_at: string
}

/// Baut ein Kassenbuch-Ereignis aus seinen gespeicherten Spalten: Actor und Payload über die
/// Decoder des Kassenbuchs. Unlesbares wird gemeldet. Gemeinsam für `events` und die Probe
/// über das alte Log.
let private recordedLedgerEventOf
    (resolve: YnabAccountResolution)
    (entryGuid: Guid)
    (sequence: int)
    (occurredAt: DateTime)
    (actorKind: string)
    (actorRef: string option)
    (eventType: string)
    (schemaVersion: int)
    (payload: string)
    : RecordedLedgerEvent =
    let actor =
        match actorFromColumns actorKind actorRef with
        | Ok a -> a
        | Error e -> failwith e

    let body =
        match decodePayload resolve eventType schemaVersion payload with
        | Ok b -> b
        | Error e -> failwith $"Ereignis {entryGuid}/{sequence} nicht lesbar: {e}"

    {
        Sequence = sequence
        EventType = eventType
        SchemaVersion = schemaVersion
        Event = { EntryId = EntryId entryGuid; OccurredAt = occurredAt; Actor = actor; Body = body }
    }

/// Ein gespeichertes Kassenbuch-Ereignis aus `events`. `Sequence` ist die `stream_version`.
let private toRecordedLedgerEvent (resolve: YnabAccountResolution) (recorded: EventStore.RecordedEvent) : RecordedLedgerEvent =
    recordedLedgerEventOf
        resolve
        (entryGuidOfStream recorded.StreamId)
        (int recorded.StreamVersion)
        recorded.OccurredAt
        recorded.ActorKind
        recorded.ActorRef
        recorded.EventType
        recorded.SchemaVersion
        recorded.Payload

let private rowToRecordedEvent (resolve: YnabAccountResolution) (row: StoredEventRow) : RecordedLedgerEvent =
    toRecordedLedgerEvent resolve (EventStore.toRecordedEvent row)

/// Die Split-Übertrags-Verknüpfungen (ADR 0046) als JSON-Liste von
/// `{ ynabSubtransactionId, counterpartEntryId }`.
let private encodeSplitTransferCounterparts (counterparts: Map<string, EntryId>) : string =
    counterparts
    |> Map.toList
    |> List.map (fun (subId, EntryId counterpart) ->
        Thoth.Json.Net.Encode.object [
            "ynabSubtransactionId", Thoth.Json.Net.Encode.string subId
            "counterpartEntryId", Thoth.Json.Net.Encode.guid counterpart
        ])
    |> Thoth.Json.Net.Encode.list
    |> Thoth.Json.Net.Encode.toString 0

let private decodeSplitTransferCounterparts (text: string) : Map<string, EntryId> =
    if String.IsNullOrWhiteSpace text then
        Map.empty
    else
        let decoder =
            Thoth.Json.Net.Decode.list (
                Thoth.Json.Net.Decode.object (fun get ->
                    get.Required.Field "ynabSubtransactionId" Thoth.Json.Net.Decode.string,
                    EntryId (get.Required.Field "counterpartEntryId" Thoth.Json.Net.Decode.guid)))
        match Thoth.Json.Net.Decode.fromString decoder text with
        | Ok pairs -> Map.ofList pairs
        | Error e -> failwith $"Split-Übertrags-Verknüpfungen nicht lesbar: {e}"

/// Der offene Ersatz als JSON-Spalte (ledger-f8bjm). Eine unbekannte Art ist ein Fehler.
let private encodePendingReplacement (p: PendingReplacement) : string =
    Thoth.Json.Net.Encode.object [
        "kind", Thoth.Json.Net.Encode.string (match p.Kind with Replace -> "replace" | Restore -> "restore")
        "oldYnabTransactionId", Thoth.Json.Net.Encode.string p.OldYnabTransactionId
        "newImportId", Thoth.Json.Net.Encode.string p.NewImportId
    ]
    |> Thoth.Json.Net.Encode.toString 0

let private decodePendingReplacement : Thoth.Json.Net.Decoder<PendingReplacement> =
    let kind =
        Thoth.Json.Net.Decode.string
        |> Thoth.Json.Net.Decode.andThen (fun text ->
            match text with
            | "replace" -> Thoth.Json.Net.Decode.succeed Replace
            | "restore" -> Thoth.Json.Net.Decode.succeed Restore
            | other -> Thoth.Json.Net.Decode.fail $"unbekannte Art eines offenen Ersatzes: {other}")
    Thoth.Json.Net.Decode.object (fun get -> {
        Kind = get.Required.Field "kind" kind
        OldYnabTransactionId = get.Required.Field "oldYnabTransactionId" Thoth.Json.Net.Decode.string
        NewImportId = get.Required.Field "newImportId" Thoth.Json.Net.Decode.string
    })

let private rowToEntry (row: EntryRow) : Entry =
    let category =
        match toOption row.category_id, toOption row.category_name with
        | Some id, Some name ->
            Some { CategoryId = YnabCategoryId (Guid.Parse id); CategoryName = name }
        | _ -> None

    let splits =
        // Seit der Umschlüsselung beim Start (ledger-pjqs6) trägt die Spalte nur noch `ledgerTransfer`; eine Zeile der
        // alten Form `transfer` ist ein Fehler, kein Fall für die Abbildung.
        match Thoth.Json.Net.Decode.fromString (Codec.decodeSplits noYnabAccountResolution) row.splits with
        | Ok s -> s
        | Error e -> failwith $"Splits der Buchung {row.id} nicht lesbar: {e}"

    {
        Id = EntryId (Guid.Parse row.id)
        AccountId = LedgerAccountId (Guid.Parse row.account_id)
        Date = dateFromText row.date
        Amount = { Amount = decimalFromText row.amount; Currency = row.currency }
        Payee = toOption row.payee
        Memo = toOption row.memo
        Category = category
        Splits = splits
        Cleared = clearedFromText row.cleared
        TransferEntryId = toOption row.transfer_entry_id |> Option.map (Guid.Parse >> EntryId)
        SplitTransferCounterparts = decodeSplitTransferCounterparts row.split_transfer_counterparts
        Removal = toOption row.removal_reason |> Option.map removalFromText
        Approved = row.approved = 1L
        FlagColor = toOption row.flag_color
        FlagName = toOption row.flag_name
        OpenQuestion =
            toOption row.question_id
            |> Option.map (fun id ->
                { QuestionId = Guid.Parse id
                  AskedUserId = UserId (Guid.Parse row.question_asked_user_id)
                  AskedByUserId = UserId (Guid.Parse row.question_asked_by_user_id)
                  AskedAt = dateFromText row.question_asked_at })
        ReviewMarkWriteBackFailure = toOption row.review_mark_write_back_failure
        CategorizationWriteBackFailure =
            toOption row.categorization_write_back_failure
            |> Option.map (fun json ->
                match Thoth.Json.Net.Decode.fromString (Codec.decodeCategorizationWriteBackFailed noYnabAccountResolution) json with
                | Ok p ->
                    { Reason = p.Reason
                      BaselineCategory = p.BaselineCategory
                      BaselineSplits = p.BaselineSplits
                      YnabDeletedTransactionId = p.YnabDeletedTransactionId
                      BaselineTransferAccountId = p.BaselineTransferAccountId }
                | Error e -> failwith $"Kategorie-Fehlschlag der Buchung {row.id} nicht lesbar: {e}")
        FlagWriteBackFailure =
            toOption row.flag_write_back_failure
            |> Option.map (fun json ->
                match Thoth.Json.Net.Decode.fromString Codec.decodeFlagWriteBackFailed json with
                | Ok p ->
                    { Reason = p.Reason
                      BaselineFlagColor = p.BaselineFlagColor
                      BaselineFlagName = p.BaselineFlagName }
                | Error e -> failwith $"Flag-Fehlschlag der Buchung {row.id} nicht lesbar: {e}")
        MemoWriteBackFailure =
            toOption row.memo_write_back_failure
            |> Option.map (fun json ->
                match Thoth.Json.Net.Decode.fromString Codec.decodeMemoWriteBackFailed json with
                | Ok p -> { Reason = p.Reason; BaselineMemo = p.BaselineMemo }
                | Error e -> failwith $"Memo-Fehlschlag der Buchung {row.id} nicht lesbar: {e}")
        AmountWriteBackFailure =
            toOption row.amount_write_back_failure
            |> Option.map (fun json ->
                match Thoth.Json.Net.Decode.fromString Codec.decodeAmountWriteBackFailed json with
                | Ok p -> { Reason = p.Reason; BaselineAmount = p.BaselineAmount }
                | Error e -> failwith $"Betrags-Fehlschlag der Buchung {row.id} nicht lesbar: {e}")
        PayeeWriteBackFailure =
            toOption row.payee_write_back_failure
            |> Option.map (fun json ->
                match Thoth.Json.Net.Decode.fromString Codec.decodePayeeWriteBackFailed json with
                | Ok p -> { Reason = p.Reason; BaselinePayee = p.BaselinePayee }
                | Error e -> failwith $"Payee-Fehlschlag der Buchung {row.id} nicht lesbar: {e}")
        LinkedToYnab = row.linked_to_ynab = 1L
        PushToYnabFailure =
            toOption row.push_failure_reason
            |> Option.map (fun reason ->
                { Reason = reason; FailedAt = dateFromText row.push_failure_at })
        TransferAccountId = toOption row.transfer_account_id |> Option.map (Guid.Parse >> LedgerAccountId)
        PayeeBeforeTransfer = toOption row.payee_before_transfer
        PossibleDuplicate =
            toOption row.possible_duplicate
            |> Option.map (fun json ->
                match Thoth.Json.Net.Decode.fromString Codec.decodeHeldAsPossibleDuplicate json with
                | Ok p -> p
                | Error e -> failwith $"Wartende Buchung {row.id} nicht lesbar: {e}")
        PendingReplacement =
            toOption row.pending_replacement
            |> Option.map (fun json ->
                match Thoth.Json.Net.Decode.fromString decodePendingReplacement json with
                | Ok p -> p
                | Error e -> failwith $"Offener Ersatz der Buchung {row.id} nicht lesbar: {e}")
        MergedIntoEntryId = toOption row.merged_into_entry_id |> Option.map (Guid.Parse >> EntryId)
        AwaitsCounterpartLink = row.awaits_counterpart_link = 1L
    }

let private rowToAccount (row: AccountRow) : LedgerAccount =
    {
        Id = LedgerAccountId (Guid.Parse row.id)
        Name = row.name
        Kind = accountKindFromText row.kind
        BudgetAxis = budgetAxisFromInt row.on_budget
        Link =
            match row.link_kind, toOption row.ynab_account_id with
            | "YnabMirrored", Some id -> YnabMirrored (YnabAccountId (Guid.Parse id))
            | "YnabMirrored", None -> failwith $"Konto {row.id} ist gespiegelt, hat aber keine YnabAccountId"
            | "BbOwned", _ -> BbOwned
            | other, _ -> failwith $"Unbekannte Kontoverknuepfung: {other}"
        Closed = row.closed = 1L
    }

// ============================================
// Schreibpfad: append-only Log + Zustand in einer Transaktion
// ============================================

let private entryParams (entry: Entry) =
    let (EntryId id) = entry.Id
    let (LedgerAccountId accountId) = entry.AccountId
    let categoryId, categoryName =
        match entry.Category with
        | Some c ->
            let (YnabCategoryId cid) = c.CategoryId
            box (cid.ToString()), box c.CategoryName
        | None -> null, null

    {|
        id = id.ToString()
        account_id = accountId.ToString()
        date = dateToText entry.Date
        amount = decimalToText entry.Amount.Amount
        currency = entry.Amount.Currency
        payee = orNull entry.Payee
        memo = orNull entry.Memo
        category_id = categoryId
        category_name = categoryName
        splits = Thoth.Json.Net.Encode.toString 0 (Codec.encodeSplits entry.Splits)
        cleared = clearedToText entry.Cleared
        transfer_entry_id =
            match entry.TransferEntryId with
            | Some (EntryId t) -> box (t.ToString())
            | None -> null
        removed = (if entry.Removal.IsSome then 1 else 0)
        removal_reason =
            match entry.Removal with
            | Some r -> box (removalToText r)
            | None -> null
        approved = (if entry.Approved then 1 else 0)
        flag_color = orNull entry.FlagColor
        flag_name = orNull entry.FlagName
        question_id = orNull (entry.OpenQuestion |> Option.map (fun q -> q.QuestionId.ToString()))
        question_asked_user_id = orNull (entry.OpenQuestion |> Option.map (fun q -> userIdText q.AskedUserId))
        question_asked_by_user_id = orNull (entry.OpenQuestion |> Option.map (fun q -> userIdText q.AskedByUserId))
        question_asked_at = orNull (entry.OpenQuestion |> Option.map (fun q -> dateToText q.AskedAt))
        review_mark_write_back_failure = orNull entry.ReviewMarkWriteBackFailure
        categorization_write_back_failure =
            match entry.CategorizationWriteBackFailure with
            | Some f ->
                box (
                    Thoth.Json.Net.Encode.toString 0 (
                        Codec.encodeCategorizationWriteBackFailed
                            { Reason = f.Reason
                              BaselineCategory = f.BaselineCategory
                              BaselineSplits = f.BaselineSplits
                              YnabDeletedTransactionId = f.YnabDeletedTransactionId
                              BaselineTransferAccountId = f.BaselineTransferAccountId }
                    )
                )
            | None -> null
        flag_write_back_failure =
            match entry.FlagWriteBackFailure with
            | Some f ->
                box (
                    Thoth.Json.Net.Encode.toString 0 (
                        Codec.encodeFlagWriteBackFailed
                            { Reason = f.Reason
                              BaselineFlagColor = f.BaselineFlagColor
                              BaselineFlagName = f.BaselineFlagName }
                    )
                )
            | None -> null
        memo_write_back_failure =
            match entry.MemoWriteBackFailure with
            | Some f ->
                box (
                    Thoth.Json.Net.Encode.toString 0 (
                        Codec.encodeMemoWriteBackFailed { Reason = f.Reason; BaselineMemo = f.BaselineMemo }
                    )
                )
            | None -> null
        amount_write_back_failure =
            match entry.AmountWriteBackFailure with
            | Some f ->
                box (
                    Thoth.Json.Net.Encode.toString 0 (
                        Codec.encodeAmountWriteBackFailed { Reason = f.Reason; BaselineAmount = f.BaselineAmount }
                    )
                )
            | None -> null
        payee_write_back_failure =
            match entry.PayeeWriteBackFailure with
            | Some f ->
                box (
                    Thoth.Json.Net.Encode.toString 0 (
                        Codec.encodePayeeWriteBackFailed { Reason = f.Reason; BaselinePayee = f.BaselinePayee }
                    )
                )
            | None -> null
        push_failure_reason = orNull (entry.PushToYnabFailure |> Option.map (fun f -> f.Reason))
        push_failure_at = orNull (entry.PushToYnabFailure |> Option.map (fun f -> dateToText f.FailedAt))
        linked_to_ynab = (if entry.LinkedToYnab then 1 else 0)
        payee_before_transfer = orNull entry.PayeeBeforeTransfer
        possible_duplicate =
            match entry.PossibleDuplicate with
            | Some p -> box (Thoth.Json.Net.Encode.toString 0 (Codec.encodeHeldAsPossibleDuplicate p))
            | None -> null
        pending_replacement =
            match entry.PendingReplacement with
            | Some p -> box (encodePendingReplacement p)
            | None -> null
        merged_into_entry_id =
            match entry.MergedIntoEntryId with
            | Some (EntryId survivor) -> box (survivor.ToString())
            | None -> null
        awaits_counterpart_link = (if entry.AwaitsCounterpartLink then 1 else 0)
        transfer_account_id =
            match entry.TransferAccountId with
            | Some (LedgerAccountId a) -> box (a.ToString())
            | None -> null
        split_transfer_counterparts =
            if Map.isEmpty entry.SplitTransferCounterparts then null
            else encodeSplitTransferCounterparts entry.SplitTransferCounterparts
    |}

let private upsertEntrySql =
    """INSERT INTO ledger_entries
         (id, account_id, date, amount, currency, payee, memo, category_id, category_name,
          splits, cleared, transfer_entry_id, removed, removal_reason, approved, flag_color, flag_name,
          question_id, question_asked_user_id, question_asked_by_user_id, question_asked_at,
          transfer_account_id, split_transfer_counterparts, review_mark_write_back_failure,
          categorization_write_back_failure, flag_write_back_failure, memo_write_back_failure, amount_write_back_failure, payee_write_back_failure, push_failure_reason, push_failure_at, linked_to_ynab, payee_before_transfer, possible_duplicate, pending_replacement, merged_into_entry_id, awaits_counterpart_link)
       VALUES
         (@id, @account_id, @date, @amount, @currency, @payee, @memo, @category_id,
          @category_name, @splits, @cleared, @transfer_entry_id, @removed, @removal_reason, @approved,
          @flag_color, @flag_name,
          @question_id, @question_asked_user_id, @question_asked_by_user_id, @question_asked_at,
          @transfer_account_id, @split_transfer_counterparts,
          @review_mark_write_back_failure, @categorization_write_back_failure, @flag_write_back_failure, @memo_write_back_failure, @amount_write_back_failure, @payee_write_back_failure, @push_failure_reason, @push_failure_at, @linked_to_ynab, @payee_before_transfer, @possible_duplicate, @pending_replacement, @merged_into_entry_id, @awaits_counterpart_link)
       ON CONFLICT(id) DO UPDATE SET
          account_id = excluded.account_id,
          date = excluded.date,
          amount = excluded.amount,
          currency = excluded.currency,
          payee = excluded.payee,
          memo = excluded.memo,
          category_id = excluded.category_id,
          category_name = excluded.category_name,
          splits = excluded.splits,
          cleared = excluded.cleared,
          transfer_entry_id = excluded.transfer_entry_id,
          removed = excluded.removed,
          removal_reason = excluded.removal_reason,
          approved = excluded.approved,
          flag_color = excluded.flag_color,
          flag_name = excluded.flag_name,
          question_id = excluded.question_id,
          question_asked_user_id = excluded.question_asked_user_id,
          question_asked_by_user_id = excluded.question_asked_by_user_id,
          question_asked_at = excluded.question_asked_at,
          transfer_account_id = excluded.transfer_account_id,
          split_transfer_counterparts = excluded.split_transfer_counterparts,
          review_mark_write_back_failure = excluded.review_mark_write_back_failure,
          categorization_write_back_failure = excluded.categorization_write_back_failure,
          flag_write_back_failure = excluded.flag_write_back_failure,
          memo_write_back_failure = excluded.memo_write_back_failure,
          amount_write_back_failure = excluded.amount_write_back_failure,
          payee_write_back_failure = excluded.payee_write_back_failure,
          push_failure_reason = excluded.push_failure_reason,
          push_failure_at = excluded.push_failure_at,
          linked_to_ynab = excluded.linked_to_ynab,
          payee_before_transfer = excluded.payee_before_transfer,
          possible_duplicate = excluded.possible_duplicate,
          pending_replacement = excluded.pending_replacement,
          merged_into_entry_id = excluded.merged_into_entry_id,
          awaits_counterpart_link = excluded.awaits_counterpart_link"""

/// Führt die abgeleitete Indextabelle `ledger_entry_split_categories` einer Buchung
/// nach (ADR 0038): erst `DELETE` aller Zeilen dieser Buchung, dann `INSERT` je
/// Kategorie aus `Ledger.Domain.splitCategoryIds`. Immer beides, auch bei leerer
/// Split-Liste, sonst bleibt eine Zeile stehen, nachdem eine aufgeteilte Buchung in
/// YNAB wieder zu einer einfachen wurde. Läuft auf derselben Connection und in
/// derselben Transaktion wie der `ledger_entries`-Upsert (ADR 0013, Punkt 5).
/// Führt zusätzlich `ledger_entry_split_transfers` nach (ADR 0048, Punkt 3): dieselbe
/// Form, Konto-Ids aus `Ledger.Domain.splitTransferAccountIds`.
let private writeSplitIndexes (conn: SqliteConnection) (tx: SqliteTransaction) (entry: Entry) =
    let (EntryId id) = entry.Id
    let entryIdText = id.ToString()

    conn.Execute(
        "DELETE FROM ledger_entry_split_categories WHERE entry_id = @entry_id",
        {| entry_id = entryIdText |},
        tx
    )
    |> ignore

    for categoryId in splitCategoryIds entry do
        conn.Execute(
            "INSERT INTO ledger_entry_split_categories (category_id, entry_id) VALUES (@category_id, @entry_id)",
            {| category_id = categoryId.ToString(); entry_id = entryIdText |},
            tx
        )
        |> ignore

    conn.Execute(
        "DELETE FROM ledger_entry_split_transfers WHERE entry_id = @entry_id",
        {| entry_id = entryIdText |},
        tx
    )
    |> ignore

    for accountId in splitTransferAccountIds entry do
        conn.Execute(
            "INSERT INTO ledger_entry_split_transfers (entry_id, transfer_account_id) VALUES (@entry_id, @transfer_account_id)",
            {| entry_id = entryIdText; transfer_account_id = accountId.ToString() |},
            tx
        )
        |> ignore

/// Ein Kassenbuch-Ereignis als Eingabe für `EventStore.appendOn`.
let private toNewEvent (event: LedgerEvent) : EventStore.NewEvent =
    let actorKind, actorRef = actorToColumns event.Actor

    {
        EventType = eventTypeName event.Body
        SchemaVersion = schemaVersion event.Body
        Payload = encodePayload event.Body
        OccurredAt = event.OccurredAt
        ActorKind = actorKind
        ActorRef = actorRef
    }

/// Ein Anhängen an `events`: ein Stream-Abschnitt je Ereignis, in der Reihenfolge des
/// Aufrufers. `EventStore.appendOn` zählt die `stream_version` je Stream über die Abschnitte
/// fort, so behalten Ereignisse mehrerer Buchungen in einem Aufruf ihre Reihenfolge.
let private appendRequestOf (events: LedgerEvent list) : EventStore.AppendRequest = {
    Context = ledgerContext
    CommandId = None
    Streams =
        events
        |> List.map (fun event ->
            let (EntryId entryGuid) = event.EntryId

            {
                Aggregate = entryAggregate
                Id = EventStore.GuidId entryGuid
                Events = [ toNewEvent event ]
            })
}

/// Die Read Models des Kassenbuchs (ADR 0083 Abschnitt 4): Fremd-Ids aus `linksFrom`,
/// Zustand in `ledger_entries` und die Split-Indizes, fortgeschrieben aus den gerade
/// gespeicherten Ereignissen in derselben Transaktion wie das Anhängen. Der Zustand ist
/// abgeleitet: dieselbe reine Funktion `apply`, die auch das Replay benutzt. Wirft ein
/// Schritt, rollt die Transaktion alles zurück.
let private applyLedgerReadModels : EventStore.ApplyReadModels =
    fun conn tx recorded ->
        // Zustand je betroffener Buchung nur einmal laden; mehrere Ereignisse in einem
        // Aufruf falten aufeinander auf.
        let mutable states : Map<Guid, Entry option> = Map.empty
        let resolve = ynabAccountResolutionOn conn tx

        for stored in recorded do
            let event = (toRecordedLedgerEvent resolve stored).Event
            let (EntryId entryGuid) = event.EntryId
            let entryIdText = entryGuid.ToString()

            let currentState =
                match Map.tryFind entryGuid states with
                | Some s -> s
                | None ->
                    let row =
                        conn.QueryFirstOrDefault<EntryRow>(
                            "SELECT * FROM ledger_entries WHERE id = @id",
                            {| id = entryIdText |},
                            tx
                        )

                    if isNull (box row) then None else Some (rowToEntry row)

            for link in linksFrom event do
                // ledger-f8bjm: das Ergebnis eines Ersatzes stiftet die Ersatz-import_id, die das
                // Senden schon gestiftet hat. Dieselbe import_id-Verknüpfung auf dieselbe Buchung ist
                // kein Konflikt (OR IGNORE); zeigt sie auf eine andere Buchung, scheitert das Anhängen
                // laut an der Prüfung danach. Jede andere doppelte Verknüpfung scheitert wie bisher.
                let insertSql =
                    if link.System = ImportIdSystem then
                        "INSERT OR IGNORE INTO ledger_entry_links (entry_id, system, value) VALUES (@entry_id, @system, @value)"
                    else
                        "INSERT INTO ledger_entry_links (entry_id, system, value) VALUES (@entry_id, @system, @value)"
                let inserted =
                    conn.Execute(
                        insertSql,
                        {|
                            entry_id = entryIdText
                            system = linkSystemToString link.System
                            value = link.Value
                        |},
                        tx
                    )
                if inserted = 0 then
                    let owner =
                        conn.ExecuteScalar<string>(
                            "SELECT entry_id FROM ledger_entry_links WHERE system = @system AND value = @value",
                            {| system = linkSystemToString link.System; value = link.Value |},
                            tx
                        )
                    if owner <> entryIdText then
                        failwith $"Verknüpfung {linkSystemToString link.System}:{link.Value} zeigt schon auf Buchung {owner}"

            let newState = apply currentState event
            conn.Execute(upsertEntrySql, entryParams newState, tx) |> ignore
            writeSplitIndexes conn tx newState
            states <- Map.add entryGuid (Some newState) states

/// Die Read Models des Kassenbuchs für Tests, die ein gespeichertes Ereignis in alter Schema-Version anhängen
/// (ledger-bvrw9): derselbe Weg wie beim Anhängen, Log und Zustand bleiben gleich.
let internal applyLedgerReadModelsOn (conn: SqliteConnection) (tx: SqliteTransaction) (recorded: EventStore.RecordedEvent list) =
    applyLedgerReadModels conn tx recorded

/// Kern von `appendAndApply` auf einer übergebenen, offenen Connection, damit Tests ihn
/// gegen eine eigene, isolierte Verbindung fahren können (wie `createLedgerSchemaOn`).
/// Eine Transaktion: `EventStore.appendOn` schreibt nach `events` (Kontext `ledger`,
/// Aggregat `entry`) und ruft die Read Models auf. Wirft ein Schritt, rollt das Dispose der
/// nicht bestätigten Transaktion alles zurück: kein Ereignis im Log ohne den passenden
/// Zustand und umgekehrt (ADR 0013, Punkt 5).
let internal appendAndApplyOn (conn: SqliteConnection) (events: LedgerEvent list) : unit =
    if not (List.isEmpty events) then
        if conn.State <> System.Data.ConnectionState.Open then
            conn.Open()

        use tx = conn.BeginTransaction()
        EventStore.appendOn conn tx (appendRequestOf events) applyLedgerReadModels |> ignore
        tx.Commit()

/// Hängt Ereignisse an das Log und schreibt den daraus abgeleiteten Zustand fort:
/// beides auf **einer** Connection in **einer** Transaktion (ADR 0013, Punkt 5).
/// Schlägt irgendein Schritt fehl, steht danach weder ein Ereignis im Log noch eine
/// Änderung im Zustand. Die laufende Nummer je Buchung (`stream_version`) vergibt
/// `EventStore.appendOn`.
let appendAndApply (events: LedgerEvent list) : Async<unit> =
    async {
        if not (List.isEmpty events) then
            use conn = Core.getConnection ()
            appendAndApplyOn conn events
    }

/// Das gesamte Kassenbuch-Log auf der übergebenen Connection, je Buchung nach
/// `stream_version`.
let internal loadAllEventsOn (conn: SqliteConnection) (tx: SqliteTransaction) : RecordedLedgerEvent list =
    let resolve = ynabAccountResolutionOn conn tx
    conn.Query<StoredEventRow>(
        """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                  actor_ref, event_type, schema_version, payload, command_id
           FROM events WHERE context = @context ORDER BY stream_id, stream_version""",
        {| context = ledgerContext |},
        tx
    )
    |> Seq.map (rowToRecordedEvent resolve)
    |> Seq.toList

// Reiht gleichzeitige Neuaufbauten im Prozess ein (ledger-cy1j8), siehe rebuildSplitIndexes.
let private rebuildSplitIndexesGate = obj ()

/// Baut die abgeleiteten Indextabellen `ledger_entry_split_categories` und
/// `ledger_entry_split_transfers` (ADR 0048) vollständig aus
/// `ledger_entries` neu auf (ADR 0038, Decision Punkt 6): leert die Tabelle und liest
/// nur die aufgeteilten Buchungen (`WHERE splits <> '[]'`, der Encoder schreibt für
/// eine Buchung ohne Splits exakt diesen Text, AC11), damit nur die wenigen
/// aufgeteilten Buchungen zu Indexzeilen werden. Idempotent durch ihre Form: ein
/// zweiter Aufruf erzeugt denselben Inhalt. Liest und schreibt das Ereignis-Log nicht.
/// Nimmt die Connection als Parameter wie `migrateLedgerEntryColumns`, damit ein Test
/// sie isoliert fahren kann; läuft am Ende von `initializeLedgerSchema`, direkt
/// hinter `migrateLedgerEntryColumns`. Liefert die Zahl der geschriebenen
/// Indexzeilen zurück (Frühindikator, siehe ADR 0038 Consequences).
let rebuildSplitIndexes (conn: SqliteConnection) : int =
    if conn.State <> System.Data.ConnectionState.Open then
        conn.Open()

    // Löschen und Neuaufbau in einer Transaktion (ledger-cy1j8): ohne sie verschränkten
    // sich zwei gleichzeitige Aufrufe (parallele Tests auf der geteilten In-Memory-DB),
    // und ein INSERT traf eine Zeile, die der andere Aufruf schon geschrieben hatte.
    // Die Transaktion allein reicht für die Korrektheit, im Shared-Cache-Modus warten
    // konkurrierende Aufrufe aber über die Wiederholungsschleife von Microsoft.Data.Sqlite
    // (160 Aufrufe brauchten 14 s statt 0,1 s). Die Sperre reiht Neuaufbauten im Prozess
    // vorher ein. Wirft ein Schritt, rollt das Dispose der nicht bestätigten Transaktion
    // alles zurück.
    lock rebuildSplitIndexesGate (fun () ->
        use tx = conn.BeginTransaction()

        conn.Execute("DELETE FROM ledger_entry_split_categories", transaction = tx) |> ignore
        conn.Execute("DELETE FROM ledger_entry_split_transfers", transaction = tx) |> ignore

        let splitRows =
            conn.Query<EntryRow>("SELECT * FROM ledger_entries WHERE splits <> '[]'", transaction = tx) |> Seq.toList

        let mutable written = 0

        for row in splitRows do
            let entry = rowToEntry row

            for categoryId in splitCategoryIds entry do
                conn.Execute(
                    "INSERT INTO ledger_entry_split_categories (category_id, entry_id) VALUES (@category_id, @entry_id)",
                    {| category_id = categoryId.ToString(); entry_id = row.id |},
                    tx
                )
                |> ignore

                written <- written + 1

            for accountId in splitTransferAccountIds entry do
                conn.Execute(
                    "INSERT INTO ledger_entry_split_transfers (entry_id, transfer_account_id) VALUES (@entry_id, @transfer_account_id)",
                    {| entry_id = row.id; transfer_account_id = accountId.ToString() |},
                    tx
                )
                |> ignore

                written <- written + 1

        tx.Commit()
        written)

/// Faltet gespeicherte Ereignisse je Buchung nach laufender Nummer zum Zustand, nach Id
/// sortiert. Rein; Grundlage von `replayAll` und der Migrationsprobe.
let private replayRecorded (recorded: RecordedLedgerEvent list) : Entry list =
    recorded
    |> List.groupBy (fun r -> r.Event.EntryId)
    |> List.map (fun (_, forEntry) ->
        forEntry
        |> List.sortBy (fun r -> r.Sequence)
        |> List.map (fun r -> r.Event)
        |> List.fold (fun state ev -> Some (apply state ev)) None
        |> Option.get)
    |> List.sortBy (fun e ->
        let (EntryId id) = e.Id
        id.ToString())

/// Der Zustand aller Buchungen aus `ledger_entries` auf der übergebenen Connection, nach Id sortiert wie `replayRecorded`:
/// die Gegenprobe zum Replay auf einer isolierten Verbindung (ADR 0118, Umschlüsselung der Übertragsziele).
let private loadAllEntriesIn (conn: SqliteConnection) (tx: SqliteTransaction) : Entry list =
    conn.Query<EntryRow>("SELECT * FROM ledger_entries", transaction = tx)
    |> Seq.map rowToEntry
    |> Seq.sortBy (fun e ->
        let (EntryId id) = e.Id
        id.ToString())
    |> Seq.toList

/// `loadAllEntriesIn` ohne Transaktion.
let internal loadAllEntriesOn (conn: SqliteConnection) : Entry list = loadAllEntriesIn conn null

// ============================================
// Lena-Flags werden Rückfragen (ledger-p2hd0)
// ============================================

/// Die Marke der einmaligen Umstellung in `ledger_migrations`.
let internal lenaFlagsToQuestionsMigrationName = "lena-flags-to-questions"

// Reiht gleichzeitige Umstellungen im Prozess ein, wie `transferTargetMigrationGate`.
let private lenaFlagsToQuestionsGate = obj ()

/// Was die Umstellung getan hat.
type internal LenaFlagMigration = {
    /// Buchungen mit neu geschriebenen Flag- oder Frage-Spalten.
    Rewritten: int
    /// Danach offene Fragen, ohne die an gelöschten Buchungen.
    OpenQuestions: int
    /// Umgeschriebene Buchungen ohne „Lena“ in den alten Spalten: Ihr Flag wich schon vorher vom Log ab.
    DeviatedBefore: EntryId list
}

/// Einmalige Umstellung beim Start hinter der Marke `lenaFlagsToQuestionsMigrationName`: faltet das ganze Log mit `apply`,
/// das ein altes Lena-Flag als Frage von Roman an Lena deutet, und schreibt Flag- und Frage-Spalten jeder Buchung, bei der
/// sie abweichen, auch gelöschter. Ein UPDATE allein aus den Spalten reicht nicht: ein unter „Lena“ verdecktes Flag
/// *Markiert* und das Datum der Frage stehen nur im Log. Danach werden diese Spalten aller Buchungen neu gelesen und mit
/// dem Replay verglichen; eine Abweichung oder eine Buchung nur auf einer Seite bricht den Start ab und lässt die
/// Datenbank unverändert (eine Transaktion). Das Log wird nur gelesen (ADR 0013 Punkt 7). Ohne Lauf `None`.
let internal migrateLenaFlagsToQuestionsOn (conn: SqliteConnection) : LenaFlagMigration option =
    if conn.State <> System.Data.ConnectionState.Open then
        conn.Open()

    conn.Execute("CREATE TABLE IF NOT EXISTS ledger_migrations (name TEXT PRIMARY KEY, applied_at TEXT NOT NULL)")
    |> ignore

    let isDone (tx: SqliteTransaction) =
        conn.ExecuteScalar<int64>(
            "SELECT COUNT(*) FROM ledger_migrations WHERE name = @name",
            {| name = lenaFlagsToQuestionsMigrationName |},
            tx
        ) > 0L

    if isDone null then
        None
    else
      lock lenaFlagsToQuestionsGate (fun () ->
        use tx = conn.BeginTransaction()

        if isDone tx then
            None
        else
            let marksOf (entries: Entry list) =
                entries |> List.map (fun e -> e.Id, (e.FlagColor, e.FlagName, e.OpenQuestion)) |> Map.ofList

            let replayed = replayRecorded (loadAllEventsOn conn tx)
            let expected = marksOf replayed
            let before = marksOf (loadAllEntriesIn conn tx)
            let outdated =
                replayed
                |> List.filter (fun e ->
                    let marks = Map.tryFind e.Id before
                    marks.IsSome && marks <> Map.tryFind e.Id expected)
            let deviatedBefore =
                outdated
                |> List.filter (fun e ->
                    match Map.tryFind e.Id before with
                    | Some (_, name, _) -> not (isLenaFlagName name)
                    | None -> false)

            // Ein UPDATE je Buchung mit Absicht: es sind die mit einem Lena-Flag (und `deviatedBefore`), alle in derselben
            // Transaktion.
            for entry in outdated do
                conn.Execute(
                    """UPDATE ledger_entries
                       SET flag_color = @flag_color, flag_name = @flag_name, question_id = @question_id,
                           question_asked_user_id = @question_asked_user_id,
                           question_asked_by_user_id = @question_asked_by_user_id, question_asked_at = @question_asked_at
                       WHERE id = @id""",
                    entryParams entry,
                    tx
                )
                |> ignore

            let after = marksOf (loadAllEntriesIn conn tx)

            if after <> expected then
                let deviating =
                    Set.union (after |> Map.keys |> Set.ofSeq) (expected |> Map.keys |> Set.ofSeq)
                    |> Set.filter (fun id -> Map.tryFind id after <> Map.tryFind id expected)
                    |> Seq.map (fun (EntryId id) -> id.ToString())
                    |> Seq.toList
                let shown = String.Join(", ", List.truncate 20 deviating)
                failwith
                    $"Flag und Rückfrage weichen nach der Umstellung bei {List.length deviating} Buchungen vom Ereignis-Log ab (ledger-p2hd0), nichts geschrieben: {shown}"

            conn.Execute(
                "INSERT INTO ledger_migrations (name, applied_at) VALUES (@name, @at)",
                {| name = lenaFlagsToQuestionsMigrationName; at = dateToText DateTime.UtcNow |},
                tx
            )
            |> ignore

            tx.Commit()
            Some
                { Rewritten = List.length outdated
                  OpenQuestions = replayed |> List.filter (fun e -> e.OpenQuestion.IsSome && e.Removal.IsNone) |> List.length
                  DeviatedBefore = deviatedBefore |> List.map (fun e -> e.Id) })

/// Legt die Ereignistabelle (ADR 0083) und die Kassenbuch-Tabellen auf der
/// übergebenen Verbindung an, überführt ein früheres Log nach `events` (ledger-k9tm2), führt
/// die Spalten-Migrationen samt Backfills aus, stellt Lena-Flags einmal auf Rückfragen um
/// (`migrateLenaFlagsToQuestionsOn`) und baut anschließend die abgeleiteten
/// Split-Indextabellen neu auf (ADR 0038, Decision Punkt 6): der Aufruf folgt dem Muster
/// von `Persistence.initializeDatabase`.
let internal initializeLedgerSchemaOn (conn: SqliteConnection) =
    createLedgerSchemaOn conn
    match migrateLenaFlagsToQuestionsOn conn with
    | Some result ->
        printfn "Lena-Flags auf Rückfragen umgestellt: %d Buchungen geändert, %d Fragen offen" result.Rewritten result.OpenQuestions
        if not result.DeviatedBefore.IsEmpty then
            let ids = result.DeviatedBefore |> List.map (fun (EntryId id) -> string id) |> String.concat ", "
            eprintfn "Flag wich schon vor der Umstellung vom Ereignis-Log ab, es steht jetzt wie im Log: %s" ids
    | None -> ()
    rebuildSplitIndexes conn |> ignore

/// `initializeLedgerSchemaOn` auf der Datenbank der Anwendung, beim Serverstart.
let initializeLedgerSchema () =
    EventStore.initializeSchema ()
    use conn = Core.getConnection ()
    initializeLedgerSchemaOn conn

// ============================================
// Lesepfad
// ============================================

/// Die vollständige Historie einer Buchung, nach `stream_version`.
let loadEventsForEntry (entryId: EntryId) : Async<RecordedLedgerEvent list> =
    async {
        let (EntryId id) = entryId
        let! recorded = EventStore.loadStream ledgerContext entryAggregate (EventStore.GuidId id)
        return recorded |> List.map (toRecordedLedgerEvent (ynabAccountResolution ()))
    }

/// Die Historien mehrerer Buchungen, je nach `stream_version`, in Stücken gelesen. Eine Buchung ohne Ereignis fehlt.
let loadEventsForEntries (entryIds: EntryId list) : Async<Map<EntryId, LedgerEvent list>> =
    async {
        if List.isEmpty entryIds then
            return Map.empty
        else
            use conn = Core.getConnection ()
            conn.Open()
            let resolve = ynabAccountResolutionOn conn null
            let found = ResizeArray<RecordedLedgerEvent>()
            for chunk in entryIds |> List.map (fun (EntryId id) -> entryStreamId id) |> List.distinct |> List.chunkBySize 400 do
                let! rows =
                    conn.QueryAsync<StoredEventRow>(
                        """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                                  actor_ref, event_type, schema_version, payload, command_id
                           FROM events WHERE context = @context AND stream_id IN @streamIds
                           ORDER BY stream_id, stream_version""",
                        {| context = ledgerContext; streamIds = chunk |}
                    )
                    |> Async.AwaitTask
                found.AddRange(rows |> Seq.map (rowToRecordedEvent resolve))
            return found |> Seq.map (fun r -> r.Event) |> Seq.toList |> List.groupBy (fun e -> e.EntryId) |> Map.ofList
    }

/// Das gesamte Kassenbuch-Log, je Buchung nach `stream_version`.
let loadAllEvents () : Async<RecordedLedgerEvent list> =
    async {
        use conn = Core.getConnection ()
        conn.Open()
        return loadAllEventsOn conn null
    }

/// Die Beträge aller von Bob angelegten Buchungen (`CashExpenseAdded`, Actor `Bob`), deren
/// Ereignis-Zeitpunkt in [fromUtc, toUtc) liegt (ledger-ssmp3, ADR 0068). Für die
/// Tagesgrenze des Bots: gezählt wird, was gespeichert ist, nicht was im Speicher steht.
/// Liest nur Zeilen des Kassenbuchs (`context = 'ledger'`); der Vergleich auf `occurred_at`
/// läuft wie vor ledger-k9tm2 über den Text im Format `o`.
let internal loadBobBookedAmountsBetweenOn (conn: SqliteConnection) (fromUtc: DateTime) (toUtc: DateTime) : Money list =
    conn.Query<StoredEventRow>(
        """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                  actor_ref, event_type, schema_version, payload, command_id
           FROM events
           WHERE context = @context AND actor_kind = 'Bob' AND event_type = 'CashExpenseAdded'
             AND occurred_at >= @fromAt AND occurred_at < @toAt""",
        {| context = ledgerContext; fromAt = dateToText fromUtc; toAt = dateToText toUtc |}
    )
    |> Seq.map (rowToRecordedEvent (ynabAccountResolutionOn conn null))
    |> Seq.choose (fun r ->
        match r.Event.Body with
        | CashExpenseAdded p -> Some p.Amount
        | _ -> None)
    |> Seq.toList

/// Wie `loadBobBookedAmountsBetweenOn`, auf der Standard-Verbindung.
let loadBobBookedAmountsBetween (fromUtc: DateTime) (toUtc: DateTime) : Async<Money list> =
    async {
        use conn = Core.getConnection ()
        return loadBobBookedAmountsBetweenOn conn fromUtc toUtc
    }

/// Der gespeicherte Zustand einer Buchung.
let loadEntry (entryId: EntryId) : Async<Entry option> =
    async {
        let (EntryId id) = entryId
        use conn = Core.getConnection ()
        let! row =
            conn.QueryFirstOrDefaultAsync<EntryRow>(
                "SELECT * FROM ledger_entries WHERE id = @id",
                {| id = id.ToString() |}
            )
            |> Async.AwaitTask
        return if isNull (box row) then None else Some (rowToEntry row)
    }

/// Die gespeicherten Zustände mehrerer Buchungen, in Stücken zu 400 Ids (ledger-r8h19, kein
/// N+1 in Sammelbefehlen und im Spiegel-Lauf). Eine unbekannte Id fehlt in der Map; eine leere
/// Liste fragt nichts ab.
let loadEntries (entryIds: EntryId list) : Async<Map<EntryId, Entry>> =
    async {
        let ids = entryIds |> List.distinct |> List.map (fun (EntryId id) -> id.ToString())
        if List.isEmpty ids then
            return Map.empty
        else
            use conn = Core.getConnection ()
            let mutable found : Map<EntryId, Entry> = Map.empty
            for chunk in List.chunkBySize 400 ids do
                let! rows =
                    conn.QueryAsync<EntryRow>("SELECT * FROM ledger_entries WHERE id IN @ids", {| ids = chunk |})
                    |> Async.AwaitTask
                for row in rows do
                    let entry = rowToEntry row
                    found <- Map.add entry.Id entry found
            return found
    }

/// Alle gespeicherten Buchungen, nach Id sortiert.
let loadAllEntries () : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<EntryRow>("SELECT * FROM ledger_entries ORDER BY id") |> Async.AwaitTask
        return rows |> Seq.map rowToEntry |> Seq.toList
    }

/// Alle Buchungen eines Kontos, neueste zuerst, aus der Zustandstabelle (ADR 0013). In der Produktion ruft sie nur
/// `loadAccountHistory` (Bewertung und Depot-Ansicht); die Kassenbuch-Seite lädt seitenweise.
///
/// Bewusst **kein** `SUM(amount)` und kein `CAST(amount AS REAL)`: der Betrag bleibt
/// exakter Dezimal-Text, der Kontostand wird in F# ueber die geladenen Buchungen
/// summiert (ADR 0017).
let loadEntriesForAccount (accountId: LedgerAccountId) : Async<Entry list> =
    async {
        let (LedgerAccountId id) = accountId
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<EntryRow>(
                "SELECT * FROM ledger_entries WHERE account_id = @id ORDER BY date DESC, id DESC",
                {| id = id.ToString() |}
            )
            |> Async.AwaitTask
        return rows |> Seq.map rowToEntry |> Seq.toList
    }

/// Die Buchungen eines Kontos samt ihrer Ereignisse mit der Stelle in der Ereignisreihenfolge (`events.position`),
/// für die Bewertung eines Kontos des Depots (ledger-nwd34, `Ledger.Depot.accountHistory`). Zwei Abfragen: die
/// Buchungen, dann ihre Ereignisse über die Stream-Ids.
let loadAccountHistory (accountId: LedgerAccountId) : Async<Entry list * (int64 * LedgerEvent) list> =
    async {
        let! entries = loadEntriesForAccount accountId
        match entries with
        | [] -> return [], []
        | _ ->
            use conn = Core.getConnection ()
            let resolve = ynabAccountResolutionOn conn null
            let streams = entries |> List.map (fun e -> let (EntryId id) = e.Id in entryStreamId id)
            let! rows =
                conn.QueryAsync<StoredEventRow>(
                    """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                              actor_ref, event_type, schema_version, payload, command_id
                       FROM events WHERE context = @context AND stream_id IN @streams ORDER BY position""",
                    {| context = ledgerContext; streams = streams |}
                )
                |> Async.AwaitTask
            return entries, rows |> Seq.map (fun row -> row.position, (rowToRecordedEvent resolve row).Event) |> Seq.toList
    }

/// Eine ING-Buchung eines Kassenbuch-Kontos, wie sie importiert wurde (banking-import-qyasr, ADR 0102 Punkt 4):
/// Schlüssel, Buchungstag, Betrag und Payee aus `EntryImportedFromIng`, nicht aus dem heutigen Stand (Roman oder YNAB
/// können sie geändert haben). Dazu die aktuelle YNAB-Id (`ynab`-Verknüpfung, die nicht abgelöst ist) und ob die
/// Buchung in YNAB mit einer anderen zusammengelegt wurde. Gelöschte, verworfene und wartende Buchungen gehören dazu.
type IngBookedEntry = {
    EntryId: EntryId
    ImportId: string
    BookingDate: DateTime
    Amount: Money
    Payee: string option
    YnabTransactionId: string option
    MergedInYnab: bool
}

[<CLIMutable>]
type private IngBookedRow = {
    entry_id: string
    schema_version: int64
    payload: string
    merged_into_entry_id: string option
    ynab_transaction_id: string option
}

/// Ein `EntryImportedFromIng` ließ sich nicht lesen. Die Meldung nennt nur Buchungs-Id und Schema-Version: der
/// Fehler des Decoders kann den Payload zitieren, also Payee und Verwendungszweck.
exception IngImportUnreadable of entryId: string * schemaVersion: int
    with
        override this.Message =
            $"EntryImportedFromIng der Buchung {this.entryId} (Schema-Version {this.schemaVersion}) nicht lesbar"

/// Die ING-Buchungen eines Kassenbuch-Kontos mit importiertem Buchungstag von `fromDay` bis `toDay` (beide
/// eingeschlossen), in einer Abfrage. Der Tag steht nur im Payload und SQLite-JSON-Funktionen sind tabu (ADR 0013
/// Punkt 8): das genaue Fenster fällt in F#. Die Abfrage grenzt nur grob nach unten ab, über den Zeitpunkt des
/// Imports: eine Buchung mit Buchungstag ab `fromDay` kann erst an diesem Tag oder später importiert worden sein
/// (`occurred_at` des `EntryImportedFromIng` ist der Zeitpunkt des Pushs, UTC im Format `o`). Ein Tag Puffer vor
/// `fromDay` deckt den Unterschied zwischen Berliner Tag und UTC: ein Import kurz nach Mitternacht in Berlin liegt in
/// UTC noch am Vortag. Ein unlesbares Ereignis wirft `IngImportUnreadable` mit der Buchungs-Id.
let internal loadIngBookedEntriesOn
    (conn: SqliteConnection)
    (accountId: LedgerAccountId)
    (fromDay: DateTime)
    (toDay: DateTime)
    : IngBookedEntry list =
    let (LedgerAccountId id) = accountId
    let importedFrom = DateTime.SpecifyKind(fromDay.Date.AddDays -1.0, DateTimeKind.Utc)
    conn.Query<IngBookedRow>(
        """SELECT le.id AS entry_id, ev.schema_version, ev.payload, le.merged_into_entry_id,
                  (SELECT y.value FROM ledger_entry_links y
                   WHERE y.entry_id = le.id AND y.system = @ynab
                     AND NOT EXISTS (SELECT 1 FROM ledger_entry_links s WHERE s.system = @superseded AND s.value = y.value)
                   ORDER BY y.value LIMIT 1) AS ynab_transaction_id
           FROM ledger_entries le
           JOIN events ev
             ON ev.context = @context AND ev.event_type = 'EntryImportedFromIng'
            AND ev.stream_id = @streamPrefix || le.id
            AND ev.occurred_at >= @importedFrom
           WHERE le.account_id = @account""",
        {| account = id.ToString()
           importedFrom = dateToText importedFrom
           context = ledgerContext
           streamPrefix = EventStore.streamIdOf ledgerContext entryAggregate (EventStore.TextId "")
           ynab = linkSystemToString YnabSystem
           superseded = linkSystemToString YnabSupersededSystem |}
    )
    |> Seq.choose (fun row ->
        match decodePayload noYnabAccountResolution "EntryImportedFromIng" (int row.schema_version) row.payload with
        | Ok (EntryImportedFromIng p) when p.Date.Date >= fromDay.Date && p.Date.Date <= toDay.Date ->
            Some
                { EntryId = EntryId (Guid.Parse row.entry_id)
                  ImportId = p.ImportId
                  BookingDate = p.Date
                  Amount = p.Amount
                  Payee = p.Payee
                  YnabTransactionId = row.ynab_transaction_id
                  MergedInYnab = row.merged_into_entry_id.IsSome }
        | Ok _ -> None
        | Error _ -> raise (IngImportUnreadable (row.entry_id, int row.schema_version)))
    |> Seq.toList

/// Wie `loadIngBookedEntriesOn`, auf der Standard-Verbindung.
let loadIngBookedEntries (accountId: LedgerAccountId) (fromDay: DateTime) (toDay: DateTime) : Async<IngBookedEntry list> =
    async {
        use conn = Core.getConnection ()
        return loadIngBookedEntriesOn conn accountId fromDay toDay
    }

/// Eine Buchung des Kassenbuchs als Kandidat der Duplikatprüfung des Abrufs (ADR 0110 Punkt 1, banking-import-sw1zc,
/// banking-import-rw1j5): der heutige Stand der Buchung, ihre Kategorie (eine Split-Buchung ohne), ihre
/// `import_id`-Verknüpfungen (auch abgelöste `:r<n>`), ob sie ein Übertrag ist und ihre `ynab`-Verknüpfung.
type DuplicateCandidate = {
    EntryId: EntryId
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    /// Die Kategorie-Id als Text, wie sie in der Spalte steht; der Order-ID-Vorschlag prüft sie selbst.
    CategoryId: string option
    CategoryName: string option
    ImportIds: string list
    TransferAccountId: LedgerAccountId option
    TransferEntryId: EntryId option
    /// Die YNAB-Id der Buchung (`ynab`-Verknüpfung, nicht abgelöst), `None` ohne Verknüpfung.
    YnabTransactionId: string option
}

[<CLIMutable>]
type private DuplicateCandidateRow = {
    id: string
    date: string
    amount: string
    currency: string
    payee: string
    memo: string
    transfer_account_id: string
    transfer_entry_id: string
    category_id: string
    category_name: string
    ynab_transaction_id: string
    import_ids: string
}

/// Die Kandidaten der Duplikatprüfung eines Kassenbuch-Kontos (ADR 0110 Punkt 1): alle Buchungen, die im Kontostand
/// zählen, mit Datum ab `fromDay`. Nicht gelöscht oder verworfen (`removed = 0`), nicht zusammengelegt; wartende,
/// nicht mit YNAB verknüpfte und in BB erfasste zählen mit. Eine Abfrage, die `import_id`-Verknüpfungen kommen als
/// Unterabfrage mit Zeilenumbruch getrennt. Sortiert nach Datum, dann Id: bei mehreren passenden Buchungen trägt die
/// früheste das Urteil (`DuplicateDetection.detectDuplicateInLedger`), unabhängig vom Abfrageplan.
let internal loadDuplicateCandidatesOn
    (conn: SqliteConnection)
    (accountId: LedgerAccountId)
    (fromDay: DateTime)
    : DuplicateCandidate list =
    let (LedgerAccountId id) = accountId
    conn.Query<DuplicateCandidateRow>(
        """SELECT le.id, le.date, le.amount, le.currency, le.payee, le.memo, le.transfer_account_id,
                  le.transfer_entry_id,
                  CASE WHEN le.splits = '[]' THEN le.category_id END AS category_id,
                  CASE WHEN le.splits = '[]' THEN le.category_name END AS category_name,
                  (SELECT y.value FROM ledger_entry_links y
                   WHERE y.entry_id = le.id AND y.system = @ynab
                     AND NOT EXISTS (SELECT 1 FROM ledger_entry_links s WHERE s.system = @superseded AND s.value = y.value)
                   ORDER BY y.value LIMIT 1) AS ynab_transaction_id,
                  (SELECT group_concat(l.value, char(10)) FROM ledger_entry_links l
                   WHERE l.entry_id = le.id AND l.system = @importIdSystem) AS import_ids
           FROM ledger_entries le
           WHERE le.account_id = @account
             AND le.removed = 0
             AND le.merged_into_entry_id IS NULL
             AND substr(le.date, 1, 10) >= @fromDay
           ORDER BY le.date, le.id""",
        {| account = id.ToString()
           importIdSystem = linkSystemToString ImportIdSystem
           ynab = linkSystemToString YnabSystem
           superseded = linkSystemToString YnabSupersededSystem
           fromDay = fromDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) |}
    )
    |> Seq.map (fun row ->
        { EntryId = EntryId (Guid.Parse row.id)
          Date = dateFromText row.date
          Amount = { Amount = decimalFromText row.amount; Currency = row.currency }
          Payee = toOption row.payee
          Memo = toOption row.memo
          CategoryId = toOption row.category_id
          CategoryName = toOption row.category_name
          ImportIds =
            match toOption row.import_ids with
            | Some text -> text.Split('\n') |> List.ofArray
            | None -> []
          TransferAccountId = toOption row.transfer_account_id |> Option.map (Guid.Parse >> LedgerAccountId)
          TransferEntryId = toOption row.transfer_entry_id |> Option.map (Guid.Parse >> EntryId)
          YnabTransactionId = toOption row.ynab_transaction_id })
    |> Seq.toList

/// Wie `loadDuplicateCandidatesOn`, auf der Standard-Verbindung.
let loadDuplicateCandidates (accountId: LedgerAccountId) (fromDay: DateTime) : Async<DuplicateCandidate list> =
    async {
        use conn = Core.getConnection ()
        return loadDuplicateCandidatesOn conn accountId fromDay
    }

// ============================================
// Seitenweise Liste und Kontostaende (ledger-b1xwe)
// ============================================
// Zwei Zweige statt eines "IS NULL OR"-Tricks: ein Konto-Filter oder keiner. Explizit
// statt clever, damit kein Nullable-Parameter-Sonderfall stillschweigend die falschen
// Zeilen liefert. Kein SQL-`SUM`, kein `CAST(amount AS REAL)` irgendwo unten
// (ADR 0017) — die Summenbildung bleibt F#.

/// Die WHERE-Klausel für "zu prüfen" (ADR 0032): nicht genehmigt oder noch offen.
/// `Reconciled` zählt wie `Cleared` als geprüft, deshalb reicht der Vergleich auf
/// `Uncleared`.
let private needsReviewSqlClause = "(approved = 0 OR cleared = 'Uncleared')"

/// Die WHERE-Klausel für eine sichtbare offene Rückfrage (ledger-p2hd0): nicht an einer Buchung, die nicht mehr zählt oder
/// als unsicheres Duplikat wartet, auch nicht mit „Gelöschte zeigen“. Wie `Ledger.QueryHandlers.ReadModel.toEntryView`.
let private openQuestionSqlClause =
    "question_id IS NOT NULL AND removed = 0 AND possible_duplicate IS NULL"

/// Eine Buchung auf einem Konto im Budget (ledger-k4d2r, ADR 0117). Verneint formuliert: ein Konto ohne Zeile in
/// `ledger_accounts` zählt wie eines im Budget (`Ledger.Domain.outsideBudgetAccountIds`).
let private onBudgetSqlClause =
    "account_id NOT IN (SELECT id FROM ledger_accounts WHERE on_budget = 0)"

/// Die Such-Filter Kategorie, Zeitraum, Suche und Betrag mit Richtung (ledger-vgfw3, ADR 0036,
/// ledger-d9z3n, ADR 0095), dazu die Schalter Gelöschte, Zu prüfen, Frage an einen Nutzer und Ohne
/// Kategorie. Gebündelt, weil die meisten Lese-Funktionen unten dieselben Kriterien anwenden
/// müssen (AC "alle Zählwege ziehen mit").
/// `AmountMin`/`AmountMax` und `AmountDirection` werden bewusst NICHT Teil der SQL-Klausel unten: der
/// Betrag liegt als exakter Dezimal-Text (ADR 0017), ein SQL-Vergleich (auch über
/// `CAST(amount AS REAL)`) würde dieselbe Rundungsdrift riskieren, die ADR 0017
/// gerade ausschließt. Sie wirken stattdessen als Nachfilter in F#
/// (`amountMatches`) auf die SQL-vorgefilterte Treffermenge — ADR 0017 sah diesen
/// Fall bereits vor ("wenn [Vergleich nach Betrag] auftritt, wird in F# sortiert").
type EntryFilter = {
    /// Alle Konten oder nur die im Budget (ledger-k4d2r).
    Scope: LedgerAccountScope
    IncludeDeleted: bool
    OnlyNeedsReview: bool
    /// Chips „An dich“ und „An <Name>“ (ledger-p2hd0): Buchungen mit offener Frage an diesen Nutzer.
    QuestionFor: Guid option
    /// Chip "Ohne Kategorie" (ADR 0048): Buchungen ohne Ziel (weder Kategorie noch Übertrag) auf einem Konto im Budget.
    WithoutCategory: bool
    CategoryIds: Guid list
    DateFrom: DateTime option
    DateTo: DateTime option
    /// Die freie Suche (ledger-d9z3n): Teiltext in Payee, Memo oder Kategoriename.
    Search: string option
    /// Höhe ohne Vorzeichen (ADR 0095).
    AmountMin: decimal option
    AmountMax: decimal option
    /// Ausgaben, Einnahmen oder beide (ADR 0095).
    AmountDirection: AmountDirection
}

/// Kein Filter gesetzt — die Rückwärtskompatibilitäts-Basislinie (AC1): ein Aufruf
/// mit `noFilter` (plus `IncludeDeleted`/`OnlyNeedsReview` wie zuvor) liefert
/// dasselbe Ergebnis wie vor ledger-vgfw3.
let noFilter = {
    Scope = EveryAccount
    IncludeDeleted = false
    OnlyNeedsReview = false
    QuestionFor = None
    WithoutCategory = false
    CategoryIds = []
    DateFrom = None
    DateTo = None
    Search = None
    AmountMin = None
    AmountMax = None
    AmountDirection = AllDirections
}

/// Der Filter einer Seitenanfrage (ohne Seite und Versatz): die gemeinsame Grundlage für
/// `getLedgerEntriesPage`, `getLedgerPayeeSuggestions` und die Auflösung einer Auswahl
/// `AllExcept` im Stapel-Befehl (ledger-nhwrt), damit alle drei denselben Treffer meinen.
let entryFilterOfPageQuery (query: LedgerEntryPageQuery) : EntryFilter = {
    // Null von einem alten Client ohne das Feld gilt als alle Konten.
    Scope = LedgerAccountScope.orDefault query.Scope
    IncludeDeleted = query.IncludeDeleted
    OnlyNeedsReview = query.OnlyNeedsReview
    QuestionFor = query.QuestionFor
    WithoutCategory = query.WithoutCategory
    CategoryIds = query.CategoryIds
    DateFrom = query.DateFrom
    DateTo = query.DateTo
    Search = query.Search
    AmountMin = query.AmountMin
    AmountMax = query.AmountMax
    // Null von einem alten Client ohne das Feld gilt als beide Richtungen (`AmountDirection.orDefault`).
    AmountDirection = AmountDirection.orDefault query.AmountDirection
}

let private hasAmountFilter (filter: EntryFilter) =
    filter.AmountMin.IsSome || filter.AmountMax.IsSome || filter.AmountDirection <> AllDirections

/// Prüft `AmountMin`/`AmountMax` und `AmountDirection` gegen einen geladenen Betrag, in `decimal`, nie
/// über eine SQL-Bedingung (siehe `EntryFilter`). Die Grenzen gelten für die Höhe ohne Vorzeichen
/// (ADR 0095): „5 bis 50“ trifft eine Ausgabe über 12,00 € wie eine Einnahme über 12,00 €. Beide
/// Enden sind unabhängig voneinander offen: nur `AmountMin` heißt "mindestens", nur `AmountMax`
/// "höchstens". `AmountDirection` trennt Ausgaben (unter 0) und Einnahmen (über 0), ein Betrag von 0 ist
/// keines von beiden.
let private amountMatches (filter: EntryFilter) (amount: decimal) : bool =
    let height = abs amount
    let directionMatches =
        match filter.AmountDirection with
        | AllDirections -> true
        | OnlyOutflows -> amount < 0m
        | OnlyInflows -> amount > 0m
    directionMatches
    && (filter.AmountMin |> Option.forall (fun min -> height >= min))
    && (filter.AmountMax |> Option.forall (fun max -> height <= max))

/// Baut die WHERE-Klausel (ohne die führende `WHERE`) und die dazugehörigen
/// Dapper-Parameter aus Konto und `EntryFilter`, ohne `AmountMin`/`AmountMax` und
/// `AmountDirection` (die wirken als Nachfilter in F#, siehe `EntryFilter`). Gemeinsame Grundlage für alle Lese-Funktionen unten,
/// damit sie nie auseinanderlaufen können (AC "denselben Filter anwenden").
let private buildFilterClause (accountId: LedgerAccountId option) (filter: EntryFilter) : string * DynamicParameters =
    let clause = System.Text.StringBuilder("1 = 1")
    let ps = DynamicParameters()

    match accountId with
    | Some (LedgerAccountId id) ->
        clause.Append(" AND account_id = @accountId") |> ignore
        ps.Add("accountId", id.ToString())
    | None -> ()

    match filter.Scope with
    | EveryAccount -> ()
    | OnlyBudgetAccounts -> clause.Append(" AND ").Append(onBudgetSqlClause) |> ignore

    if not filter.IncludeDeleted then
        clause.Append(" AND removed = 0") |> ignore

    if filter.OnlyNeedsReview then
        clause.Append($" AND {needsReviewSqlClause}") |> ignore

    match filter.QuestionFor with
    | Some userId ->
        clause.Append($" AND {openQuestionSqlClause} AND question_asked_user_id = @questionFor") |> ignore
        ps.Add("questionFor", userIdText (UserId userId))
    | None -> ()

    // Chip "Ohne Kategorie" (ADR 0048): kein Ziel, weder Kategorie noch Übertrag. Außerhalb des Budgets gibt es keine
    // Kategorien, dort ist das kein offener Fall (ADR 0117, ledger-k4d2r), in keinem Umfang.
    let withoutCategoryClause =
        "(category_id IS NULL AND transfer_account_id IS NULL AND transfer_entry_id IS NULL"
        + " AND id NOT IN (SELECT entry_id FROM ledger_entry_split_categories)"
        + " AND id NOT IN (SELECT entry_id FROM ledger_entry_split_transfers)"
        + " AND "
        + onBudgetSqlClause
        + ")"

    match filter.CategoryIds with
    | [] -> if filter.WithoutCategory then clause.Append(" AND ").Append(withoutCategoryClause) |> ignore
    | ids ->
        // Die einfache Kategorie (`category_id`-Spalte) ODER eine Split-Zeilen-
        // Kategorie über die abgeleitete Indextabelle `ledger_entry_split_categories`
        // (ADR 0038): die Split-Zeilen selbst liegen als JSON-Text, und Queries
        // dürfen keine SQLite-JSON-Funktionen benutzen (ADR 0013, Punkt 8): die
        // Indextabelle trägt die Ableitung stattdessen als gewöhnliches SQL. Die
        // äußere Klammer ist tragend: `countDeletedEntries` und
        // `loadPayeeSuggestions` hängen hinter die gebaute Klausel weitere
        // `AND`-Glieder an. Die Unterabfrage ist bewusst nicht korreliert (`id IN
        // (SELECT ...)`, kein `EXISTS` mit Rückverweis auf `ledger_entries.id`):
        // eine korrelierte Form muss je Zeile erneut ausgewertet werden und
        // blockiert die OR-Optimierung. Dieselbe Id-Liste geht unter zwei
        // Parameternamen hinein, statt sich darauf zu verlassen, dass Dapper einen
        // doppelt vorkommenden Listen-Parameter im ganzen Kommandotext erweitert.
        let idTexts = ids |> List.map (fun g -> g.ToString())
        // Mit dem Chip "Ohne Kategorie" per OR in gemeinsamer Klammer (ADR 0048).
        let categoryClause =
            "category_id IN @categoryIds OR id IN (SELECT entry_id FROM ledger_entry_split_categories WHERE category_id IN @splitCategoryIds)"

        if filter.WithoutCategory then
            clause.Append(" AND (").Append(categoryClause).Append(" OR ").Append(withoutCategoryClause).Append(")")
            |> ignore
        else
            clause.Append(" AND (").Append(categoryClause).Append(")") |> ignore
        ps.Add("categoryIds", idTexts)
        ps.Add("splitCategoryIds", idTexts)

    // Datum liegt als ISO-8601-Roundtrip-Text (ADR 0017, Punkt 4: "`\"o\"` plus
    // `RoundtripKind`"). Roundtrip heißt: die Länge hängt vom `DateTimeKind` ab —
    // `Utc` hängt ein `Z` an, `Local` eine Zonenverschiebung, `Unspecified` nichts.
    // Die `date`-Spalte mischt beides: bis ledger-wy10y schrieb der Spiegel `Utc`
    // (`SpecifyKind(..., Utc)`), gespeicherte Zeilen behalten es; Comdirect-/Quick-Add-Zeilen
    // kommen aus `DateTime.Parse` ohne Kind. Ein direkter Textvergleich des vollen
    // Roundtrip-Strings ist deshalb falsch: je nach Kind-Mix verliert ein Rand still
    // Buchungen genau am Grenztag (siehe Verifier-Befund, Iteration 1). Der Vergleich
    // greift stattdessen nur den Datumsanteil ab (die ersten 10 Zeichen, `yyyy-MM-dd`
    // — bei jedem Kind gleich, weil der Kind-Suffix erst danach beginnt) und
    // vergleicht ihn gegen denselben `yyyy-MM-dd`-Text auf der Bound-Seite. `substr`
    // ist gewöhnliches SQL, keine SQLite-Spezialität (ADR 0013, Punkt 8 verbietet nur
    // `json_extract` u. Ä.). `.Date` kappt eine evtl. Uhrzeit auf der Bound-Seite,
    // damit die Randtage (AC "einschließlich") nicht an einer Uhrzeit scheitern.
    match filter.DateFrom with
    | Some d ->
        clause.Append(" AND substr(date, 1, 10) >= @dateFrom") |> ignore
        ps.Add("dateFrom", d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
    | None -> ()

    match filter.DateTo with
    | Some d ->
        clause.Append(" AND substr(date, 1, 10) <= @dateTo") |> ignore
        ps.Add("dateTo", d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
    | None -> ()

    // Die freie Suche (ledger-d9z3n): Teiltext in Payee, Memo oder Kategoriename. Der Kategoriename
    // kommt aus dem gespeicherten Namen der Buchung und aus dem heutigen Namen in `ledger_categories`
    // (eigene Kategorie oder Split-Zeile). Ohne Berücksichtigung der Groß-/Kleinschreibung, auch für
    // Umlaute: `bb_lower` (ADR 0037) statt der SQLite-Kollation, die nur ASCII A-Z faltet. Beide Seiten
    // des Vergleichs laufen durch dieselbe Funktion, sonst findet ein Suchtext mit Großbuchstaben nichts.
    // `%` und `_` im Suchtext sind Zeichen, keine Platzhalter: `Core.escapeLike` maskiert sie, jedes
    // LIKE trägt dazu `ESCAPE '\'`.
    match filter.Search with
    | Some search ->
        clause
            .Append(" AND (bb_lower(payee) LIKE @search ESCAPE '\\' OR bb_lower(memo) LIKE @search ESCAPE '\\'")
            .Append(" OR bb_lower(category_name) LIKE @search ESCAPE '\\'")
            .Append(" OR category_id IN (SELECT ynab_category_id FROM ledger_categories WHERE bb_lower(name) LIKE @search ESCAPE '\\')")
            .Append(" OR id IN (SELECT entry_id FROM ledger_entry_split_categories WHERE category_id IN")
            .Append(" (SELECT ynab_category_id FROM ledger_categories WHERE bb_lower(name) LIKE @search ESCAPE '\\')))")
        |> ignore
        ps.Add("search", $"%%{Core.escapeLike (Core.searchFold search)}%%")
    | None -> ()

    clause.ToString(), ps

[<CLIMutable>]
type private QueryPlanRow = { id: int64; parent: int64; notused: int64; detail: string }

/// `EXPLAIN QUERY PLAN` der gebauten Filter-Abfrage, zeilenweise (AC12, ADR 0038
/// Decision Punkt 8): beantwortet ausdrücklich "welchen Zugriffspfad nimmt diese
/// Abfrage", nicht "wie lautet das SQL": der Rückgabewert ist deshalb der Plan
/// (die `detail`-Spalte je Zeile), nicht die Klausel selbst, und `buildFilterClause`
/// bleibt `private`. Kein Aufrufer im Produktivpfad, nur für die Prüfung.
let explainEntryFilterPlan (accountId: LedgerAccountId option) (filter: EntryFilter) : string list =
    use conn = Core.getConnection ()
    let whereSql, ps = buildFilterClause accountId filter

    conn.Query<QueryPlanRow>($"EXPLAIN QUERY PLAN SELECT * FROM ledger_entries WHERE {whereSql}", ps)
    |> Seq.map (fun r -> r.detail)
    |> Seq.toList

/// Die Zuordnung Kategorie-Id auf Gruppenname für den Lesepfad (`ledger-h6ptn`). Eine
/// leere Tabelle liefert eine leere Map, nie einen Fehler: nach einem frischen Deploy
/// ohne gelaufenen Spiegel-Lauf ist die Tabelle leer, das ist der vorgesehene Zustand.
let loadCategoryGroups () : Async<Map<Guid, string>> =
    async {
        use conn = Core.getConnection ()

        let! rows =
            conn.QueryAsync<CategoryRow>("SELECT * FROM ledger_categories") |> Async.AwaitTask

        return
            rows
            |> Seq.map (fun r -> Guid.Parse r.ynab_category_id, r.group_name)
            |> Map.ofSeq
    }

/// Die Zuordnung Kategorie-Id auf eigenen Namen (ledger-jkb0f), dieselbe Tabelle wie
/// `loadCategoryGroups`, nur die Spalte `name` statt `group_name`. Speist den
/// Kategorie-Namen-Resolver für `Ledger.Domain.recordComdirectPush`: ein Review-Schritt
/// kann einen fehlenden oder veralteten `CategoryName` tragen (gescheiterter
/// `getCategories`-Aufruf zum Zeitpunkt der Kategorisierung, oder ein seither in YNAB
/// umbenannter Regel-Cache-Name), der Spiegel hält hier den frischeren Stand. Leere
/// Tabelle liefert eine leere Map, nie einen Fehler, wie `loadCategoryGroups`.
let loadCategoryNames () : Async<Map<Guid, string>> =
    async {
        use conn = Core.getConnection ()

        let! rows =
            conn.QueryAsync<CategoryRow>("SELECT * FROM ledger_categories") |> Async.AwaitTask

        return
            rows
            |> Seq.map (fun r -> Guid.Parse r.ynab_category_id, r.name)
            |> Map.ofSeq
    }

/// Der heutige Name einer Kategorie (ADR 0044): der Name aus `ledger_categories`, bei
/// fehlendem oder leerem Treffer der gespeicherte. Eine Stelle für `ReadModel.toEntryView`
/// und den Sortierschlüssel der Kategorie-Sortierung (ADR 0051), damit die Sortierung zeigt,
/// was die Zelle zeigt.
let liveCategoryName (categoryNames: Map<Guid, string>) (YnabCategoryId categoryId) (stored: string) : string =
    match categoryNames |> Map.tryFind categoryId with
    | Some name when not (String.IsNullOrWhiteSpace name) -> name
    | _ -> stored

/// Der Gruppenname einer Kategorie (ADR 0039) aus der Zuordnung Kategorie-Id -> Gruppe,
/// roh (die Sicht trimmt, ein leerer Gruppenname heißt keine Gruppe).
let categoryGroupOf (categoryGroups: Map<Guid, string>) (YnabCategoryId categoryId) : string option =
    categoryGroups |> Map.tryFind categoryId

/// Der voll qualifizierte Kategorie-Name `Gruppe: Name` (ohne Gruppe nur der Name), wie
/// ihn die PC-Tabelle zeigt (`categoryLabelQualified`). Sortierschlüssel von Rang 0 (ADR 0051).
let qualifiedCategoryName
    (categoryNames: Map<Guid, string>)
    (categoryGroups: Map<Guid, string>)
    (category: CategoryRef)
    : string =
    let name = liveCategoryName categoryNames category.CategoryId category.CategoryName
    match categoryGroupOf categoryGroups category.CategoryId with
    | Some group when not (String.IsNullOrWhiteSpace group) -> $"{group.Trim()}: {name}"
    | _ -> name

/// Kontoname je Konto-Id für den Sortierschlüssel "Konto" im F#-Pfad (ADR 0051).
let private loadAccountNames () : Async<Map<string, string>> =
    async {
        use conn = Core.getConnection ()
        let! rows = conn.QueryAsync<AccountRow>("SELECT * FROM ledger_accounts") |> Async.AwaitTask
        return rows |> Seq.map (fun r -> r.id, r.name) |> Map.ofSeq
    }

/// Lädt ALLE Buchungen, die Konto und `EntryFilter` (ohne Betrag) treffen, neueste
/// zuerst, ohne `LIMIT`. Nur der Weg für `AmountMin`/`AmountMax`: weil der Betrag
/// nicht in SQL geprüft werden kann (`EntryFilter`), braucht der Nachfilter in F#
/// die volle Treffermenge der übrigen Kriterien. Ohne Betrags-Filter benutzen
/// `loadEntriesPage`/`countEntries`/`loadAmountsForQuery`/`countDeletedEntries`/
/// `loadPayeeSuggestions` weiterhin ihre eigene, gezielte SQL-Abfrage (LIMIT/OFFSET,
/// COUNT, Projektion) statt dieser Funktion — sonst würde jede Abfrage ohne Not
/// erst alle rund 14.000 Buchungen laden (Task-Vorgabe: "Die Filterung gehört in
/// die Abfrage, nicht hinter sie").
let private loadAllMatching (accountId: LedgerAccountId option) (filter: EntryFilter) : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        let whereSql, ps = buildFilterClause accountId filter
        let! rows =
            conn.QueryAsync<EntryRow>($"SELECT * FROM ledger_entries WHERE {whereSql} ORDER BY date DESC, id DESC", ps)
            |> Async.AwaitTask
        return rows |> Seq.map rowToEntry |> Seq.toList
    }

/// Die Buchungen mehrerer Kategorien (eigene oder als Split-Zeile) zwischen zwei Kalendertagen, beide
/// einschließlich, ohne in YNAB gelöschte, in einer Abfrage (budgeting-p2zr6). Ohne Kategorie keine Abfrage.
let loadCategoriesEntries (categoryIds: Guid list) (firstDay: DateTime) (lastDay: DateTime) : Async<Entry list> =
    match categoryIds with
    | [] -> async { return [] }
    | ids -> loadAllMatching None { noFilter with CategoryIds = ids; DateFrom = Some firstDay; DateTo = Some lastDay }

/// Der Kalendertag der ersten Buchung im Kassenbuch, ohne in YNAB gelöschte (budgeting-k5q2w). Verglichen wird
/// wie im Filter auf dem Tagesteil. `MIN(date)` vor `substr`, damit der Index auf `date` greift (ISO-Format, die
/// Reihenfolge der Texte ist die der Tage). Ohne Buchung `None`.
let loadFirstEntryDate () : Async<DateTime option> =
    async {
        use conn = Core.getConnection ()
        let! first =
            conn.ExecuteScalarAsync<string>("SELECT substr(MIN(date), 1, 10) FROM ledger_entries WHERE removed = 0")
            |> Async.AwaitTask
        return
            first
            |> Option.ofObj
            |> Option.map (fun day -> DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture))
    }

[<CLIMutable>]
type private FirstEntryRow = { CategoryId: string; FirstDay: string }

/// Je Kategorie der Kalendertag ihrer ersten Buchung im Kassenbuch überhaupt (eigene oder als Split-Zeile),
/// ohne in YNAB gelöschte, in einer Abfrage für alle (budgeting-k7r2w, Targets prüfen). Verglichen wird wie in
/// `loadFirstEntryDate` auf dem Tagesteil. Eine Kategorie ohne Buchung fehlt in der Map, ohne Kategorie keine
/// Abfrage.
let loadFirstEntryDaysByCategory (categoryIds: Guid list) : Async<Map<Guid, DateTime>> =
    async {
        match categoryIds with
        | [] -> return Map.empty
        | ids ->
            use conn = Core.getConnection ()
            let idTexts = ids |> List.distinct |> List.map (fun g -> g.ToString())
            let! rows =
                conn.QueryAsync<FirstEntryRow>(
                    """SELECT category_id AS CategoryId, substr(MIN(date), 1, 10) AS FirstDay FROM (
                         SELECT category_id, date FROM ledger_entries
                         WHERE removed = 0 AND category_id IN @categoryIds
                         UNION ALL
                         SELECT s.category_id, e.date FROM ledger_entry_split_categories s
                         JOIN ledger_entries e ON e.id = s.entry_id
                         WHERE e.removed = 0 AND s.category_id IN @splitCategoryIds
                       ) GROUP BY category_id""",
                    {| categoryIds = idTexts; splitCategoryIds = idTexts |}
                )
                |> Async.AwaitTask
            return
                rows
                |> Seq.map (fun row ->
                    Guid.Parse row.CategoryId,
                    DateTime.ParseExact(row.FirstDay, "yyyy-MM-dd", CultureInfo.InvariantCulture))
                |> Map.ofSeq
    }

/// Die Buchungen einer Kategorie (eigene oder als Split-Zeile) zwischen zwei Kalendertagen, beide
/// einschließlich, ohne in YNAB gelöschte, neueste zuerst (budgeting-m1bce).
let loadCategoryEntries (YnabCategoryId categoryId) (firstDay: DateTime) (lastDay: DateTime) : Async<Entry list> =
    loadCategoriesEntries [ categoryId ] firstDay lastDay

/// Die Buchungen zwischen zwei Kalendertagen (beide einschließlich, ohne in YNAB gelöschte), die einen
/// unkategorisierten Anteil haben können, in einer Abfrage (ledger-w3n8d): ohne Kategorie und ohne Übertrag, oder mit
/// Split. Mit `withTransfers` auch ein Übertrag ohne Kategorie (er zählt, wenn er das Budget verlässt, budgeting-wbvzn);
/// ohne Konto außerhalb des Budgets zählt er nie und bleibt ungeladen. Ob eine Split-Zeile unkategorisiert ist, steht nur
/// im JSON der Splits, das SQL nicht lesen darf (ADR 0013, Punkt 8). Die Auswahl der Zeilen trifft deshalb
/// `Ledger.Domain.budgetUncategorizedShare`.
let loadUncategorizedCandidates (withTransfers: bool) (firstDay: DateTime) (lastDay: DateTime) : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<EntryRow>(
                """SELECT * FROM ledger_entries
                   WHERE removed = 0
                     AND substr(date, 1, 10) >= @dateFrom AND substr(date, 1, 10) <= @dateTo
                     AND ((category_id IS NULL
                           AND (@withTransfers = 1 OR (transfer_account_id IS NULL AND transfer_entry_id IS NULL)))
                          OR splits <> '[]')""",
                {| dateFrom = firstDay.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                   dateTo = lastDay.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                   withTransfers = (if withTransfers then 1 else 0) |}
            )
            |> Async.AwaitTask
        return rows |> Seq.map rowToEntry |> Seq.toList
    }

/// Die Überträge (ganze Buchung mit YNAB-Übertragskonto oder aufgelöster Gegenbuchung) zwischen zwei Kalendertagen, beide
/// einschließlich, ohne in YNAB gelöschte, in einer Abfrage (budgeting-wbvzn). Ob ein Übertrag die Budget-Grenze kreuzt,
/// entscheidet `Ledger.Domain.boundaryCrossing`.
let loadTransfersBetween (firstDay: DateTime) (lastDay: DateTime) : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<EntryRow>(
                """SELECT * FROM ledger_entries
                   WHERE removed = 0
                     AND substr(date, 1, 10) >= @dateFrom AND substr(date, 1, 10) <= @dateTo
                     AND (transfer_account_id IS NOT NULL OR transfer_entry_id IS NOT NULL)""",
                {| dateFrom = firstDay.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                   dateTo = lastDay.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) |}
            )
            |> Async.AwaitTask
        return rows |> Seq.map rowToEntry |> Seq.toList
    }

/// Die Buchungen eines Kontos oder (`None`) der Konten aus `scope` zwischen zwei Kalendertagen nach Buchungsdatum, beide
/// einschließlich, ohne in YNAB gelöschte, in einer Abfrage (ledger-rd7gb, Monatssummen). Ob eine Buchung oder
/// Split-Zeile zählt, entscheidet `Ledger.Domain.monthFlow`; Splits stehen nur im JSON, das SQL nicht liest.
let loadEntriesBetween
    (scope: LedgerAccountScope)
    (accountId: LedgerAccountId option)
    (firstDay: DateTime)
    (lastDay: DateTime)
    : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        let accountParam = accountId |> Option.map (fun (LedgerAccountId id) -> id.ToString()) |> Option.toObj
        let! rows =
            conn.QueryAsync<EntryRow>(
                $"""SELECT * FROM ledger_entries
                   WHERE removed = 0
                     AND substr(date, 1, 10) >= @dateFrom AND substr(date, 1, 10) <= @dateTo
                     AND (@accountId IS NULL OR account_id = @accountId)
                     AND (@onlyBudget = 0 OR {onBudgetSqlClause})""",
                {| dateFrom = firstDay.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                   dateTo = lastDay.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                   accountId = accountParam
                   onlyBudget = (match scope with OnlyBudgetAccounts -> 1 | EveryAccount -> 0) |}
            )
            |> Async.AwaitTask
        return rows |> Seq.map rowToEntry |> Seq.toList
    }

[<CLIMutable>]
type private DatedAmountRow = { account_id: string; day: string; amount: string; currency: string; is_transfer: int64 }

/// Konto, Kalendertag, Betrag und die Marke Übertrag jeder Buchung aller Konten bis einschließlich `lastDay`, ohne in YNAB gelöschte, in
/// einer Abfrage (ledger-w3n8d, Konto für die Budget-Achse seit ledger-k4v9p). Summiert wird in F# (ADR 0017:
/// Beträge sind Dezimal-Text, kein SQL-`SUM`).
let loadDatedAmountsUntil (lastDay: DateTime) : Async<DatedAmount list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<DatedAmountRow>(
                """SELECT account_id, substr(date, 1, 10) AS day, amount, currency,
                          (transfer_account_id IS NOT NULL OR transfer_entry_id IS NOT NULL) AS is_transfer
                   FROM ledger_entries
                   WHERE removed = 0 AND substr(date, 1, 10) <= @dateTo""",
                {| dateTo = lastDay.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) |}
            )
            |> Async.AwaitTask
        return
            rows
            |> Seq.map (fun r ->
                { DatedAmount.AccountId = LedgerAccountId (Guid.Parse r.account_id)
                  DatedAmount.Day = DateTime.ParseExact(r.day, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                  DatedAmount.Amount = { Amount = decimalFromText r.amount; Currency = r.currency }
                  DatedAmount.IsTransfer = r.is_transfer <> 0L })
            |> Seq.toList
    }

let private safePage (offset: int) (pageSize: int) (xs: Entry list) : Entry list =
    if offset >= List.length xs then [] else xs |> List.skip offset |> List.truncate pageSize

let private directionSql (direction: LedgerSortDirection) : string =
    match direction with
    | SortAsc -> "ASC"
    | SortDesc -> "DESC"

/// Ob die Sortierung zwingend in F# läuft (ADR 0051 Punkt 4): Betrag und Kategorie, weil
/// der Betrag Text ist (ADR 0017) und der Kategorie-Name erst im Lesepfad entsteht.
let private sortsInMemory (sort: LedgerSort) : bool =
    match sort.Field with
    | SortByAmount
    | SortByCategory -> true
    | SortByDate
    | SortByPayee
    | SortByAccount -> false

/// Das `ORDER BY` der SQL-Felder (ADR 0051 Punkt 5 und 6). Der Richtungstext kommt aus
/// der geschlossenen Union, nie aus Eingabetext.
let private orderBySql (sort: LedgerSort) : string =
    let dir = directionSql sort.Direction
    match sort.Field with
    | SortByDate -> $"date {dir}, id {dir}"
    | SortByPayee ->
        // Leere Payees (NULL, '' und nur Leerzeichen) bekommen den Schlüssel NULL, damit unter
        // ihnen allein der Tiebreaker entscheidet und nicht der rohe Text ('' vor '  ').
        $"(payee IS NULL OR trim(payee) = '') ASC, CASE WHEN trim(payee) = '' THEN NULL ELSE bb_lower(payee) END {dir}, date DESC, id DESC"
    | SortByAccount ->
        $"bb_lower((SELECT name FROM ledger_accounts a WHERE a.id = ledger_entries.account_id)) {dir}, date DESC, id DESC"
    | SortByAmount
    | SortByCategory -> "date DESC, id DESC"

/// Rang einer Buchung für die Kategorie-Sortierung (ADR 0051 Punkt 5), in der Rangfolge
/// von `categoryLabel`: eigene Kategorie (0), Split (1), Übertrag (2), ohne Kategorie (3).
let private categoryRank (entry: Entry) : int =
    if entry.Category.IsSome then 0
    elif not (List.isEmpty entry.Splits) then 1
    elif entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome then 2
    else 3

/// Sortiert die Treffermenge in F# (ADR 0051 Punkt 4): Betrag und Kategorie, und jedes
/// Feld, wenn ein Betragsfilter den F#-Pfad erzwingt. Die Schlüssel entsprechen denen
/// des SQL-Pfads (gefalteter Text, ordinal), der Gleichstand entscheidet nach Punkt 6.
/// Schlüssel werden einmal je Buchung gebildet.
let private sortEntriesInMemory
    (sort: LedgerSort)
    (categoryNames: Map<Guid, string>)
    (categoryGroups: Map<Guid, string>)
    (accountNames: Map<string, string>)
    (entries: Entry list)
    : Entry list =
    let sign =
        match sort.Direction with
        | SortAsc -> 1
        | SortDesc -> -1
    // (Entry, Rang, Textschlüssel, Betrag, Datumstext, Id-Text). Rang 0 ist "hat einen
    // Textschlüssel"; höhere Ränge stehen in beiden Richtungen hinter allen Rang 0.
    let keyed =
        entries
        |> List.map (fun e ->
            let (EntryId id) = e.Id
            let (LedgerAccountId accountGuid) = e.AccountId
            let rank, text =
                match sort.Field with
                | SortByCategory ->
                    (match e.Category with
                     | Some c -> 0, Core.searchFold (qualifiedCategoryName categoryNames categoryGroups c)
                     | None -> categoryRank e, "")
                | SortByPayee ->
                    (match e.Payee with
                     | Some p when not (String.IsNullOrWhiteSpace p) -> 0, Core.searchFold p
                     | _ -> 1, "")
                | SortByAccount ->
                    0, Core.searchFold (accountNames |> Map.tryFind (accountGuid.ToString()) |> Option.defaultValue "")
                | SortByAmount
                | SortByDate -> 0, ""
            struct (e, rank, text, e.Amount.Amount, dateToText e.Date, id.ToString()))
        |> List.toArray
    let tiebreak (struct (_, _, _, _, d1: string, i1: string)) (struct (_, _, _, _, d2: string, i2: string)) =
        let c = String.CompareOrdinal(d2, d1)
        if c <> 0 then c else String.CompareOrdinal(i2, i1)
    let compare' (struct (_, r1, t1, a1, d1, i1) as x) (struct (_, r2, t2, a2, d2, i2) as y) =
        match sort.Field with
        | SortByDate ->
            let c = sign * String.CompareOrdinal(d1, d2)
            if c <> 0 then c else sign * String.CompareOrdinal(i1, i2)
        | SortByAmount ->
            let c = sign * compare a1 a2
            if c <> 0 then c else tiebreak x y
        | SortByPayee
        | SortByAccount
        | SortByCategory ->
            if r1 <> r2 then compare r1 r2
            else
                let c = if r1 = 0 then sign * String.CompareOrdinal(t1, t2) else 0
                if c <> 0 then c else tiebreak x y
    keyed |> Array.toList |> List.sortWith compare' |> List.map (fun (struct (e, _, _, _, _, _)) -> e)

/// Eine Seite der Buchungen eines Kontos oder — `accountId = None` — aller Konten,
/// in der Reihenfolge von `sort` (ADR 0051; `LedgerSort.defaultSort` = neueste zuerst).
/// Liest ausschliesslich die Zustandstabelle (ADR 0013).
/// `filter.IncludeDeleted = false` (Standard, ledger-p3n8k) lässt in YNAB gelöschte
/// Buchungen aus der Seite weg, sonst zählen sie mit. `filter.OnlyNeedsReview = true`
/// (ADR 0032) lässt nur ungeprüfte Buchungen stehen. Die Such-Filter (Kategorie, Zeitraum,
/// Suche, Betrag mit Richtung) wirken zusätzlich, alle als Und-Verknüpfung. Datum, Payee und Konto
/// sortieren in SQL, Betrag und Kategorie sowie jeder Betragsfilter in F#.
let loadEntriesPage
    (accountId: LedgerAccountId option)
    (offset: int)
    (pageSize: int)
    (filter: EntryFilter)
    (sort: LedgerSort)
    : Async<Entry list> =
    async {
        if hasAmountFilter filter || sortsInMemory sort then
            let! all = loadAllMatching accountId filter
            let matching =
                if hasAmountFilter filter then
                    all |> List.filter (fun e -> amountMatches filter e.Amount.Amount)
                else
                    all
            // Nur die Nachschlage-Tabellen laden, die das Feld braucht.
            let! categoryNames =
                if sort.Field = SortByCategory then loadCategoryNames () else async { return Map.empty }
            let! categoryGroups =
                if sort.Field = SortByCategory then loadCategoryGroups () else async { return Map.empty }
            let! accountNames =
                if sort.Field = SortByAccount then loadAccountNames () else async { return Map.empty }
            return
                sortEntriesInMemory sort categoryNames categoryGroups accountNames matching
                |> safePage offset pageSize
        else
            use conn = Core.getConnection ()
            let whereSql, ps = buildFilterClause accountId filter
            ps.Add("limit", pageSize)
            ps.Add("offset", offset)
            let! rows =
                conn.QueryAsync<EntryRow>(
                    $"SELECT * FROM ledger_entries WHERE {whereSql} ORDER BY {orderBySql sort} LIMIT @limit OFFSET @offset",
                    ps
                )
                |> Async.AwaitTask
            return rows |> Seq.map rowToEntry |> Seq.toList
    }

/// Die Gesamtzahl der Buchungen eines Kontos oder aller Konten — die Trefferzahl
/// einer Seiten-Abfrage, nicht die Zahl der geladenen Seite. Derselbe `filter` wie
/// `loadEntriesPage`, damit Trefferzahl und Seite immer zum selben Treffer gehören.
let countEntries (accountId: LedgerAccountId option) (filter: EntryFilter) : Async<int> =
    async {
        if hasAmountFilter filter then
            let! all = loadAllMatching accountId filter
            return all |> List.filter (fun e -> amountMatches filter e.Amount.Amount) |> List.length
        else
            use conn = Core.getConnection ()
            let whereSql, ps = buildFilterClause accountId filter
            let! count = conn.ExecuteScalarAsync<int64>($"SELECT COUNT(*) FROM ledger_entries WHERE {whereSql}", ps) |> Async.AwaitTask
            return int count
    }

/// Die Zahl der in YNAB gelöschten Buchungen eines Kontos oder aller Konten
/// (unabhängig von `filter.IncludeDeleted`, ledger-p3n8k
/// AC2): die Seite soll "N gelöschte Buchungen ausgeblendet" auch zeigen können,
/// während sie ausgeblendet sind. Die Such-Filter (Kategorie, Zeitraum, Suche, Betrag mit Richtung) gelten
/// trotzdem mit, ebenso `OnlyNeedsReview` (ledger-fgt4k): sonst passt die Zahl nicht
/// mehr zum aktiven Filter (AC).
let countDeletedEntries (accountId: LedgerAccountId option) (filter: EntryFilter) : Async<int> =
    async {
        let deletedFilter = { filter with IncludeDeleted = true }
        if hasAmountFilter filter then
            let! all = loadAllMatching accountId deletedFilter
            return
                all
                |> List.filter (fun e -> e.Removal.IsSome && amountMatches filter e.Amount.Amount)
                |> List.length
        else
            use conn = Core.getConnection ()
            let whereSql, ps = buildFilterClause accountId deletedFilter
            let! count =
                conn.ExecuteScalarAsync<int64>($"SELECT COUNT(*) FROM ledger_entries WHERE {whereSql} AND removed = 1", ps)
                |> Async.AwaitTask
            return int count
    }

/// Die Zahl der Buchungen ohne Kategorie (weder Kategorie noch Übertrag) eines Kontos oder aller
/// Konten, nie auf einem Konto außerhalb des Budgets (ledger-k4d2r), ohne in YNAB gelöschte, unabhängig von den
/// übrigen Filtern (ledger-d9z3n): die Anzahl
/// hinter dem Schalter „Ohne Kategorie“ im Filter-Sheet, dasselbe Muster wie `countNeedsReviewEntries`.
let countWithoutCategoryEntries (accountId: LedgerAccountId option) : Async<int> =
    countEntries accountId { noFilter with WithoutCategory = true }

/// Die Zahl der zu prüfenden Buchungen eines Kontos oder aller Konten (ADR 0032),
/// unabhängig von `onlyNeedsReview` (wie `countDeletedEntries`/`IncludeDeleted`):
/// die Seite soll den Chip "Zu prüfen (n)" auch zeigen können, während der Filter
/// aus ist. Gelöschte Buchungen zählen nie mit. Bewusst OHNE die Such-Filter (Kategorie, Zeitraum, Suche, Betrag mit Richtung)
/// (ledger-vgfw3): der Chip ist ein fester Zähler über das Konto, keine
/// Trefferzahl der laufenden Suche — anders als `countDeletedEntries`, das die
/// Summenzeile stützt.
let countNeedsReviewEntries (accountId: LedgerAccountId option) : Async<int> =
    async {
        use conn = Core.getConnection ()
        let! count =
            match accountId with
            | Some (LedgerAccountId id) ->
                conn.ExecuteScalarAsync<int64>(
                    $"SELECT COUNT(*) FROM ledger_entries WHERE account_id = @accountId AND removed = 0 AND {needsReviewSqlClause}",
                    {| accountId = id.ToString() |}
                )
                |> Async.AwaitTask
            | None ->
                conn.ExecuteScalarAsync<int64>(
                    $"SELECT COUNT(*) FROM ledger_entries WHERE removed = 0 AND {needsReviewSqlClause}")
                |> Async.AwaitTask
        return int count
    }

/// Die zu prüfenden Buchungen über alle Konten (ledger-v6s7c, Warteschlange des Durchgehens):
/// dieselbe Bedingung wie `countNeedsReviewEntries None`, gelöschte nie. Die Reihenfolge legt
/// der Lesepfad fest (`reviewQueueOrder`).
let loadNeedsReviewEntries () : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<EntryRow>(
                $"SELECT * FROM ledger_entries WHERE removed = 0 AND {needsReviewSqlClause}")
            |> Async.AwaitTask
        return rows |> Seq.map rowToEntry |> Seq.toList
    }

/// Die zu prüfenden Buchungen ohne Kategorie (wie der Schalter „Ohne Kategorie“: kein Übertrag, keine Aufteilung, nicht
/// außerhalb des Budgets). An ihnen sucht das Durchgehen Konflikte der Regeln (ADR 0128 Punkt 8).
let loadNeedsReviewWithoutCategory () : Async<Entry list> =
    loadAllMatching None { noFilter with OnlyNeedsReview = true; WithoutCategory = true }

[<CLIMutable>]
type private RuleCheckEntryRow = { day: string; payee: string; memo: string; amount: string; currency: string }

/// Payee, Memo, Betrag und Tag jeder gezählten Buchung ohne Überträge, über alle Konten, auf der übergebenen Verbindung.
/// Gegen sie prüfen die Regeln, welche Paare gemeinsame Buchungen haben (ADR 0128 Punkt 6 und 7).
let loadRuleCheckEntriesOn (conn: SqliteConnection) (tx: SqliteTransaction) : RuleCheckEntry list =
    conn.Query<RuleCheckEntryRow>(
        """SELECT substr(date, 1, 10) AS day, payee, memo, amount, currency
           FROM ledger_entries
           WHERE removed = 0 AND transfer_account_id IS NULL AND transfer_entry_id IS NULL""",
        transaction = tx
    )
    |> Seq.map (fun r ->
        { RuleCheckEntry.Day = DateTime.ParseExact(r.day, "yyyy-MM-dd", CultureInfo.InvariantCulture)
          RuleCheckEntry.Payee = toOption r.payee
          RuleCheckEntry.Memo = toOption r.memo
          RuleCheckEntry.Amount = { Amount = decimalFromText r.amount; Currency = r.currency } })
    |> Seq.toList

/// Wie `loadRuleCheckEntriesOn`, auf der Standard-Verbindung.
let loadRuleCheckEntries () : Async<RuleCheckEntry list> =
    async {
        use conn = Core.getConnection ()
        return loadRuleCheckEntriesOn conn null
    }

/// Jede Kategorisierung durch eine Regel, in der Reihenfolge des Logs, auch an gelöschten Buchungen (ADR 0128 Punkt 9).
let loadRuleCategorizations () : Async<RuleCategorization list> =
    async {
        use conn = Core.getConnection ()
        conn.Open()
        let! rows =
            conn.QueryAsync<StoredEventRow>(
                """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id
                   FROM events
                   WHERE context = @context AND event_type = @eventType AND actor_kind = 'Rule'
                   ORDER BY position""",
                {| context = ledgerContext; eventType = eventTypeName (EntryCategorizedByRule Unchecked.defaultof<_>) |}
            )
            |> Async.AwaitTask
        let resolve = ynabAccountResolutionOn conn null
        return
            rows
            |> Seq.map (rowToRecordedEvent resolve)
            |> Seq.choose (fun recorded ->
                match recorded.Event.Actor, recorded.Event.Body with
                | Rule ruleId, EntryCategorizedByRule p ->
                    Some
                        { RuleCategorization.EntryId = recorded.Event.EntryId
                          RuleCategorization.RuleId = ruleId
                          RuleCategorization.Category = p.Category
                          RuleCategorization.OccurredAt = recorded.Event.OccurredAt }
                | _ -> None)
            |> Seq.toList
    }

/// Die Buchungen unter `entryIds`, deren jüngste Kategorisierung `EntryRecategorized` mit Actor
/// `OrderIdMatch` ist (ledger-v6s7c, „aus Bestellnummer“). Eine spätere Änderung durch Roman, eine
/// Regel oder den Spiegel nimmt die Buchung heraus. Gelesen werden nur die Streams der übergebenen
/// Buchungen (die Seite, die Schlange, die eine Buchung), in Stücken.
let loadOrderIdCategorizedEntries (entryIds: EntryId list) : Async<Set<Guid>> =
    async {
        use conn = Core.getConnection ()
        let streamIds = entryIds |> List.map (fun (EntryId g) -> entryStreamId g) |> List.distinct
        let found = ResizeArray<Guid>()
        for chunk in List.chunkBySize 400 streamIds do
            // Die Ereignisse, die die Kategorie setzen oder ändern (`categorySettingEventTypes`): das
            // jüngste davon nennt, woher die heutige kommt.
            let! rows =
                conn.QueryAsync<string>(
                    """SELECT e.stream_id FROM events e
                        WHERE e.context = @context AND e.stream_id IN @streamIds
                          AND e.event_type = @recategorized AND e.actor_kind = 'OrderIdMatch'
                          AND NOT EXISTS (
                            SELECT 1 FROM events later
                            WHERE later.context = e.context AND later.stream_id = e.stream_id
                              AND later.stream_version > e.stream_version
                              AND later.event_type IN @categorySetting)""",
                    {| context = ledgerContext
                       streamIds = chunk
                       recategorized = eventTypeName (EntryRecategorized Unchecked.defaultof<_>)
                       categorySetting = categorySettingEventTypes |}
                )
                |> Async.AwaitTask
            found.AddRange(rows |> Seq.map entryGuidOfStream)
        return Set.ofSeq found
    }

/// Die Buchungen mit einer sichtbaren offenen Frage über alle Konten (ledger-g6jy5, ledger-g47hp): dieselbe Bedingung wie
/// `countOpenQuestions`, gelöschte und wartende also nie. Die Reihenfolge legt der Lesepfad fest.
let loadOpenQuestionEntriesOn (conn: SqliteConnection) : Entry list =
    conn.Query<EntryRow>($"SELECT * FROM ledger_entries WHERE {openQuestionSqlClause}")
    |> Seq.map rowToEntry
    |> List.ofSeq

/// Wie `loadOpenQuestionEntriesOn`, auf der Datenbank der Anwendung.
let loadOpenQuestionEntries () : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        return loadOpenQuestionEntriesOn conn
    }

[<CLIMutable>]
type private QuestionCountRow = { user_id: string; question_count: int64 }

/// Die Zahl der offenen Fragen je gefragtem Nutzer in einem Konto oder in den Konten aus `scope` (ledger-p2hd0),
/// unabhängig von `QuestionFor` und den Such-Filtern: wie `countNeedsReviewEntries` ein fester Zähler für die Chips „An
/// dich“ und „An <Name>“, aber im Umfang der Liste (ledger-k4d2r). Ein Nutzer ohne offene Frage fehlt.
let countOpenQuestions (scope: LedgerAccountScope) (accountId: LedgerAccountId option) : Async<Map<Guid, int>> =
    async {
        use conn = Core.getConnection ()
        let whereSql, ps = buildFilterClause accountId { noFilter with Scope = scope }
        let! rows =
            conn.QueryAsync<QuestionCountRow>(
                $"SELECT question_asked_user_id AS user_id, COUNT(*) AS question_count FROM ledger_entries WHERE {whereSql} AND {openQuestionSqlClause} GROUP BY question_asked_user_id",
                ps
            )
            |> Async.AwaitTask
        return rows |> Seq.map (fun row -> Guid.Parse row.user_id, int row.question_count) |> Map.ofSeq
    }

[<CLIMutable>]
type private AmountRow = { amount: string; currency: string }

/// Die Betraege aller Buchungen eines Treffers (ein Konto oder alle), fuer die in F#
/// gebildete Summe ueber den GESAMTEN Treffer (ADR 0017, ledger-b1xwe AC1). Bewusst
/// kein `SUM(amount)`: der Betrag liegt als exakter Dezimal-Text, nicht als `REAL`.
/// Derselbe `filter` wie `loadEntriesPage`/`countEntries`, damit die Summe zum
/// tatsächlichen Treffer passt.
let loadAmountsForQuery (accountId: LedgerAccountId option) (filter: EntryFilter) : Async<Money list> =
    async {
        if hasAmountFilter filter then
            let! all = loadAllMatching accountId filter
            return all |> List.filter (fun e -> amountMatches filter e.Amount.Amount) |> List.map (fun e -> e.Amount)
        else
            use conn = Core.getConnection ()
            let whereSql, ps = buildFilterClause accountId filter
            let! rows =
                conn.QueryAsync<AmountRow>($"SELECT amount, currency FROM ledger_entries WHERE {whereSql}", ps)
                |> Async.AwaitTask
            return rows |> Seq.map (fun r -> { Amount = decimalFromText r.amount; Currency = r.currency }) |> Seq.toList
    }

[<CLIMutable>]
type private PayeeCountRow = { payee: string; cnt: int64 }

/// Fasst literale Payee-Zählungen (eine Zeile je tatsächlich vorkommender
/// Schreibweise, z. B. aus `GROUP BY payee`) zu den eigentlichen Vorschlägen
/// zusammen: gruppiert über `Core.searchFold` (dieselbe Faltung wie der
/// Payee-Filter selbst, ADR 0037), summiert die Anzahl je gefalteter Gruppe und
/// wählt als Anzeige-Schreibweise die häufigste vorkommende Schreibweise, bei
/// Gleichstand die lexikografisch kleinste nach Ordinalvergleich (ledger-h4qtx).
/// Beide Zweige von `loadPayeeSuggestions` rufen ausschließlich diese eine
/// Funktion auf, damit ihre Gruppierung nicht auseinanderlaufen kann. Bewusst
/// NICHT `GROUP BY bb_lower(payee)` in SQL: SQLite legt bei einer Aggregation
/// ohne `MIN`/`MAX` nicht fest, welche Zeile ein nicht gruppiertes Feld wie
/// `payee` liefert (SQLite-Dokumentation: "the specific value returned for bare
/// columns in aggregate queries is undefined" ohne `min()`/`max()`). Das hätte
/// die Anzeige-Schreibweise dem Ausführungsplan überlassen, nicht der hier
/// getroffenen Entscheidung.
let private groupFoldedPayeeCounts (literalCounts: (string * int) list) : (string * int) list =
    literalCounts
    |> List.groupBy (fun (payee, _) -> Core.searchFold payee)
    |> List.map (fun (_, group) ->
        let totalCount = group |> List.sumBy snd
        let display =
            group
            |> List.sortWith (fun (payeeA, countA) (payeeB, countB) ->
                if countA <> countB then
                    compare countB countA
                else
                    String.CompareOrdinal(payeeA, payeeB))
            |> List.head
            |> fst
        display, totalCount)
    |> List.sortByDescending snd

/// Die Payees eines Treffers samt ihrer Anzahl **innerhalb dieses Treffers**
/// (ledger-vgfw3 AC, ADR 0036) — nicht über alle Buchungen, nicht über die geladene
/// Seite.
///
/// Beide Schreibweisen desselben Payees (z. B. "Rewe" und "REWE") gehören zu
/// einem Vorschlag, nicht zu zwei getrennten (ledger-h4qtx, ADR 0037): dieselbe
/// Faltung wie die freie Suche, über die gemeinsame
/// `groupFoldedPayeeCounts`.
let loadPayeeSuggestions (accountId: LedgerAccountId option) (filter: EntryFilter) : Async<(string * int) list> =
    async {
        if hasAmountFilter filter then
            let! all = loadAllMatching accountId filter
            return
                all
                |> List.filter (fun e -> amountMatches filter e.Amount.Amount)
                |> List.choose (fun e -> e.Payee)
                |> List.countBy id
                |> groupFoldedPayeeCounts
        else
            use conn = Core.getConnection ()
            let whereSql, ps = buildFilterClause accountId filter
            let! rows =
                conn.QueryAsync<PayeeCountRow>(
                    $"SELECT payee, COUNT(*) as cnt FROM ledger_entries WHERE {whereSql} AND payee IS NOT NULL GROUP BY payee",
                    ps
                )
                |> Async.AwaitTask
            return rows |> Seq.map (fun r -> r.payee, int r.cnt) |> Seq.toList |> groupFoldedPayeeCounts
    }

[<CLIMutable>]
type private PayeeCategoryRow = { category_id: string; cnt: int64; latest: string }

/// Die Kategorien, die ein Payee im Kassenbuch bisher hatte (ledger-sfab0, ADR 0055
/// Nachtrag): Vorschläge im Kategorie-Picker. Payee ohne Beachtung der Groß-/Kleinschreibung
/// (`bb_lower`, ADR 0037), nicht in YNAB gelöschte Buchungen mit gesetzter `category_id`,
/// die ausgeschlossene Kategorie (die aktuelle) zählt nicht mit. Häufigste zuerst, bei
/// Gleichstand die Kategorie mit der jüngsten Buchung, höchstens `limit`.
let loadPayeeCategorySuggestions (payee: string) (exclude: Guid option) (limit: int) : Async<Guid list> =
    async {
        use conn = Core.getConnection ()
        let excludeSql = if exclude.IsSome then " AND category_id <> @exclude" else ""
        let sql =
            "SELECT category_id, COUNT(*) AS cnt, MAX(date) AS latest FROM ledger_entries "
            + "WHERE bb_lower(payee) = @payee AND removed = 0 AND category_id IS NOT NULL"
            + excludeSql
            + " GROUP BY category_id ORDER BY cnt DESC, latest DESC LIMIT @limit"
        let ps = DynamicParameters()
        ps.Add("payee", Core.searchFold payee)
        ps.Add("limit", limit)
        exclude |> Option.iter (fun id -> ps.Add("exclude", id.ToString()))
        let! rows = conn.QueryAsync<PayeeCategoryRow>(sql, ps) |> Async.AwaitTask
        return rows |> Seq.map (fun r -> Guid.Parse r.category_id) |> Seq.toList
    }

[<CLIMutable>]
type private LastCategoryRow = { category_id: string }

/// Die Kategorie der jüngsten Buchung dieses Payees (ledger-at63w, Vorbelegung beim Erfassen):
/// Payee ohne Groß-/Kleinschreibung, ohne gelöschte Buchungen und ohne Buchungen ohne
/// Kategorie; jüngste nach Buchungsdatum. `None`, wenn es keine gibt.
let loadLastPayeeCategory (payee: string) : Async<Guid option> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<LastCategoryRow>(
                "SELECT category_id FROM ledger_entries WHERE bb_lower(payee) = @payee AND removed = 0 AND category_id IS NOT NULL ORDER BY date DESC, rowid DESC LIMIT 1",
                {| payee = Core.searchFold payee |}
            )
            |> Async.AwaitTask
        return rows |> Seq.tryHead |> Option.map (fun r -> Guid.Parse r.category_id)
    }

[<CLIMutable>]
type private CapturedRow = { stream_id: string }

/// Die Buchungen, die ein Nutzer selbst erfasst hat (`CashExpenseAdded` mit Actor `UserInBb` oder
/// `QuickAdd`), neueste zuerst, höchstens `limit` (ledger-at63w, Zuletzt-Chips und zuletzt
/// genutztes Konto). Bob zählt nicht.
let internal loadCapturedEntryIdsOn (conn: SqliteConnection) (limit: int) : EntryId list =
    conn.Query<CapturedRow>(
        """SELECT stream_id FROM events
           WHERE context = @context AND event_type = 'CashExpenseAdded' AND actor_kind IN ('UserInBb', 'QuickAdd')
           ORDER BY position DESC LIMIT @limit""",
        {| context = ledgerContext; limit = limit |}
    )
    |> Seq.map (fun r -> EntryId (entryGuidOfStream r.stream_id))
    |> Seq.toList

/// Wie `loadCapturedEntryIdsOn`, auf der Standard-Verbindung.
let loadCapturedEntryIds (limit: int) : Async<EntryId list> =
    async {
        use conn = Core.getConnection ()
        return loadCapturedEntryIdsOn conn limit
    }

/// Die letzten Buchungen je offenem Kassenbuch-Konto ohne `excludedAccountId` (ledger-sre0f, Zuletzt-Chips):
/// höchstens `perAccount` je Konto, ohne in YNAB gelöschte, gleich wer sie angelegt hat (in BB erfasst,
/// Bob, Spiegel). Eine Abfrage für alle Konten, kein N+1. Sortiert nach Konto, je Konto neueste zuerst:
/// Buchungsdatum absteigend, bei gleichem Tag die zuletzt verbuchte (rowid) zuerst.
let internal loadRecentEntriesPerAccountOn
    (conn: SqliteConnection)
    (excludedAccountId: LedgerAccountId option)
    (perAccount: int)
    : Entry list =
    // Ohne Import-Konto ein leerer Text, keine Id passt darauf. Nicht NULL: `account_id <> NULL` ist in SQL
    // nie wahr und die Abfrage gäbe still keine Zeile zurück.
    let excluded =
        match excludedAccountId with
        | Some (LedgerAccountId id) -> id.ToString()
        | None -> ""
    conn.Query<EntryRow>(
        """SELECT * FROM (
             SELECT e.*, ROW_NUMBER() OVER (PARTITION BY e.account_id ORDER BY e.date DESC, e.rowid DESC) AS recent_rank
             FROM ledger_entries e JOIN ledger_accounts a ON a.id = e.account_id
             WHERE e.removed = 0 AND a.closed = 0 AND e.account_id <> @excluded)
           WHERE recent_rank <= @perAccount
           ORDER BY account_id, recent_rank""",
        {| excluded = excluded; perAccount = perAccount |}
    )
    |> Seq.map rowToEntry
    |> Seq.toList

/// Wie `loadRecentEntriesPerAccountOn`, auf der Standard-Verbindung.
let loadRecentEntriesPerAccount (excludedAccountId: LedgerAccountId option) (perAccount: int) : Async<Entry list> =
    async {
        use conn = Core.getConnection ()
        return loadRecentEntriesPerAccountOn conn excludedAccountId perAccount
    }

/// Actor und Körper des ersten Ereignisses einer Buchung (ledger-at63w: "Rückgängig" nur für
/// eine in BB erfasste Buchung). Liest nur die Zeile mit `stream_version = 1`, nicht das ganze
/// Log. `None` für eine unbekannte Buchung.
let loadEntryOrigin (entryId: EntryId) : Async<(Actor * LedgerEventBody) option> =
    async {
        let (EntryId id) = entryId
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<StoredEventRow>(
                """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id
                   FROM events
                   WHERE context = @context AND stream_id = @streamId AND stream_version = 1""",
                {| context = ledgerContext; streamId = entryStreamId id |}
            )
            |> Async.AwaitTask
        let resolve = ynabAccountResolutionOn conn null
        return rows |> Seq.map (fun row -> (rowToRecordedEvent resolve row).Event) |> Seq.toList |> Ledger.Domain.originOf
    }

[<CLIMutable>]
type private BalanceRow = { account_id: string; amount: string; currency: string; removed: int64 }

/// Die Rohdaten fuer die Kontostaende aller Konten in einem Durchlauf (ledger-b1xwe
/// AC2): Konto, Betrag und Geloescht-Kennzeichen jeder Buchung, ungefiltert — die
/// Auswahl "nicht geloescht" trifft die reine Funktion `ledgerBalancesByAccount`
/// (Shared.Domain), nicht diese Query. Kein SQL-`SUM`, kein `GROUP BY` mit Aggregat.
let loadAmountsForBalances () : Async<(Guid * Money * bool) list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<BalanceRow>("SELECT account_id, amount, currency, removed FROM ledger_entries")
            |> Async.AwaitTask
        return
            rows
            |> Seq.map (fun r ->
                Guid.Parse r.account_id, { Amount = decimalFromText r.amount; Currency = r.currency }, r.removed = 1L)
            |> Seq.toList
    }

[<CLIMutable>]
type private OriginRow = { stream_id: string; actor_kind: string; actor_ref: string }

/// Die Herkunft jeder Buchung: der Actor ihres **ersten** Ereignisses (`stream_version = 1`).
/// Eine Zeile je Buchung, kein Replay: die Herkunft steht fest, sobald die Buchung entsteht.
let internal loadEntryOriginsOn (conn: SqliteConnection) : Map<Guid, Actor> =
    conn.Query<OriginRow>(
        "SELECT stream_id, actor_kind, actor_ref FROM events WHERE context = @context AND stream_version = 1",
        {| context = ledgerContext |}
    )
    |> Seq.map (fun row ->
        match actorFromColumns row.actor_kind (toOption row.actor_ref) with
        | Ok actor -> entryGuidOfStream row.stream_id, actor
        | Error e -> failwith $"Herkunft von {row.stream_id} nicht lesbar: {e}")
    |> Map.ofSeq

/// Wie `loadEntryOriginsOn`, auf der Standard-Verbindung.
let loadEntryOrigins () : Async<Map<Guid, Actor>> =
    async {
        use conn = Core.getConnection ()
        return loadEntryOriginsOn conn
    }

/// Alle Fremd-Id-Verknuepfungen einer Buchung.
let linksForEntry (entryId: EntryId) : Async<EntryLink list> =
    async {
        let (EntryId id) = entryId
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<LinkRow>(
                "SELECT * FROM ledger_entry_links WHERE entry_id = @id ORDER BY system, value",
                {| id = id.ToString() |}
            )
            |> Async.AwaitTask
        return
            rows
            |> Seq.map (fun r ->
                match linkSystemFromString r.system with
                | Ok s -> { EntryId = EntryId (Guid.Parse r.entry_id); System = s; Value = r.value }
                | Error e -> failwith e)
            |> Seq.toList
    }

let private linkOfRow (r: LinkRow) : EntryLink =
    match linkSystemFromString r.system with
    | Ok s -> { EntryId = EntryId (Guid.Parse r.entry_id); System = s; Value = r.value }
    | Error e -> failwith e

/// Alle Fremd-Id-Verknüpfungen mehrerer Buchungen, in Stücken zu 400 Ids (ledger-r8h19), je
/// Buchung wie `linksForEntry` nach System und Wert sortiert. Eine Buchung ohne Verknüpfung
/// und eine unbekannte Id fehlen in der Map; eine leere Liste fragt nichts ab.
let linksForEntries (entryIds: EntryId list) : Async<Map<EntryId, EntryLink list>> =
    async {
        let ids = entryIds |> List.distinct |> List.map (fun (EntryId id) -> id.ToString())
        if List.isEmpty ids then
            return Map.empty
        else
            use conn = Core.getConnection ()
            let found = ResizeArray<EntryLink>()
            for chunk in List.chunkBySize 400 ids do
                let! rows =
                    conn.QueryAsync<LinkRow>("SELECT * FROM ledger_entry_links WHERE entry_id IN @ids", {| ids = chunk |})
                    |> Async.AwaitTask
                for row in rows do
                    found.Add (linkOfRow row)
            return
                found
                |> Seq.toList
                |> List.groupBy (fun l -> l.EntryId)
                |> List.map (fun (entryId, links) ->
                    entryId, links |> List.sortBy (fun l -> linkSystemToString l.System, l.Value))
                |> Map.ofList
    }

[<CLIMutable>]
type private EntryCreationRow = { id: string; event_type: string; position: int64 }

/// Die lebenden Buchungen eines Kassenbuch-Kontos mit Art und Stelle ihres ersten Ereignisses: mit Verweis auf eine
/// andere Seite (`transfer_entry_id`, `withPartner`) oder ohne, mit dem Datum ab `dateFrom` und vor `dateTo` (Tage als
/// `yyyy-MM-dd`, über den Index auf `date`). Geteilt von `loadCounterpartCandidates` und `loadTransferLinkCandidates`.
let private loadEntryCreationRows
    (accountId: LedgerAccountId)
    (withPartner: bool)
    (dateFrom: DateTime)
    (dateTo: DateTime)
    : EntryCreationRow list =
    let (LedgerAccountId id) = accountId
    let day (d: DateTime) = d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    use conn = Core.getConnection ()
    conn.Query<EntryCreationRow>(
        """SELECT le.id, ev.event_type, ev.position FROM ledger_entries le
           JOIN events ev
             ON ev.context = @context AND ev.stream_id = @streamPrefix || le.id AND ev.stream_version = 1
           WHERE le.account_id = @account AND le.removed = 0
             AND (le.transfer_entry_id IS NOT NULL) = @withPartner
             AND le.date >= @dateFrom AND le.date < @dateTo""",
        {| context = ledgerContext
           streamPrefix = EventStore.streamIdOf ledgerContext entryAggregate (EventStore.TextId "")
           account = id.ToString()
           withPartner = (if withPartner then 1 else 0)
           dateFrom = day dateFrom
           dateTo = day dateTo |}
    )
    |> Seq.toList

/// Die Buchungen eines Kassenbuch-Kontos, die der Abruf vielleicht als Gegenbuchung ersetzt (ledger-xbgv2): jede
/// lebende Buchung des Kontos mit Verweis auf eine andere Seite (`transfer_entry_id`), dazu die Art und Stelle ihres
/// ersten Ereignisses, ob sie ein Bankimport ist, und die Buchung, auf die sie zeigt. Ob sie eine offene Gegenbuchung ist,
/// entscheidet `Ledger.Domain.isOpenCounterpart`. Ohne Zeitfenster (`DateTime.MinValue` bis `DateTime.MaxValue`).
let loadCounterpartCandidates (accountId: LedgerAccountId) : Async<CounterpartCandidate list> =
    async {
        let rows = loadEntryCreationRows accountId true DateTime.MinValue DateTime.MaxValue
        let ids = rows |> List.map (fun r -> EntryId (Guid.Parse r.id))
        let! entries = loadEntries ids
        let! partners = entries |> Map.toList |> List.choose (fun (_, e) -> e.TransferEntryId) |> loadEntries
        let! links = linksForEntries ids
        return
            rows
            |> List.choose (fun row ->
                let entryId = EntryId (Guid.Parse row.id)
                entries
                |> Map.tryFind entryId
                |> Option.map (fun entry ->
                    { Entry = entry
                      CreatedAsCounterpartInBb = row.event_type = "TransferCounterpartAddedInBb"
                      IsBankImport = links |> Map.tryFind entryId |> Option.defaultValue [] |> isBankImport
                      Partner = entry.TransferEntryId |> Option.bind (fun p -> Map.tryFind p partners)
                      CreatedAt = row.position }))
    }

/// Die Buchungen eines Kassenbuch-Kontos, die BB beim Setzen eines Übertrags an einer Buchung vom Tag `day` vielleicht
/// als andere Seite verbindet (ledger-g4d0b): jede lebende Buchung des Kontos ohne Verweis auf eine andere Seite, deren
/// Datum höchstens `transferLinkMaxDays` + 1 Tage von `day` entfernt liegt, mit der Stelle ihres ersten Ereignisses. Ob
/// sie passt (auch die genaue Tagesgrenze), entscheidet `Ledger.Domain.transferLinkFor`. Eine Bewertungsbuchung
/// (`ValuationRecorded`, ledger-nwd34) ist nie dabei: sie wird nie Seite eines Übertrags, BB legt dann eine Gegenbuchung an.
let loadTransferLinkCandidates (accountId: LedgerAccountId) (day: DateTime) : Async<TransferLinkCandidate list> =
    async {
        let window = float (transferLinkMaxDays + 1)
        let rows =
            loadEntryCreationRows accountId false (day.Date.AddDays -window) (day.Date.AddDays window)
            |> List.filter (fun row -> row.event_type <> valuationRecordedEventType)
        let! entries = rows |> List.map (fun r -> EntryId (Guid.Parse r.id)) |> loadEntries
        return
            rows
            |> List.choose (fun row ->
                entries
                |> Map.tryFind (EntryId (Guid.Parse row.id))
                |> Option.map (fun entry -> { Entry = entry; CreatedAt = row.position }))
    }

/// Die weggenommenen Buchungen eines Kassenbuch-Kontos, die auf `partner` zeigen, mit ihren Ereignissen (ledger-w2gaw).
/// Welche davon beim erneuten Setzen zurückkommt, entscheidet `Ledger.Domain.revivableCounterpart`.
let loadRemovedCounterparts (accountId: LedgerAccountId) (partner: EntryId) : Async<(Entry * LedgerEvent list) list> =
    async {
        let (LedgerAccountId account), (EntryId partnerId) = accountId, partner
        let ids =
            use conn = Core.getConnection ()
            conn.Query<string>(
                "SELECT id FROM ledger_entries WHERE account_id = @account AND transfer_entry_id = @partner AND removed = 1",
                {| account = account.ToString(); partner = partnerId.ToString() |}
            )
            |> Seq.map (Guid.Parse >> EntryId)
            |> Seq.toList
        let! entries = loadEntries ids
        let! events = loadEventsForEntries ids
        return
            entries
            |> Map.toList
            |> List.map (fun (id, entry) -> entry, events |> Map.tryFind id |> Option.defaultValue [])
    }

/// Die Buchungen, an denen Rückgängig des Ersetzens frei ist (ledger-xbgv2), mit dem Tag der ersetzten Gegenbuchung:
/// das jüngste Ereignis am Import ist `EntryTookOverTransferCounterpartOnImport`, und das jüngste an seiner Partnerseite
/// ist `TransferCounterpartReplacedOnImport` auf den Import. Zwei Abfragen über die wenigen Ereignisse dieser Typen.
/// Die dritte Prüfung von `Ledger.Domain.counterpartTakeoverUndo` (die Gegenbuchung ist noch `ReplacedByImport`) fehlt
/// hier mit Absicht: aus diesem Zustand holt sie nur ein Ereignis zurück, das auch an Import oder Partnerseite steht.
/// `CounterpartTakeoverRevokedInBb` steht an allen drei Buchungen, `TransferCounterpartRestoredInBb` folgt nur dem
/// Wiederherstellen oder dem erneuten Setzen an der Partnerseite, das dort ein jüngeres Ereignis hinterlässt; Wiederherstellen an der Gegenbuchung
/// selbst lehnt `restoreDeletedEntry` ab, weil sie kein Lösch-Ereignis hat. Der Befehl prüft die dritte Bedingung trotzdem.
let loadOpenCounterpartTakeovers () : Async<Map<EntryId, DateTime>> =
    async {
        use conn = Core.getConnection ()
        let resolve = ynabAccountResolutionOn conn null
        let latestOf (eventType: string) =
            conn.Query<StoredEventRow>(
                """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id
                   FROM events ev
                   WHERE ev.context = @context AND ev.event_type = @eventType
                     AND ev.stream_version =
                         (SELECT MAX(later.stream_version) FROM events later WHERE later.stream_id = ev.stream_id)""",
                {| context = ledgerContext; eventType = eventType |}
            )
            |> Seq.map (rowToRecordedEvent resolve)
            |> Seq.toList
        let takeovers =
            latestOf "EntryTookOverTransferCounterpartOnImport"
            |> List.choose (fun r ->
                match r.Event.Body with
                | EntryTookOverTransferCounterpartOnImport p -> Some (r.Event.EntryId, p)
                | _ -> None)
        let relinked =
            latestOf "TransferCounterpartReplacedOnImport"
            |> List.choose (fun r ->
                match r.Event.Body with
                | TransferCounterpartReplacedOnImport p -> Some (r.Event.EntryId, p.NewCounterpartEntryId)
                | _ -> None)
            |> Set.ofList
        return
            takeovers
            |> List.filter (fun (importId, p) -> relinked.Contains (p.PartnerEntryId, importId))
            |> List.map (fun (importId, p) -> importId, p.ReplacedCounterpartDate)
            |> Map.ofList
    }

/// Die Buchungen zu mehreren Fremd-Ids eines Systems, in Stücken zu 400 Werten (ledger-r8h19,
/// Spiegel-Lauf). Ein Wert ohne Buchung fehlt in der Map; eine leere Liste fragt nichts ab.
let findEntriesByLinks (system: LinkSystem) (values: string list) : Async<Map<string, EntryId>> =
    async {
        let values = List.distinct values
        if List.isEmpty values then
            return Map.empty
        else
            use conn = Core.getConnection ()
            let mutable found : Map<string, EntryId> = Map.empty
            for chunk in List.chunkBySize 400 values do
                let! rows =
                    conn.QueryAsync<LinkRow>(
                        "SELECT * FROM ledger_entry_links WHERE system = @system AND value IN @values",
                        {| system = linkSystemToString system; values = chunk |}
                    )
                    |> Async.AwaitTask
                for row in rows do
                    found <- Map.add row.value (EntryId (Guid.Parse row.entry_id)) found
            return found
    }

/// Sucht die Buchung zu einer Fremd-Id. Der Spiegel matcht damit YNAB-Id vor ImportId
/// (ADR 0015).
let findEntryByLink (system: LinkSystem) (value: string) : Async<EntryId option> =
    async {
        use conn = Core.getConnection ()
        let! found =
            conn.QueryFirstOrDefaultAsync<string>(
                "SELECT entry_id FROM ledger_entry_links WHERE system = @system AND value = @value",
                {| system = linkSystemToString system; value = value |}
            )
            |> Async.AwaitTask
        return if isNull found then None else Some (EntryId (Guid.Parse found))
    }

/// Baut den Zustand aller Buchungen ausschliesslich aus dem Log neu, ohne zu schreiben.
/// Pflichtgegenprobe zum synchron gefuehrten Zustandsmodell (ADR 0013, Punkt 6).
let replayAll () : Async<Entry list> =
    async {
        let! recorded = loadAllEvents ()
        return replayRecorded recorded
    }

/// `replayAll` auf der übergebenen Connection.
let internal replayAllOn (conn: SqliteConnection) : Entry list = replayRecorded (loadAllEventsOn conn null)

// ============================================
// Probe der Startmigration (ledger-k9tm2)
// ============================================

/// Ergebnis der Migrationsprobe: nur Zahlen und Wahrheitswerte, keine Beträge, Namen oder
/// Ids, damit es in ein Testprotokoll darf.
type LedgerEventMigrationProbe = {
    /// Ereignisse in `ledger_entry_events` vor der Migration.
    EventsBefore: int
    /// Kassenbuch-Ereignisse in `events` nach der Migration.
    EventsAfter: int
    /// Buchungen mit mindestens einem Ereignis.
    Entries: int
    /// Zeilen in `ledger_entries`.
    EntryRows: int
    /// Je Ereignis gleich: Typ, Version, Payload, `occurred_at` als Text, Actor-Art und
    /// Actor-Referenz, Buchung und laufende Nummer; `position` folgt der rowid-Reihenfolge.
    EnvelopeUnchanged: bool
    /// `stream_version` je Buchung lückenlos ab 1.
    StreamVersionsGapless: bool
    /// Replay vor und nach der Migration ergibt denselben Zustand.
    ReplayUnchanged: bool
    /// Replay nach der Migration ist gleich `ledger_entries`.
    ReplayMatchesEntries: bool
    /// Replay nach der Migration ergibt `ledger_entry_split_categories` und
    /// `ledger_entry_split_transfers`.
    ReplayMatchesSplitIndexes: bool
    /// Die Verknüpfungen aus dem Log sind gleich `ledger_entry_links`.
    ReplayMatchesLinks: bool
    /// Die alte Tabelle ist nach der Migration entfernt.
    LegacyTableGone: bool
}

[<CLIMutable>]
type private SplitCategoryRow = { category_id: string; entry_id: string }

[<CLIMutable>]
type private SplitTransferRow = { entry_id: string; transfer_account_id: string }

/// Führt die Startmigration auf der übergebenen Connection aus und prüft sie (ledger-k9tm2,
/// ADR 0083 Abschnitt 6). Gedacht für eine **Kopie** der Produktions-Datenbank: die
/// Migration wird dabei wirklich ausgeführt. Legt `events` an, falls sie fehlt, wie der Start.
let internal probeLedgerEventMigrationOn (conn: SqliteConnection) : LedgerEventMigrationProbe =
    if conn.State <> System.Data.ConnectionState.Open then
        conn.Open()

    EventStore.createSchemaOn conn

    let legacy = if hasLegacyEventLog conn null then loadLegacyEventsOn conn null else []

    let resolve = ynabAccountResolutionOn conn null

    let legacyRecorded =
        legacy
        |> List.map (fun row ->
            recordedLedgerEventOf
                resolve
                (Guid.Parse row.entry_id)
                (int row.sequence)
                (dateFromText row.occurred_at)
                row.actor_kind
                (toOption row.actor_rule_id)
                row.event_type
                (int row.schema_version)
                row.payload)

    let replayBefore = replayRecorded legacyRecorded

    migrateLedgerEventsOn conn |> ignore

    let stored =
        conn.Query<StoredEventRow>(
            """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                      actor_ref, event_type, schema_version, payload, command_id
               FROM events WHERE context = @context ORDER BY position""",
            {| context = ledgerContext |}
        )
        |> Seq.toList

    let sameEnvelope (before: LegacyEventRow) (after: StoredEventRow) =
        after.stream_id = entryStreamId (Guid.Parse before.entry_id)
        && after.stream_version = before.sequence
        && after.event_type = before.event_type
        && after.schema_version = before.schema_version
        && after.payload = before.payload
        && after.occurred_at = before.occurred_at
        && after.actor_kind = before.actor_kind
        && after.actor_ref = toOption before.actor_rule_id
        && after.command_id = None

    let gapless =
        stored
        |> List.groupBy (fun r -> r.stream_id)
        |> List.forall (fun (_, rows) ->
            (rows |> List.map (fun r -> r.stream_version) |> List.sort) = [ 1L .. int64 rows.Length ])

    let recordedAfter = loadAllEventsOn conn null
    let replayAfter = replayRecorded recordedAfter

    let entryRows =
        conn.Query<EntryRow>("SELECT * FROM ledger_entries ORDER BY id") |> Seq.map rowToEntry |> Seq.toList

    let idText (EntryId id) = id.ToString()

    let splitCategoriesFromReplay =
        replayAfter
        |> List.collect (fun e -> splitCategoryIds e |> List.map (fun c -> c.ToString(), idText e.Id))
        |> Set.ofList

    let splitCategoriesInTable =
        conn.Query<SplitCategoryRow>("SELECT category_id, entry_id FROM ledger_entry_split_categories")
        |> Seq.map (fun r -> r.category_id, r.entry_id)
        |> Set.ofSeq

    let splitTransfersFromReplay =
        replayAfter
        |> List.collect (fun e -> splitTransferAccountIds e |> List.map (fun a -> idText e.Id, a.ToString()))
        |> Set.ofList

    let splitTransfersInTable =
        conn.Query<SplitTransferRow>("SELECT entry_id, transfer_account_id FROM ledger_entry_split_transfers")
        |> Seq.map (fun r -> r.entry_id, r.transfer_account_id)
        |> Set.ofSeq

    let linksFromLog =
        recordedAfter
        |> List.collect (fun r -> linksFrom r.Event)
        |> List.map (fun l -> idText l.EntryId, linkSystemToString l.System, l.Value)
        |> Set.ofList

    let linksInTable =
        conn.Query<LinkRow>("SELECT entry_id, system, value FROM ledger_entry_links")
        |> Seq.map (fun r -> r.entry_id, r.system, r.value)
        |> Set.ofSeq

    {
        EventsBefore = legacy.Length
        EventsAfter = stored.Length
        Entries = replayAfter.Length
        EntryRows = entryRows.Length
        EnvelopeUnchanged = legacy.Length = stored.Length && List.forall2 sameEnvelope legacy stored
        StreamVersionsGapless = gapless
        ReplayUnchanged = replayBefore = replayAfter
        ReplayMatchesEntries = replayAfter = entryRows
        ReplayMatchesSplitIndexes =
            splitCategoriesFromReplay = splitCategoriesInTable && splitTransfersFromReplay = splitTransfersInTable
        ReplayMatchesLinks = linksFromLog = linksInTable
        LegacyTableGone = not (hasLegacyEventLog conn null)
    }

// ============================================
// Konten (reiner Zustand, keine Historie in v1)
// ============================================

/// Schreibt ein Konto als Upsert. `transferPayeeId` ist YNABs Übertrags-Payee des Kontos (ADR 0111 Punkt 11),
/// `ynabPosition` seine Stelle in YNABs Kontenliste (ab 0, Reihenfolge der Kontenwahl); `None` lässt einen schon
/// gespeicherten Wert stehen. Seit ledger-wy10y schreibt kein Spiegel-Lauf mehr eine Stelle; die gespeicherten Stellen
/// sind eingefroren und bleiben der Sortierschlüssel der Kontenwahl (ADR 0119).
let saveMirroredAccount (account: LedgerAccount) (transferPayeeId: string option) (ynabPosition: int option) : Async<unit> =
    async {
        let (LedgerAccountId id) = account.Id
        let linkKind, ynabAccountId =
            match account.Link with
            | YnabMirrored (YnabAccountId ynabId) -> "YnabMirrored", box (ynabId.ToString())
            | BbOwned -> "BbOwned", null

        use conn = Core.getConnection ()
        do!
            conn.ExecuteAsync(
                """INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed, transfer_payee_id, ynab_position, on_budget)
                   VALUES (@id, @name, @kind, @link_kind, @ynab_account_id, @closed, @transfer_payee_id, @ynab_position, @on_budget)
                   ON CONFLICT(id) DO UPDATE SET
                     name = excluded.name,
                     kind = excluded.kind,
                     on_budget = excluded.on_budget,
                     link_kind = excluded.link_kind,
                     ynab_account_id = excluded.ynab_account_id,
                     closed = excluded.closed,
                     transfer_payee_id = COALESCE(excluded.transfer_payee_id, ledger_accounts.transfer_payee_id),
                     ynab_position = COALESCE(excluded.ynab_position, ledger_accounts.ynab_position)""",
                {|
                    id = id.ToString()
                    name = account.Name
                    kind = accountKindToText account.Kind
                    link_kind = linkKind
                    ynab_account_id = ynabAccountId
                    closed = (if account.Closed then 1 else 0)
                    on_budget = budgetAxisToInt account.BudgetAxis
                    transfer_payee_id = Option.toObj transferPayeeId
                    ynab_position = ynabPosition |> Option.map int64 |> Option.toNullable
                |}
            )
            |> Async.AwaitTask
            |> Async.Ignore
    }

let saveAccount (account: LedgerAccount) : Async<unit> = saveMirroredAccount account None None

[<CLIMutable>]
type private AccountPositionRow = { id: string; ynab_position: int64 }

/// Die Stelle je Kassenbuch-Konto in YNABs Kontenliste beim letzten Spiegel-Lauf (ledger-a7k4t), soweit gespiegelt.
let loadYnabPositions () : Async<Map<LedgerAccountId, int>> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<AccountPositionRow>(
                "SELECT id, ynab_position FROM ledger_accounts WHERE ynab_position IS NOT NULL"
            )
            |> Async.AwaitTask
        return rows |> Seq.map (fun r -> LedgerAccountId (Guid.Parse r.id), int r.ynab_position) |> Map.ofSeq
    }

let loadAccounts () : Async<LedgerAccount list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<AccountRow>("SELECT * FROM ledger_accounts ORDER BY name") |> Async.AwaitTask
        return rows |> Seq.map rowToAccount |> Seq.toList
    }

let findAccountByYnabAccountId (YnabAccountId ynabId: YnabAccountId) : Async<LedgerAccount option> =
    async {
        use conn = Core.getConnection ()
        let! row =
            conn.QueryFirstOrDefaultAsync<AccountRow>(
                "SELECT * FROM ledger_accounts WHERE ynab_account_id = @id",
                {| id = ynabId.ToString() |}
            )
            |> Async.AwaitTask
        return if isNull (box row) then None else Some (rowToAccount row)
    }

// ============================================
// Kategorien (Stammdaten, gespiegelt wie die Konten; ADR 0039)
// ============================================

let private upsertCategorySql =
    """INSERT INTO ledger_categories (ynab_category_id, name, group_name, updated_at)
       VALUES (@ynab_category_id, @name, @group_name, @updated_at)
       ON CONFLICT(ynab_category_id) DO UPDATE SET
          name = excluded.name,
          group_name = excluded.group_name,
          updated_at = excluded.updated_at"""

let private categoryParameters (now: DateTime) (categories: YnabCategory list) =
    let at = dateToText now
    categories
    |> List.map (fun c ->
        let (YnabCategoryId id) = c.Id

        {|
            ynab_category_id = id.ToString()
            name = c.Name
            group_name = c.GroupName
            updated_at = at
        |})

/// `upsertCategories` auf einer offenen Verbindung in der Transaktion des Aufrufers, gestempelt mit `now` (UTC). Für
/// die Schreibwege der Seite Kategorien (budgeting-w6s2a), die Liste und `ledger_categories` in einer Transaktion
/// schreiben.
let upsertCategoriesOn (conn: SqliteConnection) (tx: SqliteTransaction) (now: DateTime) (categories: YnabCategory list) : unit =
    if not (List.isEmpty categories) then
        conn.Execute(upsertCategorySql, categoryParameters now categories, tx) |> ignore

/// Schreibt die gelieferten Kategorien als Upsert: ein geänderter Gruppenname
/// überschreibt die bestehende Zeile, es entsteht keine zweite. Kategorien, die in der
/// übergebenen Liste fehlen (in YNAB gelöscht), bleiben unverändert stehen, diese
/// Funktion löscht nie (ADR 0039, Punkt 3).
let upsertCategories (categories: YnabCategory list) : Async<unit> =
    async {
        if List.isEmpty categories then
            ()
        else
            use conn = Core.getConnection ()
            let parameters = categoryParameters DateTime.UtcNow categories
            do! conn.ExecuteAsync(upsertCategorySql, parameters) |> Async.AwaitTask |> Async.Ignore
    }

// ============================================
// Bankstand (ADR 0114)
// ============================================

[<CLIMutable>]
type private BankBalanceRow = { amount: string; currency: string; observed_at: string }

/// Schreibt einen Bankstand in einer offenen Transaktion: ein neuer Stand ersetzt den alten, je Konto eine Zeile.
let private insertBankBalanceOn (conn: SqliteConnection) (tx: SqliteTransaction) (LedgerAccountId accountId) (balance: BankBalance) =
    conn.Execute(
        """INSERT INTO ledger_bank_balances (account_id, amount, currency, observed_at)
           VALUES (@accountId, @amount, @currency, @observedAt)
           ON CONFLICT(account_id) DO UPDATE SET
               amount = excluded.amount,
               currency = excluded.currency,
               observed_at = excluded.observed_at""",
        {| accountId = accountId.ToString()
           amount = decimalToText balance.Amount.Amount
           currency = balance.Amount.Currency
           observedAt = dateToText balance.ObservedAt |},
        tx
    )
    |> ignore

/// Schreibt den Bankstand eines Kassenbuch-Kontos (Zustand, ADR 0083). Ein neuer Stand ersetzt den alten,
/// je Konto eine Zeile.
let saveBankBalance (accountId: LedgerAccountId) (balance: BankBalance) : Async<unit> =
    async {
        use conn = Core.getConnection ()
        conn.Open()
        use tx = conn.BeginTransaction()
        insertBankBalanceOn conn tx accountId balance
        tx.Commit()
    }

[<CLIMutable>]
type private BankBalanceAccountRow = { account_id: string; amount: string; currency: string; observed_at: string }

/// Die Bankstände aller Konten in einer Abfrage (ledger-bvw57, Bankvergleich), je Kassenbuch-Konto der zuletzt
/// abgelegte Stand. Ein Konto ohne Abruf mit Saldo fehlt.
let loadBankBalances () : Async<Map<LedgerAccountId, BankBalance>> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<BankBalanceAccountRow>("SELECT account_id, amount, currency, observed_at FROM ledger_bank_balances")
            |> Async.AwaitTask
        return
            rows
            |> Seq.map (fun r ->
                LedgerAccountId (Guid.Parse r.account_id),
                { Amount = { Amount = decimalFromText r.amount; Currency = r.currency }
                  ObservedAt = dateFromText r.observed_at })
            |> Map.ofSeq
    }

[<CLIMutable>]
type private BankComparisonRow =
    { account_id: string
      amount: string
      currency: string
      removed: int64
      cleared: string
      from_bank_import: int64 }

/// Die Rohdaten des Bankvergleichs (ledger-bvw57) in einer Abfrage: je Buchung eines Kontos mit Bankstand Konto,
/// Betrag, Gelöscht-Kennzeichen, `cleared` und ob sie eine Verknüpfung `comdirect` oder `ing` trägt. Ungefiltert nach
/// „gelöscht“, die Auswahl trifft die reine Funktion `Ledger.Domain.bankComparisons`. Kein SQL-`SUM` (ADR 0017).
let loadBankComparisonInputs () : Async<BankComparisonInput list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<BankComparisonRow>(
                """SELECT e.account_id, e.amount, e.currency, e.removed, e.cleared,
                          EXISTS (SELECT 1 FROM ledger_entry_links l
                                  WHERE l.entry_id = e.id AND l.system IN (@comdirect, @ing)) AS from_bank_import
                   FROM ledger_entries e
                   WHERE e.account_id IN (SELECT account_id FROM ledger_bank_balances)""",
                {| comdirect = linkSystemToString ComdirectSystem; ing = linkSystemToString IngSystem |}
            )
            |> Async.AwaitTask
        return
            rows
            |> Seq.map (fun r ->
                { AccountId = LedgerAccountId (Guid.Parse r.account_id)
                  Amount = { Amount = decimalFromText r.amount; Currency = r.currency }
                  Removed = r.removed = 1L
                  FromBankImport = r.from_bank_import = 1L
                  Cleared = clearedFromText r.cleared } : BankComparisonInput)
            |> Seq.toList
    }

// ============================================
// Depot und Zuordnung der Papiere (ADR 0117 Punkt 2, ledger-zjh7n)
// ============================================
// Zustand ohne Ereignis (ADR 0083): `ledger_depots` je Depot mit seinem Auffangkonto, `ledger_depot_securities` je
// Depot und ISIN das Konto des Papiers und die Marke „neu“. Die Konten selbst stehen in `ledger_accounts`.

[<CLIMutable>]
type private DepotRow = {
    id: string
    bank: string
    depot_number: string
    name: string
    catch_all_account_id: string
}

[<CLIMutable>]
type private DepotSecurityRow = {
    isin: string
    account_id: string
    security_name: string
    is_new: int64
}

let private rowToDepot (row: DepotRow) : Ledger.Depot.Depot =
    { Id = Ledger.Depot.DepotId (Guid.Parse row.id)
      Bank = Ledger.Depot.depotBankFromText row.bank
      DepotNumber = row.depot_number
      Name = row.name
      CatchAllAccountId = LedgerAccountId (Guid.Parse row.catch_all_account_id) }

/// `is_new` in der DB: 1 für die Marke „neu“ (`Unclassified`), 0 für eingeordnet (`Classified`).
let private securityStatusToIsNew (status: Ledger.Depot.SecurityStatus) : int64 =
    match status with
    | Ledger.Depot.Unclassified -> 1L
    | Ledger.Depot.Classified -> 0L

let private securityStatusFromIsNew (isNew: int64) : Ledger.Depot.SecurityStatus =
    match isNew with
    | 1L -> Ledger.Depot.Unclassified
    | 0L -> Ledger.Depot.Classified
    | other -> failwith $"Unbekannter Wert für is_new: {other}"

let private rowToSecurityAssignment (row: DepotSecurityRow) : Ledger.Depot.SecurityAssignment =
    { Isin = row.isin
      AccountId = LedgerAccountId (Guid.Parse row.account_id)
      SecurityName = row.security_name
      Status = securityStatusFromIsNew row.is_new }

/// Legt ein neues Konto in einer laufenden Transaktion an. Die Verknüpfung (`link_kind`, `ynab_account_id`) kommt
/// aus dem Konto, wie in `saveMirroredAccount`. Ein vorhandenes Konto mit derselben Id lässt das Schreiben scheitern.
let private insertAccountOn (conn: SqliteConnection) (tx: SqliteTransaction) (account: LedgerAccount) =
    let (LedgerAccountId id) = account.Id
    let linkKind, ynabAccountId =
        match account.Link with
        | YnabMirrored (YnabAccountId ynabId) -> "YnabMirrored", box (ynabId.ToString())
        | BbOwned -> "BbOwned", null
    conn.Execute(
        """INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed, on_budget)
           VALUES (@id, @name, @kind, @link_kind, @ynab_account_id, @closed, @on_budget)""",
        {| id = id.ToString()
           name = account.Name
           kind = accountKindToText account.Kind
           link_kind = linkKind
           ynab_account_id = ynabAccountId
           closed = (if account.Closed then 1 else 0)
           on_budget = budgetAxisToInt account.BudgetAxis |},
        tx
    )
    |> ignore

/// Alle Depots.
let loadDepots () : Async<Ledger.Depot.Depot list> =
    async {
        use conn = Core.getConnection ()
        let! rows =
            conn.QueryAsync<DepotRow>("SELECT id, bank, depot_number, name, catch_all_account_id FROM ledger_depots ORDER BY name")
            |> Async.AwaitTask
        return rows |> Seq.map rowToDepot |> Seq.toList
    }

/// Ein Depot mit allen Zuordnungen seiner Papiere, `None` für ein unbekanntes Depot.
let loadDepotState (Ledger.Depot.DepotId depotId) : Async<Ledger.Depot.DepotState option> =
    async {
        use conn = Core.getConnection ()
        let! depot =
            conn.QueryFirstOrDefaultAsync<DepotRow>(
                "SELECT id, bank, depot_number, name, catch_all_account_id FROM ledger_depots WHERE id = @id",
                {| id = depotId.ToString() |}
            )
            |> Async.AwaitTask
        if isNull (box depot) then
            return None
        else
            let! rows =
                conn.QueryAsync<DepotSecurityRow>(
                    """SELECT isin, account_id, security_name, is_new FROM ledger_depot_securities
                       WHERE depot_id = @id ORDER BY isin""",
                    {| id = depotId.ToString() |}
                )
                |> Async.AwaitTask
            return Some ({ Depot = rowToDepot depot; Assignments = rows |> Seq.map rowToSecurityAssignment |> Seq.toList } : Ledger.Depot.DepotState)
    }

/// Das Depot, zu dem ein Konto gehört: als Auffangkonto oder als Konto eines zugeordneten Papiers. `None`, wenn das
/// Konto zu keinem Depot gehört (ledger-be7st).
let loadDepotIdOfAccount (LedgerAccountId accountId) : Async<Ledger.Depot.DepotId option> =
    async {
        use conn = Core.getConnection ()
        let! ids =
            conn.QueryAsync<string>(
                """SELECT id FROM ledger_depots WHERE catch_all_account_id = @account_id
                   UNION
                   SELECT depot_id FROM ledger_depot_securities WHERE account_id = @account_id""",
                {| account_id = accountId.ToString() |}
            )
            |> Async.AwaitTask
        // Eine ISIN gehört genau einem Konto ihres Depots und jedes Depot hat sein eigenes Auffangkonto: mehr als eine Id
        // wäre ein Bruch dieser Invariante, keine Wahl zwischen Depots.
        match ids |> Seq.distinct |> Seq.toList with
        | [] -> return None
        | [ id ] -> return Some (Ledger.Depot.DepotId (Guid.Parse id))
        | _ -> return failwith $"Konto {accountId} gehört zu mehr als einem Depot."
    }

/// Schreibt ein neues Depot und sein Auffangkonto in einer Transaktion.
let saveDepotSetUp (depot: Ledger.Depot.Depot) (catchAllAccount: LedgerAccount) : Async<unit> =
    async {
        let (Ledger.Depot.DepotId depotId) = depot.Id
        let (LedgerAccountId catchAllId) = depot.CatchAllAccountId
        use conn = Core.getConnection ()
        conn.Open()
        use tx = conn.BeginTransaction()
        insertAccountOn conn tx catchAllAccount
        conn.Execute(
            """INSERT INTO ledger_depots (id, bank, depot_number, name, catch_all_account_id)
               VALUES (@id, @bank, @depot_number, @name, @catch_all_account_id)""",
            {| id = depotId.ToString()
               bank = Ledger.Depot.depotBankToText depot.Bank
               depot_number = depot.DepotNumber
               name = depot.Name
               catch_all_account_id = catchAllId.ToString() |},
            tx
        )
        |> ignore
        tx.Commit()
    }

/// Schreibt Zuordnungen neuer Papiere in einer offenen Transaktion (reines `INSERT`). Kennt das Depot eine ISIN schon,
/// scheitert das Schreiben mit einer Ausnahme.
let private insertSecurityAssignmentsOn
    (conn: SqliteConnection)
    (tx: SqliteTransaction)
    (Ledger.Depot.DepotId depotId)
    (assignments: Ledger.Depot.SecurityAssignment list)
    =
    for a in assignments do
        let (LedgerAccountId accountId) = a.AccountId
        conn.Execute(
            """INSERT INTO ledger_depot_securities (depot_id, isin, account_id, security_name, is_new)
               VALUES (@depot_id, @isin, @account_id, @security_name, @is_new)""",
            {| depot_id = depotId.ToString()
               isin = a.Isin
               account_id = accountId.ToString()
               security_name = a.SecurityName
               is_new = securityStatusToIsNew a.Status |},
            tx
        )
        |> ignore

/// Schreibt die Einordnung eines Papiers mit der Marke „neu“: Konto und Marke der Zuordnung, dazu ein angelegtes Konto
/// (`openedAccount`, aus „Neues Konto“) in derselben Transaktion. Trägt das Papier die Marke nicht (mehr) oder kennt
/// das Depot es nicht, ändert das `UPDATE` keine Zeile; dann scheitert das Schreiben mit einer Ausnahme, und weder
/// Zuordnung noch Konto entstehen. So hält die DB fest, dass ein eingeordnetes Papier das Konto nicht wechselt.
let saveSecurityClassification
    (Ledger.Depot.DepotId depotId)
    (openedAccount: LedgerAccount option)
    (assignment: Ledger.Depot.SecurityAssignment)
    : Async<unit> =
    async {
        let (LedgerAccountId accountId) = assignment.AccountId
        use conn = Core.getConnection ()
        conn.Open()
        use tx = conn.BeginTransaction()
        openedAccount |> Option.iter (insertAccountOn conn tx)
        let changed =
            conn.Execute(
                """UPDATE ledger_depot_securities
                   SET account_id = @account_id, is_new = @is_new
                   WHERE depot_id = @depot_id AND isin = @isin AND is_new = 1""",
                {| depot_id = depotId.ToString()
                   isin = assignment.Isin
                   account_id = accountId.ToString()
                   is_new = securityStatusToIsNew assignment.Status |},
                tx
            )
        if changed <> 1 then
            invalidOp $"Papier {assignment.Isin} hat im Depot {depotId} keine Marke „neu“; die Einordnung wird nicht geschrieben."
        tx.Commit()
    }

// ============================================
// Depotbestand (ADR 0117 Punkt 4, banking-import-rrvwj)
// ============================================
// Zustand ohne Ereignis (ADR 0083): `depot_snapshots` je Depot und Berliner Kalendertag des Abrufs (Abrufzeitpunkt,
// Stichtag, Gesamtwert), `depot_positions` je Position in der Reihenfolge des Abrufs. Ein zweiter Lauf am selben Tag
// ersetzt den Tag, die übrigen Tage bleiben für den Verlauf.

let private dayToText (day: DateOnly) = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

let private dayFromText (text: string) = DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture)

/// Ein Zeitpunkt der Bank als Text: mit Uhrzeit `yyyy-MM-ddTHH:mm:ss`, nur der Tag `yyyy-MM-dd`.
let private holdingTimeToText (time: Ledger.Depot.HoldingTime) : string =
    match time with
    | Ledger.Depot.HeldAt at -> at.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)
    | Ledger.Depot.HeldOn day -> dayToText day

let private holdingTimeFromText (text: string) : Ledger.Depot.HoldingTime =
    match text.Length with
    | 10 -> Ledger.Depot.HeldOn (dayFromText text)
    | 19 -> Ledger.Depot.HeldAt (DateTime.ParseExact(text, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture))
    | _ -> failwith $"Unbekannter Zeitpunkt im Depotbestand: {text}"

let private moneyFromColumns (amount: string) (currency: string) : Money option =
    match toOption amount, toOption currency with
    | Some a, Some c -> Some { Amount = decimalFromText a; Currency = c }
    | None, None -> None
    | _ -> failwith "Betrag im Depotbestand ohne Währung oder Währung ohne Betrag"

/// Schreibt die Zuordnungen neuer Papiere, den Depotbestand eines Tages und die Bankstände der Konten des Depots in
/// einer Transaktion. Ein Bestand desselben Depots am selben Tag wird ersetzt, samt seiner Positionen. Kennt das Depot
/// eine neue ISIN schon, scheitert das Schreiben mit einer Ausnahme und nichts davon entsteht.
let saveDepotSnapshot
    (newAssignments: Ledger.Depot.SecurityAssignment list)
    (day: DateOnly)
    (observation: Ledger.Depot.DepotHoldingsObservation)
    (balances: (LedgerAccountId * BankBalance) list)
    : Async<unit> =
    async {
        let (Ledger.Depot.DepotId depotId) = observation.DepotId
        let key = {| depot_id = depotId.ToString(); day = dayToText day |}
        use conn = Core.getConnection ()
        conn.Open()
        use tx = conn.BeginTransaction()
        insertSecurityAssignmentsOn conn tx observation.DepotId newAssignments
        conn.Execute("DELETE FROM depot_positions WHERE depot_id = @depot_id AND day = @day", key, tx) |> ignore
        conn.Execute(
            """INSERT INTO depot_snapshots (depot_id, day, observed_at, statement_time, total_amount, total_currency)
               VALUES (@depot_id, @day, @observed_at, @statement_time, @total_amount, @total_currency)
               ON CONFLICT(depot_id, day) DO UPDATE SET
                   observed_at = excluded.observed_at,
                   statement_time = excluded.statement_time,
                   total_amount = excluded.total_amount,
                   total_currency = excluded.total_currency""",
            {| depot_id = key.depot_id
               day = key.day
               observed_at = dateToText observation.ObservedAt
               statement_time = orNull (observation.StatementTime |> Option.map holdingTimeToText)
               total_amount = orNull (observation.Total |> Option.map (fun m -> decimalToText m.Amount))
               total_currency = orNull (observation.Total |> Option.map (fun m -> m.Currency)) |},
            tx
        )
        |> ignore
        observation.Positions
        |> List.iteri (fun index p ->
            let priceKind, price, priceCurrency =
                match p.Price with
                | Some (Ledger.Depot.PricePerUnit money) -> Some "unit", Some (decimalToText money.Amount), Some money.Currency
                | Some (Ledger.Depot.PriceInPercent percent) -> Some "percent", Some (decimalToText percent), None
                | None -> None, None, None
            conn.Execute(
                """INSERT INTO depot_positions
                       (depot_id, day, position, isin, wkn, name, quantity, price_kind, price, price_currency, price_time,
                        value_amount, value_currency, cost_price, cost_currency)
                   VALUES (@depot_id, @day, @position, @isin, @wkn, @name, @quantity, @price_kind, @price, @price_currency,
                           @price_time, @value_amount, @value_currency, @cost_price, @cost_currency)""",
                {| depot_id = key.depot_id
                   day = key.day
                   position = index
                   isin = p.Isin
                   wkn = orNull p.Wkn
                   name = p.Name
                   quantity = decimalToText p.Quantity
                   price_kind = orNull priceKind
                   price = orNull price
                   price_currency = orNull priceCurrency
                   price_time = orNull (p.PriceTime |> Option.map holdingTimeToText)
                   value_amount = orNull (p.Value |> Option.map (fun m -> decimalToText m.Amount))
                   value_currency = orNull (p.Value |> Option.map (fun m -> m.Currency))
                   cost_price = orNull (p.CostPrice |> Option.map (fun m -> decimalToText m.Amount))
                   cost_currency = orNull (p.CostPrice |> Option.map (fun m -> m.Currency)) |},
                tx
            )
            |> ignore)
        for account, balance in balances do
            insertBankBalanceOn conn tx account balance
        tx.Commit()
    }

[<CLIMutable>]
type private DepotSnapshotRow = {
    day: string
    observed_at: string
    statement_time: string
    total_amount: string
    total_currency: string
}

[<CLIMutable>]
type private DepotPositionRow = {
    day: string
    isin: string
    wkn: string
    name: string
    quantity: string
    price_kind: string
    price: string
    price_currency: string
    price_time: string
    value_amount: string
    value_currency: string
    cost_price: string
    cost_currency: string
}

/// Ein gespeicherter Depotbestand: sein Berliner Kalendertag und die Beobachtung, wie sie übergeben wurde.
type StoredDepotSnapshot = {
    Day: DateOnly
    Observation: Ledger.Depot.DepotHoldingsObservation
}

let private rowToHoldingPosition (row: DepotPositionRow) : Ledger.Depot.HoldingPosition =
    let price =
        match toOption row.price_kind with
        | None -> None
        | Some "unit" -> Some (Ledger.Depot.PricePerUnit { Amount = decimalFromText row.price; Currency = row.price_currency })
        | Some "percent" -> Some (Ledger.Depot.PriceInPercent (decimalFromText row.price))
        | Some other -> failwith $"Unbekannte Kursart im Depotbestand: {other}"
    { Isin = row.isin
      Wkn = toOption row.wkn
      Name = row.name
      Quantity = decimalFromText row.quantity
      Price = price
      PriceTime = toOption row.price_time |> Option.map holdingTimeFromText
      Value = moneyFromColumns row.value_amount row.value_currency
      CostPrice = moneyFromColumns row.cost_price row.cost_currency }

/// Alle Depotbestände eines Depots, ältester Tag zuerst, je Tag die Positionen in der Reihenfolge des Abrufs. Zwei
/// Abfragen, unabhängig von der Zahl der Tage. Aufrufer ist die Lesesicht Vermögen (`QueryHandlers.getWealthWith`,
/// ledger-xk67j); die Depot-Ansicht liest `loadLatestDepotSnapshot`.
let loadDepotSnapshots (Ledger.Depot.DepotId depotId) : Async<StoredDepotSnapshot list> =
    async {
        use conn = Core.getConnection ()
        let id = {| depot_id = depotId.ToString() |}
        let! snapshots =
            conn.QueryAsync<DepotSnapshotRow>(
                """SELECT day, observed_at, statement_time, total_amount, total_currency FROM depot_snapshots
                   WHERE depot_id = @depot_id ORDER BY day""",
                id
            )
            |> Async.AwaitTask
        let! positions =
            conn.QueryAsync<DepotPositionRow>(
                """SELECT day, isin, wkn, name, quantity, price_kind, price, price_currency, price_time, value_amount,
                          value_currency, cost_price, cost_currency
                   FROM depot_positions WHERE depot_id = @depot_id ORDER BY day, position""",
                id
            )
            |> Async.AwaitTask
        let positionsByDay = positions |> Seq.toList |> List.groupBy (fun p -> p.day) |> Map.ofList
        return
            snapshots
            |> Seq.map (fun s ->
                { Day = dayFromText s.day
                  Observation =
                    { DepotId = Ledger.Depot.DepotId depotId
                      ObservedAt = dateFromText s.observed_at
                      StatementTime = toOption s.statement_time |> Option.map holdingTimeFromText
                      Total = moneyFromColumns s.total_amount s.total_currency
                      Positions =
                        positionsByDay |> Map.tryFind s.day |> Option.defaultValue [] |> List.map rowToHoldingPosition } })
            |> Seq.toList
    }

/// Der jüngste Depotbestand eines Depots (größter Tag) mit seinen Positionen in der Reihenfolge des Abrufs, `None`
/// ohne Bestand. Zwei Abfragen, die zweite nur für diesen Tag. Aufrufer ist die Lesesicht der Depot-Ansicht
/// (`QueryHandlers.getDepotAccountView`, ledger-be7st).
let loadLatestDepotSnapshot (Ledger.Depot.DepotId depotId) : Async<StoredDepotSnapshot option> =
    async {
        use conn = Core.getConnection ()
        let! snapshot =
            conn.QueryFirstOrDefaultAsync<DepotSnapshotRow>(
                """SELECT day, observed_at, statement_time, total_amount, total_currency FROM depot_snapshots
                   WHERE depot_id = @depot_id ORDER BY day DESC LIMIT 1""",
                {| depot_id = depotId.ToString() |}
            )
            |> Async.AwaitTask
        if isNull (box snapshot) then
            return None
        else
            let! positions =
                conn.QueryAsync<DepotPositionRow>(
                    """SELECT day, isin, wkn, name, quantity, price_kind, price, price_currency, price_time, value_amount,
                              value_currency, cost_price, cost_currency
                       FROM depot_positions WHERE depot_id = @depot_id AND day = @day ORDER BY position""",
                    {| depot_id = depotId.ToString(); day = snapshot.day |}
                )
                |> Async.AwaitTask
            return
                Some
                    { Day = dayFromText snapshot.day
                      Observation =
                        { DepotId = Ledger.Depot.DepotId depotId
                          ObservedAt = dateFromText snapshot.observed_at
                          StatementTime = toOption snapshot.statement_time |> Option.map holdingTimeFromText
                          Total = moneyFromColumns snapshot.total_amount snapshot.total_currency
                          Positions = positions |> Seq.map rowToHoldingPosition |> Seq.toList } }
    }
