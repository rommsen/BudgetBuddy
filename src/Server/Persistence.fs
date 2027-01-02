module Persistence

open System
open System.IO
open System.Security.Cryptography
open System.Text
open System.Data
open Microsoft.Data.Sqlite
open Dapper
open Thoth.Json.Net
open Shared.Domain

// ============================================
// Dapper TypeHandler for F# Option
// ============================================

type OptionHandler<'T>() =
    inherit SqlMapper.TypeHandler<'T option>()

    override _.SetValue(param, value) =
        let valueOrNull =
            match value with
            | Some x -> box x
            | None -> null

        param.Value <- valueOrNull

    override _.Parse value =
        if isNull value || value = box DBNull.Value then
            None
        else
            Some (value :?> 'T)

// Register the option handler for common types
do
    SqlMapper.AddTypeHandler(OptionHandler<string>())
    SqlMapper.AddTypeHandler(OptionHandler<DateTime>())
    // Nullbare Milliunits: der Betrag einer Regel (ADR 0128) und die früheren Target-Änderungen (budgeting-k8wq3),
    // gelesen von der Budget-Migration.
    SqlMapper.AddTypeHandler(OptionHandler<int64>())

// ============================================
// Configuration (Lazy-loaded for test isolation)
// ============================================

// Use Lazy<T> to defer configuration loading until first database access
// This allows tests to set USE_MEMORY_DB before any persistence operations
type private DbConfig = {
    IsTestMode: bool
    ConnectionString: string
    SharedConnection: SqliteConnection option
}

let private dbConfig = lazy (
    let isTestMode =
        match Environment.GetEnvironmentVariable("USE_MEMORY_DB") with
        | "true" | "1" -> true
        | _ -> false

    let dataDir =
        match Environment.GetEnvironmentVariable("DATA_DIR") with
        | null | "" -> Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "my_apps", "budgetbuddy-dev")
        | path -> path

    // Ensure the data directory exists (only for file-based mode)
    if not isTestMode && not (Directory.Exists dataDir) then
        Directory.CreateDirectory dataDir |> ignore

    let connectionString =
        if isTestMode then
            "Data Source=:memory:;Mode=Memory;Cache=Shared"
        else
            let dbPath = Path.Combine(dataDir, "budgetbuddy.db")
            $"Data Source={dbPath}"

    // For in-memory mode we keep ONE connection open for the whole process lifetime.
    // It is a keep-alive *anchor* only: SQLite drops a `Mode=Memory;Cache=Shared`
    // database as soon as the last connection to it closes, so this anchor keeps the
    // shared in-memory DB alive between operations. It is NOT handed to callers — see
    // getConnection — because sharing a single SqliteConnection object across the
    // parallel Expecto test cases caused an intermittent index-out-of-range in
    // SqliteConnection.RemoveCommand during command disposal (infra-001).
    let keepAliveConnection =
        if isTestMode then
            let conn = new SqliteConnection(connectionString)
            conn.Open()
            Some conn
        else
            None

    { IsTestMode = isTestMode; ConnectionString = connectionString; SharedConnection = keepAliveConnection }
)

/// Ensure the data directory exists (call this for production mode)
let ensureDataDir () =
    let _ = dbConfig.Force() // This triggers directory creation if needed
    ()

/// Gibt den tatsächlich aufgelösten Connection-String zurück, ohne selbst eine
/// Connection zu öffnen (die Konfiguration ist bereits geladen, sobald irgendein
/// Testfall zuvor die Datenbank angefasst hat; ist sie es noch nicht, löst
/// `dbConfig.Force()` sie genau einmal auf, wie jeder andere Zugriff auch).
/// Wächter gegen ADR 0030: `dotnet test --settings` oder ein direkter
/// `dotnet vstest`-Aufruf umgehen `test.runsettings` stillschweigend und lassen
/// `USE_MEMORY_DB` ungesetzt, siehe TestDatabaseGuardTests.fs.
let activeConnectionString () =
    let config = dbConfig.Force()
    config.ConnectionString

// `internal` statt `private`: `Ledger.Persistence` (gleiche Assembly) baut seinen
// appendAndApply-Schreibpfad auf derselben frischen Connection auf (ADR 0008/0013).
// ADR 0037: SQLites eingebautes `COLLATE NOCASE` faltet nur ASCII A-Z, `lower()`/
// `upper()` sind ebenfalls ASCII-only, und es gibt kein ICU im gebundenen SQLite.
// `ToLowerInvariant` bildet dagegen unicodefähig ab, sowohl unter Globalization-
// Invariant (Container) als auch lokal unter de-DE identisch. Eine Zerlegung in
// Unicode-Normalform darf hier NICHT vorkommen: sie zerlegt im Invariant-Modus
// nicht mehr, ein darauf gebauter Test wäre lokal grün und in Produktion
// wirkungslos (ADR 0037 Context 4).
let internal searchFold (s: string) : string =
    if isNull s then s else s.ToLowerInvariant()

// Maskiert die LIKE-Platzhalter `%` und `_` sowie das Escape-Zeichen `\` selbst, damit ein
// Suchtext sie als gewöhnliche Zeichen meint ("50% Rabatt", "PAYPAL_EUROPE"). Gilt nur
// zusammen mit `ESCAPE '\'` am LIKE. Zuerst der Backslash, sonst würde er die eben
// gesetzten Escapes noch einmal verdoppeln.
let internal escapeLike (s: string) : string =
    s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")

/// Der Fehler fürs Log ohne seinen Text: der Typname, bei der Datenbank dazu ihr Code (gesperrt, Platte voll, Tabelle fehlt).
let errorName (ex: exn) : string =
    match ex with
    | :? SqliteException as failure -> $"SqliteException, Code {failure.SqliteErrorCode}"
    | _ -> ex.GetType().Name

// Registriert `bb_lower` als anwendungsdefinierte SQL-Skalarfunktion auf einer
// noch nicht geöffneten Connection (ADR 0037 Decision 1). `isDeterministic = true`
// ist das dritte Argument von `CreateFunction`. `null` läuft unverändert durch
// `searchFold` und bleibt damit SQL-`NULL`, eine Buchung ohne Payee trifft die
// Gleichheit also weiterhin nicht.
let private withSearchFunctions (conn: SqliteConnection) : SqliteConnection =
    conn.CreateFunction<string, string>("bb_lower", (fun s -> searchFold s), true)
    conn

let internal getConnection () =
    let config = dbConfig.Force()
    // Always hand out a FRESH connection (Dapper auto-opens/closes closed connections).
    // In test mode the keep-alive anchor (config.SharedConnection) keeps the shared
    // in-memory DB alive, but each operation gets its own connection object against the
    // same `Cache=Shared` string — so concurrent test cases never mutate one connection's
    // internal command list at the same time (infra-001: SqliteConnection.RemoveCommand
    // index-out-of-range during disposal). This mirrors how production already behaves.
    let _keepAlive = config.SharedConnection
    // `withSearchFunctions` läuft VOR `Open()` durch `getConnection`: Microsoft.Data.Sqlite
    // legt registrierte Funktionen bei jedem `Open()` neu auf den Handle, über
    // Pool-Zyklen hinweg (ADR 0037). Jede über diesen Flaschenhals ausgegebene
    // Connection trägt `bb_lower` deshalb garantiert.
    new SqliteConnection(config.ConnectionString) |> withSearchFunctions

// ============================================
// Encryption Helper
// ============================================

