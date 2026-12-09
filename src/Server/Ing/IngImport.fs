/// ING-Abruf mit Buchen je Konto (banking-import-pf5n2, ADR 0102 Punkte 4, 6 und 7): je Importkonto ein Aufruf von
/// `POST /v1/statements` über den FinTS-Dienst, also ein Anmeldeversuch; die CAMT-Teile gehen auf einmal durch
/// `Camt052.readParts`, die Schlüssel bildet `IngImportKey`, der Stichtag fällt danach, gebucht wird über
/// `BankImport.bookFetchedWithBalance` wie bei Comdirect, mit dem ING-Schema und dem Ziel des Kontos. Den Saldo holt
/// der Dienst im selben Dialog (ADR 0114); nach gelungenem Buchen wird er der Bankstand des Kassenbuch-Kontos.
///
/// Seit banking-import-t7adz (ADR 0103) ist `runIngFetchWith` der ING-Teil des Abruflaufs: „Abrufen“ und der
/// automatische Abruf rufen ihn über `ingFetchPortWith` vor Comdirect, während sie `ImportPorts.Gate` halten.
module Server.Ing.IngImport

open System
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Server.BankPort
open Server.BankImport
open Server.Ing.FintsSidecarClient
open Server.Ing.IngSettings

// ============================================
// Abruffenster und Stichtag (rein)
// ============================================

/// Abruffenster in Tagen (ADR 0102 Punkt 7): Girokonto höchstens 89, Extra-Konto höchstens 365. Unabhängig von
/// `DaysToFetch` der Comdirect.
let windowDaysOf (kind: IngAccountKind) : int =
    match kind with
    | IngGiro -> 89
    | IngExtra -> 365

/// Von und Bis der Anfrage an den Dienst: heute minus Fenster bis heute, als Berliner Kalendertage.
let fetchWindowOf (today: DateTime) (kind: IngAccountKind) : DateTime * DateTime =
    today.Date.AddDays(float -(windowDaysOf kind)), today.Date

/// Teilt am Stichtag: Umsätze ab dem Stichtag bleiben, ältere werden nur gezählt. Rein.
let fromStartDate (startDate: DateTime) (transactions: BankTransaction list) : BankTransaction list * int =
    let kept, before = transactions |> List.partition (fun tx -> tx.BookingDate.Date >= startDate.Date)
    kept, before.Length

// ============================================
// Bei der ING geändert? (rein, ADR 0102 Punkt 4, banking-import-qyasr)
// ============================================

/// Die Kalendertage, die das Netz prüft, beide Enden eingeschlossen.
type CheckDays = { From: DateTime; To: DateTime }

/// Der Prüfbereich eines Kontos: ab `max(Stichtag, ältester Tag des Fensters + 1)` bis heute. Der älteste Tag fällt
/// heraus, weil die ING ihn nur zum Teil liefern kann (Teilabschnitt bei 3010).
let checkDaysOf (today: DateTime) (account: IngImportAccount) : CheckDays =
    let oldest, _ = fetchWindowOf today account.Kind
    { From = max account.StartDate.Date (oldest.AddDays 1.0); To = today.Date }

/// Betrag deutsch geschrieben (`Server.MoneyFormatting`, ohne Kulturdaten), Euro als Zeichen: „-1.234,50 €“.
let private formatAmount (money: Money) : string =
    let currency = if money.Currency = "EUR" then "€" else money.Currency
    $"{Server.MoneyFormatting.germanAmount money.Amount} {currency}"

/// Der Grund einer wartenden Buchung, deren Tag und Betrag eine verschwundene ING-Buchung hat.
let changedAtIngReason (vanished: Ledger.Persistence.IngBookedEntry) : string =
    let day = vanished.BookingDate.ToString("dd.MM.yyyy", Globalization.CultureInfo.InvariantCulture)
    let payee = vanished.Payee |> Option.defaultValue "ohne Payee"
    $"Bei der ING geändert? Die ING liefert die Buchung vom {day} über {formatAmount vanished.Amount} ({payee}) nicht mehr, diese hier hat denselben Tag und Betrag."

