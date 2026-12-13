module Server.BankImport

open System
open System.Threading
open Shared.Domain
open Server.BankPort
open Server.ComdirectClient
open Server.RulesEngine
open Ledger.Events
open Ledger.Domain

module Ynab = Server.YnabClient
module LedgerCommands = Ledger.CommandHandlers

// Der Weg von der Bank ins Kassenbuch (ADR 0071 Punkt 5 und 6, ADR 0093). Der Server entscheidet über
// die TAN: bei aktiver Bankverbindung laufen Abruf und Buchen direkt in `startSyncWith`. Eine
// Prüfsitzung gibt es nicht mehr, jede neue Buchung steht nach dem Abruf als „zu prüfen“ im
// Kassenbuch und in YNAB, ein unsicheres Duplikat wartet im Kassenbuch.

// ============================================
// Ports
// ============================================

type FetchSources = {
    /// Der Comdirect-Verbindungsport: Start, TAN, Wiederaufnahme, Takt und der Abruf (`comdirectFetch`).
    Bank: BankPort
    LoadRules: unit -> Async<Rule list>
}

/// Das aufgelöste Ziel: das Kassenbuch-Konto, das YNAB-Konto und der Push (`Ynab.sendPrepared` mit
/// Token und Budget). Ohne YNAB-Ziel (`YnabTarget.readWith`, ADR 0112 Punkt 1 und 8) ist der Push `None`: der Abruf
/// schreibt dann nur ins Kassenbuch (banking-import-m7b3z).
type ResolvedTarget = {
    LedgerAccountId: LedgerAccountId
    YnabAccountId: YnabAccountId
    Push: (Ynab.PreparedTransaction list -> Async<YnabResult<Ynab.TransactionCreateResult>>) option
}

/// Wohin ein Abruf bucht, je Quelle und Konto ein eigenes Ziel (die ING hat zwei Zielkonten, ADR 0102
/// Punkt 7). Die Duplikatprüfung sieht nur die Buchungen des Kassenbuch-Kontos dieses Ziels (ADR 0110 Punkt 1).
type ImportTarget = {
    /// Der Name des Ziels im Log: `Comdirect`, `ING Girokonto` oder `ING Extra-Konto`.
    Name: string
    /// Kassenbuch-Konto, YNAB-Konto und Push, oder ein Satz, warum es fehlt. Gefragt nach den Regeln, vor den
    /// Kandidaten der Duplikatprüfung.
    Resolve: unit -> Async<Result<ResolvedTarget, string>>
}

/// Wie eine Quelle ihre Buchungen kennzeichnet (ADR 0102 Punkt 7): die `import_id` aus der
/// TransactionId, das Memo an YNAB, die Reference, die dieses Memo trägt, und die Herkunft im Kassenbuch (sie
/// bestimmt das Entstehungs-Ereignis und den Actor von Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag).
type ImportScheme = {
    ImportIdOf: TransactionId -> string
    MemoOf: BankTransaction -> string
    /// Die Reference, über die die Duplikaterkennung eine Kassenbuch-Buchung am `Ref:` im Memo als sicheres Duplikat
    /// erkennt. `None`: die Quelle schreibt keine Reference ins Memo, der Abgleich übers Memo entfällt.
    ReferenceOf: BankTransaction -> string option
    OriginOf: BankTransaction -> ImportOrigin
}

/// Das Comdirect-Schema, unverändert seit dem ersten Import (Invariante Importschlüssel): `BB:` plus
/// Reference ohne Bindestriche, Memo mit `, Ref: <Reference>`, Abgleich über diese Reference, Herkunft
/// `FromComdirect reference`.
let comdirectScheme : ImportScheme = {
    ImportIdOf = generateImportId
    MemoOf = fun tx -> Ynab.buildMemoWithReference tx.Memo tx.Reference
    ReferenceOf = fun tx -> Some tx.Reference
    OriginOf = fun tx -> FromComdirect tx.Reference
}

/// Eine Quelle für den Abruf mit Buchen: die Abruffunktion, ihr Schema und ihr Ziel.
type ImportSource = {
    Fetch: FetchRequest -> Async<Result<BankTransaction list, SourceFetchError>>
    /// Der Saldo des abgerufenen Kontos (ADR 0114), gefragt direkt nach den Umsätzen: der Betrag oder das Log-Detail,
    /// warum er fehlt. `None`: die Quelle liefert keinen Saldo.
    FetchBalance: (FetchRequest -> Async<Result<Money, string>>) option
    Scheme: ImportScheme
    Target: ImportTarget
}

/// Die Sync-Sitzung, wie der Ablauf sie braucht (live: `SyncSessionManager` und `Persistence`).
type SyncSessions = {
    Current: unit -> SyncSession option
    StartNew: unit -> SyncSession
    SetStatus: SyncSessionStatus -> unit
    Fail: string -> unit
    /// Trägt das Ergebnis einer Bank in die Sitzung ein; `Counts` bleibt die Summe über die Banken (ADR 0103).
    AddBank: BankFetch -> unit
    /// Beendet die Sitzung als `Completed`, die Zahlen stehen schon über `AddBank` darin.
    Complete: unit -> unit
    ValidateAwaitingTan: SyncSessionId -> Result<unit, SyncError>
    /// Nimmt die Sitzung aus dem Speicher (`cancelSync`).
    Clear: unit -> unit
    RecordStarted: SyncSession -> Async<unit>
    RecordChanged: SyncSession -> Async<unit>
}

type ImportSettings = {
    Comdirect: ComdirectSettings option
    DaysToFetch: int
}

/// Die ING, wie der Abruflauf sie braucht (ADR 0103). Live `IngImport.ingFetchPortWith` über `runIngFetchWith`; der
/// ING-Abruf liegt in einem späteren Modul, deshalb hier nur als Funktionswerte.
type IngFetchPort = {
    /// Ob die ING eingerichtet ist: FinTS-Dienst, Zugangsdaten und mindestens ein Importkonto. Ruft die ING nicht an.
    /// Lassen sich die Einstellungen nicht lesen, gilt die ING als eingerichtet (live `IngImport.ingIsSetUpWith`): so
    /// läuft sie, und der Lauf zeigt den festen Satz aus `runIngFetchWith`, statt dass „Abrufen“ sie still überspringt
    /// oder ohne Comdirect den Fehler „nicht eingerichtet“ meldet.
    IsSetUp: unit -> Async<bool>
    /// Ein ING-Lauf über alle Importkonten, während der Aufrufer `ImportPorts.Gate` hält. Wirft nie.
    Run: SyncTrigger -> Async<BankOutcome>
}

/// Eine ING ohne Einrichtung: wird nie gefragt.
let ingNotSetUp : IngFetchPort = {
    IsSetUp = fun () -> async.Return false
    Run = fun _ -> async.Return (BankSkipped NotSetUp)
}

/// Wohin der Abruf den Bankstand gibt (ADR 0114 Punkt 2).
type BankBalancePorts = {
    /// BankstandBeobachten, live `Ledger.CommandHandlers.recordBankBalance`.
    Record: LedgerAccountId -> BankBalance -> Async<unit>
    /// Eine Zeile ins Server-Log, wenn der Saldo fehlt oder sich nicht ablegen lässt; nie ein Secret.
    Log: string -> unit
}

