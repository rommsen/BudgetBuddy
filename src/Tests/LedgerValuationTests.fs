module Tests.LedgerValuationTests

// Bewertungsbuchung einmal im Monat (ledger-nwd34, ADR 0117 Punkt 5 mit den Nachträgen 2026-12-20 und 2026-12-21): die
// reinen Regeln in `Ledger.Depot` (Betrag, Ausgleich, Takt, Marke „neu“) und der Befehl
// `Ledger.CommandHandlers.recordDepotHoldings` gegen die geteilte In-Memory-DB. Alle ISINs, Depotnummern, Stückzahlen
// und Werte sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Depot

let private berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"

// Erfundene ISINs mit gültiger Prüfziffer und dem Länderkürzel XX.
let private isinA = "XX0000000010"
let private isinB = "XX0000000028"

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private readyToAssign : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Inflow: Ready to Assign" }

let private account (axis: BudgetAxis) : LedgerAccount =
    { Id = newLedgerAccountId (); Name = "Konto erfunden"; Kind = SecuritiesAccount; BudgetAxis = axis; Link = BbOwned; Closed = false }

/// Eine Position mit Stück, Wert und Kurszeitpunkt (Berliner Ortszeit).
let private position (isin: string) (quantity: decimal) (value: decimal) (at: DateTime) : HoldingPosition =
    { Isin = isin
      Wkn = None
      Name = $"Papier {isin}"
      Quantity = quantity
      Price = Some (PricePerUnit (eur (value / quantity)))
      PriceTime = Some (HeldAt at)
      Value = Some (eur value)
      CostPrice = None }

let private observation (positions: HoldingPosition list) : DepotHoldingsObservation =
    { DepotId = DepotId (Guid.NewGuid())
      ObservedAt = DateTime(2026, 12, 18, 16, 0, 0, DateTimeKind.Utc)
      StatementTime = None
      Total = None
      Positions = positions }

/// Eine frühere Bewertung an Stelle `pos` mit Kurszeitpunkt `pricedAt` (UTC) und Positionen (ISIN, Stück, Wert).
let private valuation (pos: int64) (balancing: ValuationBalancing) (pricedAt: DateTime) (positions: (string * decimal * decimal) list) =
    { Position = pos
      Removed = false
      Payload =
        { AccountId = newLedgerAccountId ()
          Date = pricedAt.Date
          Amount = eur 1m
          Category = None
          MarketValue = eur (positions |> List.sumBy (fun (_, _, v) -> v))
          BalanceBefore = eur 0m
          Balancing = balancing
          PricedAt = pricedAt
          ObservedAt = pricedAt
          StatementTime = None
          Positions =
            positions
            |> List.map (fun (isin, quantity, value) ->
                { Isin = isin; Name = isin; Quantity = quantity; Price = None; PriceTime = None; Value = eur value }) } }

let private november = DateTime(2026, 11, 27, 16, 0, 0, DateTimeKind.Utc)
let private december = DateTime(2026, 12, 18, 17, 30, 0)

let private value (axis: BudgetAxis) (balance: decimal) (valuations: RecordedValuation list) (transfers: AccountTransfer list) (positions: HoldingPosition list) =
    let input =
        { Account = account axis; Counted = positions; Valuations = valuations; Transfers = transfers; Balance = eur balance }
    valueAccount berlin (observation positions) (Some readyToAssign) input

let private due (outcome: ValuationOutcome) =
    match outcome with
    | ValuationDue payload -> payload
    | other -> failtest $"keine Bewertung: {other}"

let private amountAndBalancing (outcome: ValuationOutcome) =
    let p = due outcome
    p.Amount.Amount, p.Balancing

/// Basis im November: 10 Stück zu je 100 (Wert 1.000), Kontostand 1.000.
let private baseNov = valuation 10L Full november [ isinA, 10m, 1000m ]

// ============================================
// Rein: Betrag im Budget-Konto
// ============================================