/// Das Netz „Bei der ING geändert?“ (ADR 0102 Punkt 4). Verschwunden ist eine gebuchte ING-Buchung im Prüfbereich,
/// deren Schlüssel im Abruf fehlt; gezählt werden alle, auch gelöschte, verworfene und wartende. `VanishedKeys` ist
/// damit der Bestand im Prüfbereich je Lauf: ein Schlüssel zählt in jedem Lauf wieder, bis sein Tag den Prüfbereich
/// verlässt, nicht nur in dem Lauf, in dem er verschwand. Jede verschwundene
/// außer einer in YNAB zusammengelegten paart sich mit höchstens einer neuen Buchung gleichen Buchungstags und Betrags,
/// beide Seiten in fester Reihenfolge (Buchungstag, dann Schlüssel). Die neue wartet mit der alten als Treffer. Tag und
/// Betrag der alten kommen aus `EntryImportedFromIng`. Rein.
let changedAtIng
    (checkDays: CheckDays)
    (booked: Ledger.Persistence.IngBookedEntry list)
    (fetchedKeys: Set<string>)
    (fresh: SyncTransaction list)
    : LedgerCheck =
    let inRange (day: DateTime) = day.Date >= checkDays.From.Date && day.Date <= checkDays.To.Date
    let vanished =
        booked
        |> List.filter (fun b -> inRange b.BookingDate && not (fetchedKeys.Contains b.ImportId))
        |> List.sortBy (fun b -> b.BookingDate.Date, b.ImportId)
    let keyOf (tx: SyncTransaction) = let (TransactionId key) = tx.Transaction.Id in key
    let candidates = fresh |> List.sortBy (fun tx -> tx.Transaction.BookingDate.Date, keyOf tx)
    let sameDayAndAmount (old: Ledger.Persistence.IngBookedEntry) (tx: SyncTransaction) =
        tx.Transaction.BookingDate.Date = old.BookingDate.Date && tx.Transaction.Amount = old.Amount
    let holds =
        vanished
        |> List.filter (fun old -> not old.MergedInYnab)
        |> List.fold
            (fun (holds: Map<TransactionId, EntryHeldAsPossibleDuplicatePayload>) old ->
                match candidates |> List.tryFind (fun tx -> sameDayAndAmount old tx && not (holds.ContainsKey tx.Transaction.Id)) with
                | Some tx ->
                    holds.Add(
                        tx.Transaction.Id,
                        { Reason = changedAtIngReason old
                          MatchYnabTransactionId = old.YnabTransactionId |> Option.defaultValue ""
                          MatchEntryId = Some old.EntryId
                          Match = { Date = old.BookingDate; Amount = old.Amount; Payee = old.Payee; CategoryName = None } })
                | None -> holds)
            Map.empty
    { Holds = holds; VanishedKeys = vanished.Length }

/// Name der Kontoart für Logzeilen, ohne IBAN.
let kindName (kind: IngAccountKind) =
    match kind with
    | IngGiro -> "Girokonto"
    | IngExtra -> "Extra-Konto"

// ============================================
// Importschema der ING
// ============================================

/// Das Schema der ING (ADR 0102 Punkt 4 und 7): Die `TransactionId` ist schon der Schlüssel (`ING:` plus 28 Hex) und
/// damit die `import_id`. Die ING liefert keine Referenz, also kein Abgleich übers Memo. Das Memo an YNAB ist der
/// Verwendungszweck ohne `, Ref:`, auf die YNAB-Grenze gekürzt (`MemoFormatting.truncateMemo`); es gehört nicht zum
/// Schlüssel.
let ingScheme : ImportScheme = {
    ImportIdOf = fun (TransactionId key) -> key
    MemoOf = fun tx -> Server.MemoFormatting.truncateMemo tx.Memo
    ReferenceOf = fun _ -> None
    OriginOf = fun _ -> FromIng
}

// ============================================
// Ports und Ergebnis
// ============================================

/// Was der ING-Abruf braucht: die Ports des Abrufs mit Buchen (Gate, Regeln, Buchen, Uhr, Berliner Tag), die Ports
/// der ING-Einstellungen (Zugangsdaten, Sperre, Dienst, Anmelde-Gate, Log) und das Ziel je Importkonto.
type IngImportPorts = {
    Import: ImportPorts
    Settings: IngSettingsPorts
    /// Das Ziel eines Importkontos: seine YNAB-Buchungen und, danach gefragt, Kassenbuch-Konto, YNAB-Konto und Push.
    TargetOf: IngImportAccount -> ImportTarget
    /// Die ING-Buchungen eines Kassenbuch-Kontos im Prüfbereich, wie importiert (live
    /// `Ledger.Persistence.loadIngBookedEntries`). Je Konto und Lauf ein Aufruf.
    BookedOf: LedgerAccountId -> CheckDays -> Async<Ledger.Persistence.IngBookedEntry list>
}

