/// Der Weg vom gelesenen MT535 ins Kassenbuch (ADR 0117 Punkt 4), für die ING und Consors derselbe: Teile lesen, „Depotbestand
/// beobachten“. Ins Log kommen nur feste Sätze und Zahlen: keine ISIN, Stückzahl, kein Wert, keine Depotnummer.
module Server.Ing.DepotHoldings

open System
open Shared.Domain
open Server.Ing

/// „Depotbestand beobachten“ im Kassenbuch, live `Ledger.CommandHandlers.recordDepotHoldings` mit der Zone Europe/Berlin.
type RecordDepotHoldings = Ledger.Depot.DepotHoldingsObservation -> Async<Result<Ledger.Depot.DepotHoldingsRecorded, string>>

/// Warum ein abgerufener Depotbestand nicht im Kassenbuch steht.
type HoldingsProblem =
    /// Der Depotbestand (MT535) ließ sich nicht lesen.
    | HoldingsUnreadable of Mt535.Mt535ReadError
    /// Gelesen, aber das Kassenbuch hat ihn nicht abgelegt; der Grund steht im Server-Log.
    | HoldingsNotRecorded

/// Der feste Satz zu einem Bestand, der nicht im Kassenbuch steht.
let holdingsProblemText (bank: ImportBank) (problem: HoldingsProblem) : string =
    match problem with
    | HoldingsUnreadable error -> Mt535.describeError bank error
    | HoldingsNotRecorded -> "Der Depotbestand ließ sich nicht im Kassenbuch ablegen. Der Grund steht im Server-Log."

/// Der feste Satz zu einem Depotbestand, den die Bank oder der Dienst nicht geliefert hat.
let holdingsNotFetchedText (bank: ImportBank) (error: FintsSidecarClient.SidecarError) : string =
    $"Depotbestand nicht abgerufen: {FintsSidecarClient.sidecarErrorText bank error}"

/// Was das Kassenbuch aus einem gelesenen MT535 bekommt: Depot, Abrufzeitpunkt (UTC), Stichtag, Gesamtwert und je
/// Position ISIN, WKN, Name, Stück, Kurs, Kurszeitpunkt, Wert und Einstandskurs. Der Handelsplatz bleibt weg. Rein.
let observationOf
    (depotId: Ledger.Depot.DepotId)
    (observedAt: DateTime)
    (holdings: Mt535.DepotHoldings)
    : Ledger.Depot.DepotHoldingsObservation =
    let timeOf (time: Mt535.PriceTime) : Ledger.Depot.HoldingTime =
        match time with
        | Mt535.PricedAt at -> Ledger.Depot.HeldAt at
        | Mt535.PricedOn day -> Ledger.Depot.HeldOn day
    let priceOf (price: Mt535.PositionPrice) : Ledger.Depot.HoldingPrice =
        match price with
        | Mt535.PriceAmount money -> Ledger.Depot.PricePerUnit money
        | Mt535.PricePercent percent -> Ledger.Depot.PriceInPercent percent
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

/// Liest die Teile eines Depotabrufs und gibt den Bestand an das Kassenbuch. Wirft nie.
let recordHoldingsWith
    (bank: ImportBank)
    (log: string -> unit)
    (record: RecordDepotHoldings)
    (depotId: Ledger.Depot.DepotId)
    (observedAt: DateTime)
    (parts: byte[] list)
    : Async<Result<Ledger.Depot.DepotHoldingsRecorded, HoldingsProblem>> =
    async {
        let logDepot (text: string) = log $"{importBankName bank}-Abruf Depot: {text}"
        match Mt535.readParts parts with
        | Error error ->
            logDepot (Mt535.describeError bank error)
            return Error (HoldingsUnreadable error)
        | Ok holdings ->
            Mt535.consistencyLogLine bank holdings |> Option.iter log
            let observation = observationOf depotId observedAt holdings
            try
                match! record observation with
                | Ok recorded ->
                    logDepot $"Bestand mit {observation.Positions.Length} Positionen abgelegt, neu im Auffangkonto: {recorded.NewSecurities.Length}"
                    return Ok recorded
                | Error message ->
                    // Die Ablehnungen des Kassenbuchs sind feste Sätze ohne Bestand („Das Depot ist nicht bekannt.“).
                    logDepot $"Bestand nicht abgelegt ({message})"
                    return Error HoldingsNotRecorded
            with ex ->
                // Nur der Typ: der Text der Ausnahme könnte eine ISIN zitieren.
                logDepot $"Bestand nicht abgelegt ({ex.GetType().Name})"
                return Error HoldingsNotRecorded
    }
