/// Vermögen (ledger-xk67j, ADR 0117): die Stände aller Konten je Stichtag, getrennt nach im Budget und außerhalb.
///
/// Ein Bankkonto und Bar zählen die Summe ihrer Buchungen bis zum Stichtag. Ein Wertpapierkonto zählt den Wert seiner
/// Papiere aus dem jüngsten Depotbestand bis zum Stichtag, auch der Papiere mit der Marke „neu“. Vor seinem ersten
/// Depotbestand zählt auch ein Wertpapierkonto seine Buchungen, damit kein Geld verschwindet, das schon im Konto liegt.
///
/// Nach dem Tag des Bestands zählen die Überträge des Kontos bis zum Stichtag dazu (Entscheidung Roman 2026-12-22): Geld,
/// das schon vom Giro weg ist, steht sonst bis zum nächsten Abruf nirgends. Bewertungen und andere Buchungen zählen nicht.
/// Bekannte Grenze: Enthält der Bestand das Papier schon vor dem Buchungsdatum des Übertrags, zählt der Betrag bis zum
/// nächsten Abruf doppelt.
///
/// Rein, ohne I/O: Buchungen, Depotbestände und „heute“ kommen als Parameter, `QueryHandlers.getWealthWith` lädt.
module Ledger.Wealth

open System
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Depot

/// Ein Stichtag: der Tag, bis zu dem gezählt wird, und ob es heute ist.
type KeyDate = { Day: DateTime; IsToday: bool }

/// Die Stichtage von Monat `first` bis Monat `last` (Monatserste), ältester zuerst, und ob sie je Jahresende stehen. Bis
/// 24 Monate (`WealthMaxMonthlyPoints`) einer je Monatsende, darüber einer je Jahresende. Im laufenden Monat gilt statt des Monatsendes `today`.
let keyDates (today: DateTime) (first: DateTime) (last: DateTime) : bool * KeyDate list =
    let months =
        List.init ((last.Year - first.Year) * 12 + last.Month - first.Month + 1) (fun i -> first.AddMonths i)
    let isCurrent (month: DateTime) = month.Year = today.Year && month.Month = today.Month
    let yearly = months.Length > WealthMaxMonthlyPoints
    let shown = if yearly then months |> List.filter (fun m -> m.Month = 12 || isCurrent m) else months
    yearly,
    shown
    |> List.map (fun month ->
        if isCurrent month then { Day = today.Date; IsToday = true }
        else { Day = month.AddMonths(1).AddDays(-1.0); IsToday = false })

/// Der Bestand eines Depots an einem Tag: seine Positionen und der Stichtag der Bank.
type HoldingsOfDay = {
    Day: DateOnly
    StatementTime: HoldingTime option
    Positions: HoldingPosition list
}

/// Ein Depot mit der heutigen Zuordnung seiner Papiere und allen Depotbeständen, ältester zuerst.
type DepotHistory = {
    State: DepotState
    Holdings: HoldingsOfDay list
}

/// Was die Rechnung braucht: die Konten in der Folge der Anzeige, jede nicht gelöschte Buchung und die Depots.
type WealthInput = {
    Accounts: LedgerAccount list
    Bookings: DatedAmount list
    Depots: DepotHistory list
}

/// Der Wert eines Kontos aus einem Depotbestand mit dem Kurszeitpunkt dazu.
type private ValuedHoldings = { Day: DateOnly; Value: Money; PricedAt: DepotTimeView }

/// Der jüngste Kurszeitpunkt der Positionen, ohne Kurszeitpunkt der Stichtag der Bank, ohne Stichtag der Tag des Bestands.
let private pricedAt (holdings: HoldingsOfDay) (positions: HoldingPosition list) : DepotTimeView =
    match positions |> List.choose (fun p -> p.PriceTime) with
    | [] -> holdings.StatementTime |> Option.defaultValue (HeldOn holdings.Day) |> toTimeView
    | times -> times |> List.maxBy localTime |> toTimeView

/// Die Werte eines Kontos aus den Depotbeständen seines Depots, ältester zuerst, ab dem ersten Bestand mit einem seiner
/// Papiere. Danach zählt auch ein Bestand ohne Papier (alles verkauft: 0). Ein Bestand, dessen Wert sich nicht in Euro
/// rechnen lässt (Position ohne Wert, andere Währung), fehlt hier: dann gilt der davor.
let private valuedHoldings (depots: DepotHistory list) (account: LedgerAccountId) : ValuedHoldings list =
    depots
    |> List.filter (fun d -> depotAccountsOf d.State |> List.contains account)
    |> List.collect (fun depot ->
        depot.Holdings
        |> List.map (fun h -> h, accountPositions depot.State account h.Positions)
        |> List.skipWhile (fun (_, positions) -> positions.IsEmpty)
        |> List.choose (fun (h, positions) ->
            positionsValue "EUR" positions
            |> Option.filter (fun value -> value.Currency = "EUR")
            |> Option.map (fun value -> { Day = h.Day; Value = value; PricedAt = pricedAt h positions })))

