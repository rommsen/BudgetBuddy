module Shared.Api

open System
open Domain

// ============================================
// Settings API
// ============================================

/// API contract for application settings management.
/// Purpose: Persists encrypted credentials and validates external API connections.
type SettingsApi = {
    /// Liest die Einstellungen für den Client.
    /// Returns: Sicht ohne Secrets, nur ob Client-Secret und PIN gesetzt sind, dazu die beiden Konten.
    getSettings: unit -> Async<AppSettingsView>

    /// Encrypts and stores Comdirect OAuth credentials.
    /// Leere ClientSecret und Password behalten den gespeicherten Wert.
    /// Purpose: Securely persists bank API credentials for automatic syncs.
    /// Returns: Unit on success or SettingsError (EncryptionFailed, DatabaseError).
    saveComdirectCredentials: ComdirectSettings -> Async<SettingsResult<unit>>

    /// Updates sync behavior settings (e.g., days to fetch).
    /// Purpose: Allows user to customize transaction fetch window.
    saveSyncSettings: SyncSettings -> Async<SettingsResult<unit>>

    /// Tests the Comdirect connection (ADR 0071 Punkt 2).
    /// Purpose: Reads the first transactions page of the configured account on an active connection,
    /// otherwise starts the OAuth + TAN flow.
    /// Returns: BankConnectionActive (no TAN needed), TanChallengeStarted with the challenge ID
    /// for TAN confirmation, or SettingsError.
    testComdirectConnection: unit -> Async<SettingsResult<ComdirectConnectionTest>>

    /// Confirms TAN to complete credential validation.
    /// Purpose: Completes auth flow, confirming credentials are valid.
    /// Returns: Unit on success or SettingsError (TAN timeout, auth failed).
    confirmComdirectTan: unit -> Async<SettingsResult<unit>>

    /// Speichert Benutzerkennung und PIN der ING verschlüsselt (ADR 0102 Punkt 5). Leere Felder behalten den
    /// gespeicherten Wert. Hebt jede Sperre nach Anmeldeablehnung auf.
    /// Returns: Unit oder SettingsError (IngSettingsInvalid, EncryptionFailed ohne Schlüssel, DatabaseError).
    saveIngCredentials: IngCredentials -> Async<SettingsResult<unit>>

    /// Verbindungstest ING: ruft die Kontenliste über den FinTS-Dienst ab, ein Aufruf ist ein Anmeldeversuch.
    /// Bei einer 9942-Sperre ruft er die ING nicht an.
    /// Returns: die Konten der ING und getrennt davon ihre Depots ohne Depotnummer (banking-import-h6qw5) oder
    /// SettingsError (IngLoginRejected, IngConnectionFailed, NotConfigured).
    testIngConnection: unit -> Async<SettingsResult<IngConnectionTest>>

    /// Speichert höchstens zwei Importkonten der ING mit YNAB-Ziel und Stichtag und höchstens drei Depots; ein Depot
    /// ohne Konto richtet der Server im Kassenbuch ein (banking-import-h6qw5).
    /// Returns: Unit oder SettingsError (IngSettingsInvalid mit allen Gründen, DatabaseError).
    saveIngImportAccounts: IngImportSelection -> Async<SettingsResult<unit>>

    /// Speichert Kennung und PIN der Consorsbank verschlüsselt (ADR 0126). Leere Felder behalten den gespeicherten Wert.
    /// Neue Zugangsdaten verwerfen die Sperre und „TAN nötig“.
    /// Returns: Unit oder SettingsError (ConsorsSettingsInvalid, EncryptionFailed ohne Schlüssel, DatabaseError).
    saveConsorsCredentials: ConsorsCredentials -> Async<SettingsResult<unit>>

    /// „Verbindung testen“ bei Consors: ruft die Kontenliste ohne TAN ab, ein Aufruf ist ein Anmeldeversuch. Bei
    /// „TAN nötig“ und nach einer 9942 kein Aufruf.
    /// Returns: die Depots zur Auswahl oder „TAN nötig“, sonst SettingsError (ConsorsLoginRejected,
    /// ConsorsConnectionFailed, NotConfigured).
    testConsorsConnection: unit -> Async<SettingsResult<ConsorsConnection>>

    /// „Mit TAN anmelden“: genau ein Aufruf mit dieser TAN. Ist ein Depot gewählt, holt er den Bestand, sonst die
    /// Kontenliste. Eine angenommene TAN beendet „TAN nötig“. BB speichert die TAN nicht und schickt sie nie noch einmal.
    /// Returns: wie testConsorsConnection, dazu die abgelehnte TAN; ConsorsSettingsInvalid ohne Aufruf, wenn die Eingabe
    /// keine TAN sein kann.
    connectConsorsWithTan: string -> Async<SettingsResult<ConsorsConnection>>

    /// Wählt das eine Depot der Consorsbank, dessen Bestand BB abruft; ohne Konto richtet der Server es im Kassenbuch
    /// ein, außerhalb des Budgets. `None` wählt es ab, das Konto bleibt.
    /// Returns: Unit oder SettingsError (ConsorsSettingsInvalid mit allen Gründen, DatabaseError).
    saveConsorsDepot: DepotChoice option -> Async<SettingsResult<unit>>
}

// ============================================
// Buchungs-Einstellungen (ynab-sync-km6rx)
// ============================================

/// Die Optionen der Kategorie-Picker und die beiden Konten der Einstellungen, alles aus BB (ynab-sync-km6rx, ADR 0119).
/// Die Konten werden weiter über ihre YNAB-Konto-Id gespeichert und über `ledger_accounts.ynab_account_id` aufgelöst
/// (ADR 0118 Punkt 3).
type BookingSettingsApi = {
    /// Die Optionen der Kategorie-Picker aus BBs Kategorienliste (budgeting-h5n8x, ADR 0111 Punkt 5).
    /// Returns: Kategorien oder `LocalReadFailed`, wenn die Liste nicht lesbar ist.
    getCategories: unit -> Async<YnabResult<YnabCategory list>>

    /// Speichert das Importkonto der Comdirect.
    /// Returns: Unit oder `LocalWriteFailed`, wenn das Speichern scheitert.
    setDefaultAccount: YnabAccountId -> Async<YnabResult<unit>>

    /// Speichert das Konto für Neue Buchung und Bob (etwa das Bargeld-Konto): Bobs Barbuchungen landen dort, und
    /// "Neue Buchung" belegt es ohne Kontofilter vor (ledger-ea70s).
    /// Returns: Unit oder `LocalWriteFailed`, wenn das Speichern scheitert.
    setQuickAddAccount: YnabAccountId -> Async<YnabResult<unit>>
}

// ============================================
// Rules API
// ============================================

