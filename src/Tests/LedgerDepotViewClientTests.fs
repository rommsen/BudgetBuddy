module LedgerDepotViewClientTests

// Die Depot-Ansicht im Kassenbuch (ledger-qj7tk, ADR 0117 Punkt 7): welche Hinweise die Seitenleiste bei
// Wertpapierkonten trägt, wann ein Kurs „alt“ ist, die Sätze des Hinweises „Kauf oder Verkauf nicht zugeordnet“, was
// der Kopf statt des Bankvergleichs zeigt, die Gruppen „Budget“ und „Vermögen“ und wie Tab, Detail und „Neues Papier
// im Depot“ im Modell gehen. Die View ruft nur diese reinen Funktionen auf (Test-Doktrin Punkt 1); das Gerenderte
// belegen `npm run skizze:vergleich -- ledger-qj7tk` und der Browser-Test `[flow:papier-einordnen]`. Alle Daten sind
// erfunden (ISIN mit Land XX).

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.State
open Components.Ledger.View
open Client.DesignSystem

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private giro = Guid.Parse "0195cc00-0000-7000-8000-00000000b001"
let private catchAll = Guid.Parse "0195cc00-0000-7000-8000-00000000b002"
let private moneyMarket = Guid.Parse "0195cc00-0000-7000-8000-00000000b003"
let private extra = Guid.Parse "0195cc00-0000-7000-8000-00000000b004"
let private depotId = Guid.Parse "0195cc00-0000-7000-8000-00000000b0d0"
let private candidateEntry = Guid.Parse "0195cc00-0000-7000-8000-00000000b0e1"

let private account (id: Guid) (name: string) (kind: LedgerAccountKindView) (onBudget: bool) : LedgerAccountView =
    { Id = id; Name = name; Kind = kind; YnabAccountId = None; Closed = false; OnBudget = onBudget }

let private accounts =
    [ account giro "Girokonto" LedgerBankAccount true
      account extra "Extra-Konto" LedgerBankAccount true
      account moneyMarket "Geldmarkt-ETF" LedgerSecuritiesAccount true
      account catchAll "Direkt-Depot" LedgerSecuritiesAccount false ]

let private position (isin: string) (name: string) (isNew: bool) : DepotPositionView =
    { Isin = isin
      Wkn = Some (isin.Substring(2, 6))
      Name = name
      Quantity = 12m
      Price = Some (DepotPricePerUnit (eur 104.5m))
      PriceTime = Some (DepotTimeAt (DateTime(2026, 12, 18, 17, 30, 0)))
      Value = Some (eur 1254m)
      CostPrice = Some (eur 101.2m)
      Cost = Some (eur 1214.4m)
      Gain = Some (eur 39.6m)
      GainPercent = Some 3.26m
      IsNew = isNew }

let private view (accountId: Guid) (onBudget: bool) (positions: DepotPositionView list) (trade: DepotUnassignedTradeView option) : DepotAccountView =
    { AccountId = accountId
      DepotId = depotId
      OnBudget = onBudget
      Positions = positions
      TotalValue = Some (eur 19159.73m)
      TotalCost = Some (eur 16110.30m)
      TotalGain = Some (eur 3049.43m)
      TotalGainPercent = Some 18.93m
      Balance = eur 18150.40m
      ValuedOn = Some (DateTime(2026, 12, 1))
      MarketValue = Some (eur 19159.73m)
      MarketValueOverBalance = Some (eur 1009.33m)
      NextValuation = Some (eur 1009.33m)
      PricedAt = Some (DateTime(2026, 12, 18, 17, 30, 0, DateTimeKind.Local).ToUniversalTime())
      PriceChangeSinceValuation = Some (eur 24.73m)
      Fetch = { Bank = "ING"; DepotNumberEnd = "4711"; FetchedAt = Some (DateTime(2026, 12, 19, 7, 19, 0, DateTimeKind.Local).ToUniversalTime()) }
      UnassignedTrade = trade }

let private trade (difference: decimal) (baseDate: DateTime option) (candidate: DepotPurchaseCandidateView option) : DepotUnassignedTradeView =
    { Isin = "XX0000A1B014"; SecurityName = "Welt-ETF Beispiel"; QuantityDifference = difference; BaseValuationDate = baseDate; Candidate = candidate }

let private withNewPaper = view catchAll false [ position "XX0000F3G011" "Beispiel Geldmarkt Fonds" true ] None
let private budgetWithGap = view moneyMarket true [ position "XX0000G1M011" "Geldmarkt-ETF Beispiel (Acc)" false ] None

let private comparison (accountId: Guid) (difference: decimal) : BankComparisonView =
    { AccountId = accountId
      ConfirmedBalance = eur 100m
      NotYetAtBank = eur 0m
      BankBalance = eur (100m + difference)
      BankBalanceObservedAt = DateTime(2026, 12, 19, 6, 19, 0, DateTimeKind.Utc)
      Difference = eur difference }

// Die Tests laufen mit TZ=Europe/Berlin (`src/Tests/Main.fs`).
let private today = DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Local)

let private update msg model =
    let m, _, _ = Components.Ledger.State.update msg model
    m

/// Eine Buchung für den Sprung über die Route einer Buchung; das Konto setzt der Test.
let private routedEntry : LedgerEntryView =
    { Id = Guid.Parse "0195cc00-0000-7000-8000-00000000b0e2"
      AccountId = giro
      Date = DateTime(2026, 12, 18)
      Amount = eur -500m
      Payee = Some "Sparplan Beispiel"
      Memo = None
      CategoryName = None
      CategoryId = None
      CategoryGroupName = None
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      Removal = None
      NeedsReview = false
      Flag = NoFlag
      OpenQuestion = None
      IsTransfer = false
      TransferAccountId = None
      AmountLockReason = None
      SplitLockReason = None
      ExternalLinks = []
      PossibleDuplicate = None
      CategoryFromOrderId = false
      ReplacedCounterpartDate = None
      UserName = None }

let private updateFull msg model = Components.Ledger.State.update msg model

/// Sammelt die Nachrichten eines Cmd ein; ein Aufruf über den Proxy wirft unter .NET und fällt dabei weg.
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> try effect collected.Add with _ -> ())
    List.ofSeq collected

let private loadedModel (selected: Guid) (views: (Guid * DepotAccountView) list) =
    let model = fst (Components.Ledger.State.init ())
    { model with
        Accounts = Success { Accounts = accounts; DefaultAccountId = Some giro }
        SelectedFilter = Some (OneAccount selected)
        DepotViews = views |> List.map (fun (id, v) -> id, Success v) |> Map.ofList }