/// Warum ein Konto im Lauf scheiterte. Die Meldung für die Seite bildet `ingAccountFailureText`.
type IngAccountFailure =
    /// Die ING hat die Anmeldung abgelehnt, die Sperre ist gesetzt.
    | Rejected of IngLoginBlock
    /// Keine Antwort der ING (`bank-timeout`): ob die Anmeldung ankam, ist unklar.
    | NoAnswer
    /// Ein anderer Fehler des Dienstes.
    | ServiceFailed of SidecarError
    /// Der Kontoauszug ließ sich nicht lesen.
    | Unreadable of Camt052.CamtReadError
    /// Abgerufen, aber nicht gebucht (Regeln, YNAB, Ziel oder Kassenbuch-Schreiben).
    | NotBooked of FetchFailure
    /// Eine Ausnahme beendete den Abruf des Kontos, nur ihr Typname.
    | Aborted of typeName: string

/// Der feste Satz zu einem gescheiterten Konto. Beim Kassenbuch-Schreiben nur die Anzahl: der Grund steht im
/// Server-Log, er könnte Inhalte der Buchungen zitieren.
let ingAccountFailureText (failure: IngAccountFailure) : string =
    match failure with
    | Rejected block -> ingLoginRejectedText block
    | NoAnswer -> sidecarErrorText IngTimeout
    | ServiceFailed error -> sidecarErrorText error
    | Unreadable error -> Camt052.describeError error
    | NotBooked (BookingFailed (count, _)) ->
        let entries = if count = 1 then "1 Buchung" else $"{count} Buchungen"
        $"Kassenbuch-Schreiben für {entries} gescheitert, Grund im Server-Log."
    | NotBooked failure -> fst (describeFailure failure)
    | Aborted typeName -> $"Abruf abgebrochen ({typeName})"

/// Das Ergebnis eines Kontos in einem Lauf.
type IngAccountOutcome =
    | IngAccountBooked of FetchCounts
    | IngAccountFailed of IngAccountFailure
    /// Nicht angefragt, weil ein früheres Konto im selben Lauf abgelehnt wurde oder unklar blieb, ob seine Anmeldung
    /// ankam.
    | IngAccountNotAsked

/// Das Ergebnis eines Laufs über alle Importkonten.
type IngFetchRun =
    /// Kein Dienst, keine Zugangsdaten oder keine Importkonten: kein Aufruf.
    | IngFetchNotConfigured of message: string
    /// Das `IngLoginGate` war besetzt, ein anderer Anmeldeversuch für denselben Zugang lief (Verbindungstest): kein
    /// Aufruf.
    | IngFetchBusy
    /// Eine Sperre nach Anmeldeablehnung verhindert den Aufruf. Die Meldung kommt aus `ingLoginRejectedText`.
    | IngFetchBlocked of IngLoginBlock
    /// Eine Ausnahme außerhalb eines Kontos (Einstellungen lesen, Sperre aufheben): fester Satz, Grund im Server-Log.
    | IngFetchFailed of message: string
    /// Je Importkonto sein Ergebnis, in der Reihenfolge der Einstellungen.
    | IngFetchRan of (IngImportAccount * IngAccountOutcome) list

let ingNotConfiguredText = "ING-Zugangsdaten oder Importkonten fehlen."

/// Fester Satz, wenn ein anderer Anmeldeversuch (Verbindungstest) lief und die ING in diesem Lauf nicht gefragt wurde.
let ingBusyText = "Ein Verbindungstest zur ING lief gerade, die ING wurde in diesem Abruf nicht gefragt."

/// Fester Satz, wenn der Lauf außerhalb eines Kontos an einer Ausnahme scheitert.
let ingFetchFailedText = "Der ING-Abruf ist abgebrochen. Der Grund steht im Server-Log."

// ============================================
// Abruf eines Kontos
// ============================================

