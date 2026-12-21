/// ING-Abruf mit Buchen je Konto (banking-import-pf5n2, ADR 0102 Punkte 4, 6 und 7): je Importkonto ein Aufruf von
/// `POST /v1/statements` über den FinTS-Dienst, also ein Anmeldeversuch; die CAMT-Teile gehen auf einmal durch
/// `Camt052.readParts`, die Schlüssel bildet `IngImportKey`, der Stichtag fällt danach, gebucht wird über
/// `BankImport.bookFetchedWithBalance` wie bei Comdirect, mit dem ING-Schema und dem Ziel des Kontos. Den Saldo holt
/// der Dienst im selben Dialog (ADR 0114); nach gelungenem Buchen wird er der Bankstand des Kassenbuch-Kontos.
///
/// Seit banking-import-t7adz (ADR 0103) ist `runIngFetchWith` der ING-Teil des Abruflaufs: „Abrufen“ und der
/// automatische Abruf rufen ihn über `ingFetchPortWith` vor Comdirect, während sie `ImportPorts.Gate` halten.
///
/// Seit banking-import-rrvwj (ADR 0117 Punkt 4) fragt der Lauf nach den Konten je gewähltem Depot (`ing_depots`)
/// `POST /v1/holdings`, liest das MT535 mit `Mt535.readParts` und gibt den Depotbestand per „Depotbestand beobachten“
/// an das Kassenbuch.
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
/// damit die `import_id`. Die ING liefert keine Referenz, also kein Abgleich übers Memo. Das Memo der Buchung ist
/// der Verwendungszweck ohne `, Ref:`, auf 300 Zeichen gekürzt (`MemoFormatting.truncateMemo`); es gehört nicht zum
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
    /// Das Ziel eines Importkontos: Name und, nach den Regeln aufgelöst, das Kassenbuch-Konto.
    TargetOf: IngImportAccount -> ImportTarget
    /// Die ING-Buchungen eines Kassenbuch-Kontos im Prüfbereich, wie importiert (live
    /// `Ledger.Persistence.loadIngBookedEntries`). Je Konto und Lauf ein Aufruf.
    BookedOf: LedgerAccountId -> CheckDays -> Async<Ledger.Persistence.IngBookedEntry list>
    /// „Depotbestand beobachten“ im Kassenbuch (ADR 0117 Punkt 4), live `Ledger.CommandHandlers.recordDepotHoldings` mit
    /// der Zone Europe/Berlin. Je Depot und Lauf ein Aufruf.
    RecordDepotHoldings: Ledger.Depot.DepotHoldingsObservation -> Async<Result<Ledger.Depot.DepotHoldingsRecorded, string>>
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
    /// Abgerufen, aber nicht gebucht (Regeln, Ziel oder Kassenbuch-Schreiben).
    | NotBooked of FetchFailure
    /// Eine Ausnahme beendete den Abruf des Kontos, nur ihr Typname.
    | Aborted of typeName: string

/// Der feste Satz zu einem gescheiterten Konto. Beim Kassenbuch-Schreiben nur die Anzahl wie bei Comdirect
/// (`describeFailure`): der Grund steht im Server-Log, er könnte Inhalte der Buchungen zitieren.
let ingAccountFailureText (failure: IngAccountFailure) : string =
    match failure with
    | Rejected block -> ingLoginRejectedText block
    | NoAnswer -> sidecarErrorText IngTimeout
    | ServiceFailed error -> sidecarErrorText error
    | Unreadable error -> Camt052.describeError error
    | NotBooked failure -> fst (describeFailure failure)
    | Aborted typeName -> $"Abruf abgebrochen ({typeName})"

/// Das Ergebnis eines Kontos in einem Lauf.
type IngAccountOutcome =
    | IngAccountBooked of FetchCounts
    | IngAccountFailed of IngAccountFailure
    /// Nicht angefragt, weil ein früheres Konto im selben Lauf abgelehnt wurde oder unklar blieb, ob seine Anmeldung
    /// ankam.
    | IngAccountNotAsked

