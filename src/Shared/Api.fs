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
    /// Returns: Sicht ohne Secrets, nur ob Token, Client-Secret und PIN gesetzt sind.
    getSettings: unit -> Async<AppSettingsView>

    /// The "Lena" flag colour (ADR 0056, Punkt 1): the saved colour and the suggestion taken
    /// from the most recently mirrored booking whose flag name reads "Lena".
    getLenaFlagSettings: unit -> Async<LenaFlagSettings>

    /// Saves the colour Roman named "Lena" in YNAB (None clears it). Only the six YNAB flag
    /// colours are accepted.
    saveLenaFlagColor: string option -> Async<SettingsResult<unit>>

    /// Validates and persists YNAB Personal Access Token.
    /// Purpose: Tests token validity before storage to prevent invalid configurations.
    /// Returns: Unit on success or SettingsError (YnabTokenInvalid, YnabConnectionFailed).
    saveYnabToken: string -> Async<SettingsResult<unit>>

    /// Encrypts and stores Comdirect OAuth credentials.
    /// Leere ClientSecret und Password behalten den gespeicherten Wert.
    /// Purpose: Securely persists bank API credentials for automatic syncs.
    /// Returns: Unit on success or SettingsError (EncryptionFailed, DatabaseError).
    saveComdirectCredentials: ComdirectSettings -> Async<SettingsResult<unit>>

    /// Updates sync behavior settings (e.g., days to fetch).
    /// Purpose: Allows user to customize transaction fetch window.
    saveSyncSettings: SyncSettings -> Async<SettingsResult<unit>>

    /// Tests YNAB connection and returns available budgets.
    /// Purpose: Validates credentials and populates budget selection UI.
    /// Returns: List of budgets or SettingsError (YnabConnectionFailed, NotConfigured ohne Token).
    testYnabConnection: unit -> Async<SettingsResult<YnabBudgetWithAccounts list>>

    /// Schaltet BB auf „ohne YNAB“ um (ynab-sync-f21nv, ADR 0112 Nachtrag ynab-sync-t62zr). `true`: vorher ein letzter
    /// Spiegel-Lauf, scheitert er, ändert sich nichts und der Fehler ist `LastMirrorFailed` mit dem Grund. `false`: ohne
    /// letzten Abgleich. Danach sind die in YNAB ausgeblendeten Kategorien in BB deaktiviert, soweit die Prüfung es
    /// erlaubt. Kein Rückweg.
    leaveYnab: bool -> Async<Result<LeaveYnabResult, LeaveYnabError>>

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
    /// Returns: die Konten der ING oder SettingsError (IngLoginRejected, IngConnectionFailed, NotConfigured).
    testIngConnection: unit -> Async<SettingsResult<IngBankAccount list>>

    /// Speichert höchstens zwei Importkonten der ING mit YNAB-Ziel und Stichtag.
    /// Returns: Unit oder SettingsError (IngSettingsInvalid mit allen Gründen, DatabaseError).
    saveIngImportAccounts: IngImportAccountChoice list -> Async<SettingsResult<unit>>
}

// ============================================
// YNAB API
// ============================================

/// API contract for YNAB integration operations.
/// Purpose: Manages communication with YNAB API for budget/category/account retrieval.
type YnabApi = {
    /// Fetches all budgets accessible with the configured token.
    /// Returns: List of budgets or YnabError (Unauthorized, NetworkError).
    getBudgets: unit -> Async<YnabResult<YnabBudget list>>

    /// Retrieves detailed information for a specific budget including accounts and categories.
    /// Purpose: Populates UI dropdowns and validates configuration.
    /// Returns: Budget details or YnabError (BudgetNotFound, Unauthorized).
    getBudgetDetails: YnabBudgetId -> Async<YnabResult<YnabBudgetWithAccounts>>

    /// Die Optionen der Kategorie-Picker aus BBs Kategorienliste, ohne YNAB (budgeting-h5n8x, ADR 0111 Punkt 5).
    /// Die Budget-Id wird nicht mehr gebraucht und bleibt, damit der Vertrag gleich bleibt.
    /// Returns: Kategorien oder `LocalReadFailed`, wenn die Liste nicht lesbar ist.
    getCategories: YnabBudgetId -> Async<YnabResult<YnabCategory list>>

    /// Persists the default budget selection for sync operations.
    /// Purpose: Simplifies UX by pre-selecting budget for imports.
    setDefaultBudget: YnabBudgetId -> Async<YnabResult<unit>>

    /// Persists the default account for transaction imports.
    /// Purpose: All Comdirect transactions import to this YNAB account.
    setDefaultAccount: YnabAccountId -> Async<YnabResult<unit>>

    /// Persists the Quick-Add account (e.g. the cash account): Bobs Barbuchungen landen dort, und
    /// "Neue Buchung" belegt es ohne Kontofilter vor (ledger-ea70s).
    /// Purpose: Manual entries must not land in the bank-import account.
    setQuickAddAccount: YnabAccountId -> Async<YnabResult<unit>>
}