[<Tests>]
let budgetAmountTests =
    testList "Bewertung im Budget-Konto (rein)" [
        test "Gleiche Stückzahl gleicht auf den Marktwert aus, mit der Kategorie Zu verteilen und dem Tag des Kurszeitpunkts" {
            let p = value InBudget 1000m [ baseNov ] [] [ position isinA 10m 1050m december ] |> due
            Expect.equal (p.Amount, p.Balancing, p.Category) (eur 50m, Full, Some readyToAssign) "Ausgleich"
            Expect.equal p.Date (DateTime(2026, 12, 18)) "Datum"
            Expect.equal (p.MarketValue, p.BalanceBefore) (eur 1050m, eur 1000m) "Marktwert und Kontostand davor"
        }
        test "Ein Kauf ohne Übertrag bucht nur den Kurseffekt auf die Stückzahl der Basis" {
            let outcome = value InBudget 1000m [ baseNov ] [] [ position isinA 15m 1575m december ]
            Expect.equal (amountAndBalancing outcome) (50m, PriceEffectOnly) "10 × (105 − 100)"
        }
        test "Ein Kauf mit Übertrag hinein nach der Basis gleicht auf den Marktwert aus" {
            let outcome = value InBudget 1500m [ baseNov ] [ { Position = 11L; Amount = eur 500m } ] [ position isinA 15m 1575m december ]
            Expect.equal (amountAndBalancing outcome) (75m, Full) "1.575 − 1.500"
        }
        test "Ein Übertrag hinein vor der Basis zählt nicht" {
            let outcome = value InBudget 1500m [ baseNov ] [ { Position = 9L; Amount = eur 500m } ] [ position isinA 15m 1575m december ]
            Expect.equal (amountAndBalancing outcome) (50m, PriceEffectOnly) "nur Kurseffekt"
        }
        test "Ein Verkauf mit Gewinn und Übertrag hinaus gleicht auf den Marktwert samt realisiertem Gewinn aus" {
            // 5 Stück zu 120 verkauft (600 hinaus), 5 Stück bleiben zu 110.
            let outcome = value InBudget 400m [ baseNov ] [ { Position = 11L; Amount = eur -600m } ] [ position isinA 5m 550m december ]
            Expect.equal (amountAndBalancing outcome) (150m, Full) "550 − 400"
        }
        test "Ein Verkauf ohne Übertrag hinaus bucht nur den Kurseffekt auf die Stückzahl der Basis" {
            // 5 von 10 Stück verkauft, 5 bleiben zu 110: ohne Übertrag 10 × (110 − 100), mit Übertrag hinein ebenso.
            let outcome = value InBudget 1000m [ baseNov ] [] [ position isinA 5m 550m december ]
            Expect.equal (amountAndBalancing outcome) (100m, PriceEffectOnly) "ohne Übertrag"
            let withInbound = value InBudget 1500m [ baseNov ] [ { Position = 11L; Amount = eur 500m } ] [ position isinA 5m 550m december ]
            Expect.equal (amountAndBalancing withInbound) (100m, PriceEffectOnly) "ein Übertrag hinein passt nicht zum Verkauf"
        }
        test "Ein Übertrag in falscher Richtung zählt nicht" {
            let outcome = value InBudget 500m [ baseNov ] [ { Position = 11L; Amount = eur -500m } ] [ position isinA 15m 1575m december ]
            Expect.equal (amountAndBalancing outcome) (50m, PriceEffectOnly) "Kauf braucht einen Übertrag hinein"
        }
        // Regression (ledger-eaab1): der Übertrag eines Kaufs, dessen Stücke noch nicht im Bestand standen, ging als
        // Verlust nach „Zu verteilen“ (−500 statt 0).
        test "Ein Übertrag hinein ohne neue Stücke im Bestand bucht nur den Kurseffekt" {
            let transfers = [ { Position = 11L; Amount = eur 500m } ]
            Expect.equal (value InBudget 1500m [ baseNov ] transfers [ position isinA 10m 1000m december ]) ZeroAmount "gleicher Kurs, keine Buchung"
            let outcome = value InBudget 1500m [ baseNov ] transfers [ position isinA 10m 1010m december ]
            Expect.equal (amountAndBalancing outcome) (10m, PriceEffectOnly) "10 × (101 − 100)"
        }
        test "Stehen die Stücke im Folgemonat im Bestand, gleicht BB voll aus, in Summe bleibt nur der Kursgewinn" {
            let transfers = [ { Position = 11L; Amount = eur 500m } ]
            let december = value InBudget 1500m [ baseNov ] transfers [ position isinA 10m 1010m december ] |> due
            let recorded = { Position = 12L; Removed = false; Payload = december }
            let january =
                value InBudget (1500m + december.Amount.Amount) [ baseNov; recorded ] transfers [ position isinA 15m 1530m (DateTime(2027, 1, 15, 17, 30, 0)) ]
            Expect.equal (amountAndBalancing january) (20m, Full) "1.530 − 1.510"
            Expect.equal (december.Amount.Amount + (due january).Amount.Amount) 30m "Marktwert 1.530 minus Basis 1.000 minus Kauf 500"
        }
        test "Ein Übertrag hinaus, solange die verkauften Stücke noch im Bestand stehen, bucht nur den Kurseffekt" {
            let outcome = value InBudget 500m [ baseNov ] [ { Position = 11L; Amount = eur -500m } ] [ position isinA 10m 1010m december ]
            Expect.equal (amountAndBalancing outcome) (10m, PriceEffectOnly) "10 × (101 − 100), nicht 510"
        }
        test "Überträge in beide Richtungen bei gleicher Stückzahl gleichen auf den Marktwert aus" {
            let transfers = [ { Position = 11L; Amount = eur 500m }; { Position = 12L; Amount = eur -490m } ]
            let outcome = value InBudget 1010m [ baseNov ] transfers [ position isinA 10m 1000m december ]
            Expect.equal (amountAndBalancing outcome) (-10m, Full) "1.000 − 1.010"
        }
        // Ein Konto mit zwei Papieren: hat nur eines mehr (weniger) Stück, ist der Übertrag trotzdem gedeckt.
        test "Kauf oder Verkauf eines von zwei Papieren mit passendem Übertrag gleicht auf den Marktwert aus" {
            let baseline = valuation 10L Full november [ isinA, 10m, 1000m; isinB, 4m, 400m ]
            let unchanged = position isinB 4m 400m december
            let bought = value InBudget 1900m [ baseline ] [ { Position = 11L; Amount = eur 500m } ] [ position isinA 15m 1575m december; unchanged ]
            Expect.equal (amountAndBalancing bought) (75m, Full) "1.975 − 1.900"
            let sold = value InBudget 800m [ baseline ] [ { Position = 11L; Amount = eur -600m } ] [ position isinA 5m 550m december; unchanged ]
            Expect.equal (amountAndBalancing sold) (150m, Full) "950 − 800"
        }
        test "Ein Komplettverkauf mit Übertrag hinaus bucht den realisierten Gewinn" {
            let sold = value InBudget -100m [ baseNov ] [ { Position = 11L; Amount = eur -1100m } ] []
            Expect.equal (amountAndBalancing sold) (100m, Full) "0 − (−100)"
        }
        test "Ein Komplettverkauf ohne Übertrag hinaus bucht nichts" {
            Expect.equal (value InBudget 1000m [ baseNov ] [] []) ZeroAmount "kein Verlust von 1.000"
        }
        test "Im Folgemonat nach einem nicht zugeordneten Kauf wieder nur Kurseffekt auf die Stückzahl der Basis" {
            let priceEffectDec = valuation 12L PriceEffectOnly (DateTime(2026, 12, 18, 16, 0, 0, DateTimeKind.Utc)) [ isinA, 15m, 1575m ]
            let outcome = value InBudget 1050m [ baseNov; priceEffectDec ] [] [ position isinA 15m 1620m (DateTime(2027, 1, 15, 17, 30, 0)) ]
            Expect.equal (amountAndBalancing outcome) (30m, PriceEffectOnly) "10 × (108 − 105), nicht der Kauf als Gewinn"
        }
        test "Ein Rückgang ergibt einen negativen Betrag nach Zu verteilen" {
            let p = value InBudget 1000m [ baseNov ] [] [ position isinA 10m 950m december ] |> due
            Expect.equal (p.Amount, p.Category) (eur -50m, Some readyToAssign) "Rückgang"
        }
        test "Ohne Basis und ohne Übertrag entsteht kein Eintrag" {
            Expect.equal (value InBudget 0m [] [] [ position isinA 10m 1000m december ]) ZeroAmount "Kurseffekt ohne Basis ist 0"
        }
        test "Ohne Kategorie Zu verteilen keine Bewertung im Budget-Konto" {
            let input =
                { Account = account InBudget; Counted = [ position isinA 10m 1050m december ]; Valuations = [ baseNov ]; Transfers = []; Balance = eur 1000m }
            Expect.equal (valueAccount berlin (observation input.Counted) None input) (NotValuable readyToAssignMissingReason) "Grund"
        }
        test "Der Hinweis Kauf oder Verkauf nicht zugeordnet folgt Stückzahl der Basis und Übertrag seit der Basis" {
            let now = Map.ofList [ isinA, 15m ]
            Expect.isTrue (unassignedTrade (Some baseNov) [] now) "Kauf ohne Übertrag"
            Expect.isFalse (unassignedTrade (Some baseNov) [ { Position = 11L; Amount = eur 500m } ] now) "Kauf mit Übertrag hinein"
            Expect.isFalse (unassignedTrade (Some baseNov) [] (Map.ofList [ isinA, 10m ])) "gleiche Stückzahl"
            Expect.isTrue (unassignedTrade None [] now) "ohne Basis zählt 0"
            let sold = Map.ofList [ isinA, 5m ]
            Expect.isTrue (unassignedTrade (Some baseNov) [] sold) "Verkauf ohne Übertrag"
            Expect.isTrue (unassignedTrade (Some baseNov) [ { Position = 11L; Amount = eur 500m } ] sold) "Verkauf mit Übertrag hinein"
            Expect.isFalse (unassignedTrade (Some baseNov) [ { Position = 11L; Amount = eur -500m } ] sold) "Verkauf mit Übertrag hinaus"
        }
    ]

// ============================================
// Rein: außerhalb des Budgets, Takt, Marke „neu“
// ============================================