/// API contract for categorization rules management.
/// Purpose: CRUD operations for rules engine and pattern testing.
type RulesApi = {
    /// Alle Regeln, in der Reihenfolge, in der sie angelegt wurden. Die Seite sortiert selbst.
    getAllRules: unit -> Async<Rule list>

    /// Creates a new categorization rule after validation.
    /// Purpose: Validates pattern compiles and category exists before persistence.
    /// Returns: Created rule or RulesError (ValidationFailed, InvalidPattern, CategoryNotFound, CategoryLookupFailed, PrecedenceUndecided, DatabaseError).
    /// PrecedenceUndecided: eine andere Regel mit anderer Kategorie passt auf dieselben Buchungen (ADR 0128 Punkt 6).
    createRule: NewRule -> Async<RulesResult<Rule>>

    /// Updates an existing rule.
    /// Purpose: Applies partial updates. Fragt wie das Anlegen nach dem Vorrang, außer wenn sich nur der Name ändert.
    /// Returns: Updated rule or RulesError (RuleNotFound, ValidationFailed, InvalidPattern, CategoryNotFound, CategoryLookupFailed, PrecedenceUndecided, DatabaseError).
    updateRule: RuleChange -> Async<RulesResult<Rule>>

    /// Deletes a rule permanently.
    /// Returns: Unit on success, also for an unknown id, or RulesError (DatabaseError).
    deleteRule: RuleId -> Async<RulesResult<unit>>

    /// Legt eine gelöschte Regel wieder an („Rückgängig“, categorization-n3sxw). Ihr Vorrang gilt wieder.
    /// Purpose: Die Regel kommt mit allen Feldern und derselben Id zurück.
    /// Returns: Alle Regeln wie `getAllRules` oder RulesError (ValidationFailed, InvalidPattern, DatabaseError).
    restoreRule: RuleRestore -> Async<RulesResult<Rule list>>

    /// Was die Regeln getroffen haben, aus den Ereignissen des Kassenbuchs (ADR 0128 Punkt 9). Liest nur.
    getRuleHits: unit -> Async<RuleHits>

    /// Alle gespeicherten Vorränge zwischen vorhandenen Regeln.
    getRulePrecedences: unit -> Async<RulePrecedence list>

    /// Setzt für einen Gewinner den Vorrang gegen die genannten Regeln, eine Gegenrichtung dreht er um.
    /// Parameters: (winner, losers)
    /// Returns: Was vorher zwischen diesen Paaren galt (für `undoRulePrecedence`) oder RulesError (ValidationFailed,
    /// RuleNotFound, DatabaseError).
    setRulePrecedence: RuleId * RuleId list -> Async<RulesResult<RulePrecedence list>>

    /// Nimmt ein `setRulePrecedence` zurück und stellt den Stand davor wieder her.
    /// Returns: Unit oder RulesError (ValidationFailed, DatabaseError).
    undoRulePrecedence: PrecedenceUndo -> Async<RulesResult<unit>>

    /// Die Buchungen ohne Kategorie in der Schlange zum Durchgehen, auf die Regeln mit verschiedenen Kategorien passen
    /// (ADR 0128 Punkt 8). Entscheidet allein der Betrag, fehlt die Buchung. Liest nur.
    getRuleConflicts: unit -> Async<EntryRuleConflict list>

    /// Tests if a pattern matches input text without persisting.
    /// Purpose: Allows users to validate regex before creating rule.
    /// Parameters: (pattern, patternType, targetField, testInput)
    /// Returns: True if pattern matches test input, false otherwise.
    testRule: string * PatternType * TargetField * string -> Async<RulesResult<bool>>

    /// Greift ein Muster auf diese Buchung (categorization-enp54)?
    /// Purpose: Das Urteil „Greift auf diese Buchung“ im Regel-Formular aus einer Buchung. Payee und Memo bleiben
    /// getrennt und werden je „Suchen in“ gelesen wie beim Import, der Betrag zählt mit. Liest nur.
    /// Returns: True bei Treffer, false ohne; InvalidPattern bei einem ungültigen Muster, ValidationFailed bei einem
    /// ungültigen Betrag der Regel.
    testRuleOnEntry: RulePatternCheck -> Async<RulesResult<bool>>

    /// Das Urteil der Regeln, nachdem eine Buchung von Hand diese Kategorie bekam (ledger-hg5m5, ADR 0128).
    /// Purpose: Ob BB eine neue Regel oder einen neuen Betrag anbietet, mit derselben Engine wie beim Import. Liest nur.
    /// Parameters: (Buchung, gewählte Kategorie)
    ruleVerdictFor: RuleSubject * YnabCategoryId -> Async<RuleVerdict>
}

// ============================================
// Sync Flow API
// ============================================

/// API contract for "Abrufen": Push-TAN, Abruf und Buchen (ADR 0071, ADR 0093).
/// Purpose: Ein Abruf bucht neue Umsätze sofort ins Kassenbuch und nach YNAB, eine Prüfsitzung gibt es nicht.
type SyncApi = {
    /// Startet einen Abruf, der Server entscheidet über die TAN (ADR 0071 Punkt 6).
    /// Purpose: Bei aktiver Bankverbindung laufen Abruf und Buchen in diesem Aufruf (`Fetched` mit der
    /// beendeten Sitzung), sonst startet die Push-TAN (`TanRequired`). Ein zweiter Start während eines
    /// Abrufs wartet und bekommt dessen Ergebnis.
    /// Returns: SyncStart or SyncError (ComdirectAuthFailed, TransactionFetchFailed, ImportTargetUnavailable, LedgerBookingFailed, RunAborted).
    startSync: unit -> Async<SyncResult<SyncStart>>

    /// Die aktuelle Sitzung, falls es eine gibt. Nach verlorener Antwort liest der Client hier das Ergebnis.
    getCurrentSession: unit -> Async<SyncSession option>

    /// Bricht eine Sitzung ab, die auf die Bank wartet.
    /// Returns: Unit on success or SyncError (SessionNotFound).
    cancelSync: SyncSessionId -> Async<SyncResult<unit>>

    /// Liest den Stand der Bankverbindung, ohne Bankzugriff und ohne Wiederaufnahme.
    /// Direkt nach einem Neustart kann er kurz `BankDisconnected` zeigen.
    getBankConnectionStatus: unit -> Async<BankConnectionStatus>

    /// Trennt die Bankverbindung und löscht den gespeicherten Wert.
    /// Returns: Unit oder `DatabaseError`, wenn der gespeicherte Wert liegen geblieben ist. Dann bleiben
    /// Verbindung und Sitzung unverändert.
    disconnectBank: unit -> Async<SyncResult<unit>>

    /// Schließt die Push-TAN ab, ruft ab und bucht.
    /// Returns: die beendete Sitzung mit ihren Zahlen, oder SyncError (TransactionFetchFailed, ...).
    confirmTan: SyncSessionId -> Async<SyncResult<SyncSession>>

    /// Retrieves recent sync sessions for history display.
    /// Returns: die jüngsten N Sitzungen, N auf 1 bis 50 begrenzt (scheitert nie, ohne Historie eine leere Liste).
    getSyncHistory: int -> Async<SyncSession list>
}