type ImportPorts = {
    /// Ein Abruf zur Zeit: Start, TAN-Bestätigung und Trennen laufen nacheinander. Ein zweiter
    /// `startSync` während eines Abrufs wartet und bekommt dessen Ergebnis.
    Gate: SemaphoreSlim
    Sources: FetchSources
    /// Die ING: ein Lauf fragt sie vor Comdirect (ADR 0103 Punkt 1).
    Ing: IngFetchPort
    Sessions: SyncSessions
    LoadSettings: unit -> Async<ImportSettings>
    /// Das Ziel des Comdirect-Abrufs (live das YNAB-Import-Konto unter `Ledger.QueryHandlers.importAccountSettingKey`).
    Target: ImportTarget
    /// Stößt nach einem gelungenen Push den Spiegel an (ADR 0014 Punkt 2).
    TriggerMirror: unit -> unit
    /// Kassenbuch zuerst, dann Push, dann Verknüpfung (ADR 0021); live
    /// `Ledger.CommandHandlers.pushBankImports`. Ohne Push (`None`, kein YNAB-Ziel) nur das Kassenbuch.
    BookImports:
        DateTime
            -> (Ynab.PreparedTransaction list -> Async<YnabResult<Ynab.TransactionCreateResult>>) option
            -> (unit -> unit)
            -> LedgerAccountId
            -> LedgerCommands.ImportCandidate list
            -> Async<LedgerCommands.ImportPushResult>
    /// Das Ergebnis des letzten Starts mit seiner Sitzung. Ein zweiter Start, der am Gate gewartet
    /// hat, bekommt daraus den Fehler mit seinem Typ statt nur der Meldung der Sitzung.
    LastStart: (SyncSessionId * SyncResult<SyncStart>) option ref
    Clock: unit -> DateTime
    /// Der Berliner Kalendertag.
    Today: unit -> DateTime
    /// Die Kandidaten der Duplikatprüfung (ADR 0110 Punkt 1 und 3): die Buchungen eines Kassenbuch-Kontos mit Datum ab
    /// diesem Tag, eine Abfrage je Ziel und Lauf. Live `Ledger.Persistence.loadDuplicateCandidates`.
    DuplicateCandidates: LedgerAccountId -> DateTime -> Async<Ledger.Persistence.DuplicateCandidate list>
    /// Der Bankstand nach einem Abruf mit Saldo (ADR 0114).
    BankBalance: BankBalancePorts
    /// Eine Zeile ins Server-Log, etwa der Grund eines gescheiterten Kassenbuch-Schreibens im Comdirect-Abruf von Hand
    /// (banking-import-zm271); nie ein Secret.
    Log: string -> unit
}

// ============================================
// Meldungen
// ============================================

/// Dieselbe Meldung für Sync und Verbindungstest.
let missingAccountIdMessage =
    "Keine Comdirect-Konto-Id eingetragen. Ohne sie lassen sich die Umsätze nicht lesen."

/// Der Grund im Ereignis einer wartenden Buchung (ADR 0093 Punkt 3, Wortlaut seit banking-import-rw1j5, Entscheidung
/// Roman 2026-12-11). Ein Übertrag (Gegenkonto oder Gegenbuchung) nennt keinen Payee. Schon geschriebene Wartemarken
/// behalten ihren Satz, er steht im Ereignis.
let possibleDuplicateReason (matched: Ledger.Persistence.DuplicateCandidate) : string =
    let day = matched.Date.ToString("dd.MM.yyyy")
    if matched.TransferAccountId.IsSome || matched.TransferEntryId.IsSome then
        transferDuplicateReason matched.Date
    else
        let payee = matched.Payee |> Option.defaultValue "ohne Payee"
        $"Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am {day} bei {payee}."

// ============================================
// Planen: Kassenbuch-Abgleich, Duplikate, Order-ID (rein)
// ============================================

/// Was der Abruf mit den abgerufenen Umsätzen tut, bevor gebucht wird.
type ImportPlan = {
    /// Neue Umsätze, kategorisiert und mit Order-ID-Vorschlag; ein unsicheres Duplikat trägt
    /// `PossibleDuplicate`.
    ToBook: SyncTransaction list
    /// Schon im Kassenbuch, unverknüpft, nicht wartend und nicht verworfen: erneut senden.
    ToSendAgain: SyncTransaction list
    /// Im Kassenbuch über Reference oder `import_id` gefunden: übersprungen, keine Buchung.
    SafeDuplicatesSkipped: int
    /// Die unsicheren Duplikate unter `ToBook` mit der Kassenbuch-Buchung, die das Urteil trägt.
    PossibleDuplicates: Map<TransactionId, Ledger.Persistence.DuplicateCandidate>
}

/// Ordnet die klassifizierten Umsätze ein. Zuerst der Abgleich mit dem Kassenbuch über die
/// `import_id` (ADR 0093 Punkt 7), danach für die neuen die Duplikaterkennung gegen die Kandidaten aus dem Kassenbuch
/// und der Order-ID-Vorschlag aus denselben Kandidaten (ADR 0110 Punkt 3 und 5). Die `import_id` kommt aus dem Schema
/// der Quelle. Rein.
let planImport
    (scheme: ImportScheme)
    (now: DateTime)
    (known: Map<string, KnownImportDecision>)
    (candidates: Ledger.Persistence.DuplicateCandidate list)
    (classified: SyncTransaction list)
    : ImportPlan =
    let decisionOf (tx: SyncTransaction) = Map.tryFind (scheme.ImportIdOf tx.Transaction.Id) known
    let fresh = classified |> List.filter (fun tx -> (decisionOf tx).IsNone)
    let sendAgain = classified |> List.filter (fun tx -> decisionOf tx = Some SendImportAgain)
    let marked = DuplicateDetection.markDuplicates scheme.ReferenceOf scheme.ImportIdOf candidates fresh
    let isSafeDuplicate (tx: SyncTransaction) =
        match tx.DuplicateStatus with
        | ConfirmedDuplicate _ -> true
        | NotDuplicate _ | PossibleDuplicate _ -> false
    let possibleDuplicates =
        marked
        |> List.choose (fun (tx, hit) ->
            match tx.DuplicateStatus, hit with
            | PossibleDuplicate _, Some matched -> Some (tx.Transaction.Id, matched)
            // Ohne Treffer gäbe es keine Wartemarke, und der Umsatz ginge still nach YNAB (Review-Fund zu
            // banking-import-d0fey). `judge` liefert das nie; kommt es doch, endet der Abruf sichtbar.
            | PossibleDuplicate _, None ->
                failwith $"Unsicheres Duplikat ohne Treffer im Kassenbuch: {tx.Transaction.Id}"
            | ConfirmedDuplicate _, _
            | NotDuplicate _, _ -> None)
        |> Map.ofList
    let toBook =
        marked
        |> List.map fst
        |> List.filter (isSafeDuplicate >> not)
        |> OrderIdMatcher.applySuggestions now (OrderIdMatcher.buildOrderIdMap candidates)
    {
        ToBook = toBook
        ToSendAgain = sendAgain
        SafeDuplicatesSkipped = marked |> List.filter (fst >> isSafeDuplicate) |> List.length
        PossibleDuplicates = possibleDuplicates
    }

/// Das Ereignis-Payload für ein unsicheres Duplikat aus der Kassenbuch-Buchung, die das Urteil trägt
/// (banking-import-rw1j5): `MatchEntryId` ist immer diese Buchung, `MatchYnabTransactionId` ihre `ynab`-Verknüpfung oder
/// leer, der Schnappschuss (Tag, Betrag, Payee, Kategorie) ihr heutiger Stand. Rein.
let holdOf (matched: Ledger.Persistence.DuplicateCandidate) : EntryHeldAsPossibleDuplicatePayload =
    { Reason = possibleDuplicateReason matched
      MatchYnabTransactionId = matched.YnabTransactionId |> Option.defaultValue ""
      MatchEntryId = Some matched.EntryId
      Match = {
          Date = matched.Date
          Amount = matched.Amount
          Payee = matched.Payee
          CategoryName = matched.CategoryName
      } }