[<Tests>]
let outsideAndTaktTests =
    testList "Bewertung außerhalb des Budgets und Takt (rein)" [
        test "Außerhalb des Budgets gleicht ein Kauf ohne Übertrag auf den Marktwert aus, ohne Kategorie" {
            let p = value OutsideBudget 1000m [ baseNov ] [] [ position isinA 15m 1575m december ] |> due
            Expect.equal (p.Amount, p.Balancing, p.Category) (eur 575m, Full, None) "Ausgleich"
        }
        test "Die erste Bewertung außerhalb des Budgets bucht den ganzen Marktwert" {
            Expect.equal (value OutsideBudget 0m [] [] [ position isinA 10m 1000m december ] |> amountAndBalancing) (1000m, Full) "Marktwert"
        }
        test "Ein zweiter Bestand im selben Monat nach einer Bewertung schreibt nichts" {
            let decValuation = valuation 12L Full (DateTime(2026, 12, 5, 16, 0, 0, DateTimeKind.Utc)) [ isinA, 10m, 1010m ]
            Expect.equal (value OutsideBudget 1010m [ decValuation ] [] [ position isinA 10m 1050m december ]) NotDue "Dezember ist bewertet"
        }
        test "Ein Kurszeitpunkt im Vormonat der letzten Bewertung oder gleich schreibt nichts" {
            let decValuation = valuation 12L Full (DateTime(2026, 12, 18, 16, 30, 0, DateTimeKind.Utc)) [ isinA, 10m, 1010m ]
            Expect.equal (value OutsideBudget 1010m [ decValuation ] [] [ position isinA 10m 990m (DateTime(2026, 11, 30, 17, 0, 0)) ]) NotDue "Vormonat"
            Expect.equal (value OutsideBudget 1010m [ decValuation ] [] [ position isinA 10m 990m december ]) NotDue "gleich"
        }
        test "Der erste Bestand mit Kurszeitpunkt im neuen Berliner Monat schreibt, Datum ist der Berliner Tag" {
            let p = value OutsideBudget 1000m [ baseNov ] [] [ position isinA 10m 1020m (DateTime(2027, 1, 1, 0, 30, 0)) ] |> due
            Expect.equal p.Date (DateTime(2027, 1, 1)) "00:30 in Berlin ist schon der 1. Januar (UTC noch Dezember)"
            Expect.equal p.PricedAt (DateTime(2026, 12, 31, 23, 30, 0, DateTimeKind.Utc)) "Kurszeitpunkt in UTC"
        }
        test "0 Cent schreibt nichts, der nächste Bestand im selben Monat mit Betrag schreibt" {
            Expect.equal (value OutsideBudget 1000m [ baseNov ] [] [ position isinA 10m 1000.004m december ]) ZeroAmount "0 Cent"
            let later = position isinA 10m 1010m (DateTime(2026, 12, 19, 17, 30, 0))
            Expect.equal (value OutsideBudget 1000m [ baseNov ] [] [ later ] |> amountAndBalancing) (10m, Full) "neu gerechnet"
        }
        test "Eine gelöschte Bewertung zählt weder für den Takt noch als Basis" {
            let deleted = { valuation 12L Full (DateTime(2026, 12, 5, 16, 0, 0, DateTimeKind.Utc)) [ isinA, 15m, 1500m ] with Removed = true }
            let p = value InBudget 1000m [ baseNov; deleted ] [] [ position isinA 15m 1575m december ] |> due
            Expect.equal (p.Amount.Amount, p.Balancing) (50m, PriceEffectOnly) "Basis bleibt der November, Dezember ist frei"
        }
        test "Ohne Kurszeitpunkt gilt der Stichtag, ohne Stichtag der Abrufzeitpunkt" {
            let noTime = { position isinA 10m 1000m december with PriceTime = None }
            let obs = observation [ noTime ]
            Expect.equal (accountPricedAt berlin obs [ noTime ]) obs.ObservedAt "Abrufzeitpunkt"
            let withStatement = { obs with StatementTime = Some (HeldOn (DateOnly(2026, 12, 17))) }
            Expect.equal (accountPricedAt berlin withStatement [ noTime ]) (DateTime(2026, 12, 16, 23, 0, 0, DateTimeKind.Utc)) "Stichtag"
        }
        test "Der Kurszeitpunkt des Kontos ist der jüngste seiner Positionen" {
            let older = position isinB 4m 400m (DateTime(2026, 12, 17, 10, 0, 0))
            let positions = [ older; position isinA 10m 1000m december ]
            Expect.equal (accountPricedAt berlin (observation positions) positions) (DateTime(2026, 12, 18, 16, 30, 0, DateTimeKind.Utc)) "18.12. 17:30 in Berlin"
        }
        test "Eine gezählte Position ohne Wert lässt das Konto ohne Bewertung" {
            let noValue = { position isinA 10m 1000m december with Value = None }
            Expect.equal (value OutsideBudget 0m [] [] [ noValue ]) (NotValuable positionWithoutValueReason) "Grund"
        }
        test "Positionen in verschiedenen Währungen lassen das Konto ohne Bewertung" {
            let usd = { position isinB 4m 400m december with Value = Some { Amount = 400m; Currency = "USD" } }
            Expect.equal (value OutsideBudget 0m [] [] [ position isinA 10m 1000m december; usd ]) (NotValuable mixedCurrenciesReason) "Grund"
        }
        // Regression (Review ledger-nwd34): Positionen in USD auf einem Konto mit Kontostand in EUR ergaben eine
        // Bewertung mit Marktwert minus Kontostand über zwei Währungen und einem Betrag in USD.
        test "Positionen in einer anderen Währung als der Kontostand lassen das Konto ohne Bewertung" {
            let usd = { position isinA 10m 1050m december with Value = Some { Amount = 1050m; Currency = "USD" } }
            Expect.equal (value OutsideBudget 1000m [ baseNov ] [] [ usd ]) (NotValuable currencyMismatchReason) "Grund"
        }
        test "Ein Papier mit der Marke neu zählt weder in Marktwert noch in Stückzahl, ein Konto nur mit neuen bekommt keine" {
            let catchAll = newLedgerAccountId ()
            let state =
                { Depot = { Id = DepotId (Guid.NewGuid()); Bank = IngBank; DepotNumber = "1"; Name = "Depot erfunden"; CatchAllAccountId = catchAll }
                  Assignments =
                    [ { Isin = isinA; AccountId = catchAll; SecurityName = "A"; Status = Classified }
                      { Isin = isinB; AccountId = catchAll; SecurityName = "B"; Status = Unclassified } ] }
            let positions = [ position isinA 10m 1000m december; position isinB 7m 700m december ]
            let counted = countedPositions state catchAll positions
            let p = value OutsideBudget 0m [] [] counted |> due
            Expect.equal (p.MarketValue, p.Positions |> List.map (fun x -> x.Isin)) (eur 1000m, [ isinA ]) "nur das eingeordnete Papier"
            let onlyNew = countedPositions state catchAll [ position isinB 7m 700m december ]
            Expect.equal (value OutsideBudget 0m [] [] onlyNew) NothingToValue "keine Bewertung"
        }
    ]

// ============================================
// Kontohistorie und Payload (rein)
// ============================================

let private occurredAt = DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)

let private eventOf (entryId: EntryId) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = occurredAt; Actor = romanInBb; Body = body }

/// Eine Buchung über 500 im Konto, entstanden als Barbuchung.
let private cashAdded (accountId: LedgerAccountId) (entryId: EntryId) : LedgerEvent =
    eventOf entryId (CashExpenseAdded {
        AccountId = accountId; Date = DateTime(2026, 12, 1); Amount = eur 500m; Payee = Some "Händler erfunden"; Memo = None
        Category = None; Cleared = Cleared; Approved = true; ImportId = None })

/// Ein Übertrag auf ein erfundenes Konto, in BB gesetzt.
let private transferSet (entryId: EntryId) : LedgerEvent =
    eventOf entryId (EntryTransferTargetSetInBb {
        OldCategory = None; OldPayee = None; OldTransferAccountId = None; NewTransferAccountId = newLedgerAccountId ()
        NewTransferAccountName = "Extra-Konto erfunden"; TransferPayeeId = None; NewPayee = None; CounterpartEntryId = None })