[<Tests>]
let sidebarTests =
    testList "Depot-Ansicht: Hinweise in der Seitenleiste" [

        test "Ein Wertpapierkonto weicht nie ab: Auffangkonto mit neuem Papier und Budget-Depot mit Lücke" {
            let securities = securitiesAccountIds (Success { Accounts = accounts; DefaultAccountId = None })
            let comparisons = Success [ comparison giro 12.4m; comparison catchAll 1254m; comparison moneyMarket 162.83m ]
            Expect.equal (deviatingAccountIds securities comparisons) (Set.ofList [ giro ]) "nur das Girokonto weicht ab"
            let hints = depotHints (Map.ofList [ catchAll, Success withNewPaper; moneyMarket, Success budgetWithGap ])
            let deviating = deviatingAccountIds securities comparisons
            Expect.equal (sidebarAccountHint deviating hints (OneAccount catchAll)) (Some "neues Papier") "Auffangkonto"
            Expect.isNone (sidebarAccountHint deviating hints (OneAccount moneyMarket)) "Budget-Depot mit Lücke: kein „weicht ab“"
            Expect.equal (sidebarAccountHint deviating hints (OneAccount giro)) (Some "weicht ab") "Girokonto wie bisher"
        }

        test "„nicht zugeordnet“, solange ein Kauf oder Verkauf nicht zugeordnet ist" {
            let withTrade = view moneyMarket true [] (Some (trade 10m (Some (DateTime(2026, 12, 1))) None))
            Expect.equal (depotHint withTrade) (Some "nicht zugeordnet") "nicht zugeordnet"
            Expect.isNone (depotHint budgetWithGap) "ohne offene Punkte kein Hinweis"
        }

        test "Hat ein Konto beides, gewinnt „neues Papier“" {
            let both = { withNewPaper with UnassignedTrade = Some (trade 10m None None) }
            Expect.equal (depotHint both) (Some "neues Papier") "neues Papier vor nicht zugeordnet"
        }

        test "Eine geladene Sicht behält ihren Hinweis beim Neuladen und nach einem späten Fehler" {
            let model = loadedModel giro [ catchAll, withNewPaper ]
            let reloading = update LoadDepotViews model
            Expect.equal (depotHints reloading.DepotViews) (Map.ofList [ catchAll, "neues Papier" ]) "während des Ladens"
            let failed = update (DepotViewsLoaded (reloading.DepotViewsGeneration, [ catchAll, Error "weg"; moneyMarket, Error "weg" ])) reloading
            Expect.equal (depotHints failed.DepotViews) (Map.ofList [ catchAll, "neues Papier" ]) "nach dem Fehler"
            Expect.equal failed.DepotViews.[moneyMarket] (Failure "weg") "ohne stehende Sicht still gescheitert, kein Hinweis"
        }
    ]

[<Tests>]
let groupTests =
    testList "Depot-Ansicht: Gruppen „Budget“ und „Vermögen“" [

        test "„Alle im Budget“ summiert nur die Konten im Budget, „Vermögen“ trägt die Konten außerhalb mit Summe" {
            let balances =
                Success
                    [ { AccountId = giro; Balance = eur 2318.55m }
                      { AccountId = extra; Balance = eur 5747.22m }
                      { AccountId = moneyMarket; Balance = eur 44186.30m }
                      { AccountId = catchAll; Balance = eur 18150.40m } ]
            let groups = buildAccountGroups accounts balances
            let all = groups.Budget |> List.head
            Expect.equal all.Label "Alle im Budget" "Name"
            Expect.equal all.Balance (BalanceShown (eur 52252.07m)) "Summe nur im Budget"
            Expect.equal (groups.Budget |> List.map (fun c -> c.Label)) [ "Alle im Budget"; "Girokonto"; "Extra-Konto"; "Geldmarkt-ETF" ] "Budget"
            Expect.equal (groups.Wealth |> List.map (fun c -> c.Label)) [ "Direkt-Depot" ] "Vermögen"
            Expect.equal groups.WealthTotal (BalanceShown (eur 18150.40m)) "Summe Vermögen"
        }
    ]

[<Tests>]
let textTests =
    testList "Depot-Ansicht: Texte und Zahlen" [

        test "Kurs alt: am Montag ist ein Kurs vom Freitag nicht alt, einer vom Donnerstag schon" {
            let monday = DateTime(2026, 12, 21)
            Expect.isFalse (priceStale monday (DepotTimeAt (DateTime(2026, 12, 18, 17, 30, 0)))) "Freitag"
            Expect.isTrue (priceStale monday (DepotTimeAt (DateTime(2026, 12, 17, 17, 30, 0)))) "Donnerstag"
            Expect.isFalse (priceStale (DateTime(2026, 12, 19)) (DepotTimeOn (DateTime(2026, 12, 18)))) "Samstag, Kurs vom Freitag"
            Expect.isTrue (priceStale (DateTime(2026, 12, 18)) (DepotTimeAt (DateTime(2026, 12, 16, 17, 30, 0)))) "Freitag, Kurs vom Mittwoch"
        }

        test "Stückzahl, Prozent und Gewinn deutsch mit Vorzeichen" {
            Expect.equal (quantityText 152.318m) "152,318" "Nachkommastellen"
            Expect.equal (quantityText 40m) "40" "ganz"
            Expect.equal (quantityText 1250m) "1.250" "Tausenderpunkt"
            Expect.equal (gainPercentText (Some 24.38m)) "+24,4 %" "Plus"
            Expect.equal (gainPercentText (Some -29.43m)) "-29,4 %" "Minus"
            Expect.equal (gainPercentText (Some 0.01m)) "0,0 %" "null"
            Expect.equal (gainText (Some (eur -192m))) "-192,00 €" "Verlust"
            Expect.equal (gainText (Some (eur 2945.83m))) "+2.945,83 €" "Gewinn"
            Expect.equal (gainColor (Some (eur 1m))) Tokens.Colors.successSoft "grün"
            Expect.equal (gainColor (Some (eur -1m))) Tokens.Colors.error "rot"
            Expect.equal (gainColor (Some (eur 0m))) Tokens.Colors.textSecondary "neutral"
            Expect.equal (positionCountText 1) "1 Position" "eine"
            Expect.equal (positionCountText 4) "4 Positionen" "mehrere"
        }

        test "Satz mit Basis-Bewertung und Kauf-Kandidat nennt das Konto der Buchung" {
            let names (id: Guid) = if id = extra then Some "Extra-Konto" else None
            let t = trade 10m (Some (DateTime(2026, 12, 1))) (Some { EntryId = candidateEntry; AccountId = extra })
            Expect.equal
                (unassignedTradeText names t)
                "Welt-ETF Beispiel: 10 Stück mehr als bei der Bewertung am 01.12. Ordne die Buchung vom Extra-Konto als Übertrag zu, dann bewertet BB den vollen Kurswert."
                "mit Kandidat"
        }

        test "Ohne Kauf-Kandidat endet der Satz mit „Setze den Kauf als Übertrag auf dieses Konto.“, bei Verkauf „weniger“ und „von diesem Konto“" {
            let t = trade 10m (Some (DateTime(2026, 12, 1))) None
            Expect.equal
                (unassignedTradeText (fun _ -> None) t)
                "Welt-ETF Beispiel: 10 Stück mehr als bei der Bewertung am 01.12. Setze den Kauf als Übertrag auf dieses Konto."
                "ohne Kandidat"
            Expect.equal
                (unassignedTradeText (fun _ -> None) (trade -2.5m (Some (DateTime(2026, 12, 1))) None))
                "Welt-ETF Beispiel: 2,5 Stück weniger als bei der Bewertung am 01.12. Setze den Verkauf als Übertrag von diesem Konto."
                "Verkauf"
        }

        test "Verkauf ohne Basis-Bewertung und Kauf-Kandidat ohne bekannten Kontonamen" {
            Expect.equal
                (unassignedTradeText (fun _ -> None) (trade -3m None None))
                "Welt-ETF Beispiel: 3 Stück, noch nicht bewertet. Setze den Verkauf als Übertrag von diesem Konto, dann bewertet BB den vollen Kurswert."
                "Verkauf ohne Basis"
            let unknownAccount = trade 10m (Some (DateTime(2026, 12, 1))) (Some { EntryId = candidateEntry; AccountId = Guid.NewGuid() })
            Expect.equal
                (unassignedTradeText (fun _ -> None) unknownAccount)
                "Welt-ETF Beispiel: 10 Stück mehr als bei der Bewertung am 01.12. Ordne die Buchung als Übertrag zu, dann bewertet BB den vollen Kurswert."
                "Kandidat ohne Kontonamen"
        }

        test "Einstand je Stück in drei Formen, Konto als Budget-Geld oder Vermögen" {
            let p = position "XX0000A1B014" "Welt-ETF Beispiel (Acc)" false
            Expect.equal (costPerUnitText p) (Some "101,20 € je Stück") "Kurs je Stück"
            Expect.equal
                (costPerUnitText { p with Price = Some (DepotPriceInPercent 101.25m); CostPrice = Some (eur 99.5m) })
                (Some "99,50 %")
                "Kurs in Prozent vom Nennwert: Einstand in Prozent"
            Expect.isNone (costPerUnitText { p with CostPrice = None }) "ohne Einstandskurs nichts"
            Expect.equal (positionAccountScope true) "Budget-Geld" "im Budget"
            Expect.equal (positionAccountScope false) "Vermögen, außerhalb des Budgets" "außerhalb"
        }

        test "Ohne Basis-Bewertung: „noch nicht bewertet“" {
            Expect.equal
                (unassignedTradeText (fun _ -> None) (trade 12m None None))
                "Welt-ETF Beispiel: 12 Stück, noch nicht bewertet. Setze den Kauf als Übertrag auf dieses Konto, dann bewertet BB den vollen Kurswert."
                "ohne Basis"
        }

        test "Kopf: Bewertung und Abruf hinter Konto und Stand" {
            Expect.equal (depotHeaderExtra today withNewPaper) (Some " · Bewertet am 01.12. · Abgerufen heute 07:19") "beides"
            let none = { withNewPaper with ValuedOn = None; Fetch = { withNewPaper.Fetch with FetchedAt = None } }
            Expect.isNone (depotHeaderExtra today none) "ohne beides nichts"
        }
    ]