module Encryption =
    // Use a machine-specific key derived from environment or machine ID
    // In production, this should be stored securely (e.g., Azure Key Vault, environment variable)
    let private getEncryptionKey () =
        let keyEnv = Environment.GetEnvironmentVariable("BUDGETBUDDY_ENCRYPTION_KEY")
        if String.IsNullOrWhiteSpace(keyEnv) then
            // Fallback: derive from machine name (not ideal for production)
            let machineKey = Environment.MachineName + "BudgetBuddy2025"
            use sha = SHA256.Create()
            sha.ComputeHash(Encoding.UTF8.GetBytes(machineKey))
        else
            Convert.FromBase64String(keyEnv)

    /// Wahr nur mit gesetztem `BUDGETBUDDY_ENCRYPTION_KEY`. Für Werte, die der Maschinen-Fallback
    /// nicht schützen darf (ADR 0071 Punkt 4). Leer zählt als nicht gesetzt, dann griffe der
    /// Fallback. Die Umgebung ist eingespeist, weil Tests sie nicht umstellen dürfen.
    let hasConfiguredKey (readEnvironment: string -> string) : bool =
        not (String.IsNullOrWhiteSpace (readEnvironment "BUDGETBUDDY_ENCRYPTION_KEY"))

    /// Encrypts a plaintext string using AES-256
    let encrypt (plaintext: string) : Result<string, string> =
        try
            if String.IsNullOrEmpty(plaintext) then
                Ok ""
            else
                use aes = Aes.Create()
                aes.Key <- getEncryptionKey()
                aes.GenerateIV()

                use encryptor = aes.CreateEncryptor(aes.Key, aes.IV)
                use msEncrypt = new MemoryStream()
                use csEncrypt = new CryptoStream(msEncrypt, encryptor, CryptoStreamMode.Write)
                use swEncrypt = new StreamWriter(csEncrypt)
                swEncrypt.Write(plaintext)
                swEncrypt.Close()

                let encrypted = msEncrypt.ToArray()
                let combined = Array.append aes.IV encrypted
                Ok (Convert.ToBase64String(combined))
        with ex ->
            Error $"Encryption failed: {ex.Message}"

    /// Decrypts an encrypted string using AES-256
    let decrypt (ciphertext: string) : Result<string, string> =
        try
            if String.IsNullOrEmpty(ciphertext) then
                Ok ""
            else
                let combined = Convert.FromBase64String(ciphertext)

                use aes = Aes.Create()
                aes.Key <- getEncryptionKey()

                let iv = combined.[0..15]
                let encrypted = combined.[16..]

                use decryptor = aes.CreateDecryptor(aes.Key, iv)
                use msDecrypt = new MemoryStream(encrypted)
                use csDecrypt = new CryptoStream(msDecrypt, decryptor, CryptoStreamMode.Read)
                use srDecrypt = new StreamReader(csDecrypt)

                Ok (srDecrypt.ReadToEnd())
        with ex ->
            Error $"Decryption failed: {ex.Message}"

// ============================================
// Database Initialization
// ============================================