// Jeder Vertrag ist ein eigener Fable.Remoting-Endpoint, siehe `webApp` in `src/Server/Api.fs`.

// ============================================
// Auskunft über den Server
// ============================================

/// Auskunft über den laufenden Server, ohne Einrichtung und ohne Secrets (design-system-bf7ry).
type ServerInfoApi = {
    /// Die Version des Servers: der Zeitpunkt (UTC), zu dem `scripts/deploy-build.sh` das Image gebaut hat. Jeder Deploy
    /// hat eine neue, ein Neustart behält sie.
    /// Returns: `None` ohne Angabe im Image, also lokal.
    getServerVersion: unit -> Async<string option>
}

// ============================================
// Nutzer (infrastructure-hndrc, ADR 0121)
// ============================================

/// Der Header mit der Id des Nutzers dieses Geräts (Guid). Schreibbefehle von Kassenbuch und Budget verlangen ihn.
[<Literal>]
let UserHeader = "X-BB-User"

/// Die Nutzer von BudgetBuddy: Liste, anlegen, umbenennen. Löschen gibt es nicht, Ereignisse verweisen auf die Id.
type UsersApi = {
    /// Alle Nutzer in ihrer Reihenfolge.
    /// Returns: `Error` mit einem Satz, wenn die Liste nicht lesbar ist.
    getUsers: unit -> Async<Result<User list, string>>

    /// Legt einen Nutzer am Ende der Reihenfolge an.
    /// Returns: seine Id oder alle Gründe der Ablehnung (leer, zu lang, schon vergeben).
    addUser: string -> Async<Result<UserId, string list>>

    /// Benennt einen Nutzer um. Der neue Name steht danach auch an alten Einträgen der Historie.
    /// Returns: alle Gründe der Ablehnung (unbekannter Nutzer, leer, zu lang, schon vergeben).
    renameUser: UserId -> string -> Async<Result<unit, string list>>
}

// ============================================
// Nachrichten über Web-Push (ledger-fkbqw, ADR 0124)
// ============================================

/// Das Abo dieses Geräts, wie der Browser es liefert. Es geht nur vom Gerät zum Server, nie zurück. Ausgegeben (`string`,
/// `%A`) steht nur „(Abo)“, damit es in kein Log gerät.
[<StructuredFormatDisplay("(Abo)")>]
type DeviceSubscription =
    { Endpoint: string
      P256dh: string
      Auth: string }
    override _.ToString () = "(Abo)"

/// Welche Nachrichten ein Gerät bekommt. Sein Abo gibt es, solange eine davon an ist.
type DeviceNotices = {
    /// Jemand hat den Nutzer etwas gefragt.
    Questions: bool
    /// Die Verbindung zur Comdirect ist verloren (banking-import-r9tfx). Nur für Romans Geräte.
    BankLoss: bool
}

module DeviceNotices =
    let none : DeviceNotices = { Questions = false; BankLoss = false }
    let any (notices: DeviceNotices) : bool = notices.Questions || notices.BankLoss

/// Die Nachrichten dieses Geräts, wie die Einstellungen sie zeigen.
type NotificationSettings = {
    /// BBs öffentlicher Schlüssel, mit dem der Browser das Abo anlegt. `None`: Der Server hat keine Adresse
    /// (`BB_PUBLIC_URL`) und sendet nichts.
    PublicKey: string option
    /// Was der Server für genau dieses Abo und den Nutzer der Anfrage eingeschaltet hat. Kennt er es nicht, ist alles aus.
    Notices: DeviceNotices
    /// Kann dieser Nutzer die Bankmeldung einschalten?
    BankLossOffered: bool
    /// Ein Satz, warum gerade nichts ankommt.
    Problem: string option
}

/// Warum eine Testnachricht nicht sicher angekommen ist.
type TestMessageFailure =
    | TestNotSent of reason: string
    /// Der Push-Dienst hat nicht geantwortet, sie kann trotzdem ankommen.
    | TestAnswerMissing
    /// Das Abo dieses Geräts gibt es nicht mehr.
    | DeviceLost

/// Die Nachrichten für den Nutzer aus dem Header `X-BB-User`, je Gerät. Ein Gerät weist sich mit dem Endpoint seines Abos
/// aus. Ohne bekannten Nutzer antwortet jeder Aufruf mit `Error`.
type NotificationsApi = {
    /// Der Stand zum Abo im Browser, ohne Abo `None`.
    getNotificationSettings: string option -> Async<Result<NotificationSettings, string>>

    /// Speichert das Abo mit seinen Nachrichten für den Nutzer der Anfrage. Gehörte es einem anderen, wechselt es, und die
    /// Bankmeldung ist aus. Fragen von vor dem Einschalten meldet BB nicht. Ist nichts eingeschaltet, löscht er das Abo.
    subscribeDevice: DeviceSubscription -> DeviceNotices -> Async<Result<NotificationSettings, string>>

    /// Löscht das Abo mit diesem Endpoint.
    unsubscribeDevice: string -> Async<Result<NotificationSettings, string>>

    /// Schickt sofort eine Testnachricht an das Gerät mit diesem Endpoint.
    sendTestMessage: string -> Async<Result<NotificationSettings, TestMessageFailure>>
}

// ============================================
// Ledger API (Kassenbuch)
// ============================================