[<Tests>]
let gapTests =
    testList "Depot-Ansicht: Kopf statt Bankvergleich" [

        test "Außerhalb des Budgets: Lücke neutral mit dem Monat der nächsten Bewertung" {
            match depotGapDisplay today withNewPaper with
            | Some (DepotGapNeutral (headline, rows)) ->
                Expect.equal headline "Kurswert heute +1.009,33 € gegenüber dem Stand" "Kopf"
                Expect.equal (rows |> List.map (fun r -> r.Label)) [ "Kurswert, 18.12. 17:30"; "Stand, bewertet am 01.12."; "Nächste Bewertung, ohne Budget-Wirkung" ] "Zeilen"
                Expect.equal (rows |> List.map (fun r -> r.Value)) [ "19.159,73 €"; "18.150,40 €"; "Januar" ] "Werte"
                Expect.isFalse (List.last rows).Mono "der Monat ist kein Betrag"
            | other -> failtest $"neutrale Lücke erwartet, war {other}"
        }

        test "Im Budget: dritte Zeile „Zu verteilen“ grün bei Plus, rot bei Minus" {
            match depotGapDisplay today budgetWithGap with
            | Some (DepotGapNeutral (_, rows)) ->
                let third = List.last rows
                Expect.equal third.Label "Mit der nächsten Bewertung nach „Zu verteilen“" "Bezeichnung"
                Expect.equal third.Value "+1.009,33 €" "Betrag"
                Expect.equal third.ValueColor Tokens.Colors.successSoft "grün"
            | other -> failtest $"neutrale Lücke erwartet, war {other}"
            let minus = { budgetWithGap with MarketValueOverBalance = Some (eur -50m); NextValuation = Some (eur -50m) }
            match depotGapDisplay today minus with
            | Some (DepotGapNeutral (_, rows)) -> Expect.equal (List.last rows).ValueColor Tokens.Colors.error "rot"
            | other -> failtest $"neutrale Lücke erwartet, war {other}"
        }

        // Regression (ledger-qg85z): der Kopf kündigte bei einem Übertrag ohne Stücke im Bestand Kurswert minus Stand für
        // „Zu verteilen“ an, die Bewertung bucht nur den Kurseffekt.
        test "Übertrag ohne Stücke im Bestand: eigene Zeile mit der Differenz, darunter der Betrag der Bewertung" {
            let rowsOf (market: decimal) (balance: decimal) (next: decimal) =
                let view =
                    { budgetWithGap with
                        MarketValue = Some (eur market)
                        Balance = eur balance
                        MarketValueOverBalance = Some (eur (market - balance))
                        NextValuation = Some (eur next) }
                match depotGapDisplay today view with
                | Some (DepotGapNeutral (headline, rows)) -> headline, rows
                | other -> failtest $"neutrale Lücke erwartet, war {other}"
            let headline, rows = rowsOf 1000m 1500m 0m
            Expect.equal headline "Kurswert heute -500,00 € gegenüber dem Stand" "der Satz bleibt"
            Expect.equal
                (rows |> List.map (fun r -> r.Label, r.Value))
                [ "Kurswert, 18.12. 17:30", "1.000,00 €"
                  "Stand, bewertet am 01.12.", "1.500,00 €"
                  "Übertrag ohne Änderung im Bestand", "-500,00 €"
                  "Mit der nächsten Bewertung nach „Zu verteilen“", "0,00 €" ]
                "Kauf gesetzt, Kurs unverändert"
            let transfer = rows |> List.item 2
            Expect.equal (transfer.ValueColor, transfer.Mono) (Tokens.Colors.textSecondary, true) "die Erklärung ist neutral, in Mono"
            Expect.equal (List.last rows).ValueColor Tokens.Colors.textSecondary "0 ist neutral"
            let lastTwo rows = rows |> List.skip 2 |> List.map (fun (r: Client.DesignSystem.Card.ValuationGapRow) -> r.Value, r.ValueColor)
            Expect.equal
                (rowsOf 1010m 1500m 10m |> snd |> lastTwo)
                [ "-500,00 €", Tokens.Colors.textSecondary; "+10,00 €", Tokens.Colors.successSoft ]
                "Kauf gesetzt, Kurs gestiegen"
            Expect.equal
                (rowsOf 1010m 500m 10m |> snd |> lastTwo)
                [ "+500,00 €", Tokens.Colors.textSecondary; "+10,00 €", Tokens.Colors.successSoft ]
                "Verkauf gesetzt, Stücke noch im Bestand"
        }

        test "Bucht die Bewertung den vollen Ausgleich, bleibt es bei drei Zeilen, auch bei Bruchteilen eines Cents" {
            let rounded = { budgetWithGap with MarketValueOverBalance = Some (eur 10.005m); NextValuation = Some (eur 10.01m) }
            for view in [ budgetWithGap; rounded ] do
                match depotGapDisplay today view with
                | Some (DepotGapNeutral (_, rows)) ->
                    Expect.equal
                        (rows |> List.map (fun r -> r.Label))
                        [ "Kurswert, 18.12. 17:30"; "Stand, bewertet am 01.12."; "Mit der nächsten Bewertung nach „Zu verteilen“" ]
                        "Zeilen"
                | other -> failtest $"neutrale Lücke erwartet, war {other}"
        }

        test "Nicht zugeordnet im Budget: Abweichung = Kurswert − Stand − Kursänderung" {
            let withTrade = { budgetWithGap with UnassignedTrade = Some (trade 10m (Some (DateTime(2026, 12, 1))) None) }
            match depotGapDisplay today withTrade with
            | Some (DepotGapDeviates (headline, rows)) ->
                Expect.equal headline "Weicht um +984,60 € von der Bank ab" "1.009,33 − 24,73"
                Expect.equal
                    (rows |> List.map (fun r -> r.Label, r.Value))
                    [ "Bank, Kurswert 18.12. 17:30", "19.159,73 €"
                      "Stand, bewertet am 01.12.", "18.150,40 €"
                      "Davon Kursänderung, erwartet", "+24,73 €" ]
                    "Zeilen"
            | other -> failtest $"Abweichung erwartet, war {other}"
        }

        test "Ohne Betrag der nächsten Bewertung kündigt der Kopf keinen an" {
            match depotGapDisplay today { budgetWithGap with NextValuation = None } with
            | Some (DepotGapNeutral (_, rows)) ->
                Expect.equal (rows |> List.map (fun r -> r.Label)) [ "Kurswert, 18.12. 17:30"; "Stand, bewertet am 01.12." ] "Zeilen"
            | other -> failtest $"neutrale Lücke erwartet, war {other}"
        }

        test "Ohne Kurswert kein Kopf" {
            Expect.isNone (depotGapDisplay today { withNewPaper with MarketValue = None }) "nichts"
        }
    ]

