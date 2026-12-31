/// Depot und Zuordnung der Papiere (ADR 0117 Punkt 2, Nachträge 2026-12-19 und 2026-12-20, ledger-zjh7n).
///
/// Ein **Depot** (Bank, Depotnummer, Name) speist seine Wertpapierkonten: genau ein **Auffangkonto** außerhalb des
/// Budgets und je Budget-Papier ein **Budget-Konto** im Budget, das genau eine ISIN hält. Die **Zuordnung** sagt je ISIN,
/// in welchem Konto des Depots das Papier liegt. Eine unbekannte ISIN kommt ins Auffangkonto mit der Marke „neu“; Roman
/// ordnet sie einmal ein („Vermögen“ oder „Neues Konto“), danach wechselt sie das Konto nicht mehr.
///
/// Alles hier ist Zustand ohne Ereignis (ADR 0083): kein Geld bewegt sich, ein neues Konto beginnt mit Saldo 0 und ohne
/// Buchung. Rein, ohne I/O; Ids kommen als Parameter.
module Ledger.Depot

open System
open Shared.Domain
open Ledger.Events
open Ledger.Domain

/// Die Id eines Depots.
type DepotId = DepotId of Guid

/// Die Bank eines Depots (ADR 0117 Punkt 10, Consors seit ADR 0126 Punkt 7).
type DepotBank =
    | IngBank
    | ConsorsBank

let depotBankToText =
    function
    | IngBank -> "ing"
    | ConsorsBank -> "consors"

let depotBankFromText =
    function
    | "ing" -> IngBank
    | "consors" -> ConsorsBank
    | other -> failwith $"Unbekannte Depot-Bank: {other}"

/// Ein Depot mit seinem Auffangkonto (außerhalb des Budgets). Die Depotnummer wird nur maskiert angezeigt.
type Depot = {
    Id: DepotId
    Bank: DepotBank
    DepotNumber: string
    Name: string
    CatchAllAccountId: LedgerAccountId
}

/// Der Stand eines Papiers in seinem Depot: `Unclassified` trägt die Marke „neu“ (noch nicht eingeordnet),
/// `Classified` ist eingeordnet und wechselt das Konto nicht mehr.
type SecurityStatus =
    | Unclassified
    | Classified

/// Die Zuordnung eines Papiers zu einem Konto seines Depots. `SecurityName` ist der Name des Papiers aus dem
/// Depotabruf (Vorbelegung für „Neues Konto“), `Status` sagt, ob es die Marke „neu“ trägt.
type SecurityAssignment = {
    Isin: string
    AccountId: LedgerAccountId
    SecurityName: string
    Status: SecurityStatus
}

/// Ein Depot mit allen Zuordnungen seiner Papiere.
type DepotState = {
    Depot: Depot
    Assignments: SecurityAssignment list
}

/// Ein Papier aus dem Depotabruf: ISIN und Name.
type ReceivedSecurity = { Isin: string; Name: string }

/// Die Eingabe für „Depot einrichten“.
type DepotSetUpRequest = {
    Bank: DepotBank
    DepotNumber: string
    Name: string
}

/// Die Wahl beim Einordnen eines neuen Papiers: „Vermögen“ lässt es im Auffangkonto, „Neues Konto“ legt ein
/// Budget-Konto mit dem angegebenen Namen an.
type SecurityChoice =
    | KeepAsWealth
    | OpenBudgetAccount of accountName: string

/// Die Eingabe für „Papier einordnen“.
type SecurityClassificationRequest = {
    DepotId: DepotId
    Isin: string
    Choice: SecurityChoice
}

/// Das Ergebnis von „Papier einordnen“: die neue Zuordnung und, bei „Neues Konto“, das angelegte Konto.
type SecurityClassification = {
    Assignment: SecurityAssignment
    OpenedAccount: LedgerAccount option
}

let depotUnknownText = "Das Depot ist nicht bekannt."
let depotAlreadySetUpText = "Dieses Depot ist schon eingerichtet."
let accountNameTakenText = "Ein Konto mit diesem Namen gibt es schon."
let securityUnknownText = "Das Papier ist in diesem Depot nicht bekannt."
let securityAlreadyClassifiedText = "Das Papier ist schon eingeordnet."

/// Die Depotnummer ohne Leerzeichen: so vergleicht und speichert BB sie.
let normalizeDepotNumber (depotNumber: string) : string =
    depotNumber |> String.filter (fun c -> not (Char.IsWhiteSpace c))

/// Das Depot dieser Bank mit dieser Depotnummer (verglichen ohne Leerzeichen), falls es eingerichtet ist.
let tryFindDepot (bank: DepotBank) (depotNumber: string) (depots: Depot list) : Depot option =
    let wanted = normalizeDepotNumber depotNumber
    depots |> List.tryFind (fun d -> d.Bank = bank && d.DepotNumber = wanted)

/// Ein Kontoname ist vergeben, wenn ein Konto des Kassenbuchs (auch ein geschlossenes) ihn trägt, ohne Rücksicht auf
/// Groß- und Kleinschreibung und Leerzeichen am Rand. Öffentlich für die Prüfung vor „Depot einrichten“ beim Wählen eines
/// Depots (banking-import-h6qw5), damit Regel und Satz dieselben bleiben.
let nameTaken (accounts: LedgerAccount list) (name: string) : bool =
    let wanted = name.Trim()
    accounts |> List.exists (fun a -> String.Equals(a.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase))

/// Ein BB-eigenes Wertpapierkonto mit Saldo 0 (keine Buchung).
let private securitiesAccount (id: LedgerAccountId) (name: string) (axis: BudgetAxis) : LedgerAccount =
    { Id = id; Name = name.Trim(); Kind = SecuritiesAccount; BudgetAxis = axis; Link = BbOwned; Closed = false }

/// „Depot einrichten“: legt Depot und Auffangkonto an (Kontoname = Depotname, außerhalb des Budgets). Abgelehnt, wenn
/// dieselbe Bank dieselbe Depotnummer schon hat oder der Name unter den Konten vergeben ist; beide Fehler gesammelt.
let setUpDepot
    (depots: Depot list)
    (accounts: LedgerAccount list)
    (depotId: DepotId)
    (catchAllAccountId: LedgerAccountId)
    (request: DepotSetUpRequest)
    : Result<Depot * LedgerAccount, string list> =
    let number = normalizeDepotNumber request.DepotNumber
    let errors = [
        if (tryFindDepot request.Bank number depots).IsSome then depotAlreadySetUpText
        if nameTaken accounts request.Name then accountNameTakenText
    ]
    match errors with
    | [] ->
        let account = securitiesAccount catchAllAccountId request.Name OutsideBudget
        Ok ({ Id = depotId; Bank = request.Bank; DepotNumber = number; Name = request.Name.Trim(); CatchAllAccountId = account.Id }, account)
    | errors -> Error errors