/// Legt die Tabellen auf `conn` an und ergänzt fehlende Spalten, wiederholbar auf einer bestehenden Datenbank.
let initializeDatabaseOn (conn: SqliteConnection) =
    if conn.State <> Data.ConnectionState.Open then conn.Open()

    // Rules table
    use cmd1 = new SqliteCommand("""
        CREATE TABLE IF NOT EXISTS rules (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            pattern TEXT NOT NULL,
            pattern_type TEXT NOT NULL,
            target_field TEXT NOT NULL,
            category_id TEXT NOT NULL,
            category_name TEXT NOT NULL,
            payee_override TEXT,
            priority INTEGER NOT NULL DEFAULT 0,
            enabled INTEGER NOT NULL DEFAULT 1,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            amount_milliunits INTEGER
        );

        CREATE INDEX IF NOT EXISTS idx_rules_priority ON rules(priority DESC);

        CREATE TABLE IF NOT EXISTS rule_precedence (
            winner_rule_id TEXT NOT NULL,
            loser_rule_id TEXT NOT NULL,
            CHECK (winner_rule_id <> loser_rule_id)
        );

        CREATE UNIQUE INDEX IF NOT EXISTS idx_rule_precedence_pair
            ON rule_precedence(min(winner_rule_id, loser_rule_id), max(winner_rule_id, loser_rule_id));
    """, conn)
    cmd1.ExecuteNonQuery() |> ignore

    // categorization-a008q (ADR 0128): der Betrag als Bedingung einer Regel. Bestehende Regeln bekommen keinen. `priority`
    // bleibt stehen, gelesen wird sie nur noch einmal beim Umstieg auf den Vorrang (`Rules.PrecedenceMigration`).
    try
        use cmdRuleAmount = new SqliteCommand("ALTER TABLE rules ADD COLUMN amount_milliunits INTEGER", conn)
        cmdRuleAmount.ExecuteNonQuery() |> ignore
    with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
        ()

    // Settings table
    use cmd2 = new SqliteCommand("""
        CREATE TABLE IF NOT EXISTS settings (
            key TEXT PRIMARY KEY,
            value TEXT NOT NULL,
            encrypted INTEGER NOT NULL DEFAULT 0,
            updated_at TEXT NOT NULL
        );
    """, conn)
    cmd2.ExecuteNonQuery() |> ignore

    // Sync sessions table
    use cmd3 = new SqliteCommand("""
        CREATE TABLE IF NOT EXISTS sync_sessions (
            id TEXT PRIMARY KEY,
            started_at TEXT NOT NULL,
            completed_at TEXT,
            status TEXT NOT NULL,
            transaction_count INTEGER NOT NULL DEFAULT 0,
            imported_count INTEGER NOT NULL DEFAULT 0,
            skipped_count INTEGER NOT NULL DEFAULT 0
        );

        CREATE INDEX IF NOT EXISTS idx_sync_sessions_started ON sync_sessions(started_at DESC);
    """, conn)
    cmd3.ExecuteNonQuery() |> ignore

    // Sync transactions table
    use cmd4 = new SqliteCommand("""
        CREATE TABLE IF NOT EXISTS sync_transactions (
            id TEXT PRIMARY KEY,
            session_id TEXT NOT NULL,
            transaction_id TEXT NOT NULL,
            booking_date TEXT NOT NULL,
            amount REAL NOT NULL,
            currency TEXT NOT NULL,
            payee TEXT,
            memo TEXT NOT NULL,
            reference TEXT NOT NULL,
            status TEXT NOT NULL,
            category_id TEXT,
            category_name TEXT,
            matched_rule_id TEXT,
            payee_override TEXT,
            created_at TEXT NOT NULL,
            review_steps TEXT,
            FOREIGN KEY (session_id) REFERENCES sync_sessions(id)
        );

        CREATE INDEX IF NOT EXISTS idx_sync_transactions_session ON sync_transactions(session_id);
    """, conn)
    cmd4.ExecuteNonQuery() |> ignore

    // Migration: `review_steps` (categorization-gdrx8, Review-Spur) for databases
    // created before this column existed. SQLite has no "ADD COLUMN IF NOT EXISTS";
    // the CREATE TABLE above already covers fresh databases, so this only ever fires
    // once against a pre-existing file and is a no-op afterwards.
    try
        use cmdMigrateReviewSteps =
            new SqliteCommand("ALTER TABLE sync_transactions ADD COLUMN review_steps TEXT", conn)
        cmdMigrateReviewSteps.ExecuteNonQuery() |> ignore
    with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
        ()

    // banking-import-d0fey (ADR 0093 Punkt 10): Auslöser und Zahlen des Abrufs mit Buchen.
    // Bestandszeilen bekommen 0 und keinen Auslöser (gelesen als `Manual`).
    for statement in [
        "ALTER TABLE sync_sessions ADD COLUMN triggered_by TEXT"
        "ALTER TABLE sync_sessions ADD COLUMN new_count INTEGER NOT NULL DEFAULT 0"
        "ALTER TABLE sync_sessions ADD COLUMN by_rule_count INTEGER NOT NULL DEFAULT 0"
        "ALTER TABLE sync_sessions ADD COLUMN by_order_id_count INTEGER NOT NULL DEFAULT 0"
        "ALTER TABLE sync_sessions ADD COLUMN without_category_count INTEGER NOT NULL DEFAULT 0"
        "ALTER TABLE sync_sessions ADD COLUMN safe_duplicate_count INTEGER NOT NULL DEFAULT 0"
        "ALTER TABLE sync_sessions ADD COLUMN held_count INTEGER NOT NULL DEFAULT 0"
        "ALTER TABLE sync_sessions ADD COLUMN not_in_ynab_count INTEGER NOT NULL DEFAULT 0"
        // Review-Fund zu banking-import-d0fey: Umsätze mit Datum nach dem Berliner Tag.
        "ALTER TABLE sync_sessions ADD COLUMN future_dated_count INTEGER NOT NULL DEFAULT 0"
        // banking-import-t7adz (ADR 0103): 1, wenn die Zeilen je Bank in `sync_session_banks` stehen. Eine Sitzung von
        // vorher behält 0 und liest sich als ein Comdirect-Eintrag mit ihren Zahlen.
        "ALTER TABLE sync_sessions ADD COLUMN banks_recorded INTEGER NOT NULL DEFAULT 0"
    ] do
        try
            use cmdMigrate = new SqliteCommand(statement, conn)
            cmdMigrate.ExecuteNonQuery() |> ignore
        with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
            ()

    // banking-import-t7adz (ADR 0103 Punkt 2): ein Lauf ist eine Sitzung, je Bank eine Zeile mit ihrem Ergebnis.
    // `outcome` ist `Ran` oder der Grund des Überspringens, `message` das Problem einer gelaufenen Bank oder der Satz
    // zur Sperre. Alte Sitzungen bekommen keine Zeilen.
    use cmdBanks = new SqliteCommand("""
        CREATE TABLE IF NOT EXISTS sync_session_banks (
            session_id TEXT NOT NULL,
            bank TEXT NOT NULL,
            outcome TEXT NOT NULL,
            message TEXT,
            new_count INTEGER NOT NULL DEFAULT 0,
            by_rule_count INTEGER NOT NULL DEFAULT 0,
            by_order_id_count INTEGER NOT NULL DEFAULT 0,
            without_category_count INTEGER NOT NULL DEFAULT 0,
            safe_duplicate_count INTEGER NOT NULL DEFAULT 0,
            held_count INTEGER NOT NULL DEFAULT 0,
            not_in_ynab_count INTEGER NOT NULL DEFAULT 0,
            future_dated_count INTEGER NOT NULL DEFAULT 0,
            vanished_key_count INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (session_id, bank)
        );
    """, conn)
    cmdBanks.ExecuteNonQuery() |> ignore

    // banking-import-qyasr (ADR 0102 Punkt 4): verschwundene ING-Schlüssel je Bank und Lauf. Bestandszeilen bekommen 0.
    try
        use cmdVanished =
            new SqliteCommand("ALTER TABLE sync_session_banks ADD COLUMN vanished_key_count INTEGER NOT NULL DEFAULT 0", conn)
        cmdVanished.ExecuteNonQuery() |> ignore
    with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
        ()

    // banking-import-sw1zc (ADR 0110 Punkt 2): die Tabelle der früheren Schattenprüfung der Duplikate. Seit dem Umstieg
    // (banking-import-rw1j5, 11.12.2026) schreibt nichts mehr hinein; sie bleibt stehen, bestehende Datenbanken
    // unverändert, und fällt mit dem Rückbau. Zustand, kein Geld (ADR 0083). Kein Payee, kein Betrag, keine IBAN.
    use cmdComparisons = new SqliteCommand("""
        CREATE TABLE IF NOT EXISTS import_duplicate_comparisons (
            session_id TEXT,
            target TEXT NOT NULL,
            import_id TEXT NOT NULL,
            ynab_verdict TEXT NOT NULL,
            ledger_verdict TEXT NOT NULL,
            ynab_transaction_id TEXT,
            entry_id TEXT,
            class TEXT NOT NULL,
            recorded_at TEXT NOT NULL
        );
    """, conn)
    cmdComparisons.ExecuteNonQuery() |> ignore

let initializeDatabase () =
    ensureDataDir()
    initializeDatabaseOn (getConnection())

// ============================================
// Rules Persistence
// ============================================