/// Warum der Abruf eines Kontos scheiterte, bevor gebucht wurde.
type IngFetchError =
    | SidecarFailed of SidecarError
    | StatementsUnreadable of Camt052.CamtReadError

/// Was der Abruf eines Kontos liefert: die Buchungen ab dem Stichtag, die Zahl der älteren und der Saldo (ADR 0114).
type IngFetched = {
    Transactions: BankTransaction list
    BeforeStartDate: int
    Balance: IngBalanceAnswer
}

/// Der Satz fürs Log, wenn die Antwort keinen Saldo trägt (HKSAL nicht angeboten, abgelehnt oder ohne Antwort).
let ingBalanceMissingDetail = "die ING lieferte keinen Saldo"

/// Der Satz fürs Log, wenn die Antwort einen Saldo trägt, der sich nicht lesen lässt.
let ingBalanceUnreadableDetail = "Saldo der ING nicht lesbar"

/// Der Saldo für `BankImport.bookFetchedWithBalance`: der Betrag oder das Log-Detail, warum er fehlt. Rein.
let balanceOfAnswer (answer: IngBalanceAnswer) : Result<Money, string> =
    match answer with
    | IngBalanceOf balance -> Ok balance
    | IngNoBalance -> Error ingBalanceMissingDetail
    | IngBalanceUnreadable -> Error ingBalanceUnreadableDetail

/// Holt die Umsätze und den Saldo eines Importkontos über den Dienst: ein Aufruf, ein Anmeldeversuch. Alle Teile gehen
/// auf einmal durch `readParts` und `bankTransactionsOf` (die laufende Nummer gilt je Abruf eines Kontos), erst danach
/// fällt der Stichtag.
let fetchIngWith
    (endpoint: SidecarEndpoint)
    (userId: string)
    (pin: string)
    (today: DateTime)
    (account: IngImportAccount)
    : Async<Result<IngFetched, IngFetchError>> =
    async {
        let fromDay, toDay = fetchWindowOf today account.Kind
        match! fetchStatementsWith endpoint userId pin account.Iban fromDay toDay with
        | Error error -> return Error (SidecarFailed error)
        | Ok statements ->
            match Camt052.readParts statements.Documents with
            | Error error -> return Error (StatementsUnreadable error)
            | Ok entries ->
                let transactions, beforeStartDate =
                    fromStartDate account.StartDate (IngImportKey.bankTransactionsOf entries)
                return
                    Ok { Transactions = transactions
                         BeforeStartDate = beforeStartDate
                         Balance = statements.Balance }
    }

/// Ob der Lauf nach einem Konto weitergeht. Leitlinie: BB schickt nie ein zweites Mal ein Passwort, das die ING
/// abgelehnt haben könnte (drei Fehlversuche sperren den Zugang).
type private Continuation =
    | Continue
    | StopRun

/// Nach einem Fehler des Dienstes geht der Lauf nur weiter, wenn der Fehler belegt, dass die Anmeldung gelang (Konto
/// oder Auftrag beurteilt) oder die ING gar nicht erreicht wurde. Alles andere ist unklar: kein weiteres Konto in
/// diesem Lauf, aber auch keine Sperre. Ohne Platzhalter, damit ein neuer Fehler eine Entscheidung verlangt.
let private continuationAfter (error: SidecarError) : Continuation =
    match error with
    | IngAccountNotFound
    | IngOrderRejected _
    | IngUnreachable -> Continue
    | LoginRejectedAtDialog _
    | IngTimeout
    | IngDialogFailed _
    | IngRequestInvalid _
    | IngProductIdMissing
    | SidecarUnreachable
    | IngResponseInvalid _ -> StopRun