/// Die Zuordnungen für Papiere aus dem Depotabruf, die das Depot noch nicht kennt: jedes kommt ins Auffangkonto mit der
/// Marke „neu“. Ein bekanntes Papier bleibt, wo es ist (keine neue Zuordnung); eine ISIN, die im Abruf zweimal steht,
/// bekommt eine Zuordnung.
let assignUnknownSecurities (state: DepotState) (received: ReceivedSecurity list) : SecurityAssignment list =
    let known = state.Assignments |> List.map (fun a -> a.Isin) |> Set.ofList
    received
    |> List.filter (fun s -> not (known.Contains s.Isin))
    |> List.distinctBy (fun s -> s.Isin)
    |> List.map (fun s -> { Isin = s.Isin; AccountId = state.Depot.CatchAllAccountId; SecurityName = s.Name; Status = Unclassified })

/// „Papier einordnen“ für ein Papier mit der Marke „neu“. „Vermögen“ nimmt nur die Marke weg. „Neues Konto“ legt ein
/// Budget-Konto (im Budget, BB-eigen, Wertpapierkonto) im selben Depot an, ordnet ihm das Papier zu und nimmt die Marke
/// weg, ohne Buchung. Ein eingeordnetes Papier wechselt das Konto nicht (kein Umhängen). Abgelehnt: das Papier ist im
/// Depot unbekannt, schon eingeordnet, oder der Name des neuen Kontos ist vergeben (gesammelt).
let classifySecurity
    (state: DepotState)
    (accounts: LedgerAccount list)
    (newAccountId: LedgerAccountId)
    (isin: string)
    (choice: SecurityChoice)
    : Result<SecurityClassification, string list> =
    let assignment = state.Assignments |> List.tryFind (fun a -> a.Isin = isin)
    let errors = [
        match assignment with
        | None -> securityUnknownText
        | Some { Status = Classified } -> securityAlreadyClassifiedText
        | Some { Status = Unclassified } -> ()
        match choice with
        | OpenBudgetAccount name when nameTaken accounts name -> accountNameTakenText
        | _ -> ()
    ]
    match errors, assignment with
    | [], Some current ->
        match choice with
        | KeepAsWealth -> Ok { Assignment = { current with Status = Classified }; OpenedAccount = None }
        | OpenBudgetAccount name ->
            let account = securitiesAccount newAccountId name InBudget
            Ok { Assignment = { current with AccountId = account.Id; Status = Classified }; OpenedAccount = Some account }
    | errors, _ -> Error errors

// ============================================
// Depotbestand aus dem Abruf (ADR 0117 Punkt 4, banking-import-rrvwj)
// ============================================
// Der **Depotbestand** ist Zustand (ADR 0083): je Depot und Berliner Kalendertag des Abrufs einer, der jüngste Lauf
// des Tages ersetzt den des Tages, alle Tage bleiben für den Verlauf. Kein Ereignis; die Bewertungsbuchung (unten)
// schreibt „Depotbestand beobachten“ danach.

/// Kurs einer Position im Depotbestand: je Stück als Betrag oder in Prozent vom Nennwert.
type HoldingPrice =
    | PricePerUnit of Money
    | PriceInPercent of decimal

/// Ein Zeitpunkt aus dem Depotbestand, Ortszeit der Bank: Tag mit Uhrzeit oder nur der Tag.
type HoldingTime =
    | HeldAt of DateTime
    | HeldOn of DateOnly

/// Ein Zeitpunkt der Bank als Ortszeit; nur der Tag gilt ab Mitternacht.
let localTime (time: HoldingTime) : DateTime =
    match time with
    | HeldAt at -> at
    | HeldOn day -> day.ToDateTime TimeOnly.MinValue

/// Ein Zeitpunkt der Bank für die Anzeige.
let toTimeView (time: HoldingTime) : DepotTimeView =
    match time with
    | HeldAt at -> DepotTimeAt at
    | HeldOn _ -> DepotTimeOn (localTime time)

/// Eine Position des Depotbestands, wie der Abruf sie gelesen hat.
type HoldingPosition = {
    Isin: string
    Wkn: string option
    Name: string
    Quantity: decimal
    Price: HoldingPrice option
    PriceTime: HoldingTime option
    Value: Money option
    CostPrice: Money option
}

/// „Depotbestand beobachten“: was der Depotabruf dem Kassenbuch übergibt. `ObservedAt` ist der Abrufzeitpunkt in UTC,
/// `StatementTime` der Stichtag der Bank, `Total` ihr Gesamtwert.
type DepotHoldingsObservation = {
    DepotId: DepotId
    ObservedAt: DateTime
    StatementTime: HoldingTime option
    Total: Money option
    Positions: HoldingPosition list
}

/// Der Bankstand eines Kontos des Depots aus einem Depotbestand: die Summe der Positionswerte seiner Papiere, `None`,
/// wenn eine seiner Positionen keinen Wert trägt oder die Währungen abweichen (dann bleibt der alte Bankstand).
type DepotAccountBalance = {
    AccountId: LedgerAccountId
    Balance: Money option
}

/// Was „Depotbestand beobachten“ geschrieben hat: neue Papiere im Auffangkonto, die Bankstände je Konto und die
/// Bewertungsbuchungen (ledger-nwd34).
type DepotHoldingsRecorded = {
    NewSecurities: SecurityAssignment list
    Balances: DepotAccountBalance list
    Valuations: ValuationRecordedPayload list
}

/// Der Berliner Kalendertag eines Abrufzeitpunkts in UTC: der Tag des Depotbestands.
let depotDayOf (zone: TimeZoneInfo) (observedAtUtc: DateTime) : DateOnly =
    let utc = DateTime.SpecifyKind(observedAtUtc, DateTimeKind.Utc)
    DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone))

/// Ein Zeitpunkt der Bank (Ortszeit `zone`) in UTC; nur der Tag gilt ab Mitternacht. Eine Ortszeit in der Lücke der
/// Zeitumstellung (in Europe/Berlin am letzten Märzsonntag 02:00 bis 03:00) gibt es nicht, sie gilt eine Stunde später;
/// sonst würfe die Umrechnung und der Tagesbestand ginge verloren (Review banking-import-rrvwj).
let holdingTimeToUtc (zone: TimeZoneInfo) (time: HoldingTime) : DateTime =
    let local = DateTime.SpecifyKind(localTime time, DateTimeKind.Unspecified)
    let valid = if zone.IsInvalidTime local then local.AddHours 1.0 else local
    TimeZoneInfo.ConvertTimeToUtc(valid, zone)