/// Baut aus dem vorbereiteten Push die Kassenbuch-Kandidaten. Payee und Memo kommen aus dem
/// tatsächlich vorbereiteten Request (`p.Request`), sonst sähe der nächste Spiegel-Lauf ein falsches
/// Kopfdaten-Ereignis (ledger-qvt84); die Herkunft (bei Comdirect die rohe Reference) kommt aus dem
/// Schema der Quelle. Ohne Wartemarke aus der Prüfung der Quelle (`sourceHolds`) darf ein Umsatz eine offene Gegenbuchung
/// ersetzen (ledger-xbgv2, `MayReplaceCounterpart`). Rein.
let candidatesOf
    (scheme: ImportScheme)
    (holds: Map<TransactionId, EntryHeldAsPossibleDuplicatePayload>)
    (sourceHolds: Map<TransactionId, EntryHeldAsPossibleDuplicatePayload>)
    (transactions: SyncTransaction list)
    (prepared: Ynab.PrepareResult)
    : LedgerCommands.ImportCandidate list =
    let byTransactionId = transactions |> List.map (fun tx -> tx.Transaction.Id, tx) |> Map.ofList
    prepared.ToSend
    |> List.map (fun p ->
        let tx = Map.find p.TransactionId byTransactionId
        ({
            Prepared = p
            Origin = scheme.OriginOf tx.Transaction
            Date = tx.Transaction.BookingDate
            Amount = tx.Transaction.Amount
            Payee = Some p.Request.PayeeName
            // Der rohe Bank-Payee, unabhängig von einem Override (ledger-jkb0f).
            RawPayee = tx.Transaction.Payee
            Memo = Some p.Request.Memo
            ReviewSteps = tx.ReviewSteps
            Hold = Map.tryFind p.TransactionId holds
            MayReplaceCounterpart = not (Map.containsKey p.TransactionId sourceHolds)
        } : LedgerCommands.ImportCandidate))

/// Die Zahlen des Abrufs aus Plan, Vorbereitung und Push-Ergebnis (ADR 0093 Punkt 10). Rein.
let countsOf
    (plan: ImportPlan)
    (prepared: Ynab.PrepareResult)
    (outcomes: Map<TransactionId, LedgerCommands.ImportPushOutcome>)
    : FetchCounts =
    let booked =
        plan.ToBook
        |> List.filter (fun tx ->
            match Map.tryFind tx.Transaction.Id outcomes with
            | Some (LedgerCommands.Linked _ | LedgerCommands.WrittenNotLinked _ | LedgerCommands.BookedInBbOnly _) -> true
            | Some (LedgerCommands.HeldAsPossibleDuplicate _ | LedgerCommands.ReplacedTransferCounterpart _) -> true
            | _ -> false)
    // Ein Umsatz, der die Gegenbuchung eines Übertrags ersetzt hat (ledger-xbgv2), ist gebucht, aber ohne Regel,
    // Bestellnummer und Kategorie: ein Übertrag hat keine.
    let categorized =
        booked
        |> List.filter (fun tx ->
            match Map.tryFind tx.Transaction.Id outcomes with
            | Some (LedgerCommands.ReplacedTransferCounterpart _) -> false
            | _ -> true)
    let countOutcomes predicate = outcomes |> Map.filter (fun _ o -> predicate o) |> Map.count
    {
        NewEntries = booked.Length
        ByRule = categorized |> List.filter (fun tx -> tx.MatchedRuleId.IsSome) |> List.length
        ByOrderId = categorized |> List.filter (fun tx -> tx.SuggestedByOrderId.IsSome) |> List.length
        WithoutCategory = categorized |> List.filter (fun tx -> tx.CategoryId.IsNone) |> List.length
        SafeDuplicatesSkipped = plan.SafeDuplicatesSkipped
        Held = countOutcomes (function LedgerCommands.HeldAsPossibleDuplicate _ -> true | _ -> false)
        NotInYnab = countOutcomes (function LedgerCommands.WrittenNotLinked _ -> true | _ -> false)
        FutureDated = prepared.FutureDatedTransactionIds.Length
        VanishedKeys = 0
    }

/// Was eine Quelle vor dem Buchen gegen das Kassenbuch prüft (ADR 0102 Punkt 4, banking-import-qyasr): unsichere
/// Duplikate, die Vorrang vor einem Treffer der Duplikatprüfung haben, und die Zahl verschwundener Schlüssel. Die ING prüft so
/// „Bei der ING geändert?“ (`IngImport.changedAtIng`), Comdirect prüft nichts (`noLedgerCheck`).
type LedgerCheck = {
    Holds: Map<TransactionId, EntryHeldAsPossibleDuplicatePayload>
    VanishedKeys: int
}

/// Die Prüfung einer Quelle: das Kassenbuch-Konto des Ziels und die neuen Umsätze (`ImportPlan.ToBook`).
type CheckLedger = LedgerAccountId -> SyncTransaction list -> Async<LedgerCheck>

/// Keine Prüfung gegen das Kassenbuch (Comdirect: die Bank liefert eine feste Reference).
let noLedgerCheck : CheckLedger = fun _ _ -> async.Return { Holds = Map.empty; VanishedKeys = 0 }

// ============================================
// Abrufen und Buchen
// ============================================

type FetchFailure =
    /// Der Abruf bei der Quelle scheiterte; Meldung und Log-Detail bildet ihr Adapter (`comdirectFetchError`).
    | BankFetchFailed of SourceFetchError
    | RulesInvalid of string
    | AccountIdMissing
    | TargetUnavailable of string
    /// Das Kassenbuch-Schreiben scheiterte für so viele Buchungen (`summarizeLedgerWriteFailures`).
    | BookingFailed of count: int * message: string

/// `bookFetched` mit dem Kassenbuch-Konto, in das gebucht wurde (`None`, wenn das Ziel nicht aufgelöst wurde). Das
/// Konto kommt auch bei `BookingFailed` zurück; den Bankstand legt `fetchAndBook` trotzdem nur bei Erfolg ab.
let private bookFetchedInto
    (ports: ImportPorts)
    (scheme: ImportScheme)
    (target: ImportTarget)
    (checkLedger: CheckLedger)
    (request: FetchRequest)
    (beforeBooking: unit -> bool)
    (bankTransactions: BankTransaction list)
    : Async<Result<FetchCounts, FetchFailure> option * LedgerAccountId option> =
    async {
        let! rules = ports.Sources.LoadRules ()
        match classifyTransactions request.Now rules bankTransactions with
        | Error errors -> return Some (Error (RulesInvalid (String.concat "; " errors))), None
        | Ok classified ->
            match! target.Resolve () with
            | Error reason -> return Some (Error (TargetUnavailable reason)), None
            | Ok resolved ->
                // Die Kandidaten der Duplikatprüfung aus dem Kassenbuch-Konto des Ziels (ADR 0110 Punkt 1 und 3), dasselbe
                // Fenster wie früher die YNAB-Liste. Kein Spiegel-Lauf davor (ADR 0110 Punkt 4).
                // Scheitert das Lesen, endet der Abruf über `failingSessionOnException` mit dem festen Satz; die frühere
                // Schattenprüfung war Best-Effort, diese Prüfung entscheidet und darf nicht still fehlen.
                let fromDay = request.Today.Date.AddDays(-(float (request.DaysToFetch + 7)))
                let! duplicateCandidates = ports.DuplicateCandidates resolved.LedgerAccountId fromDay
                let importIds = classified |> List.map (fun tx -> scheme.ImportIdOf tx.Transaction.Id)
                let! known = LedgerCommands.knownImports importIds
                let plan = planImport scheme request.Now known duplicateCandidates classified
                if not (beforeBooking ()) then
                    return None, None
                else
                    let! check = checkLedger resolved.LedgerAccountId plan.ToBook
                    let holds =
                        plan.PossibleDuplicates
                        |> Map.map (fun _ matched -> holdOf matched)
                        |> fun duplicateHolds -> Map.fold (fun acc id hold -> Map.add id hold acc) duplicateHolds check.Holds
                    let toPush = plan.ToBook @ plan.ToSendAgain
                    // Ein Umsatz nach dem Berliner Tag geht noch nicht nach YNAB und nicht ins Kassenbuch,
                    // auch kein unsicheres Duplikat: YNAB nähme ihn nicht an, und beim Abruf an seinem Tag
                    // läuft die Duplikatprüfung mit dem dann aktuellen Stand des Kassenbuchs. `FutureDated` zählt ihn.
                    // Abgelehnte Übertrags-Splits gibt es hier nicht: die Regeln setzen keine Splits.
                    let prepared =
                        Ynab.prepareTransactions scheme.ImportIdOf scheme.MemoOf request.Today resolved.YnabAccountId Map.empty toPush
                    let candidates = candidatesOf scheme holds check.Holds toPush prepared
                    let! result =
                        ports.BookImports
                            request.Now
                            resolved.Push
                            ports.TriggerMirror
                            resolved.LedgerAccountId
                            candidates
                    match LedgerCommands.summarizeLedgerWriteFailures result with
                    | Some (count, message) -> return Some (Error (BookingFailed (count, message))), Some resolved.LedgerAccountId
                    | None ->
                        return
                            Some (Ok { countsOf plan prepared result.Outcomes with VanishedKeys = check.VanishedKeys }),
                            Some resolved.LedgerAccountId
    }