[<Tests>]
let overviewTests =
    testList "Depot-Ansicht: Übersicht im Panel" [

        test "Budget-Achse, Tag der Bewertung, neue Papiere und Abruf des Depots" {
            let o = depotOverview today (fun _ -> None) withNewPaper
            Expect.equal o.Scope "außerhalb des Budgets" "Achse"
            Expect.equal o.ValuedNote "Stand der Bewertung vom 01.12." "Bewertung"
            Expect.equal (o.NewPositions |> List.map (fun p -> p.Name)) [ "Beispiel Geldmarkt Fonds" ] "neu"
            Expect.equal o.Fetch (Some ("ING, Depot ····4711", "heute 07:19")) "Abruf"
            Expect.isNone o.Unassigned "kein Befund"
        }

        test "Im Budget mit Befund: Satz und Kauf-Kandidat" {
            let candidate = { EntryId = candidateEntry; AccountId = extra }
            let withTrade = { budgetWithGap with UnassignedTrade = Some (trade 10m None (Some candidate)) }
            let o = depotOverview today (fun _ -> None) withTrade
            Expect.equal o.Scope "im Budget" "Achse"
            Expect.equal (o.Unassigned |> Option.bind snd) (Some candidate) "Kandidat"
        }

        test "Der Teil des Depots steht nur bei einem gewählten Wertpapierkonto, nicht beim Girokonto und nicht in „Alle im Budget“" {
            let model = loadedModel catchAll [ catchAll, withNewPaper ]
            let overview = panelOverview today accounts (Success []) model
            Expect.isSome overview.Depot "Direkt-Depot"
            let onGiro = { model with SelectedFilter = Some (OneAccount giro) }
            Expect.isNone (panelOverview today accounts (Success []) onGiro).Depot "Girokonto"
            let onAll = { model with SelectedFilter = Some AllAccounts }
            Expect.isNone (panelOverview today accounts (Success []) onAll).Depot "Alle im Budget"
        }

        // Seitenleiste und Übersicht lesen dieselbe Menge (`deviatingIds`): ein Wertpapierkonto steht nie unter
        // „weicht ab“, auch nicht mit Differenz zur Bank.
        test "In „Alle im Budget“ steht nur das Girokonto unter „weicht ab“, nicht Auffangkonto und Geldmarkt-ETF" {
            let model =
                { loadedModel giro [] with
                    SelectedFilter = Some AllAccounts
                    BankComparison = Success [ comparison catchAll 1254m; comparison moneyMarket 162.83m; comparison giro 12.4m ] }
            Expect.equal (panelOverview today accounts (Success []) model).Deviating [ giro, "Girokonto" ] "nur das Girokonto"
        }

        test "„Kauf oder Verkauf · nicht zugeordnet ›“ führt mit Kauf-Kandidat zur Buchung, ohne zum Tab „Positionen“" {
            let candidate = { EntryId = candidateEntry; AccountId = extra }
            Expect.equal (unassignedTradeTarget (Some candidate)) (JumpToPurchaseCandidate candidate) "zur Buchung"
            Expect.equal (unassignedTradeTarget None) ShowPositions "zum Hinweis"
        }
    ]

[<Tests>]
let modelTests =
    testList "Depot-Ansicht: Tab, Detail und „Neues Papier im Depot“" [

        test "Tab „Positionen“ nur bei einem Wertpapierkonto; ein Kontowechsel schließt ihn" {
            let model = update ShowPositions (loadedModel catchAll [ catchAll, withNewPaper ])
            Expect.isTrue (positionsOpen model) "Direkt-Depot"
            Expect.isFalse (positionsOpen { model with SelectedFilter = Some (OneAccount giro) }) "Girokonto hat keine Positionen"
            let switched = update (SelectFilter (OneAccount moneyMarket)) model
            Expect.isFalse switched.PositionsShown "Kontowechsel zeigt die Buchungen"
            Expect.isFalse (update ShowBookingsList model).PositionsShown "Tab Buchungen"
        }

        test "Ein Klick auf eine Position öffnet ihr Detail, auf eine neue „Neues Papier im Depot“ mit dem Namen vorbelegt" {
            let model = update ShowPositions (loadedModel catchAll [ catchAll, withNewPaper ])
            let old = position "XX0000A1B014" "Welt-ETF Beispiel (Acc)" false
            let detail = update (PositionClicked old) model
            Expect.equal detail.SelectedPosition (Some old.Isin) "Detail"
            Expect.isNone detail.Classify "kein Dialog"
            let fresh = position "XX0000F3G011" "Beispiel Geldmarkt Fonds" true
            let dialog = update (PositionClicked fresh) model
            Expect.isNone dialog.SelectedPosition "kein Detail"
            Expect.equal
                dialog.Classify
                (Some { DepotId = depotId; Isin = fresh.Isin; AccountName = fresh.Name; Send = ClassifyIdle })
                "Dialog vorbelegt"
        }

        test "„Zur Buchung ›“ schließt den Tab und öffnet die Buchung des Kauf-Kandidaten" {
            let model = update ShowPositions (loadedModel moneyMarket [ moneyMarket, budgetWithGap ])
            let after, _, external = updateFull (JumpToPurchaseCandidate { EntryId = candidateEntry; AccountId = extra }) model
            Expect.isFalse after.PositionsShown "Tab Buchungen"
            Expect.equal external (OpenEntry candidateEntry) "Route der Buchung"
        }

        // Bug aus dem Review von ledger-qj7tk: der Sprung zu einer Buchung auf dem Wertpapierkonto (Route der Buchung,
        // etwa „Zur Buchung ›“ oder aus dem Kategorie-Detail) ließ den Tab „Positionen“ offen, die Buchung stand
        // gewählt in einer Liste, die nicht zu sehen war; nach dem Verlassen der Seite stand er beim Rückweg wieder da.
        test "Der Sprung zu einer Buchung zeigt den Tab „Buchungen“, das Verlassen der Seite schließt „Positionen“" {
            let shown =
                update ShowPositions (loadedModel moneyMarket [ moneyMarket, budgetWithGap ])
                |> update (PositionClicked (position "XX0000G1M011" "Geldmarkt-ETF Beispiel (Acc)" false))
            let onDepot = { routedEntry with AccountId = moneyMarket }
            let jumped = update (RouteEntryLoaded (onDepot.Id, Ok (Some onDepot))) { shown with PendingRouteEntry = Some onDepot.Id }
            Expect.isFalse (positionsOpen jumped) "Tab Buchungen"
            Expect.isNone jumped.SelectedPosition "kein Detail einer Position"
            Expect.equal (jumped.DetailFor |> Option.map (fun e -> e.Id)) (Some onDepot.Id) "die Buchung ist gewählt"
            let left = update (LeaveRouteEntry OtherPage) shown
            Expect.isFalse left.PositionsShown "nach dem Verlassen kein Tab „Positionen“"
            Expect.isNone left.SelectedPosition "kein Detail einer Position"
        }

        test "Die Depot-Ansichten laden nur für Wertpapierkonten, eine späte Antwort fällt weg" {
            let model = loadedModel giro []
            let started = update LoadDepotViews model
            Expect.equal (started.DepotViews |> Map.toList |> List.map fst |> Set.ofList) (Set.ofList [ catchAll; moneyMarket ]) "zwei Depots"
            let late = update (DepotViewsLoaded (started.DepotViewsGeneration - 1, [ catchAll, Ok withNewPaper ])) started
            Expect.equal late.DepotViews.[catchAll] Loading "überholt"
            let loaded = update (DepotViewsLoaded (started.DepotViewsGeneration, [ catchAll, Ok withNewPaper; moneyMarket, Error "x" ])) started
            Expect.equal loaded.DepotViews.[catchAll] (Success withNewPaper) "geladen"
            Expect.equal loaded.DepotViews.[moneyMarket] (Failure "x") "still gescheitert"
        }

        test "Mit dem Bankvergleich laden die Depot-Ansichten" {
            let _, cmd, _ = updateFull LoadBankComparison (loadedModel catchAll [])
            Expect.contains (dispatched cmd) LoadDepotViews "Depot-Ansichten"
        }

        test "Konten im Hintergrund nachgeladen, gleicher Filter: Liste und Depot-Ansichten laden neu" {
            let model = { loadedModel catchAll [ catchAll, withNewPaper ] with Entries = Success [] }
            let after, cmd, _ = updateFull (AccountsRefreshed (model.AccountsGeneration, Ok { Accounts = accounts; DefaultAccountId = Some giro })) model
            Expect.equal after.SelectedFilter (Some (OneAccount catchAll)) "Filter bleibt"
            Expect.equal (dispatched cmd) [ RefreshEntries; LoadDepotViews ] "genau diese"
        }
    ]