/// Die Konten eines Depots: das Auffangkonto, dann jedes Konto mit einer Zuordnung, je einmal.
let depotAccountsOf (state: DepotState) : LedgerAccountId list =
    state.Depot.CatchAllAccountId :: (state.Assignments |> List.map (fun a -> a.AccountId))
    |> List.distinct

/// Die Summe der Positionswerte in ihrer Währung, ohne Position 0 in `fallbackCurrency`. `None`, wenn eine Position keinen
/// Wert trägt oder die Währungen abweichen.
let positionsValue (fallbackCurrency: string) (positions: HoldingPosition list) : Money option =
    let values = positions |> List.map (fun p -> p.Value)
    if values |> List.exists Option.isNone then None
    else
        let amounts = values |> List.choose id
        match amounts |> List.map (fun m -> m.Currency) |> List.distinct with
        | []
        | [ _ ] -> Some (sumMoney fallbackCurrency amounts)
        | _ -> None

/// Der Bankstand je Konto des Depots (ADR 0117 Punkt 4): die Summe der Positionswerte seiner ISINs nach der Zuordnung
/// in `state` (die neuen Papiere schon im Auffangkonto). Ein Konto ohne Position bekommt 0 in `fallbackCurrency`. Eine
/// Position, deren ISIN das Depot nicht zuordnet, zählt zum Auffangkonto. Rein.
let depotAccountBalances
    (fallbackCurrency: string)
    (state: DepotState)
    (positions: HoldingPosition list)
    : DepotAccountBalance list =
    let accountOf =
        state.Assignments |> List.map (fun a -> a.Isin, a.AccountId) |> Map.ofList
    let positionsOf account =
        positions
        |> List.filter (fun p -> (accountOf |> Map.tryFind p.Isin |> Option.defaultValue state.Depot.CatchAllAccountId) = account)
    depotAccountsOf state
    |> List.map (fun account -> { AccountId = account; Balance = positionsValue fallbackCurrency (positionsOf account) })

// ============================================
// Bewertung (ADR 0117 Punkt 5 mit den Nachträgen 2026-12-20, 2026-12-21 und 2026-12-22, ledger-nwd34)
// ============================================
// Einmal im Monat gleicht eine **Bewertungsbuchung** (`ValuationRecorded`) den Kontostand eines Kontos des Depots an
// den Marktwert seiner gezählten Papiere an. Alles hier ist rein: Zone, Bestand, Bewertungen und Überträge kommen als
// Parameter, `CommandHandlers.recordDepotHoldings` lädt und schreibt.

/// Eine Bewertung des Kontos aus dem Log: `Position` ist die Stelle ihres Ereignisses in der Ereignisreihenfolge
/// (`events.position`), `Removed`, ob die Buchung heute gelöscht ist.
type RecordedValuation = {
    Position: int64
    Payload: ValuationRecordedPayload
    Removed: bool
}

/// Ein Übertrag im Konto: Betrag (über 0 hinein, unter 0 hinaus) und die Stelle des Ereignisses, mit dem er gesetzt
/// wurde, in der Ereignisreihenfolge.
type AccountTransfer = {
    Position: int64
    Amount: Money
}

/// Was die Bewertung eines Kontos braucht: das Konto, seine gezählten Positionen aus dem Depotbestand, seine
/// Bewertungen und Überträge aus dem Log und den Kontostand (Summe der nicht gelöschten Buchungen).
type ValuationInput = {
    Account: LedgerAccount
    Counted: HoldingPosition list
    Valuations: RecordedValuation list
    Transfers: AccountTransfer list
    Balance: Money
}

/// Das Ergebnis der Bewertung eines Kontos.
type ValuationOutcome =
    /// Fällig, mit der Payload der Bewertungsbuchung.
    | ValuationDue of ValuationRecordedPayload
    /// Kein gezähltes Papier und noch keine Bewertung.
    | NothingToValue
    /// Der Monat ist schon bewertet, oder der Kurszeitpunkt ist nicht jünger als der der letzten Bewertung.
    | NotDue
    /// Der Betrag ergibt 0 Cent; der nächste Bestand im selben Monat rechnet neu.
    | ZeroAmount
    /// Keine Bewertung möglich (Position ohne Wert, verschiedene Währungen, Währung der Positionen ungleich der des
    /// Kontostands, „Zu verteilen“ fehlt), mit Grund fürs Log.
    | NotValuable of reason: string

let positionWithoutValueReason = "eine gezählte Position trägt keinen Wert"
let mixedCurrenciesReason = "die gezählten Positionen haben verschiedene Währungen"
let currencyMismatchReason = "die gezählten Positionen haben eine andere Währung als der Kontostand"
let readyToAssignMissingReason = "die Kategorie „Zu verteilen“ fehlt in der Kategorienliste"

/// Die gezählten Positionen eines Kontos: die Positionen seiner zugeordneten ISINs ohne Papiere mit der Marke „neu“
/// (ADR 0117 Nachtrag 2026-12-21 Punkt 3). Eine ISIN ohne Zuordnung zählt nicht.
let countedPositions (state: DepotState) (account: LedgerAccountId) (positions: HoldingPosition list) : HoldingPosition list =
    let counted =
        state.Assignments
        |> List.filter (fun a -> a.AccountId = account && a.Status = Classified)
        |> List.map (fun a -> a.Isin)
        |> Set.ofList
    positions |> List.filter (fun p -> counted.Contains p.Isin)

/// Stückzahl je ISIN.
let private quantitiesOf (positions: (string * decimal) list) : Map<string, decimal> =
    positions
    |> List.groupBy fst
    |> List.map (fun (isin, rows) -> isin, rows |> List.sumBy snd)
    |> Map.ofList

let private valuedQuantities (positions: ValuationPosition list) : Map<string, decimal> =
    positions |> List.map (fun p -> p.Isin, p.Quantity) |> quantitiesOf

/// Die Stückzahl je ISIN einer Bewertung.
let valuationQuantities (payload: ValuationRecordedPayload) : Map<string, decimal> = valuedQuantities payload.Positions

/// Die Stückzahl je ISIN gezählter Positionen.
let holdingQuantities (positions: HoldingPosition list) : Map<string, decimal> =
    positions |> List.map (fun p -> p.Isin, p.Quantity) |> quantitiesOf

let private liveValuations (valuations: RecordedValuation list) =
    valuations |> List.filter (fun v -> not v.Removed) |> List.sortBy (fun v -> v.Position)