// ============================================
// Rules API
// ============================================

/// API contract for categorization rules management.
/// Purpose: CRUD operations for rules engine and pattern testing.
type RulesApi = {
    /// Retrieves all rules ordered by priority.
    /// Returns: Complete list (never fails - returns empty list if no rules).
    getAllRules: unit -> Async<Rule list>

    /// Fetches a single rule by ID.
    /// Returns: Rule or RulesError (RuleNotFound, DatabaseError).
    getRule: RuleId -> Async<RulesResult<Rule>>

    /// Creates a new categorization rule after validation.
    /// Purpose: Validates pattern compiles and category exists before persistence.
    /// Returns: Created rule or RulesError (ValidationFailed, InvalidPattern, CategoryNotFound, CategoryLookupFailed).
    createRule: NewRule -> Async<RulesResult<Rule>>

    /// Updates an existing rule.
    /// Purpose: Applies partial updates while maintaining rule priority order.
    /// Returns: Updated rule or RulesError (RuleNotFound, ValidationFailed, InvalidPattern, CategoryNotFound, CategoryLookupFailed).
    updateRule: RuleChange -> Async<RulesResult<Rule>>

    /// Deletes a rule permanently.
    /// Returns: Unit on success or RulesError (RuleNotFound, DatabaseError).
    deleteRule: RuleId -> Async<RulesResult<unit>>

    /// Reorders rules by updating their priorities.
    /// Purpose: Affects which rule matches first during categorization.
    /// Returns: Unit on success or RulesError (RuleNotFound for any missing ID).
    reorderRules: RuleId list -> Async<RulesResult<unit>>

    /// Legt eine gelöschte Regel an ihrer alten Stelle wieder an („Rückgängig“, categorization-n3sxw).
    /// Purpose: Die Regel kommt mit allen Feldern zurück, die übrigen rücken in einem Schritt nach.
    /// Returns: Alle Regeln in der neuen Reihenfolge oder RulesError (ValidationFailed, InvalidPattern, DatabaseError).
    restoreRule: RuleRestore -> Async<RulesResult<Rule list>>

    /// Tests if a pattern matches input text without persisting.
    /// Purpose: Allows users to validate regex before creating rule.
    /// Parameters: (pattern, patternType, targetField, testInput)
    /// Returns: True if pattern matches test input, false otherwise.
    testRule: string * PatternType * TargetField * string -> Async<RulesResult<bool>>

    /// Greift ein Muster auf eine Buchung mit diesem Payee und Memo (categorization-enp54)?
    /// Purpose: Das Urteil „Greift auf diese Buchung“ im Regel-Formular aus einer Buchung. Payee und Memo bleiben
    /// getrennt und werden je „Suchen in“ gelesen wie beim Import (`RulesEngine.classify`). Liest nur.
    /// Parameters: (pattern, patternType, targetField, payee, memo)
    /// Returns: True bei Treffer, false ohne; ein ungültiges Muster als RulesError.InvalidPattern.
    testRuleOnEntry: string * PatternType * TargetField * string * string -> Async<RulesResult<bool>>

    /// Die Kategorie, die die Regeln einer Buchung mit diesem Payee und Memo geben würden (ledger-hg5m5).
    /// Purpose: Das Urteil „passt schon“ für das Regel-Angebot nach einer Kategorie-Änderung, mit derselben Engine
    /// wie beim Import: die erste passende aktive Regel. Liest nur.
    /// Parameters: (payee, memo)
    /// Returns: Die Kategorie der Regel, ohne Payee oder ohne Treffer None.
    ruleCategoryFor: string * string -> Async<YnabCategoryId option>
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

// Note: Each API (SettingsApi, YnabApi, RulesApi, SyncApi) is registered
// as a separate Fable.Remoting endpoint. See Server/Api.fs for implementation.

// ============================================
// Ledger API (Kassenbuch)
// ============================================

/// API contract for the Kassenbuch (ledger).
/// Purpose: exposes the manual mirror trigger and the last run's status. The
/// freshness trigger (page open / foreground / after push, ADR 0014) is a follow-up;
/// this contract only carries the manual fallback.
type LedgerApi = {
    /// Runs the mirror YNAB -> Kassenbuch once, synchronously.
    /// Returns: what the run moved, or a human-readable failure message.
    mirrorYnabBudget: unit -> Async<Result<MirrorRunSummary, string>>

    /// The last mirror run's status (time, outcome, error text).
    /// Returns: None while no run has ever happened.
    /// This is the "Lauf-Status" the Kassenbuch page shows; there is deliberately
    /// no second `getMirrorStatus` endpoint beside it.
    getLastMirrorRun: unit -> Async<MirrorRunStatus option>

    // ============================================
    // Sichten (ledger-q5w9c)
    // ============================================

    /// The Kassenbuch's accounts plus the page's default selection.
    /// Purpose: fills the account picker; reads the state tables, never the log.
    /// Returns: all accounts (never fails — an empty book is an empty list).
    getLedgerAccounts: unit -> Async<LedgerAccountsView>

    /// The bookings of one account, newest first, deleted ones included.
    /// Purpose: the booking list and — summed in F#, never in SQL (ADR 0017) —
    /// the account balance. Superseded by `getLedgerEntriesPage` for the page (paged,
    /// all-accounts-capable) view; kept until nothing calls it anymore (ledger-b1xwe).
    /// Parameters: the Kassenbuch account id.
    getLedgerEntriesForAccount: Guid -> Async<LedgerEntryView list>

    /// One page of the booking list: one account or — `AccountId = None` — every
    /// account, newest first. Purpose: the seitenweise Kassenbuch-Liste (ledger-b1xwe).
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

    /// The month sums (Monatssummen, ledger-rd7gb) of one account or — `AccountId = None` — every account: inflows and
    /// outflows of one calendar month by booking date, gross per booking or split line, without transfers between own
    /// accounts and without deleted bookings. Independent of the list filters. Summed in F# (ADR 0017).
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

    /// Sets the review mark (Geprüft / Ungeprüft) of one booking in BB, then writes it
    /// back to YNAB. The ledger event comes first, the YNAB call second; a failed
    /// write-back leaves the mark set in BB and is reported in the outcome.
    /// Returns: the previous state (for undo), whether anything changed, and the
    /// write-back result; Error when the booking is unknown or deleted in YNAB.
    setReviewMark: Guid -> ReviewMarkTarget -> Async<Result<ReviewMarkOutcome, string>>

    /// Restores a previous review mark state (undo). Never writes from or to Reconciled.
    restoreReviewMark: Guid -> ReviewMarkState -> Async<Result<ReviewMarkOutcome, string>>

    /// Sends the booking's current review mark to YNAB again ("Erneut senden"). Does
    /// nothing (ReviewMarkNotSent) without an open write-back failure.
    retryReviewMarkWriteBack: Guid -> Async<Result<ReviewMarkWriteBack, string>>

    // ============================================
    // Kategorie ändern (ledger-k2rbn, ADR 0055)
    // ============================================

    /// Sets the category of one booking in BB (None = without category), then writes it
    /// back to YNAB. The ledger event (EntryRecategorized) comes first, the YNAB call
    /// second; a failed write-back leaves the category set in BB and is reported in the
    /// outcome. Returns the previous category (for undo and the budget card), whether
    /// anything changed and the write-back result. Error when the booking is unknown or
    /// deleted in YNAB, a transfer without category, a split booking, or the category is
    /// unknown. Undo is this call with the previous category.
    setEntryCategory: Guid -> YnabCategoryId option -> Async<Result<CategoryChangeOutcome, string>>

    /// Makes one booking a transfer to another open budget account, or changes its target
    /// (ledger-qvjvs). The ledger event comes first, then the YNAB PUT with the target's
    /// transfer payee and without category; YNAB creates the counterpart. Same outcome and
    /// write-back failure state as setEntryCategory; `PreviousTransferAccountId` names the
    /// previous target for undo. Error without event and without YNAB call for an unknown
    /// booking, a booking deleted in YNAB, a split, a booking not linked to YNAB, the own
    /// account or an account that is not an open budget account. Choosing a category on such
    /// a transfer goes through setEntryCategory and turns it back into a normal booking.
    setEntryTransfer: Guid -> YnabAccountId -> Async<Result<CategoryChangeOutcome, string>>

    /// Sets the split lines of one booking in BB, then writes them back to YNAB
    /// (ledger-kxme4, ADR 0058). Two or more lines split the booking or replace its lines;
    /// exactly one line (a category line or an uncategorized line for the full amount)
    /// removes the split, the booking then carries that category. Error without event and
    /// without YNAB call when the list is empty, a single transfer line, the sum differs
    /// from the booking amount, a category is unknown, the booking is deleted in YNAB, not
    /// linked, a transfer between budget accounts, on a tracking account, reconciled, or
    /// an already split booking whose import_id is not BB-own (`BB:` or `ING:`,
    /// `isBbOwnImportId`; changing and removing it is blocked, splitting it is allowed). Same outcome type, write-back
    /// failure state and "Erneut senden" (retryCategorizationWriteBack) as setEntryCategory.
    setEntrySplits: Guid -> TransactionSplit list -> Async<Result<CategoryChangeOutcome, string>>

    /// Die Kontenwahl (ledger-a7k4t, ADR 0111 Punkt 11): die offenen gespiegelten Konten aus
    /// `ledger_accounts` in der Folge von YNABs Kontenliste beim letzten Spiegel-Lauf, mit dem Stand aus dem
    /// Kassenbuch, ohne YNAB-Aufruf. Jedes gilt als
    /// Budget-Konto (`OnBudget` wahr). Übertragsziele, „Neue Buchung“ und die ING-Kontenauswahl lesen sie.
    getBudgetAccounts: unit -> Async<Result<YnabAccount list, string>>

    /// One booking as the Kassenbuch shows it (ledger-pafkp), None for an unknown id. The client
    /// reloads a booking with it after a failed split write-back, to learn whether a re-creation
    /// in YNAB is pending.
    getLedgerEntry: Guid -> Async<LedgerEntryView option>

    /// Die Warteschlange des Durchgehens (ledger-v6s7c): alle ungeprüften, nicht in YNAB gelöschten
    /// Buchungen über alle Konten, dieselbe Menge wie `NeedsReviewCount` ohne Konto. Geordnet nach
    /// `reviewQueueOrder`: wartende zuerst, dann Buchungsdatum absteigend, dann EntryId. Liest das
    /// Kassenbuch; für die Sperre auf Tracking-Konten fragt der Server wie bei `getLedgerEntriesPage`
    /// die YNAB-Konten ab (fünf Minuten zwischengespeichert), ohne Token oder Antwort bleibt es bei
    /// den lokalen Sperren.
    getReviewQueue: unit -> Async<LedgerEntryView list>

    /// Die Buchungen einer Kategorie in einem Monat, für das Kategorie-Detail im Budget
    /// (budgeting-m1bce, Customer/Supplier ledger an budgeting). Über alle Konten, neueste zuerst,
    /// ohne in YNAB gelöschte; bei Splits nur der Anteil dieser Kategorie. Liest nur das Kassenbuch,
    /// keine YNAB-Anfrage. Error nennt eine ungültige Anfrage.
    getCategoryMonthEntries: CategoryMonthQuery -> Async<Result<CategoryMonthEntry list, string>>

    /// Sends the booking's current category to YNAB again ("Erneut senden"). Does nothing
    /// (CategoryNotSent) without an open write-back failure.
    retryCategorizationWriteBack: Guid -> Async<Result<CategoryWriteBack, string>>
    /// "Erneut senden" am Hinweis "Noch nicht in YNAB" (ledger-cks06): pusht die eine
    /// nicht verknüpfte Buchung sofort. Eine unbekannte, gelöschte oder schon verknüpfte
    /// Buchung wird abgelehnt, ohne Push.
    retryPushToYnab: Guid -> Async<Result<PushToYnabWriteBack, string>>

    /// Die Buchungen, die nicht in YNAB sind (ledger-s1weh), über alle Konten: nicht verknüpft und nicht in
    /// YNAB gelöscht. Erst die mit offenem Push-Fehlschlag (neuester zuerst), dann die ohne bekannten Ausgang
    /// (nach Buchungsdatum, neueste zuerst). Liest nur die Zustandstabelle des Kassenbuchs.
    getEntriesNotInYnab: unit -> Async<EntryNotInYnab list>

    /// "Neue Buchung" im Kassenbuch (ledger-at63w): erfasst eine Buchung auf einem offenen
    /// Budget-Konto ohne Import, Kassenbuch zuerst, dann der Push (ADR 0021). Ein Konto als Ziel
    /// bucht einen Übertrag. Error ohne Ereignis und ohne Push bei ungültiger Eingabe, dem
    /// Import-Konto, einem geschlossenen oder unbekannten Konto oder Ziel. Ein gescheiterter Push
    /// ist kein Error: die Buchung steht, `PushFailure` nennt den Grund.
    addLedgerBooking: LedgerBookingRequest -> Async<Result<LedgerBookingCreated, string>>

    /// "Rückgängig" nach dem Erfassen (ledger-at63w): löscht die Buchung in YNAB, danach gilt
    /// sie im Kassenbuch als gelöscht. Nur für eine in BB erfasste, mit YNAB verknüpfte Buchung.
    discardCapturedBooking: Guid -> Async<Result<unit, string>>

    /// "Buchung löschen" im Buchungs-Detail (ledger-z6sya, ADR 0092): löscht die Buchung zuerst in
    /// YNAB, danach gilt sie im Kassenbuch als gelöscht. Abgelehnt ohne Aufruf bei abgeglichenen,
    /// schon gelöschten und nicht mit YNAB verknüpften Buchungen.
    deleteEntry: Guid -> Async<Result<unit, string>>

    /// "Rückgängig" nach "Buchung löschen" (ledger-z6sya, ADR 0092 Punkt 2): legt die Buchung in
    /// YNAB mit dem Stand vor dem Löschen neu an, danach ist sie im Kassenbuch nicht mehr gelöscht.
    restoreDeletedEntry: Guid -> Async<Result<unit, string>>

    /// „Ist neu“ für eine wartende Buchung (ledger-r7h2w, ADR 0093 Punkt 4): sie wartet nicht mehr und
    /// geht sofort nach YNAB. Ok nennt Erfolg oder den Grund des gescheiterten Pushs, Error eine
    /// abgelehnte Buchung (unbekannt, wartet nicht, schon verworfen, schon in YNAB).
    confirmEntryIsNew: Guid -> Async<Result<PushToYnabWriteBack, string>>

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
    /// hit query minus exclusions), writes one ledger event per changed booking and sends
    /// ONE bulk PATCH to YNAB for all of them. Returns the changed bookings with their
    /// previous state (for the shared undo), the number of unchanged ones and the number
    /// that could not be written (deleted in YNAB, not linked).
    setReviewMarkBatch: ReviewMarkBatchSelection -> Async<Result<ReviewMarkBatchOutcome, string>>

    /// One undo for a whole batch: restores each booking's previous state (one event per
    /// booking, one bulk PATCH). Never writes from or to Reconciled.
    restoreReviewMarkBatch: ReviewMarkRestoreItem list -> Async<Result<ReviewMarkBatchOutcome, string>>

    /// Sets one category (or none) for a whole selection (ledger-w29y6): the server resolves
    /// the selection like setReviewMarkBatch, writes one EntryRecategorized per changed
    /// booking and sends ONE bulk PATCH to YNAB. Bookings that cannot change category (deleted,
    /// split, transfer) and bookings already in the target category are skipped with a
    /// reason. An unknown target category rejects the whole command. The answer names the
    /// previous category per changed booking, which the client uses for the shared undo.
    setEntryCategoryBatch: ReviewMarkBatchSelection -> YnabCategoryId option -> Async<Result<CategoryBatchOutcome, string>>

    // ============================================
    // Lena fragen (ledger-xfjcp, ADR 0056)
    // ============================================

    /// Assigns the YNAB flag that Roman named "Lena" (colour from the settings) to one booking,
    /// or withdraws it, in BB first, then writes it back to YNAB (only `flag_color`). Returns
    /// the previous flag (for undo), whether anything changed and the write-back result. Error
    /// when the booking is unknown or deleted in YNAB, or the colour setting is missing.
    setLenaFlag: Guid -> LenaFlagTarget -> Async<Result<FlagOutcome, string>>

    /// Restores a previous flag (undo): colour and name of the state before.
    restoreFlag: Guid -> FlagState -> Async<Result<FlagOutcome, string>>

    /// Sends the booking's current flag to YNAB again ("Erneut senden"). Does nothing
    /// (FlagNotSent) without an open flag write-back failure.
    retryFlagWriteBack: Guid -> Async<Result<FlagWriteBack, string>>

    // ============================================
    // Memo bearbeiten (ledger-fa1fp, ADR 0062)
    // ============================================

    /// Sets, changes or clears the memo of one booking (also the undo: the same command with the
    /// old memo), in BB first, then writes it back to YNAB (only `memo`). The text is trimmed,
    /// empty means no memo, longer than YNAB's limit is rejected. Returns the previous memo (for
    /// undo), whether anything changed and the write-back result. Error when the booking is
    /// unknown or deleted in YNAB, or the text is too long.
    setEntryMemo: Guid -> string -> Async<Result<MemoOutcome, string>>

    /// Sends the booking's current memo to YNAB again ("Erneut senden"). Does nothing
    /// (MemoNotSent) without an open memo write-back failure.
    retryMemoWriteBack: Guid -> Async<Result<MemoWriteBack, string>>

    /// Changes the payee of one booking (ledger-fxt09; also the undo: the same command with the
    /// old payee), in BB first, then writes it back to YNAB (`payee_id` null and `payee_name`,
    /// YNAB finds or creates the payee). The text is trimmed; empty and longer than YNAB's limit
    /// (200) are rejected. Error without event and without YNAB call when the booking is unknown,
    /// deleted in YNAB, not linked to YNAB or a transfer. Same payee (trimmed, ignoring case):
    /// PayeeUnchanged. Reconciled bookings stay changeable. `None` removes the payee
    /// (ledger-pkrwd, sent as `payee_id` and `payee_name` null); an empty text stays an error.
    setEntryPayee: Guid -> string option -> Async<Result<PayeeOutcome, string>>

    /// Sends the booking's current payee to YNAB again ("Erneut senden"). Does nothing
    /// (PayeeNotSent) without an open payee write-back failure.
    retryPayeeWriteBack: Guid -> Async<Result<PayeeWriteBack, string>>

    /// Changes the amount of one unsplit booking (ledger-m7mye, ADR 0092; also the undo: the same
    /// command with the old amount), in BB first, then writes it back to YNAB (only `amount`, in
    /// milliunits). The request carries the amount without sign and the direction ("outflow" or
    /// "inflow"); empty, zero, negative, more than two decimals and an unknown direction are
    /// rejected with all reasons. Error without event and without YNAB call when the booking is
    /// unknown, deleted in YNAB, reconciled, not yet in YNAB, a transfer, split (use
    /// setEntrySplitsWithAmount) or its split is not yet in YNAB. Returns the previous amount
    /// (for undo), whether anything changed and the write-back result.
    setEntryAmount: Guid -> AmountChangeRequest -> Async<Result<AmountOutcome, string>>

    /// Sends the booking's current amount to YNAB again ("Erneut senden"); a split booking goes
    /// as a replacement (DELETE and POST). Does nothing (AmountNotSent) without an open amount
    /// write-back failure.
    retryAmountWriteBack: Guid -> Async<Result<AmountWriteBack, string>>

    /// The amount of a split booking together with its new split lines (ledger-m7mye, ADR 0092
    /// Punkt 3): like setEntrySplits, but the lines are checked against the new amount and both go
    /// to YNAB as one replacement (DELETE and POST, ADR 0058 Punkt 2). Same locks as
    /// setEntryAmount and setEntrySplits; same outcome type as setEntrySplits.
    setEntrySplitsWithAmount: Guid -> SplitsWithAmountRequest -> Async<Result<CategoryChangeOutcome, string>>

    /// Assigns (or withdraws) the Lena flag for a whole selection (ledger-y54gr): the server
    /// resolves the selection like setReviewMarkBatch, writes one EntryFlagChangedInBb per
    /// changed booking and sends ONE bulk PATCH with only `flag_color`. Bookings already in
    /// the target state (already Lena, or withdraw on a booking that is not Lena) are
    /// unchanged and skipped. Error when assigning without a valid colour setting.
    setLenaFlagBatch: ReviewMarkBatchSelection -> LenaFlagTarget -> Async<Result<FlagBatchOutcome, string>>

    /// One undo for a whole flag batch: restores colour and name of each booking's previous
    /// flag (one event per booking, one bulk PATCH).
    restoreFlagBatch: FlagRestoreItem list -> Async<Result<FlagBatchOutcome, string>>
}

// ============================================
// Budget (budgeting-k7wmd)
// ============================================

/// Die Budget-Seite (Context `budgeting`): liest den Monat live aus YNAB. Nur "Targets
/// anwenden" (`applyTargets`, `retryFailedTargets`), "Verschieben" (`moveMoney`) und "Zuweisen"
/// (`assignMoney`) schreiben, nach YNAB und in die Budget-Bewegungen.
type BudgetApi = {
    /// Holt den Rahmen der Seite: laufender Monat, Monatsfenster und Kategorie-Reihenfolge
    /// (ADR 0074). Error mit lesbarer Meldung bei fehlendem Token oder Budget und bei YNAB-Fehlern.
    getBudgetFrame: unit -> Async<Result<Shared.Budgeting.BudgetFrame, string>>

    /// Holt den Monat ("YYYY-MM-01") mit Zu verteilen und den Kategorien nach Gruppe. Ein ungültiger
    /// Monat wird an der Grenze abgelehnt. Error mit lesbarer Meldung bei fehlendem Token oder
    /// Budget und bei YNAB-Fehlern, auch 429 und "Monat nicht offen" (404).
    getBudgetMonth: string -> Async<Result<Shared.Budgeting.BudgetMonth, string>>

    /// Zieht den Monat ("YYYY-MM-01") mit YNAB nach (budgeting-ffjk9, ADR 0101 Punkt 6), aufgerufen nach dem
    /// sofortigen Lesen: beobachtet ihn, wenn sein Stand älter als 60 s oder veraltet ist, und liest Fenster und
    /// Platzierung nach, wenn sie älter als 5 min sind. Liefert den Monat nur, wenn sich etwas geändert hat. Ein
    /// ungültiger Monat wird an der Grenze abgelehnt; Error mit lesbarer Meldung bei fehlender Einrichtung und bei
    /// YNAB-Fehlern.
    syncBudgetMonth: string -> Async<Result<Shared.Budgeting.BudgetMonthSync, string>>

    /// Vorschau von "Targets anwenden" für den Monat ("YYYY-MM-01"): liest den Monat live, schreibt
    /// weder nach YNAB noch in die Datenbank. Ein vergangener Monat wird an der Grenze abgelehnt,
    /// ohne YNAB zu fragen.
    previewTargets: string -> Async<Result<Shared.Budgeting.TargetPreview, string>>

    /// "Übernehmen" (Monat wie bei `previewTargets`, ein vergangener wird abgelehnt): liest
    /// den Monat neu und vergleicht mit der übergebenen Vorschau. Weicht
    /// etwas ab, wird nichts geschrieben und die neue Vorschau kommt zurück. Sonst werden die
    /// Budget-Bewegungen festgehalten und die Zuweisungen nacheinander nach YNAB geschrieben.
    applyTargets: string -> Shared.Budgeting.TargetPreview -> Async<Result<Shared.Budgeting.ApplyResult, string>>

    /// "Fehlgeschlagene erneut senden" für eine Anwendung (Id aus dem `ApplyReport`).
    retryFailedTargets: string -> Async<Result<Shared.Budgeting.ApplyReport, string>>

    /// Geld verschieben oder zuweisen (budgeting-afd8h, ADR 0069) im Monat, den die Seite zeigt
    /// (`BudgetMonth.Month`, "YYYY-MM-01"): der Server liest den Monat frisch, hält die Bewegungen fest und
    /// schreibt nacheinander nach YNAB. Error heißt: Monat nicht lesbar oder Auftrag abgelehnt, nichts
    /// geschrieben. Einzige Ausnahme: Der Bericht ist nach dem Senden nicht lesbar, dann bleibt der
    /// Ausgang offen und die Bewegungen stehen im Protokoll. Fehlgeschlagene Zeilen stehen im Bericht und gehen über
    /// `retryFailedTargets` erneut hinaus.
    moveMoney: string -> Shared.Budgeting.MoveRequest -> Async<Result<Shared.Budgeting.ApplyReport, string>>

    /// Das Feld Zugewiesen (budgeting-c5w2n, ADR 0078): setzt das Zugewiesen einer Kategorie im Monat
    /// absolut. Steht YNAB schon auf dem Wert, hat der Bericht keine Zeilen. Error heißt wie bei
    /// `moveMoney`: nichts geschrieben, außer der Bericht ist nach dem Senden nicht lesbar. Eine fehlgeschlagene Zeile geht über `retryFailedTargets` erneut hinaus.
    assignMoney: string -> Shared.Budgeting.AssignRequest -> Async<Result<Shared.Budgeting.ApplyReport, string>>

    /// Ausgleichen (budgeting-q8m4z, ADR 0104): mehrere Kategorien gegen Zu verteilen in einem Befehl, im Monat
    /// ("YYYY-MM-01"). Ein frisches Lesen, eine Entscheidung, eine `ApplicationId`; die Zeilen gehen einzeln nach
    /// YNAB. Error wie bei `moveMoney`: nichts geschrieben, außer der Bericht ist nach dem Senden nicht lesbar.
    /// Fehlgeschlagene Zeilen gehen über `retryFailedTargets` erneut hinaus.
    assignMany: string -> Shared.Budgeting.AssignManyRequest -> Async<Result<Shared.Budgeting.ApplyReport, string>>

    /// Target pausieren oder die Pause aufheben (budgeting-t6p8z, ADR 0073, ADR 0079) im Monat
    /// ("YYYY-MM-01"). Schreibt nur in BB, nichts nach YNAB. Unter der Sperre je Monat: liest den Monat
    /// frisch aus YNAB und prüft, dass er nicht vergangen ist, die Kategorie im Monat sichtbar ist und ein
    /// Target hat. Doppeltes Pausieren oder Aufheben schreibt nichts.
    /// Ok trägt die Pause der Kategorie danach, Error eine lesbare Meldung, dann ist nichts geschrieben.
    setTargetPause: string -> Shared.Budgeting.TargetPauseRequest -> Async<Result<Shared.Budgeting.PauseSource option, string>>

    /// Target ändern oder entfernen (budgeting-k8wq3, ADR 0080, budgeting-eh8xe) im Monat ("YYYY-MM-01"), nur
    /// im laufenden. Unter der Sperre je Kategorie: weicht das gezeigte Target von BBs Stand ab, wird abgelehnt.
    /// Sonst ein `TargetSet` oder `TargetRemoved`, danach geht das Goal nach YNAB (budgeting-e2z7v); ein Fehlschlag
    /// dort ändert die Antwort nicht, er steht am Target ("Nicht in YNAB", `BudgetCategory.TargetInYnab`). Eine
    /// Wiederholung mit derselben Befehls-Id antwortet wie beim ersten Mal und sendet nichts. Error mit konkreter
    /// Meldung.
    changeCategoryTarget: string -> Shared.Budgeting.TargetChangeRequest -> Async<Result<Shared.Budgeting.TargetChangeResult, string>>

    /// "Erneut senden" am Target (budgeting-e2z7v): schickt die offene Target-Entscheidung der Kategorie noch einmal
    /// nach YNAB. Ok: in YNAB. Error: der Grund, warum sie weiter nicht in YNAB ist.
    retryTargetToYnab: System.Guid -> Async<Result<unit, string>>

    /// Der einmalige Lauf "Targets nach YNAB schreiben" (budgeting-e2z7v): bringt alle BB-Targets nach YNAB, bricht bei
    /// 429 ab. Ändert BBs Targets nicht. Error: YNAB oder BBs Targets nicht lesbar, nichts gesendet.
    writeAllTargetsToYnab: unit -> Async<Result<Shared.Budgeting.TargetsToYnabReport, string>>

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
    /// Kalender. Die sichtbaren Kategorien mit Target aus YNAB, je Kategorie die Ausgaben der 12 vollen
    /// Monate davor aus dem Kassenbuch und die letzte in BB geschriebene Target-Änderung, dazu der heutige
    /// Tag. Eingeordnet wird im Client (`targetCheckGroups`). Schreibt nichts. Error mit lesbarer Meldung bei
    /// fehlender Einrichtung, YNAB-Fehlern und Lesefehlern der Datenbank.
    getTargetCheck: unit -> Async<Result<Shared.Budgeting.TargetCheckData, string>>

    /// Der Report „Einnahmen und Ausgaben“ (budgeting-t5ke3) für den Zeitraum vom ersten bis zum letzten Monat
    /// ("YYYY-MM-01", aufsteigend, höchstens 120 Monate): je Monat Einnahmen je Payee und Ausgaben je Kategorie nach
    /// Gruppe aus dem Kassenbuch, Summen, Netto, Durchschnitt über die vergangenen Monate und Ausreißer. Der laufende Monat
    /// ist der des Berliner Kalendertags. Liest nur die Datenbank, kein YNAB. Ein ungültiger Zeitraum: Error mit allen
    /// Gründen.
    getIncomeExpenseReport: Shared.Budgeting.IncomeExpenseQuery -> Async<Result<Shared.Budgeting.IncomeExpenseReport, string>>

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
}

/// Kategorien verwalten (budgeting-pscgb, ADR 0088 Punkt 1): die Seite Kategorien unter Budget. Anlegen,
/// Umbenennen, Gruppe wechseln und Gruppen anlegen oder umbenennen gehen nach YNAB, danach zieht der
/// Kategorie-Spiegel die Liste nach. Kein eigenes Ereignis. Ein Fehler aus YNAB kommt als Meldung zurück,
/// dann ist nichts geändert.
type CategoryApi = {
    /// Die Gruppen mit ihren Kategorien, live aus YNAB. Error mit lesbarer Meldung bei fehlender
    /// Einrichtung und bei YNAB-Fehlern.
    getCategoryGroups: unit -> Async<Result<Shared.Budgeting.ManagedCategoryGroup list, string>>

    /// Kategorie anlegen oder bearbeiten. Ok trägt die Id der Kategorie. Error nennt alle Gründe
    /// (leerer Name, Name schon in der Gruppe, unbekannte Gruppe oder Kategorie) oder den YNAB-Fehler.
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