module Rules =
    [<CLIMutable>]
    type RuleRow = {
        id: string
        name: string
        pattern: string
        pattern_type: string
        target_field: string
        category_id: string
        category_name: string
        payee_override: string option
        amount_milliunits: int64 option
        enabled: int
        created_at: string
        updated_at: string
    }

    let private patternTypeToString = function
        | Regex -> "Regex"
        | Contains -> "Contains"
        | Exact -> "Exact"

    let private patternTypeFromString = function
        | "Regex" -> Regex
        | "Contains" -> Contains
        | "Exact" -> Exact
        | unknown -> failwith $"Unbekannter PatternType: {unknown}"

    let private targetFieldToString = function
        | Payee -> "Payee"
        | Memo -> "Memo"
        | Combined -> "Combined"

    let private targetFieldFromString = function
        | "Payee" -> Payee
        | "Memo" -> Memo
        | "Combined" -> Combined
        | unknown -> failwith $"Unbekanntes TargetField: {unknown}"

    let internal rowToRule (row: RuleRow) : Rule =
        let (RuleId ruleId) = RuleId (Guid.Parse row.id)
        let (YnabCategoryId categoryId) = YnabCategoryId (Guid.Parse row.category_id)
        {
            Id = RuleId ruleId
            Name = row.name
            Pattern = row.pattern
            PatternType = patternTypeFromString row.pattern_type
            TargetField = targetFieldFromString row.target_field
            CategoryId = YnabCategoryId categoryId
            CategoryName = row.category_name
            PayeeOverride = row.payee_override
            Amount = row.amount_milliunits |> Option.map Shared.Budgeting.euroOfMilliunits
            Enabled = row.enabled = 1
            CreatedAt = DateTime.Parse row.created_at
            UpdatedAt = DateTime.Parse row.updated_at
        }

    /// Die Regeln, wie sie angelegt wurden. Eine wiederhergestellte steht hinten, ihr `CreatedAt` bleibt.
    let getAllRules () : Async<Rule list> =
        async {
            use conn = getConnection()
            let! rows = conn.QueryAsync<RuleRow>("SELECT * FROM rules ORDER BY rowid") |> Async.AwaitTask
            return rows |> Seq.map rowToRule |> Seq.toList
        }

    /// Die Regeln in der Reihenfolge, in der sie bis ADR 0128 geprüft wurden. Nur der Umstieg auf den Vorrang liest sie.
    let loadRulesByFormerPriorityOn (conn: SqliteConnection) (transaction: SqliteTransaction) : Rule list =
        conn.Query<RuleRow>("SELECT * FROM rules ORDER BY priority DESC, rowid ASC", transaction = transaction)
        |> Seq.map rowToRule
        |> Seq.toList

    let getRuleById (RuleId ruleId: RuleId) : Async<Rule option> =
        async {
            let conn = getConnection()
            let! row =
                conn.QueryFirstOrDefaultAsync<RuleRow>(
                    "SELECT * FROM rules WHERE id = @Id",
                    {| Id = ruleId.ToString() |}
                ) |> Async.AwaitTask
            return if isNull (box row) then None else Some (rowToRule row)
        }

    let private insertRuleSql =
        """INSERT INTO rules
           (id, name, pattern, pattern_type, target_field, category_id, category_name,
            payee_override, amount_milliunits, enabled, created_at, updated_at)
           VALUES (@id, @name, @pattern, @pattern_type, @target_field, @category_id,
                   @category_name, @payee_override, @amount_milliunits, @enabled, @created_at, @updated_at)"""

    let private ruleParameters (rule: Rule) =
        let (RuleId ruleId) = rule.Id
        let (YnabCategoryId categoryId) = rule.CategoryId
        {|
            id = ruleId.ToString()
            name = rule.Name
            pattern = rule.Pattern
            pattern_type = patternTypeToString rule.PatternType
            target_field = targetFieldToString rule.TargetField
            category_id = categoryId.ToString()
            category_name = rule.CategoryName
            payee_override = rule.PayeeOverride
            amount_milliunits = rule.Amount |> Option.map Shared.Budgeting.toMilliunits
            enabled = if rule.Enabled then 1 else 0
            created_at = rule.CreatedAt.ToString("O")
            updated_at = rule.UpdatedAt.ToString("O")
        |}

    // ---- Vorrang (ADR 0128 Punkt 5) ----

    [<CLIMutable>]
    type RulePrecedenceRow = {
        winner_rule_id: string
        loser_rule_id: string
    }

    let private rowToPrecedence (row: RulePrecedenceRow) : RulePrecedence =
        { Winner = RuleId (Guid.Parse row.winner_rule_id); Loser = RuleId (Guid.Parse row.loser_rule_id) }

    let private ruleIdText (RuleId ruleId) = ruleId.ToString()

    /// Löscht den Vorrang eines Paars, gleich in welcher Richtung.
    let private clearPrecedenceOn (conn: SqliteConnection) (transaction: SqliteTransaction) (a: RuleId, b: RuleId) : unit =
        conn.Execute(
            """DELETE FROM rule_precedence
               WHERE (winner_rule_id = @a AND loser_rule_id = @b) OR (winner_rule_id = @b AND loser_rule_id = @a)""",
            {| a = ruleIdText a; b = ruleIdText b |},
            transaction)
        |> ignore

    /// Schreibt den Vorrang eines Paars, eine Gegenrichtung fällt weg.
    let writePrecedenceOn (conn: SqliteConnection) (transaction: SqliteTransaction) (precedence: RulePrecedence) : unit =
        clearPrecedenceOn conn transaction (precedence.Winner, precedence.Loser)
        conn.Execute(
            "INSERT INTO rule_precedence (winner_rule_id, loser_rule_id) VALUES (@winner, @loser)",
            {| winner = ruleIdText precedence.Winner; loser = ruleIdText precedence.Loser |},
            transaction)
        |> ignore

    /// Die Vorränge zwischen vorhandenen Regeln. Zeilen einer gelöschten Regel bleiben stehen und fehlen hier, bis
    /// „Rückgängig“ die Regel zurückbringt.
    let getPrecedences () : Async<RulePrecedence list> =
        async {
            use conn = getConnection()
            let! rows =
                conn.QueryAsync<RulePrecedenceRow>(
                    """SELECT winner_rule_id, loser_rule_id FROM rule_precedence
                       WHERE winner_rule_id IN (SELECT id FROM rules) AND loser_rule_id IN (SELECT id FROM rules)""")
                |> Async.AwaitTask
            return rows |> Seq.map rowToPrecedence |> Seq.toList
        }

    /// Ersetzt, was zwischen `winner` und `losers` gilt, durch `next`, in einer Transaktion. Die Antwort ist der Stand davor.
    let replacePrecedences (winner: RuleId) (losers: RuleId list) (next: RulePrecedence list) : Async<RulePrecedence list> =
        async {
            use conn = getConnection()
            conn.Open()
            use transaction = conn.BeginTransaction()
            let! rows =
                conn.QueryAsync<RulePrecedenceRow>(
                    """SELECT winner_rule_id, loser_rule_id FROM rule_precedence
                       WHERE (winner_rule_id = @winner AND loser_rule_id IN @losers)
                          OR (loser_rule_id = @winner AND winner_rule_id IN @losers)""",
                    {| winner = ruleIdText winner; losers = losers |> List.map ruleIdText |},
                    transaction)
                |> Async.AwaitTask
            let previous = rows |> Seq.map rowToPrecedence |> Seq.toList
            for loser in losers do
                clearPrecedenceOn conn transaction (winner, loser)
            for precedence in next do
                writePrecedenceOn conn transaction precedence
            transaction.Commit()
            return previous
        }

    // ---- Regel und Vorrang zusammen speichern ----

    let private saveWithPrecedence (sql: string) (parameters: obj) (precedences: RulePrecedence list) : Async<unit> =
        async {
            use conn = getConnection()
            conn.Open()
            use transaction = conn.BeginTransaction()
            do! conn.ExecuteAsync(sql, parameters, transaction) |> Async.AwaitTask |> Async.Ignore
            for precedence in precedences do
                writePrecedenceOn conn transaction precedence
            transaction.Commit()
        }

    /// Legt eine Regel an und speichert den Vorrang aus ihren Antworten, in einer Transaktion: scheitert ein Schritt,
    /// steht beides nicht da.
    let insertRule (rule: Rule) (precedences: RulePrecedence list) : Async<unit> =
        saveWithPrecedence insertRuleSql (ruleParameters rule) precedences

    /// Ändert eine Regel und speichert den Vorrang aus ihren Antworten, in einer Transaktion wie `insertRule`.
    let updateRule (rule: Rule) (precedences: RulePrecedence list) : Async<unit> =
        saveWithPrecedence
            """UPDATE rules
               SET name = @name, pattern = @pattern, pattern_type = @pattern_type,
                   target_field = @target_field, category_id = @category_id,
                   category_name = @category_name, payee_override = @payee_override,
                   amount_milliunits = @amount_milliunits, enabled = @enabled, updated_at = @updated_at
               WHERE id = @id"""
            (ruleParameters rule)
            precedences

    let deleteRule (RuleId ruleId: RuleId) : Async<unit> =
        async {
            let conn = getConnection()
            do! (conn.ExecuteAsync(
                "DELETE FROM rules WHERE id = @Id",
                {| Id = ruleId.ToString() |}
            ) |> Async.AwaitTask |> Async.Ignore)
        }

// ============================================
// Settings Persistence
// ============================================

/// Die Settings-Schlüssel der Comdirect. Nur hier stehen sie als Text, alle Lese- und Schreibwege nutzen diese Werte
/// (banking-import-w70sb, Vorbild `IngSettings.userSettingKey`).
module ComdirectSettingKeys =
    let clientId = "comdirect_client_id"
    let clientSecret = "comdirect_client_secret"
    let username = "comdirect_username"
    let password = "comdirect_password"
    let accountId = "comdirect_account_id"