/// Die **Basis-Bewertung**: die letzte nicht gelöschte Bewertung mit vollem Ausgleich (`Full`). Eine Bewertung mit
/// `PriceEffectOnly` ist nie Basis (ADR 0117 Nachtrag 2026-12-21 Punkt 1).
let baseValuation (valuations: RecordedValuation list) : RecordedValuation option =
    liveValuations valuations |> List.filter (fun v -> v.Payload.Balancing = Full) |> List.tryLast

/// Was sich seit der Basis-Bewertung geändert hat: je ISIN die Stückdifferenz gegenüber der Basis (ohne Basis zählt 0),
/// nach ISIN sortiert, und ob seitdem (Ereignisreihenfolge) ein Übertrag hinein (Betrag über 0) und einer hinaus
/// (unter 0) gesetzt wurde.
let private changesSinceBase
    (baseline: RecordedValuation option)
    (transfers: AccountTransfer list)
    (current: Map<string, decimal>)
    : (string * decimal) list * bool * bool =
    let before = baseline |> Option.map (fun b -> valuationQuantities b.Payload) |> Option.defaultValue Map.empty
    let quantity isin (map: Map<string, decimal>) = map |> Map.tryFind isin |> Option.defaultValue 0m
    let isins = Set.union (before |> Map.keys |> Set.ofSeq) (current |> Map.keys |> Set.ofSeq)
    let since =
        match baseline with
        | Some b -> transfers |> List.filter (fun t -> t.Position > b.Position)
        | None -> transfers
    isins |> Set.toList |> List.map (fun isin -> isin, quantity isin current - quantity isin before),
    since |> List.exists (fun t -> t.Amount.Amount > 0m),
    since |> List.exists (fun t -> t.Amount.Amount < 0m)

/// Je ISIN die Stückdifferenz gegenüber der Basis, die kein seitdem gesetzter Übertrag in passender Richtung deckt: für
/// mehr Stück einer hinein, für weniger einer hinaus. Nach ISIN sortiert; leer, wenn alles zugeordnet ist. Der Befund
/// der Depot-Ansicht (`unassignedTradeGap`, ledger-be7st).
let unassignedQuantityChanges
    (baseline: RecordedValuation option)
    (transfers: AccountTransfer list)
    (current: Map<string, decimal>)
    : (string * decimal) list =
    let differences, bought, sold = changesSinceBase baseline transfers current
    differences
    |> List.filter (fun (_, difference) -> (difference > 0m && not bought) || (difference < 0m && not sold))

/// Übertrag ohne Stücke im Bestand (ADR 0117 Nachtrag 2026-12-22, ledger-eaab1): seit der Basis gibt es nur Überträge
/// hinein und keine ISIN hat mehr Stück, oder nur Überträge hinaus und keine hat weniger. Bei Überträgen in beide
/// Richtungen nie.
let private transferWithoutQuantityChange
    (baseline: RecordedValuation option)
    (transfers: AccountTransfer list)
    (current: Map<string, decimal>)
    : bool =
    match changesSinceBase baseline transfers current with
    | differences, true, false -> differences |> List.forall (fun (_, difference) -> difference <= 0m)
    | differences, false, true -> differences |> List.forall (fun (_, difference) -> difference >= 0m)
    | _ -> false

/// **Kauf oder Verkauf nicht zugeordnet** für die Bewertung (ADR 0117 Punkt 5): Stücke ohne passenden Übertrag
/// (`unassignedQuantityChanges`) oder ein Übertrag ohne Stücke im Bestand (`transferWithoutQuantityChange`). Die
/// Depot-Ansicht meldet nur das erste.
let unassignedTrade
    (baseline: RecordedValuation option)
    (transfers: AccountTransfer list)
    (current: Map<string, decimal>)
    : bool =
    not (List.isEmpty (unassignedQuantityChanges baseline transfers current))
    || transferWithoutQuantityChange baseline transfers current

/// Der Berliner Kalendermonat eines Zeitpunkts in UTC.
let private monthOf (zone: TimeZoneInfo) (utc: DateTime) : int * int =
    let day = depotDayOf zone utc
    day.Year, day.Month

/// Der Kurszeitpunkt des Kontos in UTC: der jüngste Kurszeitpunkt seiner gezählten Positionen, ohne Kurszeitpunkt der
/// Stichtag, ohne Stichtag der Abrufzeitpunkt.
let accountPricedAt (zone: TimeZoneInfo) (observation: DepotHoldingsObservation) (counted: HoldingPosition list) : DateTime =
    match counted |> List.choose (fun p -> p.PriceTime) |> List.map (holdingTimeToUtc zone) with
    | [] ->
        observation.StatementTime
        |> Option.map (holdingTimeToUtc zone)
        |> Option.defaultValue (DateTime.SpecifyKind(observation.ObservedAt, DateTimeKind.Utc))
    | times -> List.max times

/// **Takt** (ADR 0117 Punkt 5, Nachtrag 2026-12-21 Punkt 2): fällig, wenn keine nicht gelöschte Bewertung im selben
/// Berliner Kalendermonat oder später liegt und der Kurszeitpunkt jünger ist als der der letzten Bewertung.
let valuationDue (zone: TimeZoneInfo) (valuations: RecordedValuation list) (pricedAt: DateTime) : bool =
    let live = liveValuations valuations
    let month = monthOf zone pricedAt
    let monthFree = live |> List.forall (fun v -> monthOf zone v.Payload.PricedAt < month)
    let younger = live |> List.forall (fun v -> pricedAt > v.Payload.PricedAt)
    monthFree && younger

let private toValuationTime (time: HoldingTime) : ValuationTime =
    match time with
    | HeldAt at -> ValuedAtTime at
    | HeldOn day -> ValuedOnDay day

let private toValuationPosition (p: HoldingPosition) (value: Money) : ValuationPosition =
    { Isin = p.Isin
      Name = p.Name
      Quantity = p.Quantity
      Price =
        p.Price
        |> Option.map (function
            | PricePerUnit money -> { Kind = UnitPrice; Amount = money.Amount; Currency = money.Currency }
            | PriceInPercent percent -> { Kind = PercentPrice; Amount = percent; Currency = value.Currency })
      PriceTime = p.PriceTime |> Option.map toValuationTime
      Value = value }

/// Wert je Stück aus dem Positionswert (damit ein Kurs in Prozent ohne Sonderfall geht); ohne Stück 0.
let private unitValue (quantity: decimal) (value: Money) : decimal =
    if quantity = 0m then 0m else value.Amount / quantity