// ============================================
// „Papier einordnen“: Antwort an ihren Dialog gebunden
// ============================================

// Bug aus dem Review von ledger-qj7tk: Die Antwort auf „Papier einordnen“ wirkte auf den Dialog, der gerade offen war.
// Schloss Roman den Dialog während des Sendens, ging eine Ablehnung still verloren; ein zweiter Dialog bekam die
// Meldungen des ersten oder wurde von dessen Erfolg geschlossen. Aufzählung aller Reihenfolgen (Test-Doktrin Punkt 20)
// mit einem eigenen Orakel, das nur weiß, welcher Dialog welche Anfrage geschickt hat.

let private paperA = position "XX0000N1A011" "Beispiel Neu A" true
let private paperB = position "XX0000N1B012" "Beispiel Neu B" true
let private twoNewPapers = view catchAll false [ paperA; paperB ] None

/// Wo das Orakel den Dialog sieht: nichts geschickt, die k-te Anfrage unterwegs (mit Wahl) oder abgelehnt mit der
/// Meldung der k-ten Anfrage.
type private OraclePhase =
    | OracleIdle
    | OracleSending of int * SecurityClassificationChoice
    | OracleRejected of int

type private ClassifyOracle =
    { Dialog: (string * OraclePhase) option
      /// Die echte Nummer der k-ten Anfrage, aus dem Modell gelesen, sobald sie geschickt ist.
      Requests: Map<int, int>
      Answered: Set<int> }

let private rejection (k: int) = [ $"Abgelehnt {k}"; "Zweiter Grund" ]

let private classifySteps (oracle: ClassifyOracle) : (string * Msg) list =
    [ "A öffnen", PositionClicked paperA
      "B öffnen", PositionClicked paperB
      "Vermögen", ClassifySecurity ClassifyAsWealth
      "Neues Budget-Konto", ClassifySecurity (ClassifyIntoNewAccount "Beispiel")
      "Schließen", CloseClassify
      for KeyValue (k, request) in oracle.Requests do
          if not (oracle.Answered.Contains k) then
              $"Ok {k}", SecurityClassified (request, Ok { OpenedAccountId = None })
              $"Fehler {k}", SecurityClassified (request, Error (rejection k)) ]

/// Was nach dem Schritt gelten muss, und der neue Stand des Orakels.
let private classifyExpect (path: string) (oracle: ClassifyOracle) (name: string) (msg: Msg) (model: Model) : Model * ClassifyOracle =
    let after, cmd, external = Components.Ledger.State.update msg model
    let dispatched =
        match msg with
        // Die Anfrage selbst läuft über den Proxy und wird nicht ausgeführt.
        | ClassifySecurity _ -> []
        | _ ->
            let sent = ResizeArray<Msg>()
            for sub in cmd do sub sent.Add
            List.ofSeq sent
    let next =
        match msg with
        | PositionClicked p -> { oracle with Dialog = Some (p.Isin, OracleIdle) }
        | CloseClassify -> { oracle with Dialog = None }
        | ClassifySecurity choice ->
            match oracle.Dialog with
            | Some (isin, phase) when (match phase with OracleSending _ -> false | _ -> true) ->
                let k = oracle.Requests.Count + 1
                let request =
                    match after.Classify with
                    | Some { Send = ClassifySending (request, _) } -> request
                    | other -> failtest $"{path}: Anfrage erwartet, Dialog {other}"
                Expect.isFalse (oracle.Requests |> Map.exists (fun _ r -> r = request)) $"{path}: neue Nummer je Anfrage"
                Expect.isNonEmpty cmd $"{path}: Anfrage geht hinaus"
                { oracle with Dialog = Some (isin, OracleSending (k, choice)); Requests = oracle.Requests.Add(k, request) }
            | _ ->
                Expect.isTrue (cmd.IsEmpty) $"{path}: keine zweite Anfrage"
                oracle
        | SecurityClassified (request, result) ->
            let k = oracle.Requests |> Map.findKey (fun _ r -> r = request)
            let own =
                match oracle.Dialog with
                | Some (_, OracleSending (sent, _)) -> sent = k
                | _ -> false
            let answered = { oracle with Answered = oracle.Answered.Add k }
            match result with
            | Ok _ ->
                Expect.equal dispatched [ RefreshAccounts; LoadBalances ] $"{path}: lädt Konten und Stände neu"
                Expect.equal external NoOp $"{path}: keine Meldung"
                if own then { answered with Dialog = None } else answered
            | Error _ ->
                if own then
                    Expect.equal external NoOp $"{path}: Ablehnung im Dialog"
                    { answered with Dialog = oracle.Dialog |> Option.map (fun (isin, _) -> isin, OracleRejected k) }
                else
                    Expect.equal
                        external
                        (PostFeedback (failedFeedback "Papier nicht eingeordnet" (String.concat "; " (rejection k))))
                        $"{path}: Ablehnung ohne ihren Dialog wird zur Meldung"
                    answered
        | _ -> oracle
    let expected =
        next.Dialog
        |> Option.map (fun (isin, phase) ->
            isin,
            match phase with
            | OracleIdle -> ClassifyIdle
            | OracleSending (k, choice) -> ClassifySending (next.Requests.[k], choice)
            | OracleRejected k -> ClassifyRejected (rejection k))
    Expect.equal (after.Classify |> Option.map (fun d -> d.Isin, d.Send)) expected $"{path} → {name}: Dialog"
    after, next