/// Der Stand eines Kontos an einem Stichtag: der jüngste Wert aus einem Depotbestand und die Überträge nach dessen Tag,
/// ohne Bestand die Buchungen. `bookings` sind seine Buchungen, `valued` seine Werte aus Depotbeständen.
let private standAt (isSecurities: bool) (bookings: DatedAmount list) (valued: ValuedHoldings list) (day: DateTime) : WealthStand =
    let untilDay = bookings |> List.filter (fun b -> b.Day.Date <= day.Date)
    match valued |> List.filter (fun v -> v.Day <= DateOnly.FromDateTime day) |> List.tryLast with
    | Some latest ->
        let transfers = untilDay |> List.filter (fun b -> b.IsTransfer && DateOnly.FromDateTime b.Day > latest.Day) |> List.map (fun b -> b.Amount)
        StandOf (sumMoney "EUR" (latest.Value :: transfers), Some latest.PricedAt)
    | None ->
        let booked = untilDay |> List.map (fun b -> b.Amount) |> sumMoney "EUR"
        if isSecurities && booked.Amount = 0m then NoHoldingsYet else StandOf (booked, None)

let private amountOf (stand: WealthStand) : Money option =
    match stand with
    | StandOf (amount, _) -> Some amount
    | NoHoldingsYet -> None

let private monthKeyOf (day: DateTime) : string = Shared.Budgeting.monthOfNumber (day.Year * 12 + day.Month - 1)

/// Das Vermögen je Stichtag im Zeitraum `first` bis `last` (Monatserste). Ein Konto mit Buchungen, aber ohne Zeile in
/// `Accounts` steht als eigene Zeile ohne Namen im Budget. Ein geschlossenes Konto und eines ohne Zeile stehen nur an den
/// Stichtagen, an denen ihr Stand nicht 0 ist.
let wealthView (today: DateTime) (first: DateTime) (last: DateTime) (input: WealthInput) : WealthView =
    let bookingsOf =
        input.Bookings |> List.groupBy (fun b -> b.AccountId) |> Map.ofList
    let known = input.Accounts |> List.map (fun a -> a.Id) |> Set.ofList
    let outside = outsideBudgetAccountIds input.Accounts
    let withoutRow = bookingsOf |> Map.toList |> List.map fst |> List.filter (fun id -> not (known.Contains id))
    // Je Konto: Id, Name, ob es auch mit Stand 0 dasteht, seine Werte aus Depotbeständen und sein Stand je Tag.
    let accounts =
        [ for account in input.Accounts do
              let isSecurities = account.Kind = SecuritiesAccount
              account.Id, Some account.Name, not account.Closed, isSecurities
          for id in withoutRow do
              id, None, false, false ]
        |> List.map (fun (id, name, always, isSecurities) ->
            let bookings = bookingsOf |> Map.tryFind id |> Option.defaultValue []
            let valued = valuedHoldings input.Depots id
            id, name, always, valued, standAt isSecurities bookings valued)
    let yearly, dates = keyDates today first last
    let point (date: KeyDate) : WealthPoint =
        let shown =
            accounts
            |> List.choose (fun (id, name, always, _, stand) ->
                let stand = stand date.Day
                let (LedgerAccountId accountId) = id
                let hasMoney = amountOf stand |> Option.exists (fun m -> m.Amount <> 0m)
                if always || hasMoney then
                    Some { AccountId = accountId; Name = name; OnBudget = not (outside.Contains id); Stand = stand }
                else
                    None)
        let sumOf (rows: WealthAccount list) : Money option =
            match rows |> List.choose (fun a -> amountOf a.Stand) with
            | [] -> None
            | amounts -> Some (sumMoney "EUR" amounts)
        { Month = monthKeyOf date.Day
          IsToday = date.IsToday
          Total = sumOf shown |> Option.defaultValue (sumMoney "EUR" [])
          InBudget = shown |> List.filter (fun a -> a.OnBudget) |> sumOf
          Outside = shown |> List.filter (fun a -> not a.OnBudget) |> sumOf
          Accounts = shown }
    { Yearly = yearly
      Points = dates |> List.map point
      // Aus den gewerteten Beständen, damit der genannte Beginn zu den Ständen passt.
      FirstHoldingsDay =
        accounts
        |> List.collect (fun (_, _, _, valued, _) -> valued |> List.map (fun v -> v.Day.ToDateTime TimeOnly.MinValue))
        |> List.sort
        |> List.tryHead
      FirstBookingMonth =
        input.Bookings |> List.map (fun b -> b.Day) |> List.sort |> List.tryHead |> Option.map monthKeyOf
      HasAccounts = not accounts.IsEmpty }