/// Wert je Stück je ISIN einer Bewertung.
let private unitValuesOf (positions: ValuationPosition list) : Map<string, decimal> =
    positions
    |> List.groupBy (fun p -> p.Isin)
    |> List.map (fun (isin, rows) ->
        isin, unitValue (rows |> List.sumBy (fun p -> p.Quantity)) { (List.head rows).Value with Amount = rows |> List.sumBy (fun p -> p.Value.Amount) })
    |> Map.ofList

/// Der Kurseffekt (`PriceEffectOnly`): je ISIN der Basis Stück der Basis × (Wert je Stück jetzt minus Wert je Stück der
/// letzten Bewertung, ohne die ISIN dort der der Basis), summiert. Eine ISIN, die jetzt fehlt, trägt nichts bei.
let private priceEffect
    (baseline: RecordedValuation)
    (last: RecordedValuation)
    (now: ValuationPosition list)
    : decimal =
    let baseUnits = unitValuesOf baseline.Payload.Positions
    let lastUnits = unitValuesOf last.Payload.Positions
    let nowUnits = unitValuesOf now
    valuationQuantities baseline.Payload
    |> Map.toList
    |> List.sumBy (fun (isin, quantity) ->
        match Map.tryFind isin nowUnits, Map.tryFind isin lastUnits |> Option.orElse (Map.tryFind isin baseUnits) with
        | Some unitNow, Some unitBefore -> quantity * (unitNow - unitBefore)
        | _ -> 0m)

/// Auf Cent, kaufmännisch.
let private toCents (amount: decimal) : decimal = Math.Round(amount, 2, MidpointRounding.AwayFromZero)

/// Der Betrag einer Bewertung und sein Ausgleich, ohne Rücksicht auf den Takt, auf Cent. Außerhalb des Budgets immer
/// Marktwert der gezählten Positionen minus Kontostand (`Full`). Im Budget-Konto ebenso, solange kein Kauf oder Verkauf
/// unzugeordnet ist und kein Übertrag ohne Stücke im Bestand steht (`unassignedTrade`), sonst nur der Kurseffekt auf die
/// Stückzahl der Basis (`PriceEffectOnly`), ohne Basis 0. Ohne Position und ohne lebende Bewertung gibt es nichts zu
/// bewerten, der Betrag ist 0 (`valueAccount` endet dann mit `NothingToValue`). Für die Buchung (`valueAccount`) und
/// ihre Ankündigung im Kopf (`depotAccountView`, ledger-qg85z).
let private valuationAmount
    (account: LedgerAccount)
    (valuations: RecordedValuation list)
    (transfers: AccountTransfer list)
    (balance: Money)
    (positions: ValuationPosition list)
    : ValuationBalancing * Money =
    let full = (positions |> List.sumBy (fun p -> p.Value.Amount)) - balance.Amount
    let live = liveValuations valuations
    let balancing, amount =
        match account.BudgetAxis with
        | _ when positions.IsEmpty && live.IsEmpty -> Full, 0m
        | OutsideBudget -> Full, full
        | InBudget ->
            let baseline = baseValuation valuations
            if not (unassignedTrade baseline transfers (valuedQuantities positions)) then Full, full
            else
                match baseline, List.tryLast live with
                | Some b, Some last -> PriceEffectOnly, priceEffect b last positions
                | _ -> PriceEffectOnly, 0m
    balancing, { balance with Amount = toCents amount }

/// **KontoBewerten** für ein Konto des Depots (ADR 0117 Punkt 5 mit den Nachträgen 2026-12-20 Punkt 5, 2026-12-21 und
/// 2026-12-22): Marktwert der gezählten Positionen, Kurszeitpunkt des Kontos, Takt, dann der Betrag
/// (`valuationAmount`). Im Budget-Konto mit der Kategorie `readyToAssign`, außerhalb ohne. Datum ist der Berliner Tag des
/// Kurszeitpunkts. Rein.
let valueAccount
    (zone: TimeZoneInfo)
    (observation: DepotHoldingsObservation)
    (readyToAssign: CategoryRef option)
    (input: ValuationInput)
    : ValuationOutcome =
    let live = liveValuations input.Valuations
    match input.Counted, live with
    | [], [] -> NothingToValue
    | counted, _ ->
    let values = counted |> List.map (fun p -> p.Value)
    let amounts = values |> List.choose id
    if amounts.Length <> values.Length then NotValuable positionWithoutValueReason
    elif (amounts |> List.map (fun m -> m.Currency) |> List.distinct |> List.length) > 1 then NotValuable mixedCurrenciesReason
    elif amounts |> List.exists (fun m -> m.Currency <> input.Balance.Currency) then NotValuable currencyMismatchReason
    else
    let marketValue = sumMoney input.Balance.Currency amounts
    let pricedAt = accountPricedAt zone observation counted
    if not (valuationDue zone input.Valuations pricedAt) then NotDue
    else
    let positions = List.map2 toValuationPosition counted amounts
    let balancing, amount = valuationAmount input.Account input.Valuations input.Transfers input.Balance positions
    let category =
        match input.Account.BudgetAxis with
        | OutsideBudget -> Ok None
        | InBudget ->
            match readyToAssign with
            | Some category -> Ok (Some category)
            | None -> Error readyToAssignMissingReason
    match amount.Amount, category with
    | 0m, _ -> ZeroAmount
    | _, Error reason -> NotValuable reason
    | _, Ok category ->
        let day = depotDayOf zone pricedAt
        ValuationDue {
            AccountId = input.Account.Id
            Date = DateTime(day.Year, day.Month, day.Day)
            Amount = amount
            Category = category
            MarketValue = marketValue
            BalanceBefore = input.Balance
            Balancing = balancing
            PricedAt = pricedAt
            ObservedAt = DateTime.SpecifyKind(observation.ObservedAt, DateTimeKind.Utc)
            StatementTime = observation.StatementTime |> Option.map toValuationTime
            Positions = positions
        }