/// Warum ein Depot im Lauf scheiterte. Die Meldung für die Seite bildet `ingDepotFailureText`.
type IngDepotFailure =
    /// Die ING hat die Anmeldung beim Depot abgelehnt, die Sperre ist gesetzt und kein weiteres Depot wird angefragt.
    | DepotRejected of IngLoginBlock
    /// Keine Antwort der ING (`bank-timeout`).
    | DepotNoAnswer
    /// Ein anderer Fehler des Dienstes, auch `IngDepotNotFound` und `IngOrderRejected`.
    | DepotServiceFailed of SidecarError
    /// Der Depotbestand (MT535) ließ sich nicht lesen.
    | DepotUnreadable of Server.Ing.Mt535.Mt535ReadError
    /// Gelesen, aber das Kassenbuch hat den Depotbestand nicht abgelegt; der Grund steht im Server-Log.
    | DepotNotRecorded
    /// Eine Ausnahme vor einer lesbaren Antwort, nur ihr Typname.
    | DepotAborted of typeName: string

/// Der Satz, wenn das Kassenbuch den Depotbestand nicht ablegen konnte.
let ingDepotNotRecordedText = "Der Depotbestand ließ sich nicht im Kassenbuch ablegen. Der Grund steht im Server-Log."

/// Der feste Satz zu einem gescheiterten Depot, ohne Inhalt des Bestands und ohne Depotnummer.
let ingDepotFailureText (failure: IngDepotFailure) : string =
    match failure with
    | DepotRejected block -> ingLoginRejectedText block
    | DepotNoAnswer -> $"Depotbestand nicht abgerufen: {sidecarErrorText IngTimeout}"
    | DepotServiceFailed error -> $"Depotbestand nicht abgerufen: {sidecarErrorText error}"
    | DepotUnreadable error -> Server.Ing.Mt535.describeError error
    | DepotNotRecorded -> ingDepotNotRecordedText
    | DepotAborted typeName -> $"Depotabruf abgebrochen ({typeName})"

/// Das Ergebnis eines Depots in einem Lauf.
type IngDepotOutcome =
    | IngDepotRecorded of Ledger.Depot.DepotHoldingsRecorded
    | IngDepotFailed of IngDepotFailure
    /// Nicht angefragt: die Anmeldung ist im Lauf nicht belegt gelungen, oder ein früherer Aufruf wurde abgelehnt oder
    /// blieb unklar.
    | IngDepotNotAsked

/// Das Ergebnis eines Laufs über alle Importkonten und Depots.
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
    /// Je Importkonto sein Ergebnis, in der Reihenfolge der Einstellungen, danach je gewähltem Depot sein Ergebnis.
    | IngFetchRan of accounts: (IngImportAccount * IngAccountOutcome) list * depots: (Ledger.Depot.Depot * IngDepotOutcome) list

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
    | IngDepotNotFound
    | IngOrderRejected _
    | IngUnreachable -> Continue
    | LoginRejectedAtDialog _
    | IngTimeout
    | IngDialogFailed _
    | IngRequestInvalid _
    | IngProductIdMissing
    | SidecarUnreachable
    | IngResponseInvalid _ -> StopRun

/// Ein Schritt des Laufs: das Ergebnis, ob es weitergeht, und ob die Antwort belegt, dass die Anmeldung gelang (Konto
/// oder Auftrag beurteilt).
type private Step<'Outcome> = { Outcome: 'Outcome; Next: Continuation; LoginProven: bool }