/// Wie viele Schritte die Aufzählung tief geht.
let private classifyDepth = 6

[<Tests>]
let classifyOrderTests =
    testList "Depot-Ansicht: Antwort auf „Papier einordnen“" [

        test "Jede Reihenfolge aus Öffnen, Senden, Schließen, anderem Papier und Antwort trifft nur den eigenen Dialog" {
            let start = update ShowPositions (loadedModel catchAll [ catchAll, twoNewPapers ])
            let mutable paths = 0
            let mutable foreignRejections = 0
            let rec walk (depth: int) (path: string) (oracle: ClassifyOracle) (model: Model) =
                paths <- paths + 1
                if depth < classifyDepth then
                    for name, msg in classifySteps oracle do
                        let after, next = classifyExpect path oracle name msg model
                        match msg with
                        | SecurityClassified (_, Error _) when next.Dialog = oracle.Dialog -> foreignRejections <- foreignRejections + 1
                        | _ -> ()
                        walk (depth + 1) $"{path} → {name}" next after
            walk 0 "Start" { Dialog = None; Requests = Map.empty; Answered = Set.empty } start
            // Die Aufzählung muss die Fälle des Bugs erreichen: Ablehnungen ohne ihren Dialog.
            Expect.isGreaterThan foreignRejections 100 "Ablehnungen zu geschlossenen oder anderen Dialogen"
            Expect.isGreaterThan paths 10000 "genug Reihenfolgen"
        }

        // Bug (Bestandsreview 2026-12-24, ledger-k479r): waren die Übertragsziele schon geladen, fehlte das neue Konto im
        // Kategorie-Picker, im Split-Editor und in „Neue Buchung“ bis zum Neuladen der App.
        test "Nach „Neues Konto“ laden die Übertragsziele neu, die bisherigen bleiben bis zur Antwort und nach einem Fehler" {
            let targetOf (id: Guid) name : TransferTargetView = { AccountId = LedgerAccountId id; Name = name; Balance = eur 0m; YnabAccountId = None }
            let old, added = targetOf catchAll "Giro", targetOf (Guid.NewGuid ()) "Depot neu"
            let classified opened model = Components.Ledger.State.update (SecurityClassified (1, Ok { OpenedAccountId = opened })) model
            let sentAfter opened model = classified opened model |> fun (_, cmd, _) -> dispatched cmd
            let shown = { loadedModel catchAll [ catchAll, twoNewPapers ] with TransferTargets = Success [ old ] }
            Expect.contains (sentAfter (Some (Guid.NewGuid ())) shown) RunLoadTransferTargets "lädt neu"
            Expect.isFalse (sentAfter None shown |> List.contains RunLoadTransferTargets) "Vermögen legt kein Konto an"
            Expect.isFalse
                (sentAfter (Some (Guid.NewGuid ())) { shown with TransferTargets = NotAsked } |> List.contains RunLoadTransferTargets)
                "nie geladen: der erste Picker lädt sie"
            let loading = update RunLoadTransferTargets shown
            Expect.equal loading.TransferTargets (Success [ old ]) "die bisherigen bleiben stehen"
            Expect.equal (update (TransferTargetsLoaded (loading.TransferTargetsGeneration, Error "Netz")) loading).TransferTargets (Success [ old ]) "auch nach einem Fehler"
            let loaded = update (TransferTargetsLoaded (loading.TransferTargetsGeneration, Ok [ old; added ])) loading
            Expect.equal loaded.TransferTargets (Success [ old; added ]) "das neue Konto steht zur Wahl"
            let late = update (TransferTargetsLoaded (shown.TransferTargetsGeneration, Ok [ old ])) loaded
            Expect.equal late.TransferTargets loaded.TransferTargets "die Antwort eines früheren Ladens zählt nicht"
        }

        test "Während „Papier einordnen“ läuft, zeigt nur der gewählte Knopf den Lauf, der andere ist gesperrt" {
            let sending = ClassifySending (1, ClassifyIntoNewAccount "Beispiel")
            Expect.equal (classifyButtonState sending (ClassifyIntoNewAccount "anders")) (true, false) "gewählt: Lauf"
            Expect.equal (classifyButtonState sending ClassifyAsWealth) (false, true) "anderer: gesperrt"
            Expect.equal (classifyButtonState (ClassifySending (1, ClassifyAsWealth)) ClassifyAsWealth) (true, false) "Vermögen gewählt"
            Expect.equal (classifyButtonState (ClassifyRejected [ "x" ]) ClassifyAsWealth) (false, false) "nach Ablehnung frei"
            Expect.equal (classifyButtonState ClassifyIdle (ClassifyIntoNewAccount "")) (false, false) "vor dem Senden frei"
        }
    ]

// ============================================
// Tastatur im Tab „Positionen“ (§7.8)
// ============================================

let private keyPapers =
    [ position "XX0000K1A011" "Papier Eins" false
      position "XX0000K2B012" "Papier Zwei" false
      position "XX0000K3C013" "Papier Drei" false
      position "XX0000K4D014" "Papier Neu" true ]

let private keyModel = update ShowPositions (loadedModel catchAll [ catchAll, view catchAll false keyPapers None ])

/// Eine Taste ohne Feldfokus und ohne Zusatztaste.
let private press (key: string) (model: Model) = positionKeyFor model "BODY" false false false false key

let private isinOf (n: int) = keyPapers.[n].Isin