/// Formt das Ereignis einen Übertrag an dieser Buchung (setzt ihn, verbindet sie als andere Seite, legt sie als
/// Gegenbuchung an, verschiebt sie hierher oder holt sie beim erneuten Setzen nach dem Aufheben zurück)? Das jüngste solche
/// Ereignis ist der Zeitpunkt, zu dem der Übertrag im Konto gesetzt wurde. `previous` ist das Ereignis davor an derselben
/// Buchung, `valuedSince` sagt, ob seitdem eine lebende Bewertung des Kontos geschrieben wurde.
let private setsTransfer (previous: LedgerEventBody option) (valuedSince: bool) (body: LedgerEventBody) : bool =
    match body with
    // ledger-w2gaw: eine Bewertung zwischen Aufheben und erneutem Setzen kannte die Seite nicht. Ohne eine solche kennt die
    // letzte Bewertung den Übertrag schon, dann bleibt die alte Stelle, ebenso nach dem Löschen und Wiederherstellen.
    | TransferCounterpartRestoredInBb _ ->
        match previous with
        | Some (TransferCounterpartRemovedInBb p) -> p.Reason = TransferCleared && valuedSince
        | _ -> false
    | EntryTransferTargetSetInBb _
    | TransferCounterpartAddedInBb _
    | TransferCounterpartLinkedInBb _
    | TransferCounterpartMovedInBb _
    | EntryTookOverTransferCounterpartOnImport _
    | EntryTransferCounterpartObservedInYnab _ -> true
    | _ -> false

/// Bewertungen und Überträge eines Kontos aus seinen Buchungen (heutiger Zustand) und deren Ereignissen mit ihrer Stelle
/// in der Ereignisreihenfolge. Ein Übertrag zählt, solange die Buchung nicht gelöscht und heute ein Übertrag ist; seine
/// Stelle ist die des jüngsten Ereignisses, das ihn gesetzt hat (ohne ein solches die des ersten Ereignisses). Rein.
let accountHistory
    (entries: Entry list)
    (events: (int64 * LedgerEvent) list)
    : RecordedValuation list * AccountTransfer list =
    let eventsOf = events |> List.groupBy (fun (_, e) -> e.EntryId) |> Map.ofList
    let valuations =
        entries
        |> List.collect (fun entry ->
            eventsOf
            |> Map.tryFind entry.Id
            |> Option.defaultValue []
            |> List.choose (fun (position, e) ->
                match e.Body with
                | ValuationRecorded payload -> Some { Position = position; Payload = payload; Removed = entry.Removal.IsSome }
                | _ -> None))
    let transfers =
        entries
        |> List.filter (fun e -> e.Removal.IsNone && (e.TransferAccountId.IsSome || e.TransferEntryId.IsSome))
        |> List.choose (fun entry ->
            let own = eventsOf |> Map.tryFind entry.Id |> Option.defaultValue [] |> List.sortBy fst
            let previous = None :: (own |> List.map Some)
            let valuedBetween from until =
                valuations |> List.exists (fun v -> not v.Removed && v.Position > from && v.Position < until)
            let setting =
                List.zip (List.truncate own.Length previous) own
                |> List.filter (fun (before, (position, e)) ->
                    let valuedSince = before |> Option.exists (fun (at, _) -> valuedBetween at position)
                    setsTransfer (before |> Option.map (fun (_, b) -> b.Body)) valuedSince e.Body)
                |> List.tryLast
                |> Option.map snd
            match setting |> Option.orElse (List.tryHead own) with
            | Some (position, _) -> Some { Position = position; Amount = entry.Amount }
            | None -> None)
    valuations, transfers

/// Warum eine gelöschte Bewertung nicht zurückkommt: sie und eine lebende Bewertung des Kontos schließen sich aus.
type ValuationRestoreConflict =
    /// Die lebende ist die spätere, sie hat ohne die gelöschte ausgeglichen.
    | ValuedSinceDeletion
    /// Die lebende ist die frühere, die gelöschte hat ohne sie ausgeglichen.
    | EarlierValuationIsBack

/// Schließt sich die gelöschte Bewertung `deleted` mit einer lebenden desselben Kontos aus (ledger-qg85z)? Zwei
/// Bewertungen schließen sich aus, wenn die frühere gelöscht war, als die spätere geschrieben wurde (Ereignisreihenfolge):
/// die spätere enthält dann den Betrag der früheren, zusammen zählten beide doppelt. Rechnete die spätere mit der
/// früheren, gehören beide in den Stand. `entries` und `events` wie in `accountHistory`. Rein.
let valuationRestoreConflict
    (deleted: EntryId)
    (entries: Entry list)
    (events: (int64 * LedgerEvent) list)
    : ValuationRestoreConflict option =
    let valuedAt =
        events
        |> List.choose (fun (position, e) -> match e.Body with ValuationRecorded _ -> Some (e.EntryId, position) | _ -> None)
        |> Map.ofList
    let wasDeletedAt (position: int64) (entryId: EntryId) =
        events
        |> List.filter (fun (at, e) -> e.EntryId = entryId && at < position)
        |> List.sortBy fst
        |> List.map snd
        |> pendingDeletionIn
        |> Option.isSome
    let conflictWith (own: int64) (living: EntryId, position: int64) =
        if position > own && wasDeletedAt position deleted then Some ValuedSinceDeletion
        elif position < own && wasDeletedAt own living then Some EarlierValuationIsBack
        else None
    let living =
        entries
        |> List.filter (fun e -> e.Removal.IsNone && e.Id <> deleted)
        |> List.choose (fun e -> valuedAt |> Map.tryFind e.Id |> Option.map (fun position -> e.Id, position))
    valuedAt |> Map.tryFind deleted |> Option.bind (fun own -> living |> List.tryPick (conflictWith own))

/// Der Stand eines Kontos: die Summe seiner nicht gelöschten Buchungen in EUR. Für die Bewertung
/// (`CommandHandlers.recordDepotHoldings`) und die Lesesicht der Depot-Ansicht (`QueryHandlers.getDepotAccountView`).
let accountBalance (entries: Entry list) : Money =
    entries |> List.filter (fun e -> e.Removal.IsNone) |> List.map (fun e -> e.Amount) |> sumMoney "EUR"

// ============================================
// Depot-Ansicht (ledger-be7st, angezeigt erst mit ledger-qj7tk)
// ============================================
// Die Lesesicht eines Kontos des Depots aus dem jüngsten Depotbestand: Positionen mit Einstand und Gewinn/Verlust
// (ADR 0117 Punkt 7, nur angezeigt, nie gebucht), Summen, Kurswert gegenüber dem Stand und im Budget-Konto der Befund
// „Kauf oder Verkauf nicht zugeordnet“ mit Kauf-Kandidat. Rein; `QueryHandlers.getDepotAccountView` lädt.

/// Der **Einstand** einer Position (ADR 0117 Punkt 7): Stück × Einstandskurs, bei Kurs in Prozent Nennwert ×
/// Einstandskurs / 100, auf Cent. `None` ohne Einstandskurs.
let positionCost (position: HoldingPosition) : Money option =
    position.CostPrice
    |> Option.map (fun costPrice ->
        let amount =
            match position.Price with
            | Some (PriceInPercent _) -> position.Quantity * costPrice.Amount / 100m
            | Some (PricePerUnit _)
            | None -> position.Quantity * costPrice.Amount
        { Amount = toCents amount; Currency = costPrice.Currency })