/// Bucht die abgerufenen Umsätze eines Kontos und legt nach gelungenem Buchen den Saldo als Bankstand seines
/// Kassenbuch-Kontos ab (ADR 0114). Die Anmeldung ist gelungen, der Lauf geht in jedem Fall weiter.
let private bookAccount
    (ports: IngImportPorts)
    (account: IngImportAccount)
    (today: DateTime)
    (transactions: BankTransaction list)
    (balance: IngBalanceAnswer)
    : Async<IngAccountOutcome> =
    async {
        let log = ports.Settings.Log
        let name = kindName account.Kind
        let request = {
            // Das Buchen liest `AccountId` nicht, nur der Comdirect-Abruf (`comdirectFetch`) braucht es. Deshalb
            // steht hier keine IBAN: sie soll in keinem Log und keiner Meldung landen.
            AccountId = ""
            DaysToFetch = windowDaysOf account.Kind
            Now = ports.Import.Clock ()
            Today = today
        }
        let fetchedKeys = transactions |> List.map (fun tx -> let (TransactionId key) = tx.Id in key) |> Set.ofList
        let checkDays = checkDaysOf today account
        let checkLedger ledgerAccountId fresh = async {
            let! booked = ports.BookedOf ledgerAccountId checkDays
            let check = changedAtIng checkDays booked fetchedKeys fresh
            // Nur die Zahlen: Schlüssel, Payee und Betrag gehören nicht ins Log. Verschwunden ist der Bestand im
            // Prüfbereich, nicht nur die in diesem Lauf neu verschwundenen.
            log $"ING-Abruf {name}: {check.VanishedKeys} verschwundene Schlüssel, wartend als „Bei der ING geändert?“: {check.Holds.Count}"
            return check }
        try
            match!
                bookFetchedWithBalance
                    ports.Import ingScheme (ports.TargetOf account) checkLedger request (fun () -> true) (balanceOfAnswer balance) transactions
            with
            | Some (Ok counts) -> return IngAccountBooked counts
            | Some (Error failure) ->
                // Der Grund nur ins Server-Log, die Meldung trägt beim Kassenbuch-Schreiben nur die Anzahl.
                log $"ING-Abruf {name} gescheitert: {fst (describeFailure failure)}"
                return IngAccountFailed (NotBooked failure)
            | None ->
                // Unmöglich: das Buchen liefert `None` nur, wenn `beforeBooking` nein sagt, und hier sagt es immer
                // ja. Falls doch, scheitert das Konto sichtbar statt still.
                return IngAccountFailed (Aborted "ohne Ergebnis")
        with ex ->
            // Nur der Typ: der Text der Ausnahme könnte Bankdaten zitieren. Ein unlesbarer Import nennt dazu seine
            // Buchungs-Id (keine Bankdaten), sonst stoppte er das Konto in jedem Lauf ohne auffindbare Ursache.
            let typeName = ex.GetType().Name
            match ex with
            | Ledger.Persistence.IngImportUnreadable (entryId, version) ->
                log $"ING-Abruf {name} abgebrochen ({typeName}): EntryImportedFromIng der Buchung {entryId} (Schema-Version {version}) nicht lesbar"
            | _ -> log $"ING-Abruf {name} abgebrochen ({typeName})"
            return IngAccountFailed (Aborted typeName)
    }

/// Ruft ein Konto ab und bucht es in sein Ziel. Wirft nie.
let private fetchAndBookAccount
    (ports: IngImportPorts)
    (endpoint: SidecarEndpoint)
    (access: string)
    (userId: string)
    (pin: string)
    (account: IngImportAccount)
    : Async<IngAccountOutcome * Continuation> =
    async {
        let log = ports.Settings.Log
        let name = kindName account.Kind
        let! fetched = async {
            try
                let today = ports.Import.Today ()
                let! result = fetchIngWith endpoint userId pin today account
                return Ok (today, result)
            with ex ->
                return Error (ex.GetType().Name)
        }
        match fetched with
        | Error typeName ->
            // Vor einer lesbaren Antwort: ob die Anmeldung ankam, ist unklar.
            log $"ING-Abruf {name} abgebrochen ({typeName}), weitere Konten in diesem Lauf nicht angefragt"
            return IngAccountFailed (Aborted typeName), StopRun
        | Ok (_, Error (SidecarFailed (LoginRejectedAtDialog codes))) ->
            let! block = recordLoginRejectionWith ports.Settings access "/v1/statements" codes
            return IngAccountFailed (Rejected block), StopRun
        | Ok (_, Error (SidecarFailed IngTimeout)) ->
            log $"ING-Abruf {name}: keine Antwort der ING, weitere Konten in diesem Lauf nicht angefragt"
            return IngAccountFailed NoAnswer, StopRun
        | Ok (_, Error (SidecarFailed error)) ->
            sidecarErrorLogLine "/v1/statements" error |> Option.iter log
            let continuation = continuationAfter error
            if continuation = StopRun then
                log $"ING-Abruf {name}: unklar, ob die Anmeldung ankam, weitere Konten in diesem Lauf nicht angefragt"
            return IngAccountFailed (ServiceFailed error), continuation
        | Ok (_, Error (StatementsUnreadable error)) ->
            // Eine 200 mit Dokumenten: die Anmeldung ist gelungen.
            log $"ING-Abruf {name}: {Camt052.describeError error}"
            return IngAccountFailed (Unreadable error), Continue
        | Ok (today, Ok fetched) ->
            if fetched.BeforeStartDate > 0 then log $"ING-Abruf {name}: {fetched.BeforeStartDate} vor dem Stichtag"
            let! outcome = bookAccount ports account today fetched.Transactions fetched.Balance
            return outcome, Continue
    }