/// Nach einem Fehler des Dienstes: belegt er, dass die Anmeldung gelang? Nur ein beurteiltes Konto, Depot oder ein
/// abgelehnter Auftrag. Ohne Platzhalter, damit ein neuer Fehler eine Entscheidung verlangt.
let private provesLogin (error: SidecarError) : bool =
    match error with
    | IngAccountNotFound
    | IngDepotNotFound
    | IngOrderRejected _ -> true
    | IngUnreachable
    | LoginRejectedAtDialog _
    | IngTimeout
    | IngDialogFailed _
    | IngRequestInvalid _
    | IngProductIdMissing
    | SidecarUnreachable
    | IngResponseInvalid _ -> false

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
                log $"ING-Abruf {name} gescheitert: {failureLogDetail failure}"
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
    : Async<Step<IngAccountOutcome>> =
    async {
        let log = ports.Settings.Log
        let name = kindName account.Kind
        let step outcome next proven = { Outcome = outcome; Next = next; LoginProven = proven }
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
            return step (IngAccountFailed (Aborted typeName)) StopRun false
        | Ok (_, Error (SidecarFailed (LoginRejectedAtDialog codes))) ->
            let! block = recordLoginRejectionWith ports.Settings access "/v1/statements" codes
            return step (IngAccountFailed (Rejected block)) StopRun false
        | Ok (_, Error (SidecarFailed IngTimeout)) ->
            log $"ING-Abruf {name}: keine Antwort der ING, weitere Konten in diesem Lauf nicht angefragt"
            return step (IngAccountFailed NoAnswer) StopRun false
        | Ok (_, Error (SidecarFailed error)) ->
            sidecarErrorLogLine "/v1/statements" error |> Option.iter log
            let continuation = continuationAfter error
            if continuation = StopRun then
                log $"ING-Abruf {name}: unklar, ob die Anmeldung ankam, weitere Konten in diesem Lauf nicht angefragt"
            return step (IngAccountFailed (ServiceFailed error)) continuation (provesLogin error)
        | Ok (_, Error (StatementsUnreadable error)) ->
            // Eine 200 mit Dokumenten: die Anmeldung ist gelungen.
            log $"ING-Abruf {name}: {Camt052.describeError error}"
            return step (IngAccountFailed (Unreadable error)) Continue true
        | Ok (today, Ok fetched) ->
            if fetched.BeforeStartDate > 0 then log $"ING-Abruf {name}: {fetched.BeforeStartDate} vor dem Stichtag"
            let! outcome = bookAccount ports account today fetched.Transactions fetched.Balance
            return step outcome Continue true
    }

// ============================================
// Abruf eines Depots (ADR 0117 Punkt 4)
// ============================================

/// Was das Kassenbuch aus einem gelesenen MT535 bekommt: Depot, Abrufzeitpunkt (UTC), Stichtag, Gesamtwert und je
/// Position ISIN, WKN, Name, Stück, Kurs, Kurszeitpunkt, Wert und Einstandskurs. Der Handelsplatz bleibt weg. Rein.
let observationOf
    (depotId: Ledger.Depot.DepotId)
    (observedAt: DateTime)
    (holdings: Server.Ing.Mt535.DepotHoldings)
    : Ledger.Depot.DepotHoldingsObservation =
    let timeOf (time: Server.Ing.Mt535.PriceTime) : Ledger.Depot.HoldingTime =
        match time with
        | Server.Ing.Mt535.PricedAt at -> Ledger.Depot.HeldAt at
        | Server.Ing.Mt535.PricedOn day -> Ledger.Depot.HeldOn day
    let priceOf (price: Server.Ing.Mt535.PositionPrice) : Ledger.Depot.HoldingPrice =
        match price with
        | Server.Ing.Mt535.PriceAmount money -> Ledger.Depot.PricePerUnit money
        | Server.Ing.Mt535.PricePercent percent -> Ledger.Depot.PriceInPercent percent
    { DepotId = depotId
      ObservedAt = observedAt
      StatementTime = holdings.StatementTime |> Option.map timeOf
      Total = holdings.Total
      Positions =
        holdings.Positions
        |> List.map (fun p ->
            ({ Isin = p.Isin
               Wkn = p.Wkn
               Name = p.Name
               Quantity = p.Quantity
               Price = p.Price |> Option.map priceOf
               PriceTime = p.PriceTime |> Option.map timeOf
               Value = p.Value
               CostPrice = p.CostPrice }
             : Ledger.Depot.HoldingPosition)) }