/// Gewinn/Verlust absolut (Wert minus Einstand) und in Prozent vom Einstand; `None`, wenn Wert oder Einstand fehlen oder
/// die Währungen abweichen, der Prozentwert auch bei Einstand 0.
let private gainOf (value: Money option) (cost: Money option) : Money option * decimal option =
    match value, cost with
    | Some v, Some c when v.Currency = c.Currency ->
        let gain = { Amount = v.Amount - c.Amount; Currency = v.Currency }
        Some gain, (if c.Amount = 0m then None else Some (gain.Amount / c.Amount * 100m))
    | _ -> None, None

/// Die Positionen eines Kontos im Depotbestand, mit und ohne Marke „neu“: die seiner zugeordneten ISINs; im
/// Auffangkonto dazu jede ISIN ohne Zuordnung (wie beim Bankstand, `depotAccountBalances`).
let accountPositions (state: DepotState) (account: LedgerAccountId) (positions: HoldingPosition list) : HoldingPosition list =
    let accountOf = state.Assignments |> List.map (fun a -> a.Isin, a.AccountId) |> Map.ofList
    positions
    |> List.filter (fun p -> (accountOf |> Map.tryFind p.Isin |> Option.defaultValue state.Depot.CatchAllAccountId) = account)

/// Der Abstand, den ein Kauf-Kandidat höchstens zum erwarteten Betrag haben darf: 2 % (Entscheidung Roman 2026-12-21).
let purchaseCandidateTolerance = 0.02m

/// **Kauf-Kandidat** zu „Kauf oder Verkauf nicht zugeordnet“ (ledger-be7st): die eine Buchung, die zu einem Kauf
/// oder Verkauf passt. Gesucht wird unter den Buchungen auf Konten im Budget
/// (`budgetAccounts`) außer dem Depot-Konto selbst eine nicht gelöschte Buchung ohne Übertrag und ohne Split, mit
/// Buchungsdatum ab dem Tag der Basis-Bewertung (ohne Basis jede), deren Betrag in Gegenrichtung zu `expected` liegt
/// (ein Kauf, `expected` über 0, ist auf dem Budget-Konto eine Ausgabe) und höchstens 2 % von dessen Betrag abweicht.
/// `expected` ist Stückdifferenz × aktueller Wert je Stück. Genau ein Treffer ist der Kandidat, sonst keiner.
let purchaseCandidate
    (depotAccount: LedgerAccountId)
    (budgetAccounts: Set<LedgerAccountId>)
    (baseline: RecordedValuation option)
    (expected: decimal)
    (entries: Entry list)
    : Entry option =
    let since = baseline |> Option.map (fun b -> b.Payload.Date.Date)
    let fits (entry: Entry) =
        entry.AccountId <> depotAccount
        && budgetAccounts.Contains entry.AccountId
        && entry.Removal.IsNone
        && entry.TransferAccountId.IsNone
        && entry.TransferEntryId.IsNone
        && entry.Splits.IsEmpty
        && (since |> Option.forall (fun day -> entry.Date.Date >= day))
        && Math.Sign entry.Amount.Amount = -(Math.Sign expected)
        && abs (abs entry.Amount.Amount - abs expected) <= purchaseCandidateTolerance * abs expected
    if expected = 0m then None
    else
        match entries |> List.filter fits with
        | [ single ] -> Some single
        | _ -> None

/// Ein nicht zugeordneter Kauf oder Verkauf eines Papiers im Budget-Konto: ISIN, Name, Stückdifferenz (über 0 mehr,
/// unter 0 weniger Stück als bei der Basis), aktueller Wert je Stück (aus dem Positionswert, `None` ohne Position oder
/// ohne Wert) und die Basis-Bewertung.
type UnassignedTradeGap = {
    Isin: string
    SecurityName: string
    QuantityDifference: decimal
    UnitValue: decimal option
    Baseline: RecordedValuation option
}

/// Der Befund „Kauf oder Verkauf nicht zugeordnet“ eines Kontos: Stücke ohne passenden Übertrag
/// (`unassignedQuantityChanges` über die gezählten Positionen), ohne den Fall „Übertrag ohne Stücke“ der Bewertung. Nur
/// im Budget-Konto, außerhalb nie (ADR 0117 Nachtrag 2026-12-20 Punkt 5). Bei mehreren Papieren das erste nach ISIN.
let unassignedTradeGap
    (account: LedgerAccount)
    (valuations: RecordedValuation list)
    (transfers: AccountTransfer list)
    (counted: HoldingPosition list)
    : UnassignedTradeGap option =
    match account.BudgetAxis with
    | OutsideBudget -> None
    | InBudget ->
        let baseline = baseValuation valuations
        match unassignedQuantityChanges baseline transfers (holdingQuantities counted) with
        | [] -> None
        | (isin, difference) :: _ ->
            let rows = counted |> List.filter (fun p -> p.Isin = isin)
            let quantity = rows |> List.sumBy (fun p -> p.Quantity)
            let values = rows |> List.map (fun p -> p.Value)
            let unitValue =
                match rows, values |> List.choose id with
                | [], _ -> None
                | _, amounts when amounts.Length = values.Length && quantity <> 0m ->
                    Some ((amounts |> List.sumBy (fun m -> m.Amount)) / quantity)
                | _ -> None
            let name =
                match rows with
                | first :: _ -> first.Name
                | [] ->
                    baseline
                    |> Option.bind (fun b -> b.Payload.Positions |> List.tryFind (fun p -> p.Isin = isin))
                    |> Option.map (fun p -> p.Name)
                    |> Option.defaultValue isin
            Some { Isin = isin; SecurityName = name; QuantityDifference = difference; UnitValue = unitValue; Baseline = baseline }

/// Die Kursänderung seit der letzten Bewertung auf die Stückzahl der Basis (der Betrag, den eine Bewertung mit
/// `PriceEffectOnly` buchen würde), auf Cent. `None` ohne Basis oder wenn eine gezählte Position keinen Wert trägt.
let priceChangeSinceValuation (valuations: RecordedValuation list) (counted: HoldingPosition list) : Money option =
    let values = counted |> List.map (fun p -> p.Value)
    let amounts = values |> List.choose id
    match baseValuation valuations, List.tryLast (liveValuations valuations) with
    | Some baseline, Some last when amounts.Length = values.Length ->
        let now = List.map2 toValuationPosition counted amounts
        Some { Amount = toCents (priceEffect baseline last now); Currency = baseline.Payload.MarketValue.Currency }
    | _ -> None