[<Tests>]
let accountHistoryTests =
    let accountId = newLedgerAccountId ()
    /// Die Buchung aus ihrem Entstehungs-Ereignis, als Übertrag (`TransferAccountId` gesetzt).
    let transferEntry (creation: LedgerEvent) =
        let entry = Expect.wantSome (replay [ creation ]) "Buchung"
        { entry with TransferAccountId = Some (newLedgerAccountId ()) }
    let valuationEvent (entryId: EntryId) =
        eventOf entryId (ValuationRecorded { (valuation 0L Full november [ isinA, 10m, 1000m ]).Payload with AccountId = accountId })
    testList "Kontohistorie der Bewertung (rein)" [
        // Alle Folgen aus Bewerten, Löschen und Zurückholen mit bis zu drei Bewertungen (ledger-qg85z). Der Maßstab merkt
        // sich je Bewertung, welche beim Schreiben lebten: nur mit diesen darf eine spätere zusammen leben.
        test "Eine Bewertung kommt genau dann zurück, wenn sie mit jeder lebenden verrechnet ist" {
            let ids = [| for _ in 1 .. 3 -> newEntryId () |]
            let created = ids |> Array.map (fun id -> Expect.wantSome (replay [ valuationEvent id ]) "Bewertung")
            let deletedEvent id =
                eventOf id (EntryDeletedInBb {
                    YnabTransactionId = None; Date = november; Amount = eur 1m; Payee = None; Memo = None; Category = None
                    Splits = []; TransferAccountId = None; FlagColor = None; Cleared = Cleared; Approved = true; ImportId = None })
            let restoredEvent id =
                eventOf id (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
            let mutable refused, allowed = 0, 0
            // `livingWhenWritten`: je geschriebener Bewertung die Nummern der damals lebenden.
            let rec explore (steps: int) (log: (int64 * LedgerEvent) list) (living: Set<int>) (livingWhenWritten: Set<int> list) =
                if steps > 0 then
                    let written = livingWhenWritten.Length
                    let append event = log @ [ int64 log.Length + 1L, event ]
                    if written < ids.Length then
                        explore (steps - 1) (append (valuationEvent ids[written])) (living.Add written) (livingWhenWritten @ [ living ])
                    for n in 0 .. written - 1 do
                        if living.Contains n then
                            explore (steps - 1) (append (deletedEvent ids[n])) (living.Remove n) livingWhenWritten
                        else
                            let expected =
                                [ for other in living do
                                    let earlier, later = min n other, max n other
                                    if not ((List.item later livingWhenWritten).Contains earlier) then
                                        if other > n then ValuedSinceDeletion else EarlierValuationIsBack ]
                            let entries =
                                [ for i in 0 .. written - 1 ->
                                    { created[i] with Removal = if living.Contains i then None else Some DeletedInBb } ]
                            match valuationRestoreConflict ids[n] entries log with
                            | Some conflict ->
                                refused <- refused + 1
                                if not (List.contains conflict expected) then failtest $"zu Unrecht abgelehnt: {log |> List.map (fun (_, e) -> Array.IndexOf(ids, e.EntryId), eventTypeName e.Body)}, {n}"
                            | None ->
                                allowed <- allowed + 1
                                if not expected.IsEmpty then failtest $"zählt doppelt: {log |> List.map (fun (_, e) -> Array.IndexOf(ids, e.EntryId), eventTypeName e.Body)}, {n}"
                                explore (steps - 1) (append (restoredEvent ids[n])) (living.Add n) livingWhenWritten
            explore 8 [] Set.empty []
            Expect.isTrue (refused > 0 && allowed > 0) "beide Ausgänge kommen vor"
        }
        test "Ein Übertrag, vor der Basis angelegt und nach ihr umgesetzt, steht an der Stelle des Umsetzens" {
            let id = newEntryId ()
            let creation = cashAdded accountId id
            let entry = transferEntry creation
            let events = [ 5L, creation; 6L, transferSet id; 20L, transferSet id ]
            let _, transfers = accountHistory [ entry ] events
            Expect.equal transfers [ { Position = 20L; Amount = eur 500m } ] "Stelle des jüngsten Setzens"
        }
        test "Eine nach der Basis in dieses Konto verschobene Gegenbuchung zählt als nach der Basis gesetzt" {
            let id, partner = newEntryId (), newEntryId ()
            let otherAccount = newLedgerAccountId ()
            let added =
                eventOf id (TransferCounterpartAddedInBb {
                    AccountId = otherAccount; PartnerEntryId = partner; PartnerAccountId = Some (newLedgerAccountId ())
                    PartnerAccountName = "Extra-Konto erfunden"; Date = DateTime(2026, 11, 1); Amount = eur 500m; Payee = None
                    Memo = None; Cleared = Cleared; Approved = true })
            let moved =
                eventOf id (TransferCounterpartMovedInBb {
                    PartnerEntryId = partner; OldAccountId = otherAccount; NewAccountId = accountId; NewAccountName = "ETF erfunden" })
            let entry = Expect.wantSome (replay [ added; moved ]) "Gegenbuchung"
            let _, transfers = accountHistory [ entry ] [ 5L, added; 20L, moved ]
            Expect.equal transfers [ { Position = 20L; Amount = eur 500m } ] "Stelle des Verschiebens"
            Expect.isFalse (unassignedTrade (Some baseNov) transfers (Map.ofList [ isinA, 15m ])) "deckt den Kauf nach der Basis (Stelle 10)"
        }
        test "Eine nach der Basis als andere Seite verbundene Buchung zählt als nach der Basis gesetzt" {
            let id = newEntryId ()
            let creation = cashAdded accountId id
            let linked =
                eventOf id (TransferCounterpartLinkedInBb {
                    PartnerEntryId = newEntryId (); PartnerAccountId = Some (newLedgerAccountId ())
                    PartnerAccountName = "Extra-Konto erfunden"; PreviousCategory = None })
            let entry = Expect.wantSome (replay [ creation; linked ]) "Buchung"
            let _, transfers = accountHistory [ entry ] [ 5L, creation; 20L, linked ]
            Expect.equal transfers [ { Position = 20L; Amount = eur 500m } ] "Stelle des Verbindens"
            Expect.isFalse (unassignedTrade (Some baseNov) transfers (Map.ofList [ isinA, 15m ])) "deckt den Kauf nach der Basis (Stelle 10)"
        }
        // Eine Bewertung zwischen Aufheben und erneutem Setzen kannte die Gegenbuchung nicht (ledger-w2gaw).
        // Bug (Review zu ledger-w2gaw): ohne Bewertung dazwischen rückte „Aufheben, Rückgängig“ den Übertrag hinter die Basis und
        // deckte so einen späteren Kauf ohne Übertrag.
        test "Eine nach dem Aufheben zurückgeholte Gegenbuchung zählt nur nach einer Bewertung dazwischen ab dem erneuten Setzen" {
            let id, partner = newEntryId (), newEntryId ()
            let added =
                eventOf id (TransferCounterpartAddedInBb {
                    AccountId = accountId; PartnerEntryId = partner; PartnerAccountId = Some (newLedgerAccountId ())
                    PartnerAccountName = "Extra-Konto erfunden"; Date = DateTime(2026, 11, 1); Amount = eur 500m; Payee = None
                    Memo = None; Cleared = Cleared; Approved = true })
            // Die Bewertung: Stelle (nach dem Aufheben an Stelle 7 oder davor) und ob sie gelöscht ist.
            for reason, valuedAt, valuationDeleted, expected in
                [ TransferCleared, 10L, false, 20L
                  TransferCleared, 10L, true, 5L
                  TransferCleared, 6L, false, 5L
                  PartnerDeleted, 10L, false, 5L ] do
                let removed =
                    eventOf id (TransferCounterpartRemovedInBb { PartnerEntryId = partner; Reason = reason; Amount = eur 500m; Date = DateTime(2026, 11, 1) })
                let restored = eventOf id (TransferCounterpartRestoredInBb { PartnerEntryId = partner })
                let entry = Expect.wantSome (replay [ added; removed; restored ]) "Gegenbuchung"
                let valued = valuationEvent (newEntryId ())
                let valuationEntry =
                    { Expect.wantSome (replay [ valued ]) "Bewertung" with Removal = if valuationDeleted then Some DeletedInBb else None }
                let _, transfers = accountHistory [ entry; valuationEntry ] [ 5L, added; 7L, removed; valuedAt, valued; 20L, restored ]
                Expect.equal transfers [ { Position = expected; Amount = eur 500m } ] $"{reason}, Bewertung an {valuedAt}, gelöscht: {valuationDeleted}"
        }
        test "Ein gelöschter Übertrag zählt nicht" {
            let id = newEntryId ()
            let creation = cashAdded accountId id
            let entry = { transferEntry creation with Removal = Some DeletedInBb }
            let _, transfers = accountHistory [ entry ] [ 5L, creation; 6L, transferSet id ]
            Expect.isEmpty transfers "gelöscht"
        }
        test "Eine gelöschte Bewertung trägt die Marke gelöscht, eine lebende nicht" {
            let liveId, deletedId = newEntryId (), newEntryId ()
            let liveEvent, deletedEvent = valuationEvent liveId, valuationEvent deletedId
            let liveEntry = Expect.wantSome (replay [ liveEvent ]) "lebende Bewertung"
            let deletedEntry = { Expect.wantSome (replay [ deletedEvent ]) "gelöschte Bewertung" with Removal = Some DeletedInBb }
            let valuations, transfers = accountHistory [ liveEntry; deletedEntry ] [ 10L, liveEvent; 11L, deletedEvent ]
            Expect.equal (valuations |> List.map (fun v -> v.Position, v.Removed)) [ 10L, false; 11L, true ] "Marke"
            Expect.isEmpty transfers "eine Bewertung ist kein Übertrag"
        }
    ]

[<Tests>]
let payloadTests =
    testList "Payload der Bewertung (rein)" [
        test "Die Payload von ValuationRecorded kommt mit Kurs in Prozent, Stichtag und Kategorie unverändert zurück" {
            let payload : ValuationRecordedPayload =
                { AccountId = newLedgerAccountId ()
                  Date = DateTime(2026, 12, 18)
                  Amount = eur -12.34m
                  Category = Some readyToAssign
                  MarketValue = eur 987.66m
                  BalanceBefore = eur 1000m
                  Balancing = PriceEffectOnly
                  PricedAt = DateTime(2026, 12, 18, 16, 30, 0, DateTimeKind.Utc)
                  ObservedAt = DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)
                  StatementTime = Some (ValuedOnDay (DateOnly(2026, 12, 17)))
                  Positions =
                    [ { Isin = isinA; Name = "Anleihe erfunden"; Quantity = 1000m
                        Price = Some { Kind = PercentPrice; Amount = 98.766m; Currency = "EUR" }
                        PriceTime = Some (ValuedOnDay (DateOnly(2026, 12, 17)))
                        Value = eur 987.66m }
                      { Isin = isinB; Name = "Fonds erfunden"; Quantity = 2.5m
                        Price = Some { Kind = UnitPrice; Amount = 40m; Currency = "EUR" }
                        PriceTime = Some (ValuedAtTime (DateTime(2026, 12, 18, 17, 30, 0)))
                        Value = eur 100m } ] }
            let body = ValuationRecorded payload
            match decodePayload noYnabAccountResolution (eventTypeName body) (schemaVersion body) (encodePayload body) with
            | Ok (ValuationRecorded back) ->
                Expect.equal back payload "alle Felder"
                Expect.equal
                    (back.PricedAt.Kind, back.ObservedAt.Kind)
                    (DateTimeKind.Utc, DateTimeKind.Utc)
                    "Kurs- und Abrufzeitpunkt bleiben UTC"
            | other -> failtest $"nicht zurückgelesen: {other}"
        }
    ]

