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
open Ledger.Domain

/// Die Id eines Depots.
type DepotId = DepotId of Guid

/// Die Bank eines Depots (ADR 0117 Punkt 10). Heute nur die ING; Consors kommt erst nach seiner Sonde.
type DepotBank = | IngBank

let depotBankToText =
    function
    | IngBank -> "ing"

let depotBankFromText =
    function
    | "ing" -> IngBank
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
/// Groß- und Kleinschreibung und Leerzeichen am Rand. Öffentlich für die Prüfung vor „Depot einrichten“ in der Karte ING
/// (banking-import-h6qw5), damit Regel und Satz dieselben bleiben.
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
// des Tages ersetzt den des Tages, alle Tage bleiben für den Verlauf. Kein Ereignis, keine Buchung; die
// Bewertungsbuchung kommt mit ledger-nwd34.

/// Kurs einer Position im Depotbestand: je Stück als Betrag oder in Prozent vom Nennwert.
type HoldingPrice =
    | PricePerUnit of Money
    | PriceInPercent of decimal

/// Ein Zeitpunkt aus dem Depotbestand, Ortszeit der Bank: Tag mit Uhrzeit oder nur der Tag.
type HoldingTime =
    | HeldAt of DateTime
    | HeldOn of DateOnly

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

/// Was „Depotbestand beobachten“ geschrieben hat: neue Papiere im Auffangkonto und die Bankstände je Konto.
type DepotHoldingsRecorded = {
    NewSecurities: SecurityAssignment list
    Balances: DepotAccountBalance list
}

/// Der Berliner Kalendertag eines Abrufzeitpunkts in UTC: der Tag des Depotbestands.
let depotDayOf (zone: TimeZoneInfo) (observedAtUtc: DateTime) : DateOnly =
    let utc = DateTime.SpecifyKind(observedAtUtc, DateTimeKind.Utc)
    DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone))

/// Ein Zeitpunkt der Bank (Ortszeit `zone`) in UTC; nur der Tag gilt ab Mitternacht. Eine Ortszeit in der Lücke der
/// Zeitumstellung (in Europe/Berlin am letzten Märzsonntag 02:00 bis 03:00) gibt es nicht, sie gilt eine Stunde später;
/// sonst würfe die Umrechnung und der Tagesbestand ginge verloren (Review banking-import-rrvwj).
let holdingTimeToUtc (zone: TimeZoneInfo) (time: HoldingTime) : DateTime =
    let local =
        match time with
        | HeldAt at -> at
        | HeldOn day -> day.ToDateTime(TimeOnly.MinValue)
    let local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified)
    let valid = if zone.IsInvalidTime local then local.AddHours 1.0 else local
    TimeZoneInfo.ConvertTimeToUtc(valid, zone)

/// Die Konten eines Depots: das Auffangkonto, dann jedes Konto mit einer Zuordnung, je einmal.
let depotAccountsOf (state: DepotState) : LedgerAccountId list =
    state.Depot.CatchAllAccountId :: (state.Assignments |> List.map (fun a -> a.AccountId))
    |> List.distinct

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
    |> List.map (fun account ->
        let values = positionsOf account |> List.map (fun p -> p.Value)
        let balance =
            if values |> List.exists Option.isNone then None
            else
                let amounts = values |> List.choose id
                match amounts |> List.map (fun m -> m.Currency) |> List.distinct with
                | [] -> Some { Amount = 0m; Currency = fallbackCurrency }
                | [ _ ] -> Some (sumMoney fallbackCurrency amounts)
                | _ -> None
        { AccountId = account; Balance = balance })