/// Bucht abgerufene Umsätze in ein Ziel (ADR 0093 Punkt 1 bis 7, ADR 0110 Punkt 3): Regeln, Ziel auflösen, Kandidaten
/// aus dem Kassenbuch-Konto des Ziels, Kassenbuch-Abgleich über die `import_id`, Duplikate, Order-ID, dann Kassenbuch
/// zuerst, Push, Verknüpfung (ADR 0021). YNAB wird dabei nicht gelesen, nur der Push geht dorthin.
/// `import_id`, Memo und Herkunft kommen aus dem Schema der Quelle. Ein unsicheres Duplikat bekommt
/// `EntryHeldAsPossibleDuplicate` statt des Pushs. `checkLedger` prüft die neuen Umsätze gegen das Kassenbuch-Konto
/// des Ziels; ihre Wartemarken gehen einem Treffer der Duplikatprüfung vor, ihre Zahl steht in `VanishedKeys`.
/// `beforeBooking` läuft nach der Duplikatprüfung, bevor gebucht wird; liefert es `false` (Sitzung abgebrochen), bucht
/// der Abruf nichts.
let bookFetched
    (ports: ImportPorts)
    (scheme: ImportScheme)
    (target: ImportTarget)
    (checkLedger: CheckLedger)
    (request: FetchRequest)
    (beforeBooking: unit -> bool)
    (bankTransactions: BankTransaction list)
    : Async<Result<FetchCounts, FetchFailure> option> =
    async {
        let! result, _ = bookFetchedInto ports scheme target checkLedger request beforeBooking bankTransactions
        return result
    }

/// Der Saldo aus der Antwort einer Quelle, oder bei einem Log-Detail eine Log-Zeile und `None`: der Abruf läuft weiter
/// wie ohne Saldo.
let private balanceOrLog (ports: ImportPorts) (target: ImportTarget) (answer: Result<Money, string>) : Money option =
    match answer with
    | Ok balance -> Some balance
    | Error detail ->
        ports.BankBalance.Log $"Bankstand {target.Name} nicht abgerufen ({detail}), der alte Stand bleibt."
        None

/// Fragt den Saldo der Quelle. Ein Fehler oder eine Ausnahme ergibt eine Log-Zeile (Detail oder nur der Typ der
/// Ausnahme) und `None`: der Abruf läuft weiter wie ohne Saldo.
let private fetchBalanceOf (ports: ImportPorts) (source: ImportSource) (request: FetchRequest) : Async<Money option> =
    async {
        match source.FetchBalance with
        | None -> return None
        | Some fetchBalance ->
            let! answer =
                async {
                    try
                        return! fetchBalance request
                    with ex ->
                        return Error (ex.GetType().Name)
                }
            return balanceOrLog ports source.Target answer
    }

/// BankstandBeobachten nach dem Buchen: der Saldo mit dem Zeitpunkt des Abrufs (`request.Now`). Scheitert das Ablegen,
/// steht nur der Typ der Ausnahme im Log, der Abruf endet wie ohne Saldo.
let private recordBalance
    (ports: ImportPorts)
    (target: ImportTarget)
    (request: FetchRequest)
    (ledgerAccountId: LedgerAccountId)
    (balance: Money)
    : Async<unit> =
    async {
        try
            do! ports.BankBalance.Record ledgerAccountId { Amount = balance; ObservedAt = request.Now }
        with ex ->
            ports.BankBalance.Log $"Bankstand {target.Name} nicht abgelegt ({ex.GetType().Name}), der alte Stand bleibt."
    }

/// Bucht wie `bookFetched` und legt danach den Saldo als Bankstand des Kassenbuch-Kontos ab, nur wenn das Buchen gelang.
let private bookAndRecordBalance
    (ports: ImportPorts)
    (scheme: ImportScheme)
    (target: ImportTarget)
    (checkLedger: CheckLedger)
    (request: FetchRequest)
    (beforeBooking: unit -> bool)
    (balance: Money option)
    (bankTransactions: BankTransaction list)
    : Async<Result<FetchCounts, FetchFailure> option> =
    async {
        let! result, ledgerAccountId =
            bookFetchedInto ports scheme target checkLedger request beforeBooking bankTransactions
        match result, ledgerAccountId, balance with
        | Some (Ok _), Some accountId, Some observed -> do! recordBalance ports target request accountId observed
        | _ -> ()
        return result
    }

/// `bookFetched` für eine Quelle, die den Saldo mit den Umsätzen liefert (die ING, ADR 0114): `balance` ist der Saldo
/// oder das Log-Detail, warum er fehlt. Ein fehlender Saldo ergibt eine Log-Zeile. Gelingt das Buchen, wird der Saldo
/// mit dem Zeitpunkt des Abrufs (`request.Now`) der Bankstand des Kassenbuch-Kontos des Ziels; sonst bleibt der alte.
let bookFetchedWithBalance
    (ports: ImportPorts)
    (scheme: ImportScheme)
    (target: ImportTarget)
    (checkLedger: CheckLedger)
    (request: FetchRequest)
    (beforeBooking: unit -> bool)
    (balance: Result<Money, string>)
    (bankTransactions: BankTransaction list)
    : Async<Result<FetchCounts, FetchFailure> option> =
    async {
        let observed = balanceOrLog ports target balance
        return! bookAndRecordBalance ports scheme target checkLedger request beforeBooking observed bankTransactions
    }

/// Holt die Umsätze einer Quelle und bucht sie in ihr Ziel (`bookFetched`). Der Abruf ist eine
/// quellneutrale Funktion (ADR 0102 Punkt 7), bei Comdirect `comdirectFetch` über den Bank-Port.
/// Liefert die Quelle einen Saldo (ADR 0114), fragt der Abruf ihn direkt nach den Umsätzen und legt ihn nach
/// gelungenem Buchen als Bankstand des Kassenbuch-Kontos ab. Scheitert der Umsatzabruf, wird kein Saldo gefragt;
/// scheitert der Saldoabruf oder das Buchen, bleibt der alte Bankstand stehen.
let fetchAndBook
    (ports: ImportPorts)
    (source: ImportSource)
    (request: FetchRequest)
    (beforeBooking: unit -> bool)
    : Async<Result<FetchCounts, FetchFailure> option> =
    async {
        match! source.Fetch request with
        | Error error -> return Some (Error (BankFetchFailed error))
        | Ok bankTransactions ->
            let! balance = fetchBalanceOf ports source request
            return!
                bookAndRecordBalance ports source.Scheme source.Target noLedgerCheck request beforeBooking balance bankTransactions
    }

/// Die Comdirect-Quelle aus den Ports: Abruf über den Bank-Port, Comdirect-Schema, Comdirect-Ziel.
let comdirectSource (ports: ImportPorts) : ImportSource =
    { Fetch = comdirectFetch ports.Sources.Bank
      FetchBalance = Some (comdirectFetchBalance ports.Sources.Bank)
      Scheme = comdirectScheme
      Target = ports.Target }

// ============================================
// Ein Lauf über alle Banken (ADR 0103)
// ============================================


/// Fester Satz, wenn in einem Lauf keine Bank gefragt wurde und keine Sperre den Grund nennt.
let noBankAskedText = "In diesem Abruf wurde keine Bank gefragt."

let private isRan (outcome: BankOutcome) : bool =
    match outcome with
    | BankRan _ -> true
    | BankSkipped _ -> false