/// Geht die Importkonten der Reihe nach durch. Nach `StopRun` bleiben die übrigen `IngAccountNotAsked`.
let rec private fetchAccounts
    (fetchOne: IngImportAccount -> Async<IngAccountOutcome * Continuation>)
    (finished: (IngImportAccount * IngAccountOutcome) list)
    (remaining: IngImportAccount list)
    : Async<(IngImportAccount * IngAccountOutcome) list> =
    async {
        match remaining with
        | [] -> return List.rev finished
        | account :: rest ->
            match! fetchOne account with
            | outcome, Continue -> return! fetchAccounts fetchOne ((account, outcome) :: finished) rest
            | outcome, StopRun ->
                return List.rev ((account, outcome) :: finished) @ (rest |> List.map (fun a -> a, IngAccountNotAsked))
    }

/// Ein Lauf hinter dem `IngLoginGate`: Einstellungen und Sperre lesen, dann Konto für Konto.
let private attemptFetch (ports: IngImportPorts) (endpoint: SidecarEndpoint) (trigger: SyncTrigger) (access: string) : Async<IngFetchRun> =
    async {
        let settingsPorts = ports.Settings
        let! settings = loadIngSettings settingsPorts.Log settingsPorts.GetSetting
        match settings.UserId, settings.Pin, settings.Accounts with
        | Some userId, Some pin, (_ :: _ as accounts) ->
            // Dieselbe Regel wie der Verbindungstest: gespeichert (unlesbar heißt Passwort falsch) oder im Gate gemerkt.
            let! block = loginBlockBehindGateWith settingsPorts access
            match block, trigger with
            // Passwort falsch: nur „Zugangsdaten speichern“ hebt die Sperre auf, auch „Abrufen“ von Hand ruft nicht an.
            | Some ({ Kind = IngWrongPassword } as block), _ -> return IngFetchBlocked block
            // Jede andere Ablehnung: ohne Handlung von Roman kein Aufruf.
            | Some block, Scheduled -> return IngFetchBlocked block
            | block, _ ->
                // „Abrufen“ von Hand hebt eine Sperre ohne 9942 vor dem Aufruf auf.
                if block.IsSome then do! liftLoginBlockWith settingsPorts access
                let! outcomes = fetchAccounts (fetchAndBookAccount ports endpoint access userId pin) [] accounts
                return IngFetchRan outcomes
        | _ -> return IngFetchNotConfigured ingNotConfiguredText
    }

/// Ein ING-Abruf über alle Importkonten, der ING-Teil des Abruflaufs (ADR 0103). Der Aufrufer hält `ImportPorts.Gate`
/// (`BankImport.startSyncWith`, `BankImport.runAutoFetchWith`). Wirft nie.
/// - Ohne Dienst kein Aufruf.
/// - Hinter dem `IngLoginGate` des Zugangs: läuft schon ein Anmeldeversuch, kein Aufruf. Die Sperre wird erst dort
///   gelesen (`loginBlockBehindGateWith`, wie der Verbindungstest). Mit `Manual` hebt der Lauf eine Sperre ohne 9942
///   auf, mit `Scheduled` nie.
/// - Je Konto ein Aufruf. Nach einer Ablehnung setzt BB die Sperre und fragt kein weiteres Konto an, ebenso (ohne
///   Sperre), wenn unklar ist, ob eine Anmeldung ankam.
/// - Eine Ausnahme außerhalb eines Kontos ergibt `IngFetchFailed` mit festem Satz, Typ und Meldung stehen im
///   Server-Log. Das Anmelde-Gate wird in jedem Fall freigegeben.
let runIngFetchWith (ports: IngImportPorts) (trigger: SyncTrigger) : Async<IngFetchRun> =
    async {
        match ports.Settings.Sidecar with
        | None -> return IngFetchNotConfigured sidecarNotConfiguredText
        | Some endpoint ->
            try
                let! access = loginAccessWith ports.Settings.GetSetting
                return! ports.Settings.LoginGate.TryRun(access, IngFetchBusy, attemptFetch ports endpoint trigger access)
            with ex ->
                ports.Settings.Log $"ING-Abruf abgebrochen: {ex.GetType().Name}: {ex.Message}"
                return IngFetchFailed ingFetchFailedText
    }