/// Ruft den Depotbestand eines Depots ab, liest ihn und gibt ihn an das Kassenbuch. Ein Aufruf, ein Anmeldeversuch.
/// Ins Log kommen nur feste Sätze und Zahlen: keine ISIN, Stückzahl, kein Wert, keine Depotnummer. Wirft nie.
let private fetchAndRecordDepot
    (ports: IngImportPorts)
    (endpoint: SidecarEndpoint)
    (access: string)
    (userId: string)
    (pin: string)
    (depot: Ledger.Depot.Depot)
    : Async<Step<IngDepotOutcome>> =
    async {
        let log = ports.Settings.Log
        let step outcome next proven = { Outcome = outcome; Next = next; LoginProven = proven }
        let! fetched = async {
            try
                let! result = fetchHoldingsWith endpoint userId pin depot.DepotNumber
                return Ok result
            with ex ->
                return Error (ex.GetType().Name)
        }
        match fetched with
        | Error typeName ->
            log $"ING-Abruf Depot abgebrochen ({typeName}), weitere Depots in diesem Lauf nicht angefragt"
            return step (IngDepotFailed (DepotAborted typeName)) StopRun false
        | Ok (Error (LoginRejectedAtDialog codes)) ->
            let! block = recordLoginRejectionWith ports.Settings access "/v1/holdings" codes
            return step (IngDepotFailed (DepotRejected block)) StopRun false
        | Ok (Error IngTimeout) ->
            log "ING-Abruf Depot: keine Antwort der ING, weitere Depots in diesem Lauf nicht angefragt"
            return step (IngDepotFailed DepotNoAnswer) StopRun false
        | Ok (Error error) ->
            sidecarErrorLogLine "/v1/holdings" error |> Option.iter log
            let continuation = continuationAfter error
            if continuation = StopRun then
                log "ING-Abruf Depot: unklar, ob die Anmeldung ankam, weitere Depots in diesem Lauf nicht angefragt"
            return step (IngDepotFailed (DepotServiceFailed error)) continuation (provesLogin error)
        | Ok (Ok parts) ->
            match Server.Ing.Mt535.readParts parts with
            | Error error ->
                log $"ING-Abruf Depot: {Server.Ing.Mt535.describeError error}"
                return step (IngDepotFailed (DepotUnreadable error)) Continue true
            | Ok holdings ->
                Server.Ing.Mt535.consistencyLogLine holdings |> Option.iter log
                let observation = observationOf depot.Id (ports.Import.Clock ()) holdings
                try
                    match! ports.RecordDepotHoldings observation with
                    | Ok recorded ->
                        log $"ING-Abruf Depot: Bestand mit {observation.Positions.Length} Positionen abgelegt, neu im Auffangkonto: {recorded.NewSecurities.Length}"
                        return step (IngDepotRecorded recorded) Continue true
                    | Error message ->
                        // Die Ablehnungen des Kassenbuchs sind feste Sätze ohne Bestand („Das Depot ist nicht bekannt.“).
                        log $"ING-Abruf Depot: Bestand nicht abgelegt ({message})"
                        return step (IngDepotFailed DepotNotRecorded) Continue true
                with ex ->
                    // Nur der Typ: der Text der Ausnahme könnte eine ISIN zitieren.
                    log $"ING-Abruf Depot: Bestand nicht abgelegt ({ex.GetType().Name})"
                    return step (IngDepotFailed DepotNotRecorded) Continue true
    }