/// Der Endstand eines Laufs aus den Ergebnissen je Bank (ADR 0103 Punkt 3). `Completed`, wenn eine gelaufene Bank ohne
/// Problem ist; sonst `Failed` mit dem Problem der gelaufenen Bank, bei mehreren je mit Namen der Bank davor. Lief keine
/// Bank, nennt die Meldung die Sperre der ING. Rein.
let runStatusOf (banks: BankFetch list) : SyncSessionStatus =
    let ran =
        banks
        |> List.choose (fun b ->
            match b.Outcome with
            | BankRan (_, problem) -> Some (b.Bank, problem)
            | BankSkipped _ -> None)
    if ran |> List.exists (fun (_, problem) -> problem.IsNone) then
        Completed
    else
        let messages =
            match ran with
            | [] ->
                banks
                |> List.choose (fun b ->
                    match b.Outcome with
                    | BankSkipped (LoginBlocked message) -> Some (b.Bank, message)
                    | BankSkipped (NotSetUp | NotConnected)
                    | BankRan _ -> None)
            | _ -> ran |> List.map (fun (bank, problem) -> bank, Option.defaultValue "" problem)
        match messages with
        | [] -> Failed noBankAskedText
        | [ _, message ] -> Failed message
        | many -> Failed (many |> List.map (fun (bank, message) -> $"{importBankName bank}: {message}") |> String.concat " ")

// ============================================
// startSync und confirmTan
// ============================================

/// Die Konto-Id, an die der Abruf geht. Ein leerer Wert ginge sonst bis zur Bank.
let private configuredAccountId (settings: ImportSettings) : string option =
    settings.Comdirect
    |> Option.bind (fun c -> c.AccountId)
    |> Option.filter (String.IsNullOrWhiteSpace >> not)

let private sessionNotFound (SyncSessionId id) : SyncError = SyncError.SessionNotFound id

/// Fester Satz eines abgebrochenen Laufs (`cancelSync`) in der Historie.
let cancelledRunText = "Abruf abgebrochen."

/// Die Sitzung eines abgebrochenen Laufs, wie sie in die Historie geht: `Failed` mit `cancelledRunText` und den Banken,
/// die bis dahin ein Ergebnis hatten. Gescheitert zählt sie wie jeder beendete Lauf für die Fälligkeit des automatischen
/// Abrufs (`isAutoFetchDue`).
let private cancelledSession (ports: ImportPorts) (session: SyncSession) (banks: BankFetch list) : SyncSession =
    { session with
        Status = Failed cancelledRunText
        CompletedAt = Some (ports.Clock ())
        Banks = banks
        Counts = totalCounts banks }

/// `cancelSync` löscht die Sitzung, ohne auf den Abruf zu warten. Danach darf der Ablauf sie nicht
/// mehr anfassen und keine Challenge mehr starten.
let private isCurrent (ports: ImportPorts) (sessionId: SyncSessionId) : bool =
    ports.Sessions.Current () |> Option.exists (fun session -> session.Id = sessionId)

/// Der feste Satz einer Ausnahme im Abruf für Sitzung, Historie und Client. Er nennt nur den Typ: der Text der
/// Ausnahme könnte Zugangsdaten oder einen gespeicherten Wert zitieren und geht deshalb nur ins Server-Log.
let internalFailureText (ex: exn) : string =
    $"Der Abruf brach mit einem internen Fehler ab ({ex.GetType().Name}). Der Grund steht im Server-Log."

/// Der feste Satz, wenn der Abbruch eines Abrufs scheitert. Wie `internalFailureText` nennt er nur den Typ.
let cancelFailedText (ex: exn) : string =
    $"Der Abruf ließ sich nicht abbrechen ({ex.GetType().Name}). Der Grund steht im Server-Log."

/// Schreibt eine Ausnahme mit Typ und Text ins Server-Log, etwa „Abruf: start_sync fehlgeschlagen: …“. Nur hier steht
/// der Text der Ausnahme, nach außen geht ein fester Satz.
let logOperationFailure (area: string) (operation: string) (ex: exn) : unit =
    eprintfn "%s: %s fehlgeschlagen: %s: %s" area operation (ex.GetType().Name) ex.Message

/// Schreibt die Ausnahme ins Server-Log und gibt den festen Satz für außen zurück.
let private loggedInternalFailure (operation: string) (ex: exn) : string =
    logOperationFailure "Abruf" operation ex
    internalFailureText ex