/// Remoting-Vertrag des Kassenbuchs: Sichten und Befehle.
type LedgerApi = {
    // ============================================
    // Sichten (ledger-q5w9c)
    // ============================================

    /// The Kassenbuch's accounts plus the page's default selection.
    /// Purpose: fills the account picker; reads the state tables, never the log.
    /// Returns: all accounts (never fails — an empty book is an empty list).
    getLedgerAccounts: unit -> Async<LedgerAccountsView>

    /// One page of the booking list: one account or, with `AccountId = None`, the accounts of `Scope` (every account or
    /// only those in the budget), newest first. Purpose: the seitenweise Kassenbuch-Liste (ledger-b1xwe).
    /// Returns: the page's bookings, the total hit count and the sum over the WHOLE
    /// hit set — summed in F#, never in SQL (ADR 0017), never just the page's sum.
    getLedgerEntriesPage: LedgerEntryPageQuery -> Async<LedgerEntryPage>

    /// The payees that occur within a given filter, most frequent first, each with
    /// its count WITHIN that filter's hit set (ledger-vgfw3, ADR 0036) — never over
    /// all bookings and never over just the loaded page. Purpose: the Payee picker's
    /// suggestion list.
    getLedgerPayeeSuggestions: LedgerPayeeSuggestionQuery -> Async<LedgerPayeeSuggestion list>

    /// Every account's balance in one call, so the Kontostaende-Leiste never has to
    /// load per account. Purpose: the account balance strip/column (ledger-b1xwe).
    /// Returns: one entry per account; the balance is the state's own sum (ADR 0017),
    /// independent of which page of the booking list is loaded.
    getLedgerAccountBalances: unit -> Async<LedgerAccountBalanceView list>

    /// The bank comparison (Bankvergleich, ledger-bvw57, ADR 0114 point 3): per ledger account with a bank balance the
    /// balance confirmed by the bank, the rest not yet at the bank, the bank balance with its observation time and the
    /// difference (bank balance minus confirmed). Purpose: the comparison in the ledger header (ledger-j7ke3).
    /// Returns: accounts without a bank balance are missing.
    getBankComparison: unit -> Async<BankComparisonView list>

    /// The depot view (Depot-Ansicht, ledger-be7st, ADR 0117) of one securities account: positions of the depot's
    /// latest holdings filtered to the account's ISINs, totals, cost and gain, the last valuation, market value against
    /// the balance, the fetch (last four digits of the depot number only) and, for an account in the budget, the finding
    /// „Kauf oder Verkauf nicht zugeordnet“ with its purchase candidate. Purpose: the tab „Positionen“ (ledger-qj7tk).
    /// Returns: Error for an unknown account or an account that belongs to no depot.
    getDepotAccountView: Guid -> Async<Result<DepotAccountView, string>>

    /// The wealth view (Vermögen, ledger-xk67j, ADR 0117): per key date of the period (month end, year end above 24
    /// months, today in the running month) the total, both sides of the budget axis and the stand per account. Bank and
    /// cash accounts count their bookings, securities accounts their latest holdings. Purpose: the report „Vermögen“.
    /// Returns: Error with every reason for an invalid period.
    getWealth: WealthQuery -> Async<Result<WealthView, string>>

    /// „Papier einordnen“ (ledger-zjh7n, ledger-be7st): a security with the mark „neu“ stays as wealth or gets its own
    /// securities account in the budget, without a booking. Returns: the opened account, or every rejection as a
    /// concrete message.
    classifySecurity: SecurityClassificationInput -> Async<Result<SecurityClassifiedView, string list>>

    /// The month sums (Monatssummen, ledger-rd7gb) of one account or, with `AccountId = None`, the accounts of `Scope`
    /// (every account or only those in the budget): inflows and outflows of one calendar month by booking date, gross
    /// per booking or split line, without transfers between own accounts and without deleted bookings. Independent of the list filters. Summed in F# (ADR 0017).
    /// Purpose: the tiles „Eingänge im …“ and „Ausgaben im …“ in the Kassenbuch panel.
    /// Returns: the two sums (outflow negative), or Error for a month that is not „YYYY-MM-01“ or an unknown account.
    getLedgerMonthFlow: LedgerMonthFlowQuery -> Async<Result<LedgerMonthFlow, string>>

    /// The full history of one booking, oldest first.
    /// Purpose: the per-entry history sheet. Reads the append-only event log and
    /// renders each event as a speaking sentence (ADR 0013).
    /// Returns: empty when the id is unknown.
    getEntryHistory: Guid -> Async<LedgerHistoryLine list>

    // ============================================
    // Prüfvermerk (ledger-r777c, ADR 0050)
    // ============================================

    /// Sets the review mark (Geprüft / Ungeprüft) of one booking in BB, without a YNAB call
    /// (ADR 0119). Returns: the previous state (for undo) and whether anything changed; Error
    /// when the booking is unknown, deleted or waiting as „doppelt?“.
    setReviewMark: Guid -> ReviewMarkTarget -> Async<Result<ReviewMarkOutcome, string>>

    /// Restores a previous review mark state (undo). Never writes from or to Reconciled.
    restoreReviewMark: Guid -> ReviewMarkState -> Async<Result<ReviewMarkOutcome, string>>

    // ============================================
    // Kategorie ändern (ledger-k2rbn, ADR 0055)
    // ============================================

    /// Sets the category of one booking in BB (None = without category, event
    /// EntryRecategorized), without a YNAB call (ADR 0119). Returns the previous category (for
    /// undo and the budget card) and whether anything changed. Error when the booking is
    /// unknown or deleted, a split booking, or the category is unknown. On a transfer it is the
    /// way back to a normal booking. Undo is this call with the previous category.
    setEntryCategory: Guid -> YnabCategoryId option -> Async<Result<CategoryChangeOutcome, string>>

    /// Makes one booking a transfer to another open budget account, or changes its target
    /// (ledger-qvjvs). BB writes the transfer and its counterpart in the target account in one
    /// append (ledger-n2c7d), without a YNAB call (ADR 0119). Same outcome as setEntryCategory;
    /// `PreviousTransferAccountId` names the previous target for undo. The target is the
    /// Kassenbuch account id (ledger-fb961, ADR 0118), mirrored or BB-owned. Error without event
    /// for an unknown or deleted booking, a split, the own account or an account that is not an
    /// open Kassenbuch account inside the budget. Choosing a category on such a transfer goes
    /// through setEntryCategory and turns it back into a normal booking.
    setEntryTransfer: Guid -> LedgerAccountId -> Async<Result<CategoryChangeOutcome, string>>

    /// Sets the split lines of one booking in BB (ledger-kxme4, ADR 0058), without a YNAB call
    /// (ADR 0119); the counterparts of transfer lines follow in the same append (ledger-s2f8v).
    /// Two or more lines split the booking or replace its lines; exactly one line (a category
    /// line or an uncategorized line for the full amount) removes the split, the booking then
    /// carries that category. Error without event when the list is empty, a single transfer line,
    /// the sum differs from the booking amount, a category is unknown, the booking is deleted,
    /// reconciled or a transfer between budget accounts. Same outcome type as setEntryCategory.
    setEntrySplits: Guid -> TransactionSplit list -> Async<Result<CategoryChangeOutcome, string>>

    /// Die Kontenwahl (ledger-a7k4t, ADR 0111 Punkt 11): die offenen gespiegelten Konten aus
    /// `ledger_accounts` in der Folge von YNABs Kontenliste beim letzten Spiegel-Lauf, mit dem Stand aus dem
    /// Kassenbuch, ohne YNAB-Aufruf. Jedes gilt als
    /// Budget-Konto (`OnBudget` wahr). Die Einstellungen lesen sie (Karte „Konten“, ING-Kontenauswahl); das Kassenbuch liest seit ledger-fb961
    /// `getTransferTargets`.
    getBudgetAccounts: unit -> Async<Result<YnabAccount list, string>>

    /// Die Sicht „Übertragsziele“ (ledger-pjqs6, ADR 0118): die offenen Konten im Budget aus `ledger_accounts`, je mit
    /// Kassenbuch-Konto-Id, Name und Stand; erst die gespiegelten in derselben Reihenfolge wie `getBudgetAccounts`,
    /// dahinter die BB-eigenen nach Name (ledger-zhcmq). Detail-Picker, „Neue Buchung“ (Ziel und, für die gespiegelten,
    /// Konto-Auswahl) und Split-Editor wählen daraus (ledger-fb961).
    getTransferTargets: unit -> Async<TransferTargetView list>

    /// One booking as the Kassenbuch shows it (ledger-pafkp), None for an unknown id. The client
    /// reloads a single booking with it (refresh after a change, a jump from the budget, the
    /// review card).
    getLedgerEntry: Guid -> Async<LedgerEntryView option>

    /// Die Warteschlange des Durchgehens (ledger-v6s7c): alle ungeprüften, nicht gelöschten
    /// Buchungen über alle Konten, dieselbe Menge wie `NeedsReviewCount` ohne Konto. Geordnet nach
    /// `reviewQueueOrder`: wartende zuerst, dann Buchungsdatum absteigend, dann EntryId. Liest nur
    /// das Kassenbuch.
    getReviewQueue: unit -> Async<LedgerEntryView list>

    /// Every booking with an open question, across all accounts and users, oldest question first (ledger-g6jy5). Deleted
    /// and held bookings are left out. Feeds the question entries in "Zu tun" and the queue of "Fragen an dich"; the
    /// client keeps the questions to the user of the device. Reads only the Kassenbuch.
    getOpenQuestionEntries: unit -> Async<LedgerEntryView list>

    /// Die Buchungen einer Kategorie in einem Monat, für das Kategorie-Detail im Budget
    /// (budgeting-m1bce, Customer/Supplier ledger an budgeting). Über alle Konten, neueste zuerst,
    /// ohne in YNAB gelöschte; bei Splits nur der Anteil dieser Kategorie. Liest nur das Kassenbuch,
    /// keine YNAB-Anfrage. Error nennt eine ungültige Anfrage.
    getCategoryMonthEntries: CategoryMonthQuery -> Async<Result<CategoryMonthEntry list, string>>

    /// "Neue Buchung" im Kassenbuch (ledger-at63w): erfasst eine Buchung auf einem offenen
    /// Budget-Konto ohne Import, nur im Kassenbuch (ADR 0119). Ein Konto als Ziel bucht einen Übertrag samt
    /// Gegenbuchung. Error ohne Ereignis bei ungültiger Eingabe, dem Import-Konto, einem
    /// geschlossenen oder unbekannten Konto oder Ziel und bei einer Id, die schon im Kassenbuch steht.
    addLedgerBooking: LedgerBookingRequest -> Async<Result<LedgerBookingCreated, string>>

    /// "Rückgängig" nach dem Erfassen (ledger-at63w): die Buchung gilt im Kassenbuch als
    /// verworfen, ohne YNAB-Aufruf. Nur für eine in BB erfasste, nicht abgeglichene Buchung.
    discardCapturedBooking: Guid -> Async<Result<unit, string>>

    /// "Buchung löschen" im Buchungs-Detail (ledger-z6sya, ADR 0092): die Buchung gilt im
    /// Kassenbuch als gelöscht, ohne YNAB-Aufruf. Abgelehnt bei abgeglichenen, schon gelöschten
    /// und wartenden Buchungen.
    deleteEntry: Guid -> Async<Result<unit, string>>

    /// "Rückgängig" nach "Buchung löschen" (ledger-z6sya, ADR 0092 Punkt 2): die Buchung ist im
    /// Kassenbuch nicht mehr gelöscht, ohne YNAB-Aufruf.
    restoreDeletedEntry: Guid -> Async<Result<unit, string>>

    /// „Ist neu“ für eine wartende Buchung (ledger-r7h2w, ADR 0093 Punkt 4): sie wartet nicht mehr,
    /// ohne YNAB-Aufruf. Error bei einer abgelehnten Buchung
    /// (unbekannt, wartet nicht, schon verworfen, schon mit YNAB verknüpft).
    confirmEntryIsNew: Guid -> Async<Result<unit, string>>

    /// „Ist doppelt, verwerfen“ für eine wartende Buchung (ledger-r7h2w): sie zählt danach nirgends,
    /// kein YNAB-Aufruf. Error bei einer Buchung, die nicht wartet.
    discardDuplicateEntry: Guid -> Async<Result<unit, string>>

    /// Rückgängig des Verwerfens (ledger-r7h2w): die Buchung wartet wieder. Error bei einer Buchung,
    /// die nicht als doppelt verworfen ist.
    restoreDiscardedDuplicate: Guid -> Async<Result<unit, string>>

    /// Rückgängig, nachdem der Abruf mit dieser Buchung die Gegenbuchung eines Übertrags ersetzt hat (ledger-xbgv2):
    /// die Gegenbuchung gilt wieder, die Buchung wartet als „doppelt?“. Error, wenn sie nichts ersetzt hat oder sich seit
    /// dem Abruf an ihr oder an der anderen Seite etwas geändert hat.
    revokeCounterpartTakeover: Guid -> Async<Result<unit, string>>

    /// Die Vorbelegung des Formulars "Neue Buchung": heute (Berliner Kalender), das Import-Konto,
    /// das zuletzt genutzte Konto und die Zuletzt-Chips.
    getLedgerBookingDefaults: unit -> Async<LedgerBookingDefaults>

    /// Die vorbelegte Kategorie zu einem Payee beim Erfassen: die letzte Kategorie dieses Payees,
    /// sonst die passende Regel, sonst keine.
    getBookingCategoryForPayee: string -> Async<YnabCategoryId option>

    /// The categories this payee had so far in the Kassenbuch, most frequent first, at most
    /// three (ledger-sfab0, ADR 0055 Nachtrag): the picker's VORGESCHLAGEN section. Payee
    /// match ignores case; bookings deleted in YNAB and bookings without a category do not
    /// count; the given current category is left out. Ties go to the category with the
    /// most recent booking. Returns an empty list for a blank payee.
    getPayeeCategorySuggestions: string -> YnabCategoryId option -> Async<YnabCategoryId list>

    // ============================================
    // Prüfvermerk für eine Auswahl (ledger-nhwrt)
    // ============================================

    /// Sets "Geprüft" for a whole selection: the server resolves the selection (ids, or a
    /// hit query minus exclusions) and writes one ledger event per changed booking, without a
    /// YNAB call. Returns the changed bookings with their previous state (for the shared undo),
    /// the number of unchanged ones, of skipped ones (deleted or unknown) and of waiting ones.
    setReviewMarkBatch: ReviewMarkBatchSelection -> Async<Result<ReviewMarkBatchOutcome, string>>

    /// One undo for a whole batch: restores each booking's previous state (one event per
    /// booking). Never writes from or to Reconciled.
    restoreReviewMarkBatch: ReviewMarkBatchChange list -> Async<Result<ReviewMarkBatchOutcome, string>>

    /// Sets one category (or none) for a whole selection (ledger-w29y6): the server resolves
    /// the selection like setReviewMarkBatch and writes one EntryRecategorized per changed
    /// booking, without a YNAB call. Bookings that cannot change category (deleted,
    /// split, transfer) and bookings already in the target category are skipped with a
    /// reason. An unknown target category rejects the whole command. The answer names the
    /// previous category per changed booking, which the client uses for the shared undo.
    setEntryCategoryBatch: ReviewMarkBatchSelection -> YnabCategoryId option -> Async<Result<CategoryBatchOutcome, string>>

    // ============================================
    // Rückfrage an einen Nutzer (ledger-p2hd0)
    // ============================================

    /// Asks another user about one booking. An open question to someone else is replaced, one to the same user stays
    /// (no event). Error when the booking is unknown, deleted or held, when the user is unknown or the asker.
    askUser: Guid -> UserId -> Async<Result<QuestionOutcome, string>>

    /// "Erledigt": closes the named question. Only the asked user may do this. Error when another question is open by now.
    resolveQuestion: Guid -> Guid -> Async<Result<QuestionOutcome, string>>

    /// "Frage zurücknehmen": withdraws the named question. Everyone but the asked user may do this. Error when another
    /// question is open by now.
    withdrawQuestion: Guid -> Guid -> Async<Result<QuestionOutcome, string>>

    /// "Rückgängig" after asking, resolving or withdrawing: the previous question applies again with the same id, asker
    /// and time. Error when another question than the expected one is open by now.
    undoQuestion: QuestionUndo -> Async<Result<QuestionOutcome, string>>

    // ============================================
    // Memo bearbeiten (ledger-fa1fp, ADR 0062)
    // ============================================

    /// Sets, changes or clears the memo of one booking (also the undo: the same command with the
    /// old memo), in BB without a YNAB call (ADR 0119). The text is trimmed, empty means no memo,
    /// longer than the limit is rejected. Returns the previous memo (for undo) and whether
    /// anything changed. Error when the booking is unknown or deleted, or the text is too long.
    setEntryMemo: Guid -> string -> Async<Result<MemoOutcome, string>>

    /// Changes the payee of one booking (ledger-fxt09; also the undo: the same command with the
    /// old payee), in BB without a YNAB call (ADR 0119). The text is trimmed; empty and longer
    /// than the limit (200) are rejected. Error without event when the booking is unknown,
    /// deleted or a transfer. Same payee (trimmed, ignoring case): PayeeUnchanged. Reconciled
    /// bookings stay changeable. `None` removes the payee (ledger-pkrwd); an empty text stays an
    /// error.
    setEntryPayee: Guid -> string option -> Async<Result<PayeeOutcome, string>>

    /// Changes the amount of one unsplit booking (ledger-m7mye, ADR 0092; also the undo: the same
    /// command with the old amount), in BB without a YNAB call (ADR 0119). The request carries
    /// the amount without sign and the direction ("outflow" or "inflow"); empty, zero, negative,
    /// more than two decimals and an unknown direction are rejected with all reasons. Error
    /// without event when the booking is unknown, deleted, reconciled, split (use
    /// setEntrySplitsWithAmount) or locked as a transfer (`amountNotChangeableReason`); a whole
    /// transfer changes both sides. Returns the previous amount (for undo) and whether anything
    /// changed.
    setEntryAmount: Guid -> AmountChangeRequest -> Async<Result<AmountOutcome, string>>

    /// The amount of a split booking together with its new split lines (ledger-m7mye, ADR 0092
    /// Punkt 3): like setEntrySplits, but the lines are checked against the new amount; amount and
    /// lines are written in BB in one append, without a YNAB call (ADR 0119). Same locks as
    /// setEntryAmount and setEntrySplits; same outcome type as setEntrySplits.
    setEntrySplitsWithAmount: Guid -> SplitsWithAmountRequest -> Async<Result<CategoryChangeOutcome, string>>

    /// Asks another user about a whole selection (ledger-p2hd0): the server resolves the selection like
    /// setReviewMarkBatch and writes one event per changed booking.
    askUserBatch: ReviewMarkBatchSelection -> UserId -> Async<Result<QuestionBatchOutcome, string>>

    /// Withdraws the open questions of a whole selection, one event per changed booking. Questions to the user of the
    /// request stay, only "Erledigt" closes those.
    withdrawQuestionBatch: ReviewMarkBatchSelection -> Async<Result<QuestionBatchOutcome, string>>

    /// One undo for a whole question batch, one event per booking. Bookings asked about anew by now are left alone.
    undoQuestionBatch: QuestionUndo list -> Async<Result<QuestionBatchOutcome, string>>
}