/// Geht Konten oder Depots der Reihe nach durch. Nach `StopRun` bleiben die übrigen `notAsked`. Liefert die Ergebnisse,
/// ob der Lauf angehalten hat, und ob ein Schritt die Anmeldung belegt.
let rec private fetchInTurn
    (fetchOne: 'Item -> Async<Step<'Outcome>>)
    (notAsked: 'Outcome)
    (proven: bool)
    (finished: ('Item * 'Outcome) list)
    (remaining: 'Item list)
    : Async<('Item * 'Outcome) list * Continuation * bool> =
    async {
        match remaining with
        | [] -> return List.rev finished, Continue, proven
        | item :: rest ->
            let! step = fetchOne item
            let proven = proven || step.LoginProven
            match step.Next with
            | Continue -> return! fetchInTurn fetchOne notAsked proven ((item, step.Outcome) :: finished) rest
            | StopRun ->
                return List.rev ((item, step.Outcome) :: finished) @ (rest |> List.map (fun i -> i, notAsked)), StopRun, proven
    }

/// Konten, dann Depots (ADR 0103, ADR 0117 Punkt 4). Ein Depot wird nur gefragt, wenn der Kontenteil durchlief und
/// ein Konto die Anmeldung belegt; ohne Importkonto ist das erste Depot der erste Aufruf.
let private fetchAccountsThenDepots
    (fetchAccount: IngImportAccount -> Async<Step<IngAccountOutcome>>)
    (fetchDepot: Ledger.Depot.Depot -> Async<Step<IngDepotOutcome>>)
    (accounts: IngImportAccount list)
    (depots: Ledger.Depot.Depot list)
    : Async<IngFetchRun> =
    async {
        let! accountOutcomes, next, proven = fetchInTurn fetchAccount IngAccountNotAsked false [] accounts
        let askDepots = accounts.IsEmpty || (next = Continue && proven)
        if askDepots then
            let! depotOutcomes, _, _ = fetchInTurn fetchDepot IngDepotNotAsked false [] depots
            return IngFetchRan (accountOutcomes, depotOutcomes)
        else
            return IngFetchRan (accountOutcomes, depots |> List.map (fun d -> d, IngDepotNotAsked))
    }

/// Die gewählten Depots aus `ing_depots`, wie das Kassenbuch sie kennt, in der Reihenfolge der Wahl. Ohne Wahl fragt es
/// das Kassenbuch nicht. Eine Id, die das Kassenbuch nicht kennt, fällt mit einer Logzeile ohne Depotnummer weg.
/// Wirft das Laden der Depots, ist das Ergebnis `Error ()` mit einer Logzeile nur mit dem Typ der Ausnahme: die Konten
/// laufen dann ohne Depots (Review banking-import-rrvwj).
let private chosenDepotsWith (ports: IngSettingsPorts) : Async<Result<Ledger.Depot.Depot list, unit>> =
    async {
        match! readChosenDepotIdsWith ports.Log ports.GetSetting with
        | [] -> return Ok []
        | chosen ->
            let! loaded = async {
                try
                    let! depots = ports.LoadDepots ()
                    return Ok depots
                with ex ->
                    // Nur der Typ: der Text der Ausnahme könnte eine Depotnummer zitieren.
                    ports.Log $"ING: Depots nicht lesbar ({ex.GetType().Name}), in diesem Lauf kein Depotabruf"
                    return Error () }
            match loaded with
            | Error () -> return Error ()
            | Ok depots ->
                let known = chosen |> List.choose (fun id -> depots |> List.tryFind (fun d -> d.Id = id))
                if known.Length < chosen.Length then
                    ports.Log $"ING: {chosen.Length - known.Length} gewählte Depots kennt das Kassenbuch nicht, sie werden nicht abgerufen"
                return Ok known
    }

/// Ein Lauf hinter dem `IngLoginGate`: Einstellungen und Sperre lesen, dann Konto für Konto.
let private attemptFetch (ports: IngImportPorts) (endpoint: SidecarEndpoint) (trigger: SyncTrigger) (access: string) : Async<IngFetchRun> =
    async {
        let settingsPorts = ports.Settings
        let! settings = loadIngSettings settingsPorts.Log settingsPorts.GetSetting
        let! chosen = chosenDepotsWith settingsPorts
        let depots = chosen |> Result.defaultValue []
        match settings.UserId, settings.Pin, settings.Accounts with
        // Ohne Importkonto und mit unlesbaren Depots fehlt keine Einrichtung, der Lauf ist abgebrochen.
        | Some _, Some _, [] when Result.isError chosen -> return IngFetchFailed ingFetchFailedText
        | Some userId, Some pin, accounts when not (accounts.IsEmpty && depots.IsEmpty) ->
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
                return!
                    fetchAccountsThenDepots
                        (fetchAndBookAccount ports endpoint access userId pin)
                        (fetchAndRecordDepot ports endpoint access userId pin)
                        accounts
                        depots
        | _ -> return IngFetchNotConfigured ingNotConfiguredText
    }

/// Ein ING-Abruf über alle Importkonten und gewählten Depots, der ING-Teil des Abruflaufs (ADR 0103). Der Aufrufer hält `ImportPorts.Gate`
/// (`BankImport.startSyncWith`, `BankImport.runAutoFetchWith`). Wirft nie.
/// - Ohne Dienst kein Aufruf.
/// - Hinter dem `IngLoginGate` des Zugangs: läuft schon ein Anmeldeversuch, kein Aufruf. Die Sperre wird erst dort
///   gelesen (`loginBlockBehindGateWith`, wie der Verbindungstest). Mit `Manual` hebt der Lauf eine Sperre ohne 9942
///   auf, mit `Scheduled` nie.
/// - Je Konto ein Aufruf. Nach einer Ablehnung setzt BB die Sperre und fragt kein weiteres Konto an, ebenso (ohne
///   Sperre), wenn unklar ist, ob eine Anmeldung ankam.
/// - Danach je gewähltem Depot ein Aufruf von `/v1/holdings` (ADR 0117 Punkt 4), nur wenn ein Konto die Anmeldung im
///   selben Lauf belegt hat; ohne Importkonto ist das erste Depot der erste Aufruf. Scheitert ein Depot, gelten die
///   Konten.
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

/// Ob die ING eingerichtet ist: FinTS-Dienst, Kennung, PIN und mindestens ein Importkonto oder ein gewähltes Depot.
/// Ruft die ING und das Kassenbuch nicht an. Lässt
/// sich das nicht lesen, gilt sie als eingerichtet; der Lauf meldet dann den festen Satz aus `runIngFetchWith`.
let ingIsSetUpWith (ports: IngSettingsPorts) : Async<bool> =
    async {
        match ports.Sidecar with
        | None -> return false
        | Some _ ->
            try
                let! settings = loadIngSettings ports.Log ports.GetSetting
                let! depots = readChosenDepotIdsWith ports.Log ports.GetSetting
                return settings.UserId.IsSome && settings.Pin.IsSome && not (settings.Accounts.IsEmpty && depots.IsEmpty)
            with ex ->
                ports.Log $"ING: Einrichtung nicht lesbar ({ex.GetType().Name}), der Abruf versucht es"
                return true
    }

/// Das Ergebnis eines ING-Laufs als Ergebnis einer Bank im Abruflauf. `Counts` ist die Summe der gebuchten Konten,
/// das Problem die festen Sätze der gescheiterten Konten und danach der gescheiterten Depots (gleiche nur einmal). Nie
/// Kennung, PIN, IBAN, Depotnummer oder Bestand. Rein.
let ingBankOutcomeOf (run: IngFetchRun) : BankOutcome =
    match run with
    | IngFetchNotConfigured _ -> BankSkipped NotSetUp
    | IngFetchBlocked block -> BankSkipped (LoginBlocked (ingLoginRejectedText block))
    | IngFetchBusy -> BankRan (emptyFetchCounts, Some ingBusyText)
    | IngFetchFailed message -> BankRan (emptyFetchCounts, Some message)
    | IngFetchRan (outcomes, depots) ->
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
        let depotProblems =
            depots
            |> List.choose (fun (_, outcome) ->
                match outcome with
                | IngDepotFailed failure -> Some (ingDepotFailureText failure)
                | IngDepotRecorded _
                | IngDepotNotAsked -> None)
        let problems = problems @ depotProblems |> List.distinct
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