/// Eine Ausnahme beendet die Sitzung, sonst bliebe sie ohne Ausweg im Abruf oder im Buchen stehen.
let private failingSessionOnException (ports: ImportPorts) (operation: string) (work: Async<SyncResult<'T>>) : Async<SyncResult<'T>> =
    async {
        try
            return! work
        with ex ->
            let message = loggedInternalFailure operation ex
            ports.Sessions.Fail message
            match ports.Sessions.Current () with
            | Some session -> do! ports.Sessions.RecordChanged session
            | None -> ()
            return Error (SyncError.RunAborted (operation, message))
    }

type private FetchOutcome =
    | Booked of FetchCounts
    | FetchFailed of FetchFailure
    | SessionGone

let private recordCurrent (ports: ImportPorts) : Async<SyncSession option> =
    async {
        match ports.Sessions.Current () with
        | Some session ->
            do! ports.Sessions.RecordChanged session
            return Some session
        | None -> return None
    }

let private fetchIntoSession (ports: ImportPorts) (settings: ImportSettings) (sessionId: SyncSessionId) : Async<FetchOutcome> =
    async {
        match configuredAccountId settings with
        | None -> return FetchFailed AccountIdMissing
        | Some accountId ->
            let request = {
                AccountId = accountId
                DaysToFetch = settings.DaysToFetch
                Now = ports.Clock ()
                Today = ports.Today ()
            }
            let beforeBooking () =
                isCurrent ports sessionId && (ports.Sessions.SetStatus ImportingToYnab; true)
            match! fetchAndBook ports (comdirectSource ports) request beforeBooking with
            | None -> return SessionGone
            | Some (Error failure) -> return FetchFailed failure
            | Some (Ok counts) -> return Booked counts
    }

let private bookingEntries (count: int) : string =
    if count = 1 then "1 Buchung" else $"{count} Buchungen"

/// Meldung für Sitzung, Historie und Sheet und der Fehler für den Aufrufer. Beim Kassenbuch-Schreiben nur die Anzahl:
/// der Grund kann Inhalte der Buchungen oder den Text einer Ausnahme zitieren und steht nur im Server-Log
/// (`failureLogDetail`, Invariante Fehlertexte, banking-import-zm271). Rein.
let describeFailure (failure: FetchFailure) : string * SyncError =
    match failure with
    | BankFetchFailed error -> error.Message, SyncError.TransactionFetchFailed error.Message
    | RulesInvalid reason -> reason, SyncError.TransactionFetchFailed reason
    | AccountIdMissing -> missingAccountIdMessage, SyncError.TransactionFetchFailed missingAccountIdMessage
    | TargetUnavailable reason -> reason, SyncError.ImportTargetUnavailable reason
    | BookingFailed (count, _) ->
        let m = $"Kassenbuch-Schreiben für {bookingEntries count} gescheitert, Grund im Server-Log."
        m, SyncError.LedgerBookingFailed (count, m)

/// Die Zeile fürs Server-Log zu einem gescheiterten Abruf: beim Bankfehler Status und Code, beim Kassenbuch-Schreiben
/// der Grund, sonst die Meldung. Rein.
let failureLogDetail (failure: FetchFailure) : string =
    match failure with
    | BankFetchFailed error -> error.LogDetail
    | BookingFailed (count, reason) -> $"Kassenbuch-Schreiben für {bookingEntries count} gescheitert: {reason}"
    | other -> fst (describeFailure other)

/// Was der Comdirect-Teil eines Laufs ergab.
type private ComdirectLeg =
    /// Comdirect wurde gefragt: das Ergebnis für `Banks` und bei einem Problem der Fehler für den Aufrufer.
    | ComdirectRan of BankOutcome * SyncError option
    /// Comdirect wartet auf die Push-TAN, die Sitzung steht bei `AwaitingTan`.
    | ComdirectAwaitingTan of SyncSession
    | ComdirectGone

let private comdirectProblem (message: string) (error: SyncError) : ComdirectLeg =
    ComdirectRan (BankRan (emptyFetchCounts, Some message), Some error)

/// Der Comdirect-Teil nach dem Abruf. Jeder gescheiterte Abruf schreibt sein Detail ins Server-Log (`failureLogDetail`):
/// beim Bankfehler Status und Code, beim Kassenbuch-Schreiben den Grund. Die Meldung trägt beides nicht
/// (banking-import-zm271).
let private comdirectLegOf (log: string -> unit) (outcome: FetchOutcome) : ComdirectLeg =
    match outcome with
    | Booked counts -> ComdirectRan (BankRan (counts, None), None)
    | FetchFailed failure ->
        log $"Comdirect-Abruf gescheitert: {failureLogDetail failure}"
        let message, error = describeFailure failure
        comdirectProblem message error
    | SessionGone -> ComdirectGone

/// Trägt das Ergebnis von Comdirect ein und beendet den Lauf mit dem Endstand aus allen Banken (`runStatusOf`).
/// Scheitert der Lauf und lief nur Comdirect, bekommt der Aufrufer ihren Fehler mit seinem Typ wie vor ADR 0103;
/// lief auch die ING, die Meldung des Laufs.
let private finishRun (ports: ImportPorts) (sessionId: SyncSessionId) (comdirect: BankOutcome) (error: SyncError option) : Async<SyncResult<SyncSession>> =
    async {
        if not (isCurrent ports sessionId) then
            return Error (sessionNotFound sessionId)
        else
            ports.Sessions.AddBank { Bank = ImportBank.Comdirect; Outcome = comdirect }
            let banks = ports.Sessions.Current () |> Option.map (fun s -> s.Banks) |> Option.defaultValue []
            match runStatusOf banks with
            | Failed message ->
                ports.Sessions.Fail message
                let! _ = recordCurrent ports
                let ingRan = banks |> List.exists (fun b -> b.Bank = ImportBank.Ing && isRan b.Outcome)
                match error with
                | Some comdirectError when not ingRan -> return Error comdirectError
                | _ -> return Error (SyncError.TransactionFetchFailed message)
            | _ ->
                ports.Sessions.Complete ()
                match! recordCurrent ports with
                | Some session -> return Ok session
                | None -> return Error (sessionNotFound sessionId)
    }

let private requireTan (ports: ImportPorts) (credentials: ComdirectSettings) (sessionId: SyncSessionId) : Async<ComdirectLeg> =
    async {
        ports.Sessions.SetStatus AwaitingTan
        match! ports.Sources.Bank.StartAuth (fun () -> isCurrent ports sessionId) credentials with
        | Error error ->
            // Status und Code nur ins Log, die Meldung ist ein fester Satz (banking-import-zm271).
            ports.Log $"Comdirect-Anmeldung gescheitert: {bankErrorLogDetail error}"
            let message = ports.Sources.Bank.DescribeError error
            return comdirectProblem message (SyncError.ComdirectAuthFailed message)
        | Ok None -> return ComdirectGone
        | Ok (Some _) ->
            // Gespeichert, damit das Ergebnis der ING in der Historie steht, auch wenn die TAN nie kommt.
            match! recordCurrent ports with
            | Some session -> return ComdirectAwaitingTan session
            | None -> return ComdirectGone
    }

let private fetchOrRequireTan (ports: ImportPorts) (settings: ImportSettings) (credentials: ComdirectSettings) (sessionId: SyncSessionId) : Async<ComdirectLeg> =
    async {
        ports.Sessions.SetStatus FetchingTransactions
        match! fetchIntoSession ports settings sessionId with
        | FetchFailed failure ->
            match failure, ports.Sources.Bank.Status () with
            // Die Verbindung starb im Abruf. Roman hat den Abruf ausgelöst, die Challenge ist erlaubt.
            // Ein abgebrochener Abruf startet keine mehr.
            | BankFetchFailed _, BankAuthRequired when isCurrent ports sessionId ->
                return! requireTan ports credentials sessionId
            | BankFetchFailed _, BankAuthRequired -> return ComdirectGone
            | _ -> return comdirectLegOf ports.Log (FetchFailed failure)
        | outcome -> return comdirectLegOf ports.Log outcome
    }

/// Ob eine Sitzung fertig ist (beendet, gescheitert oder bei der TAN), also kein Abruf mehr an ihr läuft.
let private isSettled (status: SyncSessionStatus) : bool =
    match status with
    | Completed | Failed _ | AwaitingTan -> true
    | AwaitingBankAuth | FetchingTransactions | ImportingToYnab -> false

/// Das Ergebnis des Abrufs, auf den ein zweiter Start am Gate gewartet hat. `before` ist die Sitzung
/// beim Ankommen am Gate. War sie schon fertig und ist sie noch die aktuelle, hat der Abruf am Gate
/// keine neue Sitzung gebracht (Review-Fund zu banking-import-d0fey: sonst bekam der Start das Ergebnis
/// von vor Stunden). `None`: es gibt kein Ergebnis (auch nach einem Abbruch), dann startet der zweite
/// Start selbst. Ein Fehler behält seinen Typ aus `LastStart`.
let private resultOfAwaited (ports: ImportPorts) (before: SyncSession option) : SyncResult<SyncStart> option =
    match ports.Sessions.Current () with
    | Some session when before |> Option.exists (fun b -> b.Id = session.Id && isSettled b.Status) -> None
    | Some ({ Status = Completed } as session) -> Some (Ok (Fetched session))
    | Some ({ Status = AwaitingTan } as session) -> Some (Ok (TanRequired session))
    | Some ({ Status = Failed message } as session) ->
        match ports.LastStart.Value with
        | Some (sessionId, (Error _ as error)) when sessionId = session.Id -> Some error
        | _ -> Some (Error (SyncError.TransactionFetchFailed message))
    | _ -> None

/// Der Satz, wenn die Comdirect-Zugangsdaten fehlen (Wort „nicht eingerichtet“ wie in den Bankeinstellungen).
let comdirectNotSetUpText = "Comdirect ist nicht eingerichtet. Richte die Zugangsdaten in den Einstellungen ein."

/// Ob Comdirect eingerichtet ist (Zugangsdaten und Konto-Id), sonst der Fehler, den „Abrufen“ ohne jede eingerichtete
/// Bank vor der Sitzung meldet (wie vor ADR 0103).
let private comdirectSetupOf (settings: ImportSettings) : Result<ComdirectSettings, SyncError> =
    match settings.Comdirect with
    | None ->
        Error (SyncError.ComdirectAuthFailed comdirectNotSetUpText)
    // Vor der Sitzung und vor einer Challenge: eine TAN brächte hier nichts.
    | Some _ when (configuredAccountId settings).IsNone -> Error (SyncError.TransactionFetchFailed missingAccountIdMessage)
    | Some credentials -> Ok credentials

/// Der Lauf von „Abrufen“ in einer neuen Sitzung: erst die ING (ohne TAN, fertig vor einer Challenge), dann Comdirect.
let private runManual
    (ports: ImportPorts)
    (settings: ImportSettings)
    (comdirect: Result<ComdirectSettings, SyncError>)
    (ingSetUp: bool)
    (session: SyncSession)
    : Async<SyncResult<SyncStart>> =
    async {
        do! ports.Sessions.RecordStarted session
        let! ing = async {
            if ingSetUp then
                ports.Sessions.SetStatus FetchingTransactions
                return! ports.Ing.Run Manual
            else
                return BankSkipped NotSetUp
        }
        let ingFetch = { Bank = ImportBank.Ing; Outcome = ing }
        // `cancelSync` nahm die Sitzung aus dem Speicher, während dieser Lauf noch lief: er beendet ihren Eintrag in der
        // Historie selbst, mit dem Ergebnis der ING (sie hat womöglich schon gebucht), ohne Comdirect.
        let cancelled () =
            async {
                do! ports.Sessions.RecordChanged (cancelledSession ports session [ ingFetch ])
                return Error (sessionNotFound session.Id)
            }
        if not (isCurrent ports session.Id) then
            return! cancelled ()
        else
            ports.Sessions.AddBank ingFetch
            let! leg = async {
                match comdirect with
                | Error _ -> return ComdirectRan (BankSkipped NotSetUp, None)
                | Ok credentials ->
                    do! ports.Sources.Bank.Resume ()
                    if not (isCurrent ports session.Id) then
                        return ComdirectGone
                    else
                        match ports.Sources.Bank.Status () with
                        | BankAuthRequired -> return! requireTan ports credentials session.Id
                        | BankReady -> return! fetchOrRequireTan ports settings credentials session.Id
            }
            match leg with
            | ComdirectRan (outcome, error) ->
                match! finishRun ports session.Id outcome error with
                | Error (SyncError.SessionNotFound _) -> return! cancelled ()
                | finished -> return finished |> Result.map Fetched
            | ComdirectAwaitingTan waiting -> return Ok (TanRequired waiting)
            | ComdirectGone -> return! cancelled ()
    }

/// Startet einen Abruflauf über alle eingerichteten Banken (ADR 0103). Läuft schon einer, wartet der Start am Gate und
/// bekommt dessen Ergebnis; sonst entsteht eine neue Sitzung. Ohne eingerichtete Bank der Fehler vor der Sitzung. Wirft
/// etwas vor `StartNew`, bleibt eine ältere Sitzung unberührt.
let startSyncWith (ports: ImportPorts) : Async<SyncResult<SyncStart>> =
    async {
        let first = ports.Gate.Wait 0
        let before = if first then None else ports.Sessions.Current ()
        if not first then
            do! ports.Gate.WaitAsync() |> Async.AwaitTask
        try
            try
                match (if first then None else resultOfAwaited ports before) with
                | Some awaited -> return awaited
                | None ->
                    let! settings = ports.LoadSettings ()
                    let comdirect = comdirectSetupOf settings
                    let! ingSetUp = ports.Ing.IsSetUp ()
                    match comdirect with
                    | Error error when not ingSetUp -> return Error error
                    | _ ->
                        let session = ports.Sessions.StartNew ()
                        let! result =
                            failingSessionOnException ports "start_sync" (runManual ports settings comdirect ingSetUp session)
                        ports.LastStart.Value <- Some (session.Id, result)
                        return result
            with ex ->
                return Error (SyncError.RunAborted ("start_sync", loggedInternalFailure "start_sync" ex))
        finally
            ports.Gate.Release() |> ignore
    }

let private serialized (ports: ImportPorts) (work: Async<'T>) : Async<'T> =
    async {
        do! ports.Gate.WaitAsync() |> Async.AwaitTask
        try
            return! work
        finally
            ports.Gate.Release() |> ignore
    }

/// Fester Satz einer Sitzung, die „Bank trennen“ beendet hat, in der Historie.
let bankDisconnectedText = "Bank getrennt. Neu abrufen."

/// "Bank trennen" (ADR 0071). Läuft nach einem Start oder einer TAN-Bestätigung, ihr Ende ist also
/// bekannt. Eine Sitzung, die noch auf die Bank wartet, verliert hier ihre Grundlage und endet
/// sichtbar, im Speicher und in der Historie. Scheitert das Löschen, bleibt die Verbindung bestehen und die Sitzung
/// deshalb unberührt.
/// Die Meldung nennt nur den Typ, der Text der Ausnahme könnte den gespeicherten Wert zitieren.
let disconnectBankWith (ports: ImportPorts) (endConnection: unit -> Async<unit>) : Async<SyncResult<unit>> =
    serialized ports (async {
        let! outcome = async {
            try
                do! endConnection ()
                return Ok ()
            with ex ->
                return Error (SyncError.DatabaseError ("disconnect_bank", $"Gespeicherte Bankverbindung nicht gelöscht ({ex.GetType().Name}). Bank trennen wiederholen."))
        }
        match outcome, ports.Sessions.Current () with
        | Ok (), Some { Status = (AwaitingBankAuth | AwaitingTan) } ->
            ports.Sessions.Fail bankDisconnectedText
            // Wie `cancelRunWith`: der Eintrag in `sync_sessions` endet mit den Banken der Sitzung und zählt danach für
            // den Beginn des jüngsten Abrufs (Invariante Sitzungsende, banking-import-w70sb). Best effort: die Bank ist
            // schon getrennt, ein gescheitertes Schreiben geht nur ins Server-Log und das Trennen bleibt ein Erfolg.
            try
                let! _ = recordCurrent ports
                ()
            with ex ->
                logOperationFailure "Abruf" "disconnect_bank_history" ex
        | _ -> ()
        return outcome
    })

/// Schließt die Push-TAN ab, ruft Comdirect ab und bucht; die ING lief schon vor der TAN und wird nicht erneut gefragt.
/// Liefert die beendete Sitzung mit den Zahlen aller Banken.
let confirmTanWith (ports: ImportPorts) (sessionId: SyncSessionId) : Async<SyncResult<SyncSession>> =
    serialized ports (failingSessionOnException ports "confirm_tan" (async {
        match ports.Sessions.ValidateAwaitingTan sessionId, ports.Sessions.Current () with
        | Error err, _ -> return Error err
        | Ok (), None -> return Error (sessionNotFound sessionId)
        | Ok (), Some waiting ->
            // Vor `CompleteAuth` (Aktivierung der Push-TAN, Token-Tausch): wer nach verlorener TAN-Antwort nachliest,
            // sieht so den laufenden Abruf. `AwaitingTan` heißt dann, die Bestätigung hat den Abruf nicht begonnen
            // (banking-import-q7vd2). Ein Abbruch in diesem Fenster wird unten über `SessionNotFound` eingetragen.
            ports.Sessions.SetStatus FetchingTransactions
            let! result = async {
                try
                    match! ports.Sources.Bank.CompleteAuth () with
                    | Error error ->
                        ports.Log $"Comdirect-TAN-Bestätigung gescheitert: {bankErrorLogDetail error}"
                        let message = ports.Sources.Bank.DescribeError error
                        return! finishRun ports sessionId (BankRan (emptyFetchCounts, Some message)) (Some (SyncError.ComdirectAuthFailed message))
                    | Ok () when not (isCurrent ports sessionId) -> return Error (sessionNotFound sessionId)
                    | Ok () ->
                        let! settings = ports.LoadSettings ()
                        let! fetched = fetchIntoSession ports settings sessionId
                        match comdirectLegOf ports.Log fetched with
                        | ComdirectRan (outcome, error) -> return! finishRun ports sessionId outcome error
                        | ComdirectAwaitingTan _
                        | ComdirectGone -> return Error (sessionNotFound sessionId)
                with
                // Abgebrochen, dann eine Ausnahme (Anmeldung oder Abruf): `failingSessionOnException` fände keine Sitzung
                // mehr und schriebe nichts, der Eintrag endet deshalb wie jeder Abbruch unten. Läuft die Sitzung noch,
                // geht die Ausnahme weiter an `failingSessionOnException`.
                | _ when not (isCurrent ports sessionId) -> return Error (sessionNotFound sessionId)
            }
            match result with
            | Error (SyncError.SessionNotFound _) ->
                // `cancelSync` während der Bestätigung: der Eintrag endet mit den Banken von vor der TAN. `cancelRunWith`
                // schreibt ihn hier nicht, die Sitzung steht schon vor `CompleteAuth` nicht mehr bei `AwaitingTan`.
                do! ports.Sessions.RecordChanged (cancelledSession ports waiting waiting.Banks)
                return result
            | _ -> return result
    }))

/// Der Teil von `cancelSync`, der die Sitzung betrifft (`Api.cancelSyncWith`); er wartet nicht am Gate. Die Sitzung geht
/// aus dem Speicher, ab dann fasst der Lauf sie nicht mehr an und startet keine Challenge. Wartete sie auf die TAN, läuft
/// an ihr kein Abruf mehr, und ihr Eintrag in der Historie endet hier als `Failed` mit `cancelledRunText` und den Banken
/// bis dahin. Läuft noch ein Abruf („Abrufen“, TAN-Bestätigung), beendet dieser den Eintrag, sobald er den Abbruch
/// bemerkt, mit dem Ergebnis der ING.
let cancelRunWith (ports: ImportPorts) : Async<unit> =
    async {
        let before = ports.Sessions.Current ()
        ports.Sessions.Clear ()
        match before with
        | Some ({ Status = AwaitingTan } as session) ->
            do! ports.Sessions.RecordChanged (cancelledSession ports session session.Banks)
        | Some _
        | None -> ()
    }

// ============================================
// Automatisch abrufen (banking-import-t4raw, ADR 0093 Punkt 9, ADR 0103)
// ============================================

/// Schalter und Intervall des automatischen Abrufs aus den Einstellungen. Sie gelten für alle Banken.
type AutoFetchSchedule = {
    Enabled: bool
    IntervalMinutes: int
}

/// Fällig ist ein Lauf, wenn der Schalter an ist und seit dem Beginn des jüngsten Abrufs (beendet oder
/// gescheitert, von Hand oder automatisch) mindestens das Intervall vergangen ist. Ohne Abruf in der
/// Historie ist er sofort fällig. Rein, beide Zeiten in UTC.
let isAutoFetchDue (now: DateTime) (schedule: AutoFetchSchedule) (latestFetch: DateTime option) : bool =
    schedule.Enabled
    && (match latestFetch with
        | None -> true
        | Some latest -> now - latest >= TimeSpan.FromMinutes (float schedule.IntervalMinutes))

/// Was ein Takt braucht: den Abruf mit seinen Ports, den Zeitplan, den Beginn des jüngsten Abrufs aus der
/// Historie (`sync_sessions`) und das Log.
type AutoFetchPorts = {
    Import: ImportPorts
    LoadSchedule: unit -> Async<AutoFetchSchedule>
    LatestFetch: unit -> Async<DateTime option>
    Log: string -> unit
}

/// Warum ein fälliger Lauf nichts tat. Ein übersprungener Lauf schreibt nichts in die Historie und bleibt fällig.
type AutoFetchSkip =
    /// Ein Abruf von Hand (oder ein Trennen, eine TAN-Bestätigung) hält das Gate.
    | FetchRunning
    /// Keine Bank lief, Comdirect ohne `Connected` (`Disconnected` oder `ChallengePending`): nie eine Challenge.
    | BankNotConnected
    /// Keine Bank lief, Comdirect ohne Zugangsdaten oder Konto-Id.
    | NotConfigured

type AutoFetchOutcome =
    | AutoFetchOff
    | AutoFetchNotDue
    | AutoFetchSkipped of AutoFetchSkip
    /// Mindestens eine Bank lief, der Lauf steht in der Historie: die Summe, oder die Meldung, wenn jede gelaufene Bank
    /// ein Problem hatte.
    | AutoFetchRan of Result<FetchCounts, string>

/// Der Comdirect-Teil eines automatischen Laufs: bei `Connected` derselbe Abruf wie „Abrufen“ (`fetchAndBook`), nie eine
/// Challenge, nie ein Passwort-Login. `beforeFetch` läuft direkt vor dem Abruf (Eintrag in der Historie). Wirft nie.
let private autoFetchComdirect (ports: AutoFetchPorts) (started: DateTime) (beforeFetch: unit -> Async<unit>) : Async<BankOutcome> =
    async {
        let importPorts = ports.Import
        match importPorts.Sources.Bank.Status () with
        | BankAuthRequired -> return BankSkipped NotConnected
        | BankReady ->
            let! settings = importPorts.LoadSettings ()
            match settings.Comdirect, configuredAccountId settings with
            | None, _
            | _, None -> return BankSkipped NotSetUp
            | Some _, Some accountId ->
                do! beforeFetch ()
                let request = {
                    AccountId = accountId
                    DaysToFetch = settings.DaysToFetch
                    Now = started
                    Today = importPorts.Today ()
                }
                let problem (message: string) (detail: string option) =
                    // Bei einem Bankfehler nur Status und Code: die Meldung sagt dasselbe noch einmal.
                    ports.Log $"Automatischer Abruf gescheitert: {detail |> Option.defaultValue message}"
                    BankRan (emptyFetchCounts, Some message)
                let! outcome = async {
                    try
                        let! result = fetchAndBook importPorts (comdirectSource importPorts) request (fun () -> true)
                        return Choice1Of2 result
                    with ex ->
                        // Nur der Typ: der Text der Ausnahme könnte Bankdaten zitieren.
                        return Choice2Of2 (ex.GetType().Name)
                }
                match outcome with
                | Choice1Of2 (Some (Ok counts)) -> return BankRan (counts, None)
                | Choice1Of2 (Some (Error failure)) ->
                    return problem (fst (describeFailure failure)) (Some (failureLogDetail failure))
                // `beforeBooking` sagt immer ja, ohne Ergebnis endet der Lauf trotzdem sichtbar.
                | Choice1Of2 None -> return problem "Abruf ohne Ergebnis beendet" None
                | Choice2Of2 typeName -> return problem $"Abruf abgebrochen ({typeName})" None
    }

/// Ein Takt des automatischen Abrufs (ADR 0103 Punkt 4). Ist ein Lauf fällig, fragt er erst die ING mit `Scheduled`
/// (eine Sperre nach Anmeldeablehnung hebt er nie auf), dann Comdirect bei `Connected` mit demselben Abruf wie
/// „Abrufen“. Er startet nie eine Challenge und meldet sich bei Comdirect nie per Passwort an (ADR 0071 Punkt 2). Jede
/// Bank wird für sich übersprungen; lief keine, schreibt er nichts und bleibt fällig. Sonst steht der Lauf in der
/// Historie, sobald die erste Bank lief. Die Sitzung im Speicher (TAN, „Abrufen“) bleibt unberührt. Hält ein Abruf von
/// Hand das Gate, wartet der Lauf nicht; „Abrufen“ dagegen wartet am Gate auf einen laufenden automatischen Lauf.
let runAutoFetchWith (ports: AutoFetchPorts) : Async<AutoFetchOutcome> =
    async {
        let! schedule = ports.LoadSchedule ()
        if not schedule.Enabled then
            return AutoFetchOff
        else
            let! latest = ports.LatestFetch ()
            let importPorts = ports.Import
            if not (isAutoFetchDue (importPorts.Clock ()) schedule latest) then
                return AutoFetchNotDue
            elif not (importPorts.Gate.Wait 0) then
                return AutoFetchSkipped FetchRunning
            else
                try
                    let started = importPorts.Clock ()
                    let session = {
                        Id = SyncSessionId (Guid.NewGuid())
                        StartedAt = started
                        CompletedAt = None
                        Status = FetchingTransactions
                        Trigger = Scheduled
                        Counts = emptyFetchCounts
                        Banks = []
                    }
                    let recorded = ref false
                    let recordStarted (banks: BankFetch list) =
                        async {
                            if not recorded.Value then
                                recorded.Value <- true
                                do! importPorts.Sessions.RecordStarted { session with Banks = banks; Counts = totalCounts banks }
                        }
                    let! ing = importPorts.Ing.Run Scheduled
                    let ingFetch = { Bank = ImportBank.Ing; Outcome = ing }
                    if isRan ing then do! recordStarted [ ingFetch ]
                    let! comdirect = autoFetchComdirect ports started (fun () -> recordStarted [ ingFetch ])
                    let banks = [ ingFetch; { Bank = ImportBank.Comdirect; Outcome = comdirect } ]
                    if not (isRan ing || isRan comdirect) then
                        match comdirect with
                        | BankSkipped NotConnected -> return AutoFetchSkipped BankNotConnected
                        | _ -> return AutoFetchSkipped NotConfigured
                    else
                        let status = runStatusOf banks
                        let counts = totalCounts banks
                        do! importPorts.Sessions.RecordChanged
                                { session with
                                    Status = status
                                    CompletedAt = Some (importPorts.Clock ())
                                    Counts = counts
                                    Banks = banks }
                        match status with
                        | Failed message -> return AutoFetchRan (Error message)
                        | _ -> return AutoFetchRan (Ok counts)
                finally
                    importPorts.Gate.Release() |> ignore
    }