// ============================================
// Historie (rein)
// ============================================

[<Tests>]
let historyTests =
    let described (balancing: ValuationBalancing) =
        let paper name isin quantity (price: ValuationPrice option) time value : ValuationPosition =
            { Isin = isin; Name = name; Quantity = quantity; Price = price; PriceTime = time; Value = eur value }
        let payload =
            { (valuation 0L balancing november []).Payload with
                MarketValue = eur 1300m
                BalanceBefore = eur 1200m
                Positions =
                    [ paper "Welt-ETF erfunden" isinA 2.5m (Some { Kind = UnitPrice; Amount = 400.25m; Currency = "EUR" }) (Some (ValuedAtTime (DateTime(2026, 12, 18, 17, 30, 0)))) 1000.63m
                      paper "Anleihe; erfunden" isinB 300m (Some { Kind = PercentPrice; Amount = 99.5m; Currency = "EUR" }) (Some (ValuedOnDay (DateOnly(2026, 12, 17)))) 299.37m ] }
        Ledger.QueryHandlers.ReadModel.describe (ValuationRecorded payload)
    let papers =
        [ $"Welt-ETF erfunden ({isinA}): 2,5 Stück, Kurs 400,25 EUR vom 18.12.2026 17:30"
          $"Anleihe; erfunden ({isinB}): 300 Stück, Kurs 99,5 %% vom 17.12.2026" ]
    // ledger-nhaa2: Kopf und alle Papiere standen mit „; “ in einem Satz.
    testList "Bewertung in der Historie (rein)" [
        test "Marktwert und Kontostand davor stehen im Kopfsatz, darunter je Papier eine Zeile" {
            let lines = (described Full).Split '\n' |> List.ofArray
            Expect.equal lines ("Bewertung angelegt: Marktwert 1.300,00 EUR, Kontostand davor 1.200,00 EUR" :: papers) "Zeilen"
        }
        test "Ein Ausgleich nur der Kursänderung nennt den Grund im Kopfsatz" {
            let lines = (described PriceEffectOnly).Split '\n' |> List.ofArray
            Expect.equal lines.Head "Bewertung angelegt: Marktwert 1.300,00 EUR, Kontostand davor 1.200,00 EUR; nur Kursänderung, Kauf oder Verkauf nicht zugeordnet" "Kopfsatz"
            Expect.equal lines.Tail papers "Papiere"
        }
    ]

// ============================================
// Befehl gegen die In-Memory-DB
// ============================================