/// Die Bank eines Depots, wie die Ansicht sie nennt.
let depotBankName =
    function
    | IngBank -> "ING"
    | ConsorsBank -> "Consors"

/// Die letzten vier Ziffern der Depotnummer, nie die ganze Nummer: bei vier oder weniger Zeichen leer.
let depotNumberEnd (depotNumber: string) : string =
    if depotNumber.Length > 4 then depotNumber.Substring(depotNumber.Length - 4) else ""

/// Was die Lesesicht der Depot-Ansicht braucht: Depot, Konto, jüngster Depotbestand (falls es einen gibt), Bewertungen
/// und Überträge des Kontos, Kontostand und der Befund „Kauf oder Verkauf nicht zugeordnet“ (`unassignedTradeGap`,
/// einmal im QueryHandler gerechnet) samt Kauf-Kandidat, falls es genau einen gibt.
type DepotAccountViewInput = {
    State: DepotState
    Account: LedgerAccount
    Latest: DepotHoldingsObservation option
    Valuations: RecordedValuation list
    Transfers: AccountTransfer list
    Balance: Money
    Gap: (UnassignedTradeGap * Entry option) option
}

let private toPriceView (price: HoldingPrice) : DepotPriceView =
    match price with
    | PricePerUnit money -> DepotPricePerUnit money
    | PriceInPercent percent -> DepotPriceInPercent percent

/// Die Lesesicht der Depot-Ansicht eines Kontos (ledger-be7st). Positionen aus dem jüngsten Depotbestand nach der
/// heutigen Zuordnung (ein frisch eingeordnetes Papier steht sofort im neuen Konto). Summen: Wert über die Positionen
/// mit Wert, Einstand über die mit Einstand, Gewinn/Verlust über die mit beidem. Kurswert, Kurszeitpunkt und
/// Kursänderung zählen wie die Bewertung nur Papiere ohne Marke „neu“. Eine Summe über Beträge in einer anderen Währung
/// als der des Kontostands ist `None` (wie der Kurswert), statt still zu addieren. Rein.
let depotAccountView (zone: TimeZoneInfo) (input: DepotAccountViewInput) : DepotAccountView =
    let (DepotId depotId) = input.State.Depot.Id
    let (LedgerAccountId accountId) = input.Account.Id
    let positions = input.Latest |> Option.map (fun o -> o.Positions) |> Option.defaultValue []
    let shown = accountPositions input.State input.Account.Id positions
    let counted = countedPositions input.State input.Account.Id positions
    let newIsins =
        input.State.Assignments |> List.filter (fun a -> a.Status = Unclassified) |> List.map (fun a -> a.Isin) |> Set.ofList
    let currency = input.Balance.Currency
    let rows =
        shown
        |> List.map (fun p ->
            let cost = positionCost p
            let gain, gainPercent = gainOf p.Value cost
            ({ Isin = p.Isin
               Wkn = p.Wkn
               Name = p.Name
               Quantity = p.Quantity
               Price = p.Price |> Option.map toPriceView
               PriceTime = p.PriceTime |> Option.map toTimeView
               Value = p.Value
               CostPrice = p.CostPrice
               Cost = cost
               Gain = gain
               GainPercent = gainPercent
               IsNew = newIsins.Contains p.Isin } : DepotPositionView))
    let inCurrency (amounts: Money list) = amounts |> List.forall (fun m -> m.Currency = currency)
    let totalValue =
        let values = rows |> List.choose (fun r -> r.Value)
        if inCurrency values then Some (sumMoney currency values) else None
    let totalCost =
        match rows |> List.choose (fun r -> r.Cost) with
        | [] -> None
        | costs when inCurrency costs -> Some (sumMoney currency costs)
        | _ -> None
    let withGain = rows |> List.choose (fun r -> match r.Gain, r.Cost with | Some g, Some c -> Some (g, c) | _ -> None)
    let totalGain, totalGainPercent =
        match withGain with
        | [] -> None, None
        | pairs when not (inCurrency (pairs |> List.map snd)) -> None, None
        | pairs ->
            let gain = sumMoney currency (pairs |> List.map fst)
            let cost = pairs |> List.sumBy (fun (_, c) -> c.Amount)
            Some gain, (if cost = 0m then None else Some (gain.Amount / cost * 100m))
    let valued =
        let values = counted |> List.map (fun p -> p.Value)
        let amounts = values |> List.choose id
        if amounts.Length <> values.Length || amounts |> List.exists (fun m -> m.Currency <> currency) then None
        else Some (List.map2 toValuationPosition counted amounts)
    let marketValue = valued |> Option.map (List.map (fun p -> p.Value) >> sumMoney currency)
    let valuedOn = liveValuations input.Valuations |> List.tryLast |> Option.map (fun v -> v.Payload.Date)
    let unassigned =
        input.Gap
        |> Option.map (fun (gap, candidate) ->
            ({ Isin = gap.Isin
               SecurityName = gap.SecurityName
               QuantityDifference = gap.QuantityDifference
               BaseValuationDate = gap.Baseline |> Option.map (fun b -> b.Payload.Date)
               Candidate =
                 candidate
                 |> Option.map (fun entry ->
                     let (EntryId entryId) = entry.Id
                     let (LedgerAccountId candidateAccount) = entry.AccountId
                     { EntryId = entryId; AccountId = candidateAccount }) } : DepotUnassignedTradeView))
    { AccountId = accountId
      DepotId = depotId
      OnBudget = (input.Account.BudgetAxis = InBudget)
      Positions = rows
      TotalValue = totalValue
      TotalCost = totalCost
      TotalGain = totalGain
      TotalGainPercent = totalGainPercent
      Balance = input.Balance
      ValuedOn = valuedOn
      MarketValue = marketValue
      MarketValueOverBalance = marketValue |> Option.map (fun m -> { m with Amount = m.Amount - input.Balance.Amount })
      NextValuation =
        valued |> Option.map (valuationAmount input.Account input.Valuations input.Transfers input.Balance >> snd)
      PricedAt = input.Latest |> Option.map (fun o -> accountPricedAt zone o counted)
      PriceChangeSinceValuation = priceChangeSinceValuation input.Valuations counted
      Fetch =
        { Bank = depotBankName input.State.Depot.Bank
          DepotNumberEnd = depotNumberEnd input.State.Depot.DepotNumber
          FetchedAt = input.Latest |> Option.map (fun o -> DateTime.SpecifyKind(o.ObservedAt, DateTimeKind.Utc)) }
      UnassignedTrade = unassigned }