// ============================================
// Budget (budgeting-k7wmd)
// ============================================

/// Die Budget-Seite (Context `budgeting`): liest den Monat aus BBs Datenbank (bis einschließlich des Ankermonats aus dem
/// gespeicherten YNAB-Stand, danach aus BBs Kette ab dem Anker). "Targets anwenden" (`applyTargets`), "Verschieben"
/// (`moveMoney`), "Zuweisen" (`assignMoney`), Ausgleichen (`assignMany`), Pausen und Targets schreiben nur in BB.
type BudgetApi = {
    /// Holt den Rahmen der Seite: laufender Monat, Monatsfenster und Kategorie-Reihenfolge
    /// (ADR 0074), alles aus BBs Datenbank. Error mit lesbarer Meldung, wenn sie nicht lesbar ist.
    getBudgetFrame: unit -> Async<Result<Shared.Budgeting.BudgetFrame, string>>

    /// Holt den Monat ("YYYY-MM-01") mit Zu verteilen und den Kategorien nach Gruppe. Ein ungültiger
    /// Monat wird an der Grenze abgelehnt. Error mit lesbarer Meldung, wenn BB für den Monat keine Zahlen hat oder sie
    /// nicht lesbar sind.
    getBudgetMonth: string -> Async<Result<Shared.Budgeting.BudgetMonth, string>>

    /// Vorschau von "Targets anwenden" für den Monat ("YYYY-MM-01"): liest BBs Monat und schreibt nichts. Ein
    /// vergangener Monat wird an der Grenze abgelehnt.
    previewTargets: string -> Async<Result<Shared.Budgeting.TargetPreview, string>>

    /// "Übernehmen" (Monat wie bei `previewTargets`, ein vergangener wird abgelehnt): liest
    /// den Monat neu und vergleicht mit der übergebenen Vorschau. Weicht
    /// etwas ab, wird nichts geschrieben und die neue Vorschau kommt zurück. Sonst werden die
    /// Budget-Bewegungen in BB festgehalten.
    applyTargets: string -> Shared.Budgeting.TargetPreview -> Async<Result<Shared.Budgeting.ApplyResult, string>>

    /// Geld verschieben oder zuweisen (budgeting-afd8h, ADR 0069) im Monat, den die Seite zeigt
    /// (`BudgetMonth.Month`, "YYYY-MM-01"): der Server liest BBs Monat frisch und hält die Bewegungen in BB fest.
    /// Error heißt: Monat nicht lesbar oder Auftrag abgelehnt, nichts geschrieben. Einzige Ausnahme: Der Bericht ist
    /// danach nicht lesbar, dann stehen die Bewegungen schon im Protokoll.
    moveMoney: string -> Shared.Budgeting.MoveRequest -> Async<Result<Shared.Budgeting.ApplyReport, string>>

    /// Das Feld Zugewiesen (budgeting-c5w2n, ADR 0078): setzt das Zugewiesen einer Kategorie im Monat
    /// absolut. Steht BB schon auf dem Wert, hat der Bericht keine Zeilen. Error heißt wie bei `moveMoney`.
    assignMoney: string -> Shared.Budgeting.AssignRequest -> Async<Result<Shared.Budgeting.ApplyReport, string>>

    /// Ausgleichen (budgeting-q8m4z, ADR 0104): mehrere Kategorien gegen Zu verteilen in einem Befehl, im Monat
    /// ("YYYY-MM-01"). Ein frisches Lesen, eine Entscheidung, eine `ApplicationId`. Error wie bei `moveMoney`.
    assignMany: string -> Shared.Budgeting.AssignManyRequest -> Async<Result<Shared.Budgeting.ApplyReport, string>>

    /// Target pausieren oder die Pause aufheben (budgeting-t6p8z, ADR 0073, ADR 0079) im Monat
    /// ("YYYY-MM-01"). Schreibt nur in BB. Unter der Sperre je Monat: liest BBs Monat frisch und prüft, dass er nicht
    /// vergangen ist, die Kategorie im Monat sichtbar ist und ein Target hat. Doppeltes Pausieren oder Aufheben
    /// schreibt nichts.
    /// Ok trägt die Pause der Kategorie danach, Error eine lesbare Meldung, dann ist nichts geschrieben.
    setTargetPause: string -> Shared.Budgeting.TargetPauseRequest -> Async<Result<Shared.Budgeting.PauseSource option, string>>

    /// Target ändern oder entfernen (budgeting-k8wq3, ADR 0080, budgeting-eh8xe) im Monat ("YYYY-MM-01"), nur
    /// im laufenden. Unter der Sperre je Kategorie: weicht das gezeigte Target von BBs Stand ab, wird abgelehnt.
    /// Sonst ein `TargetSet` oder `TargetRemoved`, nur in BB. Eine Wiederholung mit derselben Befehls-Id antwortet wie
    /// beim ersten Mal. Error mit konkreter Meldung.
    changeCategoryTarget: string -> Shared.Budgeting.TargetChangeRequest -> Async<Result<Shared.Budgeting.TargetChangeResult, string>>

    /// "Zuletzt verwendet" im Picker der Gegenseite: Kategorien aus den Bewegungen mit Herkunft
    /// Verschieben, neueste zuerst, höchstens zehn. Liest nur die Datenbank, kein YNAB.
    getRecentMoveCategories: unit -> Async<Result<System.Guid list, string>>

    /// Der Tab Historie (budgeting-dyn8g): die Budget-Bewegungen und Pause-Ereignisse (budgeting-t6p8z)
    /// der Kategorie im Monat ("YYYY-MM-01"), neueste zuerst, je mit jüngstem Ergebnis und bei Verschiebungen mit der Gegenseite, dazu die
    /// Ausgaben der 6 Monate bis einschließlich dieses Monats aus dem Kassenbuch. Liest nur die
    /// Datenbank, kein YNAB. Ungültiger Monat oder fehlende Kategorie: Error mit allen Gründen.
    getCategoryHistory: Shared.Domain.CategoryMonthQuery -> Async<Result<Shared.Budgeting.CategoryHistory, string>>

    /// Die allgemeine Historie (budgeting-h7q4v, budgeting-r5h2n): alle Budget-Bewegungen, Pause-Ereignisse und
    /// Target-Änderungen aller Monate und Kategorien, gemischt und neueste zuerst. Bewegungen je mit jüngstem
    /// Ergebnis und bei Verschiebungen mit der Gegenseite, Target-Änderungen wie im Tab Historie. Der Client
    /// fasst die Bewegungen zu Durchläufen zusammen (`generalHistoryRows`). Liest nur die Datenbank, kein YNAB.
    /// Die Antwort ist unbegrenzt: sie trägt jeden Eintrag seit Beginn der Aufzeichnung.
    getBudgetHistory: unit -> Async<Result<Shared.Budgeting.HistoryEntry list, string>>

    /// Targets prüfen (budgeting-p2zr6, ADR 0082): die Rohdaten für den laufenden Monat nach Berliner
    /// Kalender. Die sichtbaren Kategorien aus BBs Monat mit BBs Target, je Kategorie die Ausgaben der 12 vollen
    /// Monate davor aus dem Kassenbuch und die letzte in BB geschriebene Target-Änderung, dazu der heutige
    /// Tag. Eingeordnet wird im Client (`targetCheckGroups`). Schreibt nichts. Error mit lesbarer Meldung bei
    /// Lesefehlern der Datenbank.
    getTargetCheck: unit -> Async<Result<Shared.Budgeting.TargetCheckData, string>>

    /// Der Report „Einnahmen und Ausgaben“ (budgeting-t5ke3) für den Zeitraum vom ersten bis zum letzten Monat
    /// ("YYYY-MM-01", aufsteigend, höchstens 120 Monate): je Monat Einnahmen je Payee und Ausgaben je Kategorie nach
    /// Gruppe aus dem Kassenbuch, Summen, Netto, Durchschnitt über die vergangenen Monate und Ausreißer. Der laufende Monat
    /// ist der des Berliner Kalendertags. Liest nur die Datenbank, kein YNAB. Ein ungültiger Zeitraum: Error mit allen
    /// Gründen.
    getIncomeExpenseReport: Shared.Budgeting.IncomeExpenseQuery -> Async<Result<Shared.Budgeting.IncomeExpenseReport, string>>

    /// Der Report „Ausgabenentwicklung“ (budgeting-cjv3s) für volle Monate vom ersten bis zum letzten ("YYYY-MM-01",
    /// aufsteigend, höchstens 60): die Ausgaben je Kategorie gegen dieselben Kalendermonate davor, mit Differenz und
    /// Ursache. Beträge wie in `getIncomeExpenseReport`, ohne Einnahmen. Liest nur die Datenbank. Ein ungültiger Zeitraum:
    /// Error mit allen Gründen.
    getSpendingTrendReport: Shared.Budgeting.SpendingTrendQuery -> Async<Result<Shared.Budgeting.SpendingTrendReport, string>>

    /// "Ausblenden" an der Leiste Monatserster (budgeting-m3x7f): blendet sie für den Monat ("YYYY-MM-01") auf allen
    /// Geräten aus. Zustand, kein Ereignis (ADR 0083). Ein zweites Ausblenden ändert nichts. Gelesen wird über
    /// `getBudgetFrame` (`MonthStartHidden`). Ein ungültiger Monat wird abgelehnt. Kein YNAB.
    hideMonthStart: string -> Async<Result<unit, string>>

    /// Die angepinnten Kategorien der Übersicht (budgeting-w9yt4, ADR 0087 Punkt 14) in ihrer Folge, auch deaktivierte
    /// und gelöschte: der Client blendet sie aus, die Id behält ihren Platz. Zustand, kein Ereignis. Kein YNAB.
    getPinnedCategories: unit -> Async<Result<System.Guid list, string>>

    /// Setzt die angepinnten Kategorien als ganze Liste in dieser Folge. Doppelte und unbekannte Ids lehnt BB mit
    /// konkreter Meldung ab, dann ist nichts geschrieben. Kein YNAB.
    setPinnedCategories: System.Guid list -> Async<Result<unit, string>>

    /// Die erwarteten Einnahmen (budgeting-sctz7, ADR 0127) nach Tag, dann Name, je mit ihrem Stand im laufenden Monat
    /// (Europe/Berlin) aus dem Kassenbuch. Error mit lesbarer Meldung bei Lesefehlern der Datenbank.
    getExpectedIncomes: unit -> Async<Result<Shared.Budgeting.ExpectedIncomeView list, string>>

    /// Die Eingänge des laufenden und des vorigen Monats, aus denen eine erwartete Einnahme werden kann: je Payee die
    /// jüngste Buchung, ohne schon hinterlegte, jüngste zuerst. Nur Konten im Budget, kein Übertrag, nichts Gelöschtes.
    getIncomeCandidates: unit -> Async<Result<Shared.Budgeting.IncomeCandidate list, string>>

    /// Legt eine erwartete Einnahme an oder ändert Name, Betrag und Tag. Zustand, kein Ereignis. Gibt es die Id einer
    /// neuen schon (die erste Antwort ging verloren), ändert BB sie. Error trägt alle Gründe, dann ist nichts geschrieben.
    saveExpectedIncome: Shared.Budgeting.ExpectedIncomeSave -> Async<Result<unit, string list>>

    /// Entfernt eine erwartete Einnahme. Ist sie schon weg, ist das Ok.
    removeExpectedIncome: System.Guid -> Async<Result<unit, string>>
}