[<Tests>]
let commandTests =
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let run (work: Async<'a>) = Async.RunSynchronously work
    let record = Ledger.CommandHandlers.recordDepotHoldings berlin
    let now = DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)
    let setUp () =
        let prefix = $"nwd34-{Guid.NewGuid()}"
        match Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = $"{Guid.NewGuid():N}"; Name = $"{prefix} Depot" } |> run with
        | Ok depot -> prefix, depot
        | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"
    let observationOf (depot: Depot) (at: DateTime) (positions: HoldingPosition list) : DepotHoldingsObservation =
        { DepotId = depot.Id; ObservedAt = at; StatementTime = None; Total = None; Positions = positions }
    /// Das Papier kommt am 18.12. mit einem Bestand ohne Wert ins Depot (schreibt keine Bewertung) und wird eingeordnet.
    let classify (depot: Depot) (isin: string) (choice: SecurityChoice) =
        record (observationOf depot (DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc)) [ { position isin 1m 1m december with Value = None } ]) |> run |> ignore
        match Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = isin; Choice = choice } |> run with
        | Ok outcome -> outcome.OpenedAccount |> Option.map (fun a -> a.Id) |> Option.defaultValue depot.CatchAllAccountId
        | Error errors -> failtest $"nicht eingeordnet: {errors}"
    /// Ein Übertrag hinein ins Konto: die Gegenbuchung, wie BB sie beim Setzen eines Übertrags anlegt.
    let transferInto (account: LedgerAccountId) (amount: decimal) =
        Ledger.Persistence.appendAndApply [
            { EntryId = newEntryId ()
              OccurredAt = now
              Actor = romanInBb
              Body =
                TransferCounterpartAddedInBb {
                    AccountId = account
                    PartnerEntryId = newEntryId ()
                    PartnerAccountId = Some (newLedgerAccountId ())
                    PartnerAccountName = "Extra-Konto erfunden"
                    Date = DateTime(2026, 12, 1)
                    Amount = eur amount
                    Payee = None
                    Memo = None
                    Cleared = Cleared
                    Approved = true } } ]
        |> run
    /// „Zu verteilen“ in BBs Kategorienliste, wie die Bewertung sie liest.
    let seededReadyToAssign () =
        use conn = global.Persistence.getConnection ()
        let groupId = Guid.NewGuid()
        conn.Open()
        Server.Budgeting.CategoryList.createSchemaOn conn
        Server.Budgeting.CategoryList.upsertOn
            conn
            ([ { Id = groupId; Name = internalMasterGroupName; Position = 900; HiddenInYnab = false; DeletedInYnab = false } ],
             [ { Id = YnabCategoryId (Guid.NewGuid()); GroupId = Some groupId; Name = "Inflow: Ready to Assign"
                 Kind = Server.Budgeting.CategoryList.ReadyToAssign; Position = 0; HiddenInYnab = false; DeletedInYnab = false } ])
        Expect.wantSome (Ledger.CommandHandlers.readyToAssignCategoryOf (Server.Budgeting.CategoryList.loadOn conn)) "Zu verteilen"
    let valuationsIn (account: LedgerAccountId) =
        Ledger.Persistence.loadEntriesForAccount account |> run |> List.filter (fun e -> e.Payee = Some valuationPayee)
    let supersededText = "Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen."
    let expectOk (step: string) (result: Result<'a, string>) = Expect.isOk result step
    let restore (entry: EntryId) = Ledger.CommandHandlers.restoreDeletedEntry (romanAt now) entry |> run
    let balanceOf (account: LedgerAccountId) = accountBalance (Ledger.Persistence.loadEntriesForAccount account |> run)
    /// Bewertet 10 Stück am Tag `day` und liefert die neue Bewertung.
    let valueAgain (depot: Depot) (budget: LedgerAccountId) (day: DateTime) (worth: decimal) : EntryId =
        let before = valuationsIn budget |> List.map (fun e -> e.Id)
        let observedAt = DateTime.SpecifyKind(day.AddHours 17.0, DateTimeKind.Utc)
        record (observationOf depot observedAt [ position isinA 10m worth (day.AddHours 17.5) ]) |> run |> ignore
        let added = valuationsIn budget |> List.filter (fun e -> not (List.contains e.Id before))
        (Expect.wantSome (List.tryExactlyOne added) $"Bewertung am {day}").Id
    /// Ein Budget-Konto mit Übertrag über 1.000 € und einer Bewertung vom 18.12. auf 1.050 €.
    let firstValuation () : Depot * LedgerAccountId * EntryId =
        seededReadyToAssign () |> ignore
        let _, depot = setUp ()
        let budget = classify depot isinA (OpenBudgetAccount $"qg85z-{Guid.NewGuid()} ETF")
        transferInto budget 1000m
        depot, budget, valueAgain depot budget (DateTime(2026, 12, 18)) 1050m
    /// Die erste Bewertung gelöscht, die zweite (21.12., 1.060 €) ohne sie gerechnet, dann auch gelöscht.
    let secondValuedWithoutFirst () : LedgerAccountId * EntryId * EntryId =
        let depot, budget, first = firstValuation ()
        expectOk "erste löschen" (Ledger.CommandHandlers.deleteEntry (romanAt now) first |> run)
        let second = valueAgain depot budget (DateTime(2026, 12, 21)) 1060m
        expectOk "zweite löschen" (Ledger.CommandHandlers.deleteEntry (romanAt now) second |> run)
        budget, first, second
    // Geteilt: die In-Memory-DB (Kassenbuch, Depots, Depotbestand, Kategorienliste); Depots und Konten je Fall frisch.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Bewertung: Befehl" [
        testCase "Der erste Bestand mit eingeordneten Papieren schreibt je Konto eine Bewertung, ein zweiter Lauf am selben Tag nichts" <| fun () ->
            let category = seededReadyToAssign ()
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"nwd34-{Guid.NewGuid()} ETF")
            classify depot isinB KeepAsWealth |> ignore
            transferInto budget 1000m
            let positions = [ position isinA 10m 1050m december; position isinB 4m 400m december ]
            match record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) positions) |> run with
            | Ok recorded -> Expect.equal recorded.Valuations.Length 2 "zwei Bewertungen"
            | Error message -> failtest message
            let budgetEntry = Expect.wantSome (valuationsIn budget |> List.tryExactlyOne) "Bewertung im Budget-Konto"
            Expect.equal (budgetEntry.Amount, budgetEntry.Category, budgetEntry.Date) (eur 50m, Some category, DateTime(2026, 12, 18)) "Budget-Konto"
            let catchAllEntry = Expect.wantSome (valuationsIn depot.CatchAllAccountId |> List.tryExactlyOne) "Bewertung im Auffangkonto"
            Expect.equal (catchAllEntry.Amount, catchAllEntry.Category) (eur 400m, None) "ganzer Marktwert, ohne Kategorie"
            let events = Ledger.Persistence.loadEventsForEntry catchAllEntry.Id |> run
            match events with
            | [ { Event = { Actor = DepotFetch; Body = ValuationRecorded p } } ] ->
                Expect.equal (p.MarketValue, p.BalanceBefore, p.Balancing) (eur 400m, eur 0m, Full) "Payload"
                Expect.equal
                    (p.Positions |> List.map (fun x -> x.Isin, x.Quantity, x.Price, x.PriceTime, x.Value))
                    [ isinB, 4m, Some { Kind = UnitPrice; Amount = 100m; Currency = "EUR" }, Some (ValuedAtTime december), eur 400m ]
                    "Positionen"
            | other -> failtest $"Ereignisse: {other}"
            // Replay: die Projektion aus den Ereignissen ergibt dieselbe Buchung.
            Expect.equal (replay (events |> List.map (fun r -> r.Event))) (Some catchAllEntry) "Replay"
            let again = record (observationOf depot (DateTime(2026, 12, 18, 18, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1100m december; position isinB 4m 420m december ]) |> run
            Expect.equal (again |> Result.map (fun r -> r.Valuations)) (Ok []) "nichts Neues"
            Expect.equal (valuationsIn budget).Length 1 "Budget-Konto unverändert"
            Expect.equal (valuationsIn depot.CatchAllAccountId).Length 1 "Auffangkonto unverändert"

        testCase "Eine Bewertung im Budget-Konto zählt nach Zu verteilen, außerhalb weder dort noch ins Unkategorisierte" <| fun () ->
            let category = seededReadyToAssign ()
            let (YnabCategoryId inflowId) = category.CategoryId
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"nwd34-{Guid.NewGuid()} ETF")
            classify depot isinB KeepAsWealth |> ignore
            transferInto budget 1000m
            let month = DateTime(2026, 12, 1)
            let inflow () =
                Ledger.QueryHandlers.getMonthlyActivityByCategory [ inflowId ] [ month ] |> run
                |> Map.tryFind inflowId |> Option.bind List.tryHead |> Option.map (fun (_, m) -> m.Amount) |> Option.defaultValue 0m
            let uncategorized () =
                Ledger.QueryHandlers.getUncategorizedByMonth [ month ] |> run |> List.tryHead |> Option.map (fun (_, m) -> m.Amount) |> Option.defaultValue 0m
            let inflowBefore, uncategorizedBefore = inflow (), uncategorized ()
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 950m december; position isinB 4m 400m december ]) |> run |> ignore
            Expect.equal (inflow () - inflowBefore) -50m "der Rückgang senkt Zu verteilen"
            // Rot würde das, wenn die Bewertung im Auffangkonto (400, ohne Kategorie) ins Unkategorisierte zählte, also das
            // Auffangkonto im Budget stünde oder die Budget-Grenze es nicht ausschlösse, oder wenn die Bewertung im
            // Budget-Konto ohne „Zu verteilen“ entstünde (dann stünden die -50 im Unkategorisierten).
            Expect.equal (uncategorized () - uncategorizedBefore) 0m "die Bewertung außerhalb zählt nicht ins Unkategorisierte"
            // Die Bewertung außerhalb (400) wirkt nicht auf Zu verteilen: nur die -50 aus dem Budget-Konto kamen hinzu.

        testCase "Betrag einer Bewertung lässt sich nicht ändern, Memo, Kategorie und Löschen gehen" <| fun () ->
            seededReadyToAssign () |> ignore
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"nwd34-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]) |> run |> ignore
            let entry = Expect.wantSome (valuationsIn budget |> List.tryExactlyOne) "Bewertung"
            let (EntryId entryGuid) = entry.Id
            let view = Expect.wantSome (Ledger.QueryHandlers.getLedgerEntry entryGuid |> run) "Sicht"
            Expect.equal
                (view.Origin, view.AmountLockReason)
                (ValuedFromDepot, Some Ledger.CommandHandlers.amountValuationReason)
                "der Betrag ist in der Sicht gesperrt"
            Expect.equal (Ledger.CommandHandlers.setEntryAmount (romanAt now) entry.Id 70m |> run |> Result.map ignore) (Error Ledger.CommandHandlers.amountValuationReason) "Betrag"
            let splits =
                [ { Target = Uncategorized; Amount = eur 30m; Memo = None }; { Target = Uncategorized; Amount = eur 40m; Memo = None } ]
            Expect.equal
                (Ledger.CommandHandlers.setEntrySplitsWithAmount (romanAt now) entry.Id splits 70m |> run |> Result.map ignore)
                (Error Ledger.CommandHandlers.amountValuationReason)
                "Betrag mit Aufteilung"
            Expect.isOk (Ledger.CommandHandlers.setEntryMemo (romanAt now) entry.Id "Notiz erfunden" |> run) "Memo"
            Expect.isOk (Ledger.CommandHandlers.setEntryCategory (romanAt now) entry.Id None |> run) "Kategorie"
            Expect.isOk (Ledger.CommandHandlers.deleteEntry (romanAt now) entry.Id |> run) "Löschen"
            let after = Expect.wantSome (Ledger.Persistence.loadEntry entry.Id |> run) "Buchung"
            Expect.equal (after.Amount, after.Memo, after.Category, after.Removal.IsSome) (eur 50m, Some "Notiz erfunden", None, true) "Zustand"

        // Regression (ledger-eaab1): nach dem Löschen und einer neuen Bewertung holte „Rückgängig“ die alte zurück, beide
        // zählten.
        testCase "Eine gelöschte Bewertung lässt sich nicht wiederherstellen, wenn das Konto seitdem neu bewertet ist" <| fun () ->
            seededReadyToAssign () |> ignore
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"eaab1-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]) |> run |> ignore
            let old = Expect.wantSome (valuationsIn budget |> List.tryExactlyOne) "erste Bewertung"
            Expect.isOk (Ledger.CommandHandlers.deleteEntry (romanAt now) old.Id |> run) "Löschen"
            record (observationOf depot (DateTime(2026, 12, 21, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1060m (DateTime(2026, 12, 21, 17, 30, 0)) ]) |> run |> ignore
            let eventsBefore = Ledger.Persistence.loadEventsForEntry old.Id |> run
            Expect.equal
                (Ledger.CommandHandlers.restoreDeletedEntry (romanAt now) old.Id |> run)
                (Error "Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen.")
                "abgelehnt"
            Expect.equal (Ledger.Persistence.loadEventsForEntry old.Id |> run) eventsBefore "kein Ereignis"
            // Ist auch die neue gelöscht, zählt nur noch die alte.
            let newer = Expect.wantSome (valuationsIn budget |> List.tryFind (fun e -> e.Removal.IsNone)) "neue Bewertung"
            Expect.isOk (Ledger.CommandHandlers.deleteEntry (romanAt now) newer.Id |> run) "neue Bewertung löschen"
            Expect.isOk (Ledger.CommandHandlers.restoreDeletedEntry (romanAt now) old.Id |> run) "wiederhergestellt"
            Expect.equal (accountBalance (Ledger.Persistence.loadEntriesForAccount budget |> run)) (eur 1050m) "Stand der alten Bewertung"

        // Intakt-Szenario dazu: die spätere Bewertung entstand vor dem Löschen und rechnet mit der alten.
        testCase "Eine gelöschte Bewertung lässt sich wiederherstellen, solange seit dem Löschen keine neue dazukam" <| fun () ->
            seededReadyToAssign () |> ignore
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"eaab1-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]) |> run |> ignore
            let first = Expect.wantSome (valuationsIn budget |> List.tryExactlyOne) "Dezember"
            Expect.isOk (Ledger.CommandHandlers.deleteEntry (romanAt now) first.Id |> run) "Löschen"
            Expect.isOk (Ledger.CommandHandlers.restoreDeletedEntry (romanAt now) first.Id |> run) "ohne weitere Bewertung"
            record (observationOf depot (DateTime(2027, 1, 15, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1080m (DateTime(2027, 1, 15, 17, 30, 0)) ]) |> run |> ignore
            Expect.equal (valuationsIn budget).Length 2 "Januar bewertet"
            Expect.isOk (Ledger.CommandHandlers.deleteEntry (romanAt now) first.Id |> run) "Dezember löschen"
            Expect.isOk (Ledger.CommandHandlers.restoreDeletedEntry (romanAt now) first.Id |> run) "Januar entstand vor dem Löschen"
            Expect.equal (accountBalance (Ledger.Persistence.loadEntriesForAccount budget |> run)) (eur 1080m) "Marktwert vom Januar"

        // Anschluss (Review ledger-qg85z): die Abfrage reicht die Überträge des Kontos an die Ankündigung weiter.
        testCase "Die Depot-Ansicht kündigt nach einem Übertrag ohne Stücke nur die Kursänderung an" <| fun () ->
            let _, budget, _ = firstValuation ()
            transferInto budget 500m
            let (LedgerAccountId accountId) = budget
            let view = Expect.wantOk (Ledger.QueryHandlers.getDepotAccountView berlin accountId |> run) "Sicht"
            Expect.equal (view.MarketValueOverBalance, view.NextValuation) (Some (eur -500m), Some (eur 0m)) "angekündigt"

        // Regression (ledger-qg85z): A gelöscht, B ohne A gerechnet, B gelöscht: beide ließen sich zurückholen und zählten
        // doppelt.
        testCase "Von zwei gelöschten Bewertungen, deren spätere ohne die frühere rechnete, kommt nur eine zurück" <| fun () ->
            let budget, first, second = secondValuedWithoutFirst ()
            expectOk "erste zurück" (restore first)
            let eventsBefore = Ledger.Persistence.loadEventsForEntry second |> run
            Expect.equal (restore second) (Error "Eine frühere Bewertung ist wieder da, zusammen zählten beide doppelt.") "zweite abgelehnt"
            Expect.equal (Ledger.Persistence.loadEventsForEntry second |> run) eventsBefore "kein Ereignis"
            Expect.equal (balanceOf budget) (eur 1050m) "nur die erste zählt"

        testCase "Ist die spätere der beiden Bewertungen zuerst zurück, bleibt die frühere gelöscht" <| fun () ->
            let budget, first, second = secondValuedWithoutFirst ()
            expectOk "zweite zurück" (restore second)
            Expect.equal (restore first) (Error supersededText) "erste abgelehnt"
            Expect.equal (balanceOf budget) (eur 1060m) "nur die zweite zählt"

        // Regression (ledger-qg85z): geprüft wurde nur gegen das letzte Löschen; liegt es nach der späteren Bewertung, kam die
        // frühere trotzdem zurück.
        testCase "Ein weiteres Löschen der früheren Bewertung hebt die Sperre nicht auf" <| fun () ->
            let budget, first, second = secondValuedWithoutFirst ()
            expectOk "erste zurück" (restore first)
            expectOk "erste wieder gelöscht" (Ledger.CommandHandlers.deleteEntry (romanAt now) first |> run)
            expectOk "zweite zurück" (restore second)
            Expect.equal (restore first) (Error supersededText) "erste abgelehnt"
            Expect.equal (balanceOf budget) (eur 1060m) "nur die zweite zählt"

        // Intakt-Szenario dazu. Die frühere war vor der späteren schon einmal gelöscht und wieder da: es zählt der Stand,
        // als die spätere geschrieben wurde.
        testCase "Rechnete die spätere Bewertung mit der früheren, kommen nach dem Löschen beide zurück" <| fun () ->
            for earlierFirst in [ true; false ] do
                let depot, budget, first = firstValuation ()
                expectOk "erste löschen" (Ledger.CommandHandlers.deleteEntry (romanAt now) first |> run)
                expectOk "erste zurück" (restore first)
                let second = valueAgain depot budget (DateTime(2027, 1, 15)) 1080m
                for entry in [ first; second ] do
                    expectOk "löschen" (Ledger.CommandHandlers.deleteEntry (romanAt now) entry |> run)
                for entry in (if earlierFirst then [ first; second ] else [ second; first ]) do
                    expectOk $"zurück, frühere zuerst: {earlierFirst}" (restore entry)
                Expect.equal (balanceOf budget) (eur 1080m) "Marktwert der späteren"

        // Intakt-Szenario dazu: die Sperre gilt nur für Bewertungen.
        testCase "Eine gewöhnliche Buchung lässt sich wiederherstellen, auch wenn das Konto seitdem neu bewertet ist" <| fun () ->
            seededReadyToAssign () |> ignore
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"eaab1-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            let ordinary = newEntryId ()
            Ledger.Persistence.appendAndApply [
                { EntryId = ordinary
                  OccurredAt = now
                  Actor = romanInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = budget
                        Date = DateTime(2026, 12, 2)
                        Amount = eur -12m
                        Payee = Some "Gebühr erfunden"
                        Memo = None
                        Category = None
                        Cleared = Uncleared
                        Approved = false
                        ImportId = None } } ]
            |> run
            Expect.isOk (Ledger.CommandHandlers.deleteEntry (romanAt now) ordinary |> run) "Löschen"
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]) |> run |> ignore
            Expect.equal (valuationsIn budget).Length 1 "bewertet nach dem Löschen"
            Expect.isOk (Ledger.CommandHandlers.restoreDeletedEntry (romanAt now) ordinary |> run) "wiederhergestellt"

        // Regression (Review ledger-nwd34): eine Ausnahme beim Bewerten (hier beim Laden der Kontohistorie) kam beim
        // ING-Abruf als „Bestand nicht abgelegt“ an, obwohl der Bestand schon geschrieben war.
        testCase "Eine Ausnahme beim Bewerten eines Kontos lässt nur dessen Bewertung aus, der Bestand bleibt abgelegt" <| fun () ->
            let _, depot = setUp ()
            classify depot isinB KeepAsWealth |> ignore
            let secret = $"geheim-{Guid.NewGuid():N}"
            let ports =
                { Ledger.CommandHandlers.liveDepotValuationPorts with
                    LoadAccountHistory = fun _ -> async { return raise (InvalidOperationException secret) } }
            let observed = observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinB 4m 400m december ]
            let result, log = Tests.ServerLog.capture (fun () -> Ledger.CommandHandlers.recordDepotHoldingsWith ports berlin observed |> run)
            Expect.equal (result |> Result.map (fun r -> r.Valuations)) (Ok []) "Ok ohne Bewertung"
            Expect.equal (Ledger.Persistence.loadDepotSnapshots depot.Id |> run |> List.map (fun s -> s.Observation)) [ observed ] "Bestand abgelegt"
            Expect.stringContains log "ausgelassen (InvalidOperationException)" "Typname im Server-Log"
            Expect.isFalse (log.Contains secret) "kein Text der Ausnahme im Log"

        // Regression (Review ledger-nwd34): war die Kategorienliste nicht lesbar, nannte das Log „Zu verteilen“ als
        // fehlend in der Kategorienliste, der Lesefehler stand nirgends.
        testCase "Eine nicht lesbare Kategorienliste steht als Lesefehler im Log, nicht als fehlende Kategorie" <| fun () ->
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"nwd34-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            let ports =
                { Ledger.CommandHandlers.liveDepotValuationPorts with
                    LoadCategoryList = fun () -> async.Return (Error Server.Budgeting.CategoryList.CategoryListUnreadableText) }
            let observed = observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]
            let result, log = Tests.ServerLog.capture (fun () -> Ledger.CommandHandlers.recordDepotHoldingsWith ports berlin observed |> run)
            Expect.equal (result |> Result.map (fun r -> r.Valuations)) (Ok []) "keine Bewertung im Budget-Konto"
            Expect.stringContains log Server.Budgeting.CategoryList.CategoryListUnreadableText "Lesefehler im Log"
            Expect.isFalse (log.Contains readyToAssignMissingReason) "nicht als fehlende Kategorie"

        // Regression (Verifier ledger-nwd34, Iteration 1): über einen Übertrag hätte sich der Betrag der Bewertung an der
        // Gegenbuchung ändern lassen.
        testCase "Eine Bewertung lässt sich nicht zum Übertrag machen, auch nicht über eine Übertragszeile" <| fun () ->
            let category = seededReadyToAssign ()
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"nwd34-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]) |> run |> ignore
            let entry = Expect.wantSome (valuationsIn budget |> List.tryExactlyOne) "Bewertung"
            let tagesgeld = newLedgerAccountId ()
            CounterpartTakeoverFixture.saveAccount tagesgeld (YnabAccountId (Guid.NewGuid())) $"Tagesgeld {Guid.NewGuid():N}"
            Expect.equal
                (Ledger.CommandHandlers.setEntryTransfer (romanAt now) entry.Id tagesgeld |> run |> Result.map ignore)
                (Error Ledger.CommandHandlers.valuationTransferReason)
                "Übertrag"
            let lines =
                [ { Target = ToTransfer (tagesgeld, "Tagesgeld"); Amount = eur 20m; Memo = None }
                  { Target = Uncategorized; Amount = eur 30m; Memo = None } ]
            Expect.equal
                (Ledger.CommandHandlers.setEntrySplits (romanAt now) entry.Id lines |> run |> Result.map ignore)
                (Error Ledger.CommandHandlers.valuationTransferReason)
                "Übertragszeile"
            let after = Expect.wantSome (Ledger.Persistence.loadEntry entry.Id |> run) "Buchung"
            Expect.equal
                (after.TransferAccountId, after.TransferEntryId, after.Splits, after.Category)
                (None, None, [], Some category)
                "unverändert"
            Expect.isEmpty (Ledger.Persistence.loadEntriesForAccount tagesgeld |> run) "keine Gegenbuchung im Tagesgeld"

        // Intakt-Szenario zur Sperre der Übertragszeile: eine Aufteilung ohne Übertragszeile, die den Betrag hält, geht.
        testCase "Eine Bewertung lässt sich ohne Übertragszeile aufteilen" <| fun () ->
            seededReadyToAssign () |> ignore
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"nwd34-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]) |> run |> ignore
            let entry = Expect.wantSome (valuationsIn budget |> List.tryExactlyOne) "Bewertung"
            let lines =
                [ { Target = Uncategorized; Amount = eur 20m; Memo = Some "Teil A" }
                  { Target = Uncategorized; Amount = eur 30m; Memo = Some "Teil B" } ]
            Expect.isOk (Ledger.CommandHandlers.setEntrySplits (romanAt now) entry.Id lines |> run) "Aufteilung"
            let after = Expect.wantSome (Ledger.Persistence.loadEntry entry.Id |> run) "Buchung"
            Expect.equal (after.Amount, after.Splits |> List.map (fun l -> l.Amount)) (eur 50m, [ eur 20m; eur 30m ]) "aufgeteilt, Betrag gleich"

        // Regression (Verifier ledger-nwd34, Iteration 1): BB verband die Bewertung als andere Seite eines Übertrags.
        testCase "Ein Übertrag mit genau dem Gegenbetrag verbindet keine Bewertung, BB legt eine Gegenbuchung an" <| fun () ->
            let category = seededReadyToAssign ()
            let _, depot = setUp ()
            let budget = classify depot isinA (OpenBudgetAccount $"nwd34-{Guid.NewGuid()} ETF")
            transferInto budget 1000m
            record (observationOf depot (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) [ position isinA 10m 1050m december ]) |> run |> ignore
            let valuationEntry = Expect.wantSome (valuationsIn budget |> List.tryExactlyOne) "Bewertung"
            let tagesgeld = newLedgerAccountId ()
            CounterpartTakeoverFixture.saveAccount tagesgeld (YnabAccountId (Guid.NewGuid())) $"Tagesgeld {Guid.NewGuid():N}"
            let purchase = newEntryId ()
            Ledger.Persistence.appendAndApply [
                { EntryId = purchase
                  OccurredAt = now
                  Actor = romanInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = tagesgeld; Date = DateTime(2026, 12, 19); Amount = eur -50m; Payee = Some "Sparplan erfunden"
                        Memo = None; Category = None; Cleared = Cleared; Approved = true; ImportId = None } } ]
            |> run
            let outcome =
                match Ledger.CommandHandlers.setEntryTransfer (romanAt now) purchase budget |> run with
                | Ok outcome -> outcome
                | Error message -> failtest message
            Expect.isNone outcome.LinkedCounterpartDate "nicht verbunden"
            let after = Expect.wantSome (Ledger.Persistence.loadEntry valuationEntry.Id |> run) "Bewertung"
            Expect.equal
                (after.TransferAccountId, after.TransferEntryId, after.Category)
                (None, None, Some category)
                "die Bewertung bleibt mit ihrer Kategorie"
            let counterpart =
                Ledger.Persistence.loadEntriesForAccount budget |> run
                |> List.filter (fun e -> e.TransferEntryId = Some purchase)
            Expect.equal (counterpart |> List.map (fun e -> e.Amount)) [ eur 50m ] "Gegenbuchung im Budget-Konto"
    ]