// ============================================
// Anschluss an den Abruflauf (ADR 0103)
// ============================================

/// Ob die ING eingerichtet ist: FinTS-Dienst, Kennung, PIN und mindestens ein Importkonto. Ruft die ING nicht an. Lässt
/// sich das nicht lesen, gilt sie als eingerichtet; der Lauf meldet dann den festen Satz aus `runIngFetchWith`.
let ingIsSetUpWith (ports: IngSettingsPorts) : Async<bool> =
    async {
        match ports.Sidecar with
        | None -> return false
        | Some _ ->
            try
                let! settings = loadIngSettings ports.Log ports.GetSetting
                return settings.UserId.IsSome && settings.Pin.IsSome && not settings.Accounts.IsEmpty
            with ex ->
                ports.Log $"ING: Einrichtung nicht lesbar ({ex.GetType().Name}), der Abruf versucht es"
                return true
    }

/// Das Ergebnis eines ING-Laufs als Ergebnis einer Bank im Abruflauf. `Counts` ist die Summe der gebuchten Konten,
/// das Problem die festen Sätze der gescheiterten Konten (gleiche nur einmal). Nie Kennung, PIN oder IBAN. Rein.
let ingBankOutcomeOf (run: IngFetchRun) : BankOutcome =
    match run with
    | IngFetchNotConfigured _ -> BankSkipped NotSetUp
    | IngFetchBlocked block -> BankSkipped (LoginBlocked (ingLoginRejectedText block))
    | IngFetchBusy -> BankRan (emptyFetchCounts, Some ingBusyText)
    | IngFetchFailed message -> BankRan (emptyFetchCounts, Some message)
    | IngFetchRan outcomes ->
        let counts =
            outcomes
            |> List.fold
                (fun sum (_, outcome) ->
                    match outcome with
                    | IngAccountBooked counts -> addFetchCounts sum counts
                    | IngAccountFailed _
                    | IngAccountNotAsked -> sum)
                emptyFetchCounts
        let problems =
            outcomes
            |> List.choose (fun (_, outcome) ->
                match outcome with
                | IngAccountFailed failure -> Some (ingAccountFailureText failure)
                | IngAccountBooked _
                | IngAccountNotAsked -> None)
            |> List.distinct
        BankRan (counts, (if problems.IsEmpty then None else Some (String.concat " " problems)))

/// Die ING als Bank im Abruflauf (`BankImport.IngFetchPort`). Die Ports werden je Aufruf gebaut, weil der Dienst je
/// Aufruf aus der Umgebung kommt (`IngSettings.livePorts`).
let ingFetchPortWith (portsOf: unit -> IngImportPorts) : IngFetchPort = {
    IsSetUp = fun () -> ingIsSetUpWith (portsOf ()).Settings
    Run = fun trigger -> async {
        match (try Ok (portsOf ()) with ex -> Error ex) with
        | Error ex ->
            // Ohne Ports gibt es kein `Settings.Log`: die Ausnahme kommt aus `portsOf` selbst, deshalb direkt ins Server-Log.
            eprintfn "ING-Abruf abgebrochen: %s" (ex.GetType().Name)
            return BankRan (emptyFetchCounts, Some ingFetchFailedText)
        | Ok ports ->
            try
                let! run = runIngFetchWith ports trigger
                return ingBankOutcomeOf run
            with ex ->
                ports.Settings.Log $"ING-Abruf abgebrochen: {ex.GetType().Name}"
                return BankRan (emptyFetchCounts, Some ingFetchFailedText) }
}