module Settings =
    [<CLIMutable>]
    type SettingRow = {
        value: string
        encrypted: int
    }

    let getSetting (key: string) : Async<string option> =
        async {
            let conn = getConnection()
            let! row =
                conn.QueryFirstOrDefaultAsync<SettingRow>(
                    "SELECT value, encrypted FROM settings WHERE key = @Key",
                    {| Key = key |}
                ) |> Async.AwaitTask

            if isNull (box row) then
                return None
            else
                if row.encrypted = 1 then
                    match Encryption.decrypt row.value with
                    | Ok decrypted -> return Some decrypted
                    | Error _ -> return None
                else
                    return Some row.value
        }

    /// Lesen eines verschlüsselten Werts. `getSetting` macht aus einem kaputten Wert `None`, wer ihn
    /// aufräumen muss, braucht den Unterschied zu "nichts gespeichert".
    type EncryptedSettingRead =
        | SettingAbsent
        | SettingDecrypted of string
        | SettingUndecryptable

    let readEncryptedSetting (key: string) : Async<EncryptedSettingRead> =
        async {
            let conn = getConnection()
            let! row =
                conn.QueryFirstOrDefaultAsync<SettingRow>(
                    "SELECT value, encrypted FROM settings WHERE key = @Key",
                    {| Key = key |}
                ) |> Async.AwaitTask

            if isNull (box row) then
                return SettingAbsent
            elif row.encrypted <> 1 then
                return SettingUndecryptable
            else
                match Encryption.decrypt row.value with
                | Ok decrypted -> return SettingDecrypted decrypted
                | Error _ -> return SettingUndecryptable
        }

    let setSetting (key: string) (value: string) (encrypted: bool) : Async<unit> =
        async {
            let conn = getConnection()

            let valueToStore =
                if encrypted then
                    match Encryption.encrypt value with
                    | Ok encrypted -> encrypted
                    | Error err -> failwith err
                else
                    value

            do! (conn.ExecuteAsync(
                """INSERT INTO settings (key, value, encrypted, updated_at)
                   VALUES (@key, @value, @encrypted, @updated_at)
                   ON CONFLICT(key) DO UPDATE SET value = @value, encrypted = @encrypted, updated_at = @updated_at""",
                {|
                    key = key
                    value = valueToStore
                    encrypted = if encrypted then 1 else 0
                    updated_at = DateTime.UtcNow.ToString("O")
                |}
            ) |> Async.AwaitTask |> Async.Ignore)
        }

    /// Ein unverschlüsselter Wert auf der Verbindung `conn` (ynab-sync-f21nv: „ohne YNAB seit“ liest das Umschalten auf
    /// derselben Datenbank, auf der es schreibt).
    let getPlainOn (conn: SqliteConnection) (key: string) : string option =
        conn.Query<string>("SELECT value FROM settings WHERE key = @Key AND encrypted = 0", {| Key = key |})
        |> Seq.tryHead

    /// `getPlainOn` in der Transaktion `tx` des Aufrufers.
    let getPlainInTransaction (conn: SqliteConnection) (tx: SqliteTransaction) (key: string) : string option =
        conn.Query<string>("SELECT value FROM settings WHERE key = @Key AND encrypted = 0", {| Key = key |}, tx)
        |> Seq.tryHead

    /// Setzt einen unverschlüsselten Wert in der Transaktion `tx` des Aufrufers, gestempelt mit `updatedAt` (UTC).
    let setPlainInTransaction (conn: SqliteConnection) (tx: SqliteTransaction) (key: string) (value: string) (updatedAt: DateTime) : unit =
        conn.Execute(
            """INSERT INTO settings (key, value, encrypted, updated_at)
               VALUES (@key, @value, 0, @updated_at)
               ON CONFLICT(key) DO UPDATE SET value = @value, encrypted = 0, updated_at = @updated_at""",
            {| key = key; value = value; updated_at = updatedAt.ToString("O") |},
            tx
        )
        |> ignore

    /// Setzt mehrere unverschlüsselte Werte in einer Transaktion: alle oder keiner (Importkonten und Depots der ING,
    /// banking-import-h6qw5).
    let setPlainSettings (pairs: (string * string) list) : Async<unit> =
        async {
            use conn = getConnection()
            if conn.State <> Data.ConnectionState.Open then conn.Open()
            use tx = conn.BeginTransaction()
            let updatedAt = DateTime.UtcNow
            for key, value in pairs do
                setPlainInTransaction conn tx key value updatedAt
            tx.Commit()
        }

    let deleteSetting (key: string) : Async<unit> =
        async {
            let conn = getConnection()
            do! (conn.ExecuteAsync(
                "DELETE FROM settings WHERE key = @Key",
                {| Key = key |}
            ) |> Async.AwaitTask |> Async.Ignore)
        }

    // ---- Bestand verschlüsseln (banking-import-t76d4) ----

    /// Client-ID und Benutzername der Comdirect. Bis banking-import-t76d4 lagen sie im Klartext, seitdem schreibt
    /// `saveComdirectCredentialsWith` sie verschlüsselt wie Secret und PIN.
    let comdirectIdentityKeys = [ ComdirectSettingKeys.clientId; ComdirectSettingKeys.username ]

    /// Ports für das Verschlüsseln gespeicherter Klartextwerte. `ReadPlain` liefert nur einen unverschlüsselten Wert
    /// (ein schon verschlüsselter gilt als nicht vorhanden), `WriteEncrypted key plain cipher` ersetzt ihn nur, solange
    /// noch genau dieser Klartext dort steht.
    type PlainSettingEncryptionPorts = {
        ReadPlain: string -> Async<string option>
        WriteEncrypted: string -> string -> string -> Async<unit>
        Encrypt: string -> Result<string, string>
        Log: string -> unit
    }

    /// Verschlüsselt die unverschlüsselten Werte unter `keys` und schreibt sie neu. Scheitert das Verschlüsseln eines
    /// Werts (etwa ohne Schlüssel), bleibt jeder Wert, wie er ist, und eine Logzeile ohne Wert sagt es. Wirft nie: der
    /// Serverstart geht in jedem Fall weiter. Ein zweiter Lauf findet keinen Klartext mehr und schreibt nichts.
    let encryptPlainSettingsWith (ports: PlainSettingEncryptionPorts) (keys: string list) : Async<unit> =
        async {
            let names = String.concat ", " keys
            try
                let! found =
                    keys
                    |> List.map (fun key -> async {
                        let! plain = ports.ReadPlain key
                        return plain |> Option.map (fun value -> key, value) })
                    |> Async.Sequential
                let plains = found |> Array.choose id |> List.ofArray
                let encrypted = plains |> List.map (fun (key, value) -> key, value, ports.Encrypt value)
                if encrypted |> List.exists (fun (_, _, result) -> Result.isError result) then
                    ports.Log $"⚠️ Gespeicherte Werte ({names}) bleiben unverschlüsselt: kein Schlüssel oder Verschlüsseln gescheitert"
                else
                    for key, value, result in encrypted do
                        match result with
                        | Ok cipher -> do! ports.WriteEncrypted key value cipher
                        | Error _ -> ()
            with ex ->
                ports.Log $"⚠️ Gespeicherte Werte ({names}) bleiben unverschlüsselt: {ex.GetType().Name}"
        }

    /// Ersetzt einen unverschlüsselten Wert durch `cipher`, nur solange dort noch `plain` unverschlüsselt steht.
    let private replacePlainWithEncrypted (key: string) (plain: string) (cipher: string) : Async<unit> =
        async {
            let conn = getConnection()
            do! (conn.ExecuteAsync(
                """UPDATE settings SET value = @cipher, encrypted = 1, updated_at = @updated_at
                   WHERE key = @key AND encrypted = 0 AND value = @plain""",
                {| key = key; plain = plain; cipher = cipher; updated_at = DateTime.UtcNow.ToString("O") |}
            ) |> Async.AwaitTask |> Async.Ignore)
        }

    /// Ports auf der Settings-Tabelle. Verschlüsselt wird nur mit gesetztem `BUDGETBUDDY_ENCRYPTION_KEY` (aus
    /// `readEnvironment`): der Maschinen-Fallback von `Encryption` gilt hier als kein Schlüssel, der Wert bleibt dann
    /// im Klartext.
    let livePlainSettingEncryptionPorts (readEnvironment: string -> string) : PlainSettingEncryptionPorts = {
        ReadPlain = fun key -> async { return getPlainOn (getConnection ()) key }
        WriteEncrypted = replacePlainWithEncrypted
        Encrypt = fun plain ->
            if Encryption.hasConfiguredKey readEnvironment then Encryption.encrypt plain
            else Error "BUDGETBUDDY_ENCRYPTION_KEY fehlt"
        Log = fun line -> eprintfn "%s" line
    }

    /// Verschlüsselt beim Serverstart den Bestand von Client-ID und Benutzername der Comdirect (banking-import-t76d4).
    let encryptStoredComdirectIdentity () : unit =
        encryptPlainSettingsWith (livePlainSettingEncryptionPorts Environment.GetEnvironmentVariable) comdirectIdentityKeys
        |> Async.RunSynchronously

    // ---- YNAB-Einstellungen einmal löschen (ynab-sync-km6rx, ynab-sync-h9s8f, ADR 0119 Punkt 4) ----

    /// Führt `work` einmal aus und setzt die Marke `name` in `settings_migrations`, beides in einer Transaktion. Mit
    /// gesetzter Marke läuft `work` nicht, die Antwort ist dann `None`.
    let runOnceOn (name: string) (conn: SqliteConnection) (appliedAt: DateTime) (work: SqliteTransaction -> 'T) : 'T option =
        if conn.State <> Data.ConnectionState.Open then conn.Open()
        conn.Execute("CREATE TABLE IF NOT EXISTS settings_migrations (name TEXT PRIMARY KEY, applied_at TEXT NOT NULL)")
        |> ignore
        use tx = conn.BeginTransaction()
        let isDone =
            conn.ExecuteScalar<int64>(
                "SELECT COUNT(*) FROM settings_migrations WHERE name = @name",
                {| name = name |},
                tx) > 0L
        if isDone then
            tx.Rollback()
            None
        else
            let result = work tx
            conn.Execute(
                "INSERT INTO settings_migrations (name, applied_at) VALUES (@name, @at)",
                {| name = name; at = appliedAt.ToString("O") |},
                tx)
            |> ignore
            tx.Commit()
            Some result

    /// Löscht einmal `keys` aus `settings`, hinter der Marke `name`. Liefert, ob dieser Lauf gelöscht hat.
    let private removeSettingsOnceOn (name: string) (keys: string list) (conn: SqliteConnection) (appliedAt: DateTime) : bool =
        runOnceOn name conn appliedAt (fun tx ->
            for key in keys do
                conn.Execute("DELETE FROM settings WHERE key = @key", {| key = key |}, tx) |> ignore)
        |> Option.isSome

    /// Die Schlüssel, die ynab-sync-km6rx einmal löscht: das YNAB-Token (Secret) und das Standard-Budget.
    let ynabSecretKeys = [ "ynab_token"; "ynab_default_budget_id" ]

    /// Die Marke des einmaligen Löschens von `ynabSecretKeys` in `settings_migrations`.
    let ynabSecretsRemovalName = "remove-ynab-token-and-budget"

    /// Löscht beim Start einmal `ynabSecretKeys` hinter der Marke `ynabSecretsRemovalName`.
    let removeYnabSecretsOn (conn: SqliteConnection) (appliedAt: DateTime) : bool =
        removeSettingsOnceOn ynabSecretsRemovalName ynabSecretKeys conn appliedAt

    /// `removeYnabSecretsOn` auf der Datenbank der Anwendung, beim Serverstart.
    let removeStoredYnabSecrets () : unit =
        use conn = getConnection ()
        if removeYnabSecretsOn conn DateTime.UtcNow then
            printfn "YNAB-Token und Standard-Budget aus den Einstellungen gelöscht"

    /// Der Schlüssel der Einstellung „ohne YNAB seit“ (ynab-sync-t62zr). Keine Stelle liest sie mehr (ynab-sync-h9s8f).
    let withoutYnabSinceKey = "without_ynab_since"

    /// Die Marke des einmaligen Löschens von `withoutYnabSinceKey` in `settings_migrations`.
    let withoutYnabSinceRemovalName = "remove-without-ynab-since"

    /// Löscht beim Start einmal `withoutYnabSinceKey` hinter der Marke `withoutYnabSinceRemovalName` (ynab-sync-h9s8f).
    let removeWithoutYnabSinceOn (conn: SqliteConnection) (appliedAt: DateTime) : bool =
        removeSettingsOnceOn withoutYnabSinceRemovalName [ withoutYnabSinceKey ] conn appliedAt

    /// `removeWithoutYnabSinceOn` auf der Datenbank der Anwendung, beim Serverstart.
    let removeStoredWithoutYnabSince () : unit =
        use conn = getConnection ()
        if removeWithoutYnabSinceOn conn DateTime.UtcNow then
            printfn "Einstellung „ohne YNAB seit“ gelöscht"

    /// Der Schlüssel der früheren Flag-Farbe für „Lena fragen“. Seit ledger-p2hd0 liest ihn keine Stelle mehr.
    let lenaFlagColorKey = "lena_flag_color"

    /// Die Marke des einmaligen Löschens von `lenaFlagColorKey` in `settings_migrations`.
    let lenaFlagColorRemovalName = "remove-lena-flag-color"

    /// Löscht beim Start einmal `lenaFlagColorKey` hinter der Marke `lenaFlagColorRemovalName`.
    let removeLenaFlagColorOn (conn: SqliteConnection) (appliedAt: DateTime) : bool =
        removeSettingsOnceOn lenaFlagColorRemovalName [ lenaFlagColorKey ] conn appliedAt

    /// `removeLenaFlagColorOn` auf der Datenbank der Anwendung, beim Serverstart.
    let removeStoredLenaFlagColor () : unit =
        use conn = getConnection ()
        if removeLenaFlagColorOn conn DateTime.UtcNow then
            printfn "Einstellung „Flag-Farbe für Lena“ gelöscht"

// ============================================
// Sync Sessions Persistence
// ============================================

module SyncSessions =
    /// Eine Zeile in `sync_sessions`. Die Spalten `transaction_count`, `imported_count` und
    /// `skipped_count` stammen aus der Prüfsitzung und werden seit ADR 0093 nicht mehr geschrieben.
    [<CLIMutable>]
    type SyncSessionRow = {
        id: string
        started_at: string
        completed_at: string option
        status: string
        triggered_by: string option
        new_count: int64
        by_rule_count: int64
        by_order_id_count: int64
        without_category_count: int64
        safe_duplicate_count: int64
        held_count: int64
        not_in_ynab_count: int64
        future_dated_count: int64
        banks_recorded: int64
    }

    /// Eine Zeile in `sync_session_banks`: eine Bank in einem Lauf (ADR 0103).
    [<CLIMutable>]
    type SyncSessionBankRow = {
        session_id: string
        bank: string
        outcome: string
        message: string option
        new_count: int64
        by_rule_count: int64
        by_order_id_count: int64
        without_category_count: int64
        safe_duplicate_count: int64
        held_count: int64
        not_in_ynab_count: int64
        future_dated_count: int64
        vanished_key_count: int64
    }

    let private statusToString = function
        | AwaitingBankAuth -> "AwaitingBankAuth"
        | AwaitingTan -> "AwaitingTan"
        | FetchingTransactions -> "FetchingTransactions"
        | Completed -> "Completed"
        | Failed msg -> $"Failed:{msg}"

    let private statusFromString (s: string) : SyncSessionStatus =
        if s.StartsWith("Failed:") then
            Failed (s.Substring(7))
        else
            match s with
            | "AwaitingBankAuth" -> AwaitingBankAuth
            | "AwaitingTan" -> AwaitingTan
            | "FetchingTransactions" -> FetchingTransactions
            // Eine Prüfsitzung von vor ADR 0093 lebte nur im Speicher, ihr Stand ist vergangen.
            | "ReviewingTransactions" -> Failed "Prüfsitzung von vor dem Umbau"
            // Bis banking-import-h71zn hieß das Buchen nach der Duplikatprüfung `ImportingToYnab`; seitdem bleibt die
            // Sitzung dabei in `FetchingTransactions`. Eine alte Zeile liest sich so, wie eine Sitzung heute in diesem
            // Schritt aussieht.
            | "ImportingToYnab" -> FetchingTransactions
            | "Completed" -> Completed
            | other -> failwith $"Unbekannter Sitzungsstatus: {other}"

    let private triggerToString = function
        | Manual -> "Manual"
        | Scheduled -> "Scheduled"

    let private triggerFromString (s: string option) : SyncTrigger =
        match s with
        | None | Some "Manual" -> Manual
        | Some "Scheduled" -> Scheduled
        | Some other -> failwith $"Unbekannter Auslöser: {other}"

    let private bankToString = function
        | ImportBank.Comdirect -> "Comdirect"
        | ImportBank.Ing -> "Ing"
        | ImportBank.Consors -> "Consors"

    /// Die Bank einer Zeile in `sync_session_banks`; eine unbekannte ist ein Fehler, kein stiller Standard.
    let bankFromString (s: string) : ImportBank =
        match s with
        | "Comdirect" -> ImportBank.Comdirect
        | "Ing" -> ImportBank.Ing
        | "Consors" -> ImportBank.Consors
        | other -> failwith $"Unbekannte Bank: {other}"

    /// `outcome` und `message` einer Zeile je Bank.
    let private outcomeColumns (outcome: BankOutcome) : string * string option =
        match outcome with
        | BankRan (_, problem) -> "Ran", problem
        | BankSkipped NotSetUp -> "SkippedNotSetUp", None
        | BankSkipped NotConnected -> "SkippedNotConnected", None
        | BankSkipped (LoginBlocked message) -> "SkippedLoginBlocked", Some message
        | BankSkipped TanNeeded -> "SkippedTanNeeded", None

    let private countsOfRow (row: SyncSessionBankRow) : FetchCounts = {
        NewEntries = int row.new_count
        ByRule = int row.by_rule_count
        ByOrderId = int row.by_order_id_count
        WithoutCategory = int row.without_category_count
        SafeDuplicatesSkipped = int row.safe_duplicate_count
        Held = int row.held_count
        FutureDated = int row.future_dated_count
        VanishedKeys = int row.vanished_key_count
    }

    /// Eine Zeile in `sync_session_banks` als Ergebnis einer Bank. Eine unbekannte Bank, ein unbekanntes Ergebnis und eine
    /// Sperre ohne Satz sind ein Fehler, kein stiller Standard.
    let bankFromRow (row: SyncSessionBankRow) : BankFetch =
        let outcome =
            match row.outcome, row.message with
            | "Ran", problem -> BankRan (countsOfRow row, problem)
            | "SkippedNotSetUp", _ -> BankSkipped NotSetUp
            | "SkippedNotConnected", _ -> BankSkipped NotConnected
            | "SkippedLoginBlocked", Some message -> BankSkipped (LoginBlocked message)
            | "SkippedTanNeeded", _ -> BankSkipped TanNeeded
            | "SkippedLoginBlocked", None -> failwith "Sperre einer Bank ohne Satz in sync_session_banks"
            | other, _ -> failwith $"Unbekanntes Ergebnis einer Bank: {other}"
        { Bank = bankFromString row.bank; Outcome = outcome }

    /// Die Reihenfolge des Laufs.
    let private bankOrder = function
        | ImportBank.Ing -> 0
        | ImportBank.Consors -> 1
        | ImportBank.Comdirect -> 2

    let private rowToSession (banksOf: string -> BankFetch list) (row: SyncSessionRow) : SyncSession =
        let counts = {
            NewEntries = int row.new_count
            ByRule = int row.by_rule_count
            ByOrderId = int row.by_order_id_count
            WithoutCategory = int row.without_category_count
            SafeDuplicatesSkipped = int row.safe_duplicate_count
            Held = int row.held_count
            FutureDated = int row.future_dated_count
            VanishedKeys = 0
        }
        let status = statusFromString row.status
        let banks =
            if row.banks_recorded = 0L then
                // Vor ADR 0103 war eine Sitzung ein Comdirect-Abruf; ein gescheiterter trägt seine Meldung als Problem.
                let problem = match status with Failed message -> Some message | _ -> None
                [ { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, problem) } ]
            else
                banksOf row.id
        // `vanished_key_count` steht nur je Bank (banking-import-qyasr); die Summe des Laufs kommt aus den Zeilen.
        let vanished =
            banks |> List.sumBy (fun b -> match b.Outcome with BankRan (c, _) -> c.VanishedKeys | BankSkipped _ -> 0)
        let counts = { counts with VanishedKeys = vanished }
        {
            Id = SyncSessionId (Guid.Parse row.id)
            StartedAt = DateTime.Parse row.started_at
            CompletedAt = row.completed_at |> Option.map DateTime.Parse
            Status = status
            Trigger = triggerFromString row.triggered_by
            Counts = counts
            Banks = banks
        }

    let private parameters (session: SyncSession) =
        let (SyncSessionId sessionId) = session.Id
        {|
            id = sessionId.ToString()
            started_at = session.StartedAt.ToString("O")
            completed_at = session.CompletedAt |> Option.map (fun d -> d.ToString("O"))
            status = statusToString session.Status
            triggered_by = triggerToString session.Trigger
            new_count = session.Counts.NewEntries
            by_rule_count = session.Counts.ByRule
            by_order_id_count = session.Counts.ByOrderId
            without_category_count = session.Counts.WithoutCategory
            safe_duplicate_count = session.Counts.SafeDuplicatesSkipped
            held_count = session.Counts.Held
            // Der Zähler „nicht in YNAB“ entfiel mit banking-import-h71zn, die Spalte bleibt (ADR 0119 Punkt 7).
            not_in_ynab_count = 0
            future_dated_count = session.Counts.FutureDated
        |}

    let private bankParameters (sessionId: string) (bank: BankFetch) =
        let outcome, message = outcomeColumns bank.Outcome
        let counts =
            match bank.Outcome with
            | BankRan (counts, _) -> counts
            | BankSkipped _ -> emptyFetchCounts
        {|
            session_id = sessionId
            bank = bankToString bank.Bank
            outcome = outcome
            message = message
            new_count = counts.NewEntries
            by_rule_count = counts.ByRule
            by_order_id_count = counts.ByOrderId
            without_category_count = counts.WithoutCategory
            safe_duplicate_count = counts.SafeDuplicatesSkipped
            held_count = counts.Held
            not_in_ynab_count = 0
            future_dated_count = counts.FutureDated
            vanished_key_count = counts.VanishedKeys
        |}

    /// Schreibt die Sitzung (`sessionSql`) und ersetzt ihre Zeilen je Bank, in einer Transaktion. `connect` liefert die
    /// Verbindung (im Server `getConnection`, im Test eine eigene Datenbank).
    let private writeSession (connect: unit -> SqliteConnection) (sessionSql: string) (session: SyncSession) : Async<unit> =
        async {
            use conn = connect ()
            conn.Open()
            use transaction = conn.BeginTransaction()
            let sessionParameters = parameters session
            do! (conn.ExecuteAsync(sessionSql, sessionParameters, transaction) |> Async.AwaitTask |> Async.Ignore)
            do! (conn.ExecuteAsync(
                    "DELETE FROM sync_session_banks WHERE session_id = @Id",
                    {| Id = sessionParameters.id |},
                    transaction) |> Async.AwaitTask |> Async.Ignore)
            for bank in session.Banks do
                do! (conn.ExecuteAsync(
                        """INSERT INTO sync_session_banks
                           (session_id, bank, outcome, message, new_count, by_rule_count, by_order_id_count,
                            without_category_count, safe_duplicate_count, held_count, not_in_ynab_count, future_dated_count,
                            vanished_key_count)
                           VALUES (@session_id, @bank, @outcome, @message, @new_count, @by_rule_count, @by_order_id_count,
                            @without_category_count, @safe_duplicate_count, @held_count, @not_in_ynab_count, @future_dated_count,
                            @vanished_key_count)""",
                        bankParameters sessionParameters.id bank,
                        transaction) |> Async.AwaitTask |> Async.Ignore)
            transaction.Commit()
        }

    let createSessionOn (connect: unit -> SqliteConnection) (session: SyncSession) : Async<unit> =
        writeSession
            connect
            """INSERT INTO sync_sessions
               (id, started_at, completed_at, status, triggered_by, new_count, by_rule_count, by_order_id_count,
                without_category_count, safe_duplicate_count, held_count, not_in_ynab_count, future_dated_count, banks_recorded)
               VALUES (@id, @started_at, @completed_at, @status, @triggered_by, @new_count, @by_rule_count, @by_order_id_count,
                @without_category_count, @safe_duplicate_count, @held_count, @not_in_ynab_count, @future_dated_count, 1)"""
            session

    let updateSessionOn (connect: unit -> SqliteConnection) (session: SyncSession) : Async<unit> =
        writeSession
            connect
            """UPDATE sync_sessions
               SET completed_at = @completed_at, status = @status, triggered_by = @triggered_by,
                   new_count = @new_count, by_rule_count = @by_rule_count, by_order_id_count = @by_order_id_count,
                   without_category_count = @without_category_count, safe_duplicate_count = @safe_duplicate_count,
                   held_count = @held_count, not_in_ynab_count = @not_in_ynab_count,
                   future_dated_count = @future_dated_count, banks_recorded = 1
               WHERE id = @id"""
            session

    let createSession (session: SyncSession) : Async<unit> = createSessionOn getConnection session

    let updateSession (session: SyncSession) : Async<unit> = updateSessionOn getConnection session

    /// Die Zeilen je Bank zu diesen Sitzungen, in einer Abfrage, je Sitzung in der Reihenfolge des Laufs.
    let private loadBanks (conn: Microsoft.Data.Sqlite.SqliteConnection) (ids: string list) : Async<Map<string, BankFetch list>> =
        async {
            if List.isEmpty ids then
                return Map.empty
            else
                let! rows =
                    conn.QueryAsync<SyncSessionBankRow>(
                        "SELECT * FROM sync_session_banks WHERE session_id IN @Ids",
                        {| Ids = Array.ofList ids |}
                    ) |> Async.AwaitTask
                return
                    rows
                    |> Seq.groupBy (fun row -> row.session_id)
                    |> Seq.map (fun (id, group) ->
                        id, group |> Seq.map bankFromRow |> Seq.sortBy (fun b -> bankOrder b.Bank) |> List.ofSeq)
                    |> Map.ofSeq
        }

    let private toSessions (conn: Microsoft.Data.Sqlite.SqliteConnection) (rows: SyncSessionRow list) : Async<SyncSession list> =
        async {
            let! banks = loadBanks conn (rows |> List.filter (fun r -> r.banks_recorded <> 0L) |> List.map (fun r -> r.id))
            let banksOf id = Map.tryFind id banks |> Option.defaultValue []
            return rows |> List.map (rowToSession banksOf)
        }

    let getRecentSessions (count: int) : Async<SyncSession list> =
        async {
            use conn = getConnection()
            let! rows =
                conn.QueryAsync<SyncSessionRow>(
                    "SELECT * FROM sync_sessions ORDER BY started_at DESC LIMIT @Count",
                    {| Count = count |}
                ) |> Async.AwaitTask
            return! toSessions conn (List.ofSeq rows)
        }

    let getSessionById (SyncSessionId sessionId: SyncSessionId) : Async<SyncSession option> =
        async {
            use conn = getConnection()
            let! row =
                conn.QueryFirstOrDefaultAsync<SyncSessionRow>(
                    "SELECT * FROM sync_sessions WHERE id = @Id",
                    {| Id = sessionId.ToString() |}
                ) |> Async.AwaitTask
            if isNull (box row) then
                return None
            else
                let! sessions = toSessions conn [ row ]
                return List.tryHead sessions
        }

    /// Beginn des jüngsten Abrufs, der zu Ende kam (beendet oder gescheitert), von Hand oder automatisch,
    /// in UTC. Daraus rechnet der Zeitplan die Fälligkeit (banking-import-t4raw): ein Abruf von Hand setzt
    /// ihn zurück, ein Neustart nicht. Eine Sitzung, die bei der TAN stehen blieb, zählt nicht.
    let latestFinishedStartedAt () : Async<DateTime option> =
        async {
            use conn = getConnection()
            let! value =
                conn.QueryFirstOrDefaultAsync<string>(
                    """SELECT started_at FROM sync_sessions
                       WHERE status = 'Completed' OR status LIKE 'Failed:%'
                       ORDER BY started_at DESC LIMIT 1"""
                ) |> Async.AwaitTask
            return
                if isNull value then None
                else
                    Some (
                        DateTime.Parse(
                            value,
                            Globalization.CultureInfo.InvariantCulture,
                            Globalization.DateTimeStyles.AssumeUniversal ||| Globalization.DateTimeStyles.AdjustToUniversal))
        }