[<Tests>]
let positionKeyTests =
    testList "Depot-Ansicht: Positionen mit der Tastatur" [

        test "Ohne Markierung wählt ↓ die erste und ↑ die letzte Position" {
            Expect.equal (press "ArrowDown" keyModel) (Some (PositionMarkedByKey (isinOf 0))) "↓"
            Expect.equal (press "ArrowUp" keyModel) (Some (PositionMarkedByKey (isinOf 3))) "↑"
        }

        test "Nach einem Klick gehen ↑↓ von der offenen Position aus, am Ende bleibt die letzte" {
            let clicked = update (PositionClicked keyPapers.[1]) keyModel
            Expect.equal (press "ArrowDown" clicked) (Some (PositionMarkedByKey (isinOf 2))) "nächste"
            Expect.equal (press "ArrowUp" clicked) (Some (PositionMarkedByKey (isinOf 0))) "vorige"
            let atEnd = update (PositionMarkedByKey (isinOf 3)) keyModel
            Expect.equal (press "ArrowDown" atEnd) (Some (PositionMarkedByKey (isinOf 3))) "bleibt am Ende"
        }

        test "Ein offenes Detail folgt der Markierung, auf einer neuen Position zeigt das Panel die Übersicht" {
            let clicked = update (PositionClicked keyPapers.[1]) keyModel
            let stepped = update (PositionMarkedByKey (isinOf 2)) clicked
            Expect.equal stepped.SelectedPosition (Some (isinOf 2)) "Detail folgt"
            Expect.equal (positionCursor stepped) (Some (isinOf 2)) "Cursor"
            let onNew = update (PositionMarkedByKey (isinOf 3)) stepped
            Expect.isNone onNew.SelectedPosition "kein Detail für die neue Position"
            Expect.isNone onNew.Classify "kein Dialog ohne Enter"
            Expect.equal (positionCursor onNew) (Some (isinOf 3)) "markiert"
            let withoutDetail = update (PositionMarkedByKey (isinOf 0)) keyModel
            Expect.isNone withoutDetail.SelectedPosition "ohne offenes Detail öffnet ↓ keins"
        }

        test "Enter öffnet die markierte Position: Detail oder „Neues Papier im Depot“" {
            let marked = update (PositionMarkedByKey (isinOf 0)) keyModel
            Expect.equal (press "Enter" marked) (Some (PositionClicked keyPapers.[0])) "Detail"
            let opened = update (PositionClicked keyPapers.[0]) marked
            Expect.equal opened.FocusedPosition (Some (isinOf 0)) "die Markierung bleibt"
            let onNew = update (PositionMarkedByKey (isinOf 3)) keyModel
            let dialog = update (PositionClicked keyPapers.[3]) onNew
            Expect.equal (dialog.Classify |> Option.map (fun d -> d.Isin)) (Some (isinOf 3)) "Dialog"
            Expect.isNone (press "Enter" keyModel) "ohne Markierung nichts"
            Expect.isNone (positionKeyFor marked "BUTTON" false false false false "Enter") "Enter auf einem Knopf gehört dem Knopf"
        }

        test "Ein Klick auf eine andere Position hebt die Markierung auf" {
            let marked = update (PositionMarkedByKey (isinOf 0)) keyModel
            let clicked = update (PositionClicked keyPapers.[2]) marked
            Expect.isNone clicked.FocusedPosition "Markierung weg"
            Expect.equal (positionCursor clicked) (Some (isinOf 2)) "Cursor auf der geklickten"
        }

        test "Esc schließt erst das Detail, danach reagiert die Liste nicht" {
            let opened = update (PositionClicked keyPapers.[1]) keyModel
            Expect.equal (press "Escape" opened) (Some ClosePosition) "Detail zu"
            let closed = update ClosePosition opened
            Expect.isNone (press "Escape" closed) "nichts mehr"
        }

        test "Zusatztaste, Textfeld, genommene Taste und eine Ebene darüber lassen die Liste stehen" {
            let opened = update (PositionClicked keyPapers.[1]) keyModel
            Expect.isNone (positionKeyFor opened "BODY" false true false false "ArrowDown") "Alt, Strg oder Cmd"
            Expect.isNone (positionKeyFor opened "INPUT" false false false false "ArrowDown") "im Feld"
            Expect.isNone (positionKeyFor opened "BODY" false false true false "ArrowDown") "Umschalt ohne Mehrfachauswahl"
            Expect.isNone (positionKeyFor opened "BODY" false false false true "ArrowDown") "schon genommen"
            let dialog = update (PositionClicked keyPapers.[3]) keyModel
            Expect.isNone (press "ArrowDown" dialog) "„Neues Papier im Depot“ offen"
            Expect.isNone (press "Enter" dialog) "Enter im Dialog"
            Expect.isNone (press "ArrowDown" { opened with AccountSheetOpen = true }) "Kontowahl offen"
        }

        test "Tab, Kontowechsel und Sprung zur Buchung heben die Markierung auf" {
            let marked = update (PositionMarkedByKey (isinOf 0)) keyModel
            Expect.isNone (update ShowBookingsList marked).FocusedPosition "Tab Buchungen"
            Expect.isNone (update ShowPositions marked).FocusedPosition "Tab neu gewählt"
            Expect.isNone (update (SelectFilter (OneAccount giro)) marked).FocusedPosition "Kontowechsel"
            Expect.isNone (update (LeaveRouteEntry OtherPage) marked).FocusedPosition "Seite verlassen"
        }
    ]

[<Tests>]
let rootTests =
    testList "Depot-Ansicht: Sprung im Root-State" [

        test "„Zur Buchung ›“ führt auf die Route der Buchung des Kauf-Kandidaten" {
            let candidate = { EntryId = candidateEntry; AccountId = extra }
            let root = RootModelFixture.rootModel Types.Page.Ledger
            let _, cmd = State.update (State.LedgerMsg (JumpToPurchaseCandidate candidate)) root
            Expect.contains (dispatched cmd) (State.NavigateTo (Types.Page.LedgerEntry candidateEntry)) "Route der Buchung"
        }
    ]

// ledger-t0na2: Übersicht und Kontowahl zeigen die Gruppen und Hinweise der Seitenleiste.

let private balancesOf (amounts: (Guid * decimal) list) =
    amounts |> List.map (fun (id, amount) -> ({ AccountId = id; Balance = eur amount } : LedgerAccountBalanceView))

let private loadedAccounts = Success { Accounts = accounts; DefaultAccountId = Some giro }

/// Die App startet auf der Übersicht, das Kassenbuch war nie offen: ihre Ladekommandos laufen durch das echte
/// Root-`update`.
let private overviewEntered () : State.Model =
    dispatched (State.pageLoadCmd Types.Page.Overview)
    |> List.fold (fun model msg -> State.update msg model |> fst) (RootModelFixture.rootModel Types.Page.Overview)

/// Die Antwort mit den Konten der Übersicht auf die laufende Anfrage.
let private overviewAccountsAnswer (model: State.Model) =
    let answer = Components.Overview.Types.AccountsLoaded (model.Overview.AccountsRequest, Ok { Accounts = accounts; DefaultAccountId = Some giro })
    State.update (State.OverviewMsg answer) model

let private overviewStarted () : State.Model = overviewEntered () |> overviewAccountsAnswer |> fst

let private ledgerAnswer (msg: Msg) (model: State.Model) : State.Model = State.update (State.LedgerMsg msg) model |> fst

let private overviewHint (model: State.Model) = accountHint model.Overview.Accounts model.Ledger