/// Kategorien verwalten (budgeting-pscgb, ADR 0088 Punkt 1): die Seite Kategorien unter Budget. Anlegen,
/// Umbenennen, Gruppe wechseln und Gruppen anlegen oder umbenennen schreiben in BBs Kategorienliste. Kein eigenes
/// Ereignis. Ein Fehler kommt als Meldung zurück, dann ist nichts geändert.
type CategoryApi = {
    /// Die Gruppen mit ihren Kategorien aus BBs Kategorienliste. Error mit lesbarer Meldung, wenn sie nicht lesbar ist.
    getCategoryGroups: unit -> Async<Result<Shared.Budgeting.ManagedCategoryGroup list, string>>

    /// Kategorie anlegen oder bearbeiten. Ok trägt die Id der Kategorie. Error nennt alle Gründe
    /// (leerer Name, Name schon in der Gruppe, unbekannte Gruppe oder Kategorie) oder den Fehler beim Schreiben.
    saveCategory: Shared.Budgeting.CategorySave -> Async<Result<System.Guid, string>>

    /// Gruppe anlegen oder umbenennen (Name höchstens 50 Zeichen). Ok trägt die Id der Gruppe.
    saveCategoryGroup: Shared.Budgeting.CategoryGroupSave -> Async<Result<System.Guid, string>>

    /// Kategorie in BB aktivieren oder deaktivieren (budgeting-sn2sn, ADR 0088 Punkt 2), nur in BB. Deaktivieren
    /// lehnt BB mit Betrag ab, wenn die Kategorie im laufenden Monat Verfügbares oder in einem künftigen Monat
    /// Zugewiesenes hat.
    setCategoryActive: Shared.Budgeting.CategoryActiveSave -> Async<Result<unit, string>>

    /// BBs Reihenfolge einer Gruppe merken (budgeting-sn2sn, ADR 0088 Punkt 3), nur in BB, kein YNAB.
    setCategoryOrder: Shared.Budgeting.CategoryOrderSave -> Async<Result<unit, string>>

    /// Kategoriegruppe in BB aktivieren oder deaktivieren (budgeting-nyx75, Nachtrag ADR 0088 vom 2026-11-20), nur in
    /// BB. Deaktivieren lehnt BB mit allen Gründen ab, wenn eine Kategorie der Gruppe im laufenden Monat Verfügbares
    /// oder in einem künftigen Monat Zugewiesenes hat. Aktivieren prüft nichts.
    setCategoryGroupActive: Shared.Budgeting.CategoryGroupActiveSave -> Async<Result<unit, string>>
}