[<Tests>]
let overviewAccountsTests =
    testList "Konten der Übersicht: Gruppen und Hinweise" [

        // Bug ledger-t0na2: der Kopf „Konten“ nannte die Summe im Budget, darunter stand auch das Depot außerhalb.
        test "Die Summe unter jedem Kopf ergibt genau die Konten darunter" {
            let amounts = Map.ofList [ giro, 2318.55m; extra, 5747.22m; moneyMarket, 44186.30m; catchAll, 18150.40m ]
            let groups = Components.Overview.View.accountsGroups accounts (Success (balancesOf (Map.toList amounts)))
            for group in groups do
                let rows = group.Rows |> List.sumBy (fun row -> match row.Filter with OneAccount id -> amounts[id] | AllAccounts -> 0m)
                Expect.equal group.Total (BalanceShown (eur rows)) $"Summe unter „{group.Title}“"
            Expect.equal
                (groups |> List.map (fun g -> g.Title, g.Rows |> List.map (fun r -> r.Label)))
                [ "Budget", [ "Girokonto"; "Extra-Konto"; "Geldmarkt-ETF" ]; "Vermögen", [ "Direkt-Depot" ] ]
                "Köpfe und Konten"
        }

        test "Ohne Konto außerhalb des Budgets bleibt es bei einem Kopf „Konten“ mit allen Konten" {
            let inBudget = accounts |> List.filter (fun a -> a.OnBudget)
            let groups = Components.Overview.View.accountsGroups inBudget (Success (balancesOf [ giro, 10m; extra, 5m ]))
            Expect.equal
                (groups |> List.map (fun g -> g.Title, g.Total, g.Rows |> List.map (fun r -> r.Label)))
                [ "Konten", BalanceShown (eur 15m), [ "Girokonto"; "Extra-Konto"; "Geldmarkt-ETF" ] ]
                "ein Block"
        }

        test "Beim Laden und nach einem Fehler tragen beide Köpfe dasselbe wie ihre Kontozeilen" {
            for balances, expected in [ Loading, BalancePending; Failure "weg", BalanceUnavailable ] do
                let groups = Components.Overview.View.accountsGroups accounts balances
                Expect.equal groups.Length 2 "Budget und Vermögen"
                for group in groups do
                    Expect.equal group.Total expected $"Kopf „{group.Title}“"
                    for row in group.Rows do
                        Expect.equal row.Balance expected row.Label
                Expect.equal (buildAccountGroups accounts balances).WealthTotal expected "Kopf „Vermögen“ der Kontowahl"
        }

        // Bug ledger-t0na2: Bankvergleich und Depot-Ansichten luden erst mit dem Kassenbuch. Das Depot-Konto weicht ab
        // wie das Girokonto, trägt aber nie „weicht ab“, auch wenn nur die Übersicht die Konten kennt.
        test "Nach dem Start auf der Übersicht stehen die Hinweise, ohne dass das Kassenbuch offen war" {
            let started = overviewStarted ()
            Expect.equal started.Ledger.BankComparison Loading "der Bankvergleich lädt"
            Expect.equal started.Ledger.DepotViews (Map.ofList [ catchAll, Loading; moneyMarket, Loading ]) "die Depot-Ansichten laden"
            let compared =
                started
                |> ledgerAnswer (BankComparisonLoaded (started.Ledger.BankComparisonGeneration, Ok [ comparison giro 12.4m; comparison moneyMarket 162.83m ]))
            Expect.equal (overviewHint compared (OneAccount giro)) (Some "weicht ab") "Girokonto"
            Expect.isNone (overviewHint compared (OneAccount moneyMarket)) "Depot im Budget"
            Expect.isNone (overviewHint compared AllAccounts) "Alle im Budget"
            let withDepots = compared |> ledgerAnswer (DepotViewsLoaded (compared.Ledger.DepotViewsGeneration, [ catchAll, Ok withNewPaper; moneyMarket, Ok budgetWithGap ]))
            Expect.equal (overviewHint withDepots (OneAccount catchAll)) (Some "neues Papier") "Direkt-Depot"
        }

        test "Scheitert das Laden der Hinweise, bleiben Konten und Stände der Übersicht stehen" {
            let started = overviewStarted ()
            let balances = Components.Overview.Types.BalancesLoaded (started.Overview.BalancesRequest, Ok (balancesOf [ giro, 1m ]))
            let shown = State.update (State.OverviewMsg balances) started |> fst
            let failed =
                shown
                |> ledgerAnswer (BankComparisonLoaded (shown.Ledger.BankComparisonGeneration, Error "weg"))
                |> ledgerAnswer (DepotViewsLoaded (shown.Ledger.DepotViewsGeneration, [ catchAll, Error "weg"; moneyMarket, Error "weg" ]))
            Expect.equal failed.Overview shown.Overview "Übersicht unverändert"
            Expect.equal failed.Overview.Accounts loadedAccounts "Konten"
            Expect.isTrue (RemoteData.isSuccess failed.Overview.Balances) "Stände"
            Expect.isNone failed.Feedback "keine Meldung"
            for account in accounts do
                Expect.isNone (overviewHint failed (OneAccount account.Id)) account.Name
        }

        test "Hat das Kassenbuch die Konten schon, lädt die Antwort der Übersicht die Depot-Ansichten nicht ein zweites Mal" {
            let entered = overviewEntered ()
            let known = { entered with Ledger = { entered.Ledger with Accounts = loadedAccounts } }
            let after, cmd = overviewAccountsAnswer known
            Expect.equal after.Ledger.DepotViewsGeneration known.Ledger.DepotViewsGeneration "sie laden mit dem Bankvergleich"
            Expect.isEmpty cmd "kein Abruf"
        }

        test "Die Antwort der Übersicht schickt den Abruf der Depot-Ansichten ab, eine überholte nicht" {
            let entered = overviewEntered ()
            Expect.isNonEmpty (overviewAccountsAnswer entered |> snd) "Abruf"
            let stale = Components.Overview.Types.AccountsLoaded (entered.Overview.AccountsRequest - 1, Ok { Accounts = accounts; DefaultAccountId = Some giro })
            let after, cmd = State.update (State.OverviewMsg stale) entered
            Expect.equal after.Ledger.DepotViews entered.Ledger.DepotViews "überholt: nichts lädt"
            Expect.isEmpty cmd "überholt: kein Abruf"
        }

        // Review zu ledger-t0na2: nach dem Wechsel ins Budget (auch nach „Abrufen“ dort) blieben „neues Papier“ und „nicht
        // zugeordnet“ in der Seitenleiste alt oder fehlten.
        test "Kommen die Konten der Übersicht erst im Budget an, laden die Depot-Ansichten trotzdem" {
            let inBudget = { overviewEntered () with CurrentPage = Types.Page.Budget }
            let after, cmd = overviewAccountsAnswer inBudget
            Expect.equal after.Ledger.DepotViews (Map.ofList [ catchAll, Loading; moneyMarket, Loading ]) "Depot-Ansichten"
            Expect.isNonEmpty cmd "Abruf"
        }

        // Review zu ledger-t0na2: ein in den Einstellungen gewähltes Depot kennt das Kassenbuch erst, wenn es wieder offen war.
        test "Kennt das Kassenbuch ein neues Depot noch nicht, lädt die Antwort der Übersicht dessen Ansicht" {
            let entered = overviewEntered ()
            let old = Success { Accounts = accounts |> List.filter (fun a -> a.Id <> catchAll); DefaultAccountId = Some giro }
            let after, _ = overviewAccountsAnswer { entered with Ledger = { entered.Ledger with Accounts = old } }
            Expect.equal (after.Ledger.DepotViews.TryFind catchAll) (Some Loading) "das neue Depot"
        }

        // Seitenleiste und Übersicht fragen mit den Konten der Übersicht, die Kontowahl mit denen des Kassenbuchs.
        test "Der Hinweis eines Kontos ist in Seitenleiste, Übersicht und Kontowahl derselbe" {
            let root = RootModelFixture.rootModel Types.Page.Ledger
            let ledger =
                { root.Ledger with
                    Accounts = loadedAccounts
                    BankComparison = Success [ comparison giro 12.4m; comparison moneyMarket 162.83m; comparison catchAll 1254m ]
                    DepotViews = Map.ofList [ catchAll, Success withNewPaper; moneyMarket, Success (view moneyMarket true [] (Some (trade 3m None None))) ] }
            let expected =
                [ OneAccount giro, Some "weicht ab"; OneAccount extra, None; OneAccount moneyMarket, Some "nicht zugeordnet"
                  OneAccount catchAll, Some "neues Papier"; AllAccounts, None ]
            for filter, hint in expected do
                Expect.equal (accountHint ledger.Accounts ledger filter) hint "Kontowahl"
                Expect.equal (accountHint loadedAccounts { ledger with Accounts = NotAsked } filter) hint "Seitenleiste und Übersicht"
        }
    ]