/// Die Steckbriefe (Context `factsheets`, ADR 0116, factsheets-bzan0): Steckbriefe als Zustand an einer Kategorie aus
/// BBs Kategorienliste, dazu die Personen für „läuft auf“. Kein Ereignis (ADR 0083). Ohne Aufrufer im Client bis
/// factsheets-rxszj.
type FactsheetApi = {
    /// Das Lesemodell der Seite: alle Steckbriefe mit Kategorie, Target, Person, Kündigungstermin für heute
    /// (Europe/Berlin) und Zahl je Kategorie, dazu die aktiven Kategorien ohne Steckbrief.
    getFactsheetOverview: unit -> Async<Result<Shared.Factsheets.FactsheetOverview, string>>

    /// Steckbrief anlegen (`Id = None`) oder als Ganzes bearbeiten. Error nennt alle Gründe, dann ist nichts
    /// gespeichert. Ok trägt die Id.
    saveFactsheet: Shared.Factsheets.FactsheetSave -> Async<Result<System.Guid, string list>>

    /// Steckbrief löschen. Error bei unbekannter Id.
    deleteFactsheet: System.Guid -> Async<Result<unit, string>>

    /// Die Personen in ihrer Reihenfolge.
    getPersons: unit -> Async<Result<Shared.Factsheets.Person list, string>>

    /// Person anlegen (Name 1 bis 80 Zeichen, eindeutig). Ok trägt die Id.
    addPerson: string -> Async<Result<System.Guid, string list>>

    /// Person umbenennen.
    renamePerson: Shared.Factsheets.PersonRename -> Async<Result<unit, string list>>

    /// Person löschen. Abgelehnt mit der Zahl, solange Steckbriefe auf sie zeigen.
    removePerson: System.Guid -> Async<Result<unit, string>>

    /// Kategorie als „Keiner nötig“ markieren (factsheets-aa7y2): sie verlässt den Eingangskorb. Nur an einer
    /// Kategorie, an die ein Steckbrief dürfte; zweimal markieren ist kein Fehler.
    markNoFactsheetNeeded: System.Guid -> Async<Result<unit, string list>>

    /// Die Markierung „Keiner nötig“ aufheben: die Kategorie steht wieder im Eingangskorb. Ohne Markierung kein Fehler.
    unmarkNoFactsheetNeeded: System.Guid -> Async<Result<unit, string>>
}
