module Tests.BudgetBalanceChainTests

// budgeting-r6c4t, budgeting-f9m2x und budgeting-q2h9k, ADR 0107 Punkt 1, 3 und 5 mit den Nachträgen: Vortrag und Zu
// verteilen als reine Kette, YNABs Lesart des Stands am Monatsende und BBs Kette ab dem Anker bis zum Kettenende BB.
// Seit budgeting-tehy1 gibt es keinen Vergleich und keinen Rücktest gegen YNAB mehr; die Tests der Kette ab dem Anker
// stammen aus der früheren Datei BudgetRunningComparisonTests. Alle Zahlen und Namen sind erfunden.
//
// Stellen, die den Live-Port anschließen (Test-Doktrin Punkt 3), und ihr Beleg:
// - `QueryHandlers.runningChainPortWith` baut die Quellen der Kette aus den Live-Fassungen (`loadLatestAnchorWith`,
//   `anchorTotalsWith` mit `loadMonthEventsUntilWith`, `bbMonthsWith` mit `loadMonthsEventsWith`): die Handler-Tests
//   hier lesen die Seite damit über `QueryHandlers.budgetMonthWithoutYnab` auf einer eigenen Datenbank, nur das
//   Kassenbuch ist ein Fake. Leere Summen machen „Nachträglich kategorisiert …“ rot, leere Eingaben „Eine Buchung im
//   Monat nach dem laufenden …“.
// - `Api.liveRunningChainPort`, `Api.liveLedgerInputPort` und die gemessene Kette `Api.timedBbChainSource` prüft der
//   Wächter `findMissingApiWirings` mit Gegenbeweis je Stelle (`StructureGuardTests.fs`); `Api.budgetMonthFor` prüft
//   BudgetWithoutYnabTests per Verhalten.

open System
open Microsoft.Data.Sqlite
open Dapper
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.Domain

let private run x = Async.RunSynchronously x

let private eur (milliunits: int64) : Money = { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private k = Guid.Parse "00000000-0000-0000-0000-00000000a001"
let private k2 = Guid.Parse "00000000-0000-0000-0000-00000000a002"
let private j = Guid.Parse "00000000-0000-0000-0000-0000000c0002"

/// Ein Stand mit Verfügbar je Kategorie und Zu verteilen, ohne Unkategorisiertes.
let private balance (available: (Guid * int64) list) (toBeBudgeted: int64) : MonthBalance =
    { Month = "2031-10-01"
      Carryover = Map.empty
      Available = Map.ofList available
      UncategorizedCarryover = 0L
      UncategorizedAvailable = 0L
      EndOfMonthToBeBudgeted = BudgetFigure.Computed toBeBudgeted }

let private inputs (month: string) (categories: (Guid * int64 * int64) list) (inflow: int64) : MonthInputs =
    { Month = month
      Categories = categories |> List.map (fun (id, assigned, activity) -> { Id = id; Assigned = assigned; Activity = activity })
      Inflow = Ok inflow
      Uncategorized = 0L }

let private tbb (b: MonthBalance) : int64 =
    match b.EndOfMonthToBeBudgeted with
    | BudgetFigure.Computed v -> v
    | BudgetFigure.NotComputed reason -> failtest $"Zu verteilen gerechnet erwartet: {reason}"

// ============================================
// Reine Regeln
// ============================================

let private chainTests =
    testList "Kette" [
        testCase "ein Minus im Oktober bleibt nicht in der Kategorie und senkt Zu verteilen im November" <| fun () ->
            let november = stepMonth (balance [ k, -20L ] 100L) (inputs "2031-11-01" [ k, 0L, 0L ] 0L)
            Expect.equal november.Carryover[k] 0L "Vortrag"
            Expect.equal (tbb november) 80L "Zu verteilen"

        testCase "ein Plus von 30 € mit 10 € Zugewiesen und 5 € Aktivität ergibt 35 € Verfügbar" <| fun () ->
            let november = stepMonth (balance [ k, 30000L ] 0L) (inputs "2031-11-01" [ k, 10000L, -5000L ] 0L)
            Expect.equal november.Carryover[k] 30000L "Vortrag"
            Expect.equal november.Available[k] 35000L "Verfügbar"

        testCase "Zu verteilen bleibt ohne Eingaben gleich" <| fun () ->
            let november = stepMonth (balance [] 35450L) (inputs "2031-11-01" [] 0L)
            Expect.equal (tbb november) 35450L "Zu verteilen"

        testCase "eine Zuweisung im Dezember ändert Zu verteilen im November nicht" <| fun () ->
            let start = balance [ k, 0L ] 1000L
            let november = inputs "2031-11-01" [ k, 0L, 0L ] 0L
            let without = chainMonths start [ november; inputs "2031-12-01" [ k, 0L, 0L ] 0L ]
            let withDecember = chainMonths start [ november; inputs "2031-12-01" [ k, 7L, 0L ] 0L ]
            Expect.equal (tbb withDecember[0]) (tbb without[0]) "November unverändert"
            Expect.equal (tbb withDecember[1]) (tbb without[1] - 7L) "Gegenprobe: der Dezember sinkt"

        testCase "Zufluss 500 und Zugewiesen 400 erhöhen Zu verteilen um 100" <| fun () ->
            let november = stepMonth (balance [ k, 0L; k2, 0L ] 1000L) (inputs "2031-11-01" [ k, 250L, 0L; k2, 150L, 0L ] 500L)
            Expect.equal (tbb november) 1100L "Zu verteilen"

        testCase "eine Verschiebung zwischen zwei Kategorien ändert Zu verteilen nicht" <| fun () ->
            let november = stepMonth (balance [ k, 50L; k2, 0L ] 1000L) (inputs "2031-11-01" [ k, -30L, 0L; k2, 30L, 0L ] 0L)
            Expect.equal (tbb november) 1000L "Zu verteilen"
            Expect.equal november.Available[k2] 30L "das Geld steht in der Zielkategorie"

        testCase "BB rundet Verfügbar auf Cent wie YNAB" <| fun () ->
            let november = stepMonth (balance [ k, 0L ] 0L) (inputs "2031-11-01" [ k, 12345L, 0L ] 0L)
            Expect.equal november.Available[k] 12350L "12345 wird 12350"
            Expect.equal (roundToCent -12345L) -12350L "ein Minus rundet weg von 0"

        testCase "unkategorisiert −10 im Oktober senkt Zu verteilen im November um 10" <| fun () ->
            let october = { inputs "2031-10-01" [] 0L with Uncategorized = -10L }
            let chain = chainMonths (balance [] 1000L) [ october; inputs "2031-11-01" [] 0L ]
            Expect.equal chain[0].UncategorizedAvailable -10L "Verfügbar Uncategorized im Oktober"
            Expect.equal (tbb chain[1]) 990L "Zu verteilen im November"
            Expect.equal chain[1].UncategorizedCarryover 0L "kein Vortrag für ein Minus"

        testCase "unkategorisiert +10 im Oktober wird Vortrag von Uncategorized, Zu verteilen bleibt" <| fun () ->
            let october = { inputs "2031-10-01" [] 0L with Uncategorized = 10L }
            let chain = chainMonths (balance [] 1000L) [ october; inputs "2031-11-01" [] 0L ]
            Expect.equal chain[1].UncategorizedCarryover 10L "Vortrag Uncategorized im November"
            Expect.equal chain[1].UncategorizedAvailable 10L "Verfügbar Uncategorized im November"
            Expect.equal (tbb chain[0]) 1000L "kein Zufluss auf Inflow im Oktober"
            Expect.equal (tbb chain[1]) 1000L "Zu verteilen im November"

        testCase "eine Ausgabe in K senkt Verfügbar und Vortrag von K, Zu verteilen bleibt; unkategorisiert sinkt Zu verteilen" <| fun () ->
            let start = balance [ k, 50L ] 1000L
            let uncategorized = chainMonths start [ { inputs "2031-10-01" [ k, 0L, 0L ] 0L with Uncategorized = -10L }; inputs "2031-11-01" [ k, 0L, 0L ] 0L ]
            let categorized = chainMonths start [ inputs "2031-10-01" [ k, 0L, -10L ] 0L; inputs "2031-11-01" [ k, 0L, 0L ] 0L ]
            Expect.equal categorized[0].Available[k] 40L "Verfügbar(K, Oktober)"
            Expect.equal categorized[1].Carryover[k] 40L "Vortrag(K, November)"
            Expect.equal (tbb categorized[1]) 1000L "Zu verteilen(November)"
            Expect.equal (tbb uncategorized[1]) 990L "Gegenprobe: unkategorisiert sank Zu verteilen"

        testCase "ohne gerechnete Zuflüsse ist Zu verteilen nicht gerechnet, der Vortrag schon" <| fun () ->
            let november = stepMonth (balance [ k, 30L ] 0L) { inputs "2031-11-01" [] 0L with Inflow = Error "Inflow fehlt" }
            match november.EndOfMonthToBeBudgeted with
            | BudgetFigure.NotComputed reason -> Expect.equal reason "Inflow fehlt" "Grund"
            | other -> failtest $"nicht gerechnet erwartet: {other}"
            Expect.equal november.Carryover[k] 30L "Vortrag"
    ]

let private endOfMonthTests =
    testList "Stand am Monatsende und YNABs Lesart" [
        testCase "YNABs Lesart deckelt jeden Monat durch das Ende der Kette, ein Minus zeigt sich selbst" <| fun () ->
            let reported (chain: int64 list) = chain |> List.map (toBeBudgetedAsReported (List.last chain))
            Expect.equal (reported [ 300L; 200L; 0L; 0L ]) [ 0L; 0L; 0L; 0L ] "Ende bei 0"
            Expect.equal (reported [ 300L; 200L; -40L; -40L ]) [ 0L; 0L; -40L; -40L ] "Ende im Minus"
            // Die alte Deutung (min über alle späteren Monate, mindestens 0) ergäbe in den nächsten beiden Fällen im
            // ersten Monat 0 und 80.
            Expect.equal (reported [ 300L; -100L; 150L; 150L ]) [ 150L; -100L; 150L; 150L ] "Minus im Zwischenmonat bei Plus am Ende"
            Expect.equal (reported [ 300L; 80L; 250L; 250L ]) [ 250L; 80L; 250L; 250L ] "tieferer Zwischenmonat"
    ]

// ============================================
// Kette ab dem Anker (budgeting-q2h9k, budgeting-v7r2k)
// ============================================

/// Der Stand eines Ankermonats ohne Kategorien mit Stand am Monatsende `endOfMonth`.
let private startOf (month: string) (endOfMonth: int64) : MonthBalance =
    { Month = month
      Carryover = Map.empty
      Available = Map.empty
      UncategorizedCarryover = 0L
      UncategorizedAvailable = 0L
      EndOfMonthToBeBudgeted = BudgetFigure.Computed endOfMonth }

let private inputsOf (month: string) (categories: (Guid * int64 * int64) list) : MonthInputs =
    { Month = month
      Categories = categories |> List.map (fun (id, assigned, activity) -> { Id = id; Assigned = assigned; Activity = activity })
      Inflow = Ok 0L
      Uncategorized = 0L }

let private a = Guid.Parse "00000000-0000-0000-0000-0000000c0003"
let private b = Guid.Parse "00000000-0000-0000-0000-0000000c0004"
let private funded = Guid.Parse "00000000-0000-0000-0000-0000000c0005"

/// Der Dezember aus budgeting-v7r2k: zwei Kategorien um 58 € und 5 € überzogen, eine Buchung ohne Kategorie über
/// −152,91 €, keine Zuweisung. Mit C(November) = 78,70 € ist C(Dezember) = 78,70 € und C(Januar) = −137,21 €.
let private overspentDecember : MonthInputs =
    { inputsOf "2031-12-01" [ a, 0L, -58000L; b, 0L, -5000L ] with Uncategorized = -152910L }

/// Der Vortrag je Kategorie eines Monats der Kette, `None` für den Ankermonat und davor.
let private carryoverIn (chain: RunningChain) (month: string) : Map<Guid, int64> option =
    chain.Months |> List.tryFind (fun (i, _) -> i.Month = month) |> Option.map (fun (_, b) -> b.Carryover)

let private anchorChainTests =
    testList "Kette ab dem Anker (Domain)" [
        testCase "Das Kettenende BB liegt einen Monat nach dem laufenden Monat, nach Eingaben später einen nach dem letzten Monat mit Eingaben" <| fun () ->
            Expect.equal (bbChainEnd "2031-12-01" []) "2032-01-01" "ohne Eingaben: Monat nach dem laufenden"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2031-11-01" [ k, 10000L, 0L ] ]) "2032-01-01" "Eingaben davor zählen nicht"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2032-02-01" [ k, 10000L, 0L ] ]) "2032-03-01" "Soll im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2032-02-01" [ k, 0L, -5000L ] ]) "2032-03-01" "Aktivität im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ { inputsOf "2032-02-01" [] with Inflow = Ok 5000L } ]) "2032-03-01" "Zufluss im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ { inputsOf "2032-02-01" [] with Uncategorized = -5000L } ]) "2032-03-01" "Unkategorisiertes im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2032-02-01" [ k, 0L, 0L ] ]) "2032-01-01" "eine Kategorie ohne Beträge ist keine Eingabe"

        // Bis budgeting-v7r2k zeigte der November hier 0: Die Überziehung des laufenden Dezembers zählte über das
        // Kettenende schon im Deckel. Jetzt fällt die offene Überziehung aus dem Deckel, Überziehungen späterer Monate nicht.
        testCase "Überzieht K im laufenden Dezember um 150, ist der Deckel C(L) ohne die offene Überziehung, auch mit Soll im Januar" <| fun () ->
            let start = startOf "2031-10-01" 100000L
            let december = inputsOf "2031-12-01" [ k, 0L, -150000L ]
            let chain = runningChain "2031-12-01" "2031-11-01" start [ inputsOf "2031-11-01" []; december ]
            Expect.equal chain.ChainEnd "2032-01-01" "Kettenende Januar"
            Expect.equal chain.ChainEndToBeBudgeted (BudgetFigure.Computed -50000L) "Kettenende −50"
            Expect.equal (toBeBudgetedByBb chain "2031-11-01") (Some 100000L) "November: Deckel −50 + 150"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 100000L) "der laufende Dezember zeigt sein freies Geld"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -50000L) "das Kettenende zeigt sein Minus"

            let withJanuary = runningChain "2031-12-01" "2031-11-01" start [ inputsOf "2031-11-01" []; december; inputsOf "2032-01-01" [ j, 30000L, 0L ] ]
            Expect.equal withJanuary.ChainEnd "2032-02-01" "Kettenende Februar"
            Expect.equal withJanuary.ChainEndToBeBudgeted (BudgetFigure.Computed -80000L) "Kettenende −80"
            Expect.equal (toBeBudgetedByBb withJanuary "2031-11-01") (Some 70000L) "November: Deckel −80 + 150"

        // Regression (Review budgeting-v7r2k): Der Deckel ohne O(H) galt für jeden Monat. Ab H+1 steckt O(H) aber schon in
        // C (der Folgemonat zieht die Überziehungen des Vormonats ab), so gab H+1 bis zu |O(H)| frei, das verplant ist.
        // C(H) = 500 €, O(H) = −100 € (K überzogen), C(H+1) = 400 €, 300 € in H+2 zugewiesen, C(L) = 100 €.
        // Vor dem Fix zeigte H+1 200 € statt 100 €.
        testCase "Der Deckel ohne die offene Überziehung gilt nur bis zum laufenden Monat, der Folgemonat ist durch das Kettenende gedeckelt" <| fun () ->
            let chain =
                runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 500000L)
                    [ inputsOf "2031-12-01" [ k, 0L, -100000L ]; inputsOf "2032-02-01" [ j, 300000L, 0L ] ]
            Expect.equal chain.ChainEndToBeBudgeted (BudgetFigure.Computed 100000L) "Kettenende 100 €"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 200000L) "laufender Monat: Deckel 100 + 100"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some 100000L) "Folgemonat: Deckel C(L) = 100 €"
            Expect.equal (toBeBudgetedByBb chain "2032-02-01") (Some 100000L) "Monat mit der Zuweisung"

        // Regression budgeting-v7r2k: Die Überziehung des laufenden Monats (−215,91 €, davon −152,91 € ohne Kategorie)
        // steckte über das Kettenende Januar schon in der Deckelung und drückte Zu verteilen des laufenden Dezembers auf
        // 0, obwohl 78,70 € frei waren. Vor dem Fix: Dezember 0.
        testCase "Überziehung im laufenden Monat: Zu verteilen zeigt das freie Geld, der Folgemonat den Abzug" <| fun () ->
            let chain = runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 78700L) [ overspentDecember ]
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 78700L) "laufender Monat 78,70 €"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -137210L) "Folgemonat −137,21 €"
            Expect.equal (overspentByBb chain "2031-12-01") (Some (-215910L, 0L)) "Überziehung des Dezembers"
            Expect.equal (overspentByBb chain "2032-01-01") (Some (0L, -215910L)) "Überziehung des Vormonats im Januar"
            Expect.isNone (overspentByBb chain "2031-11-01") "Ankermonat ohne Werte"

        testCase "Überziehung im laufenden Monat und 50 € im Folgemonat zugewiesen: laufend 28,70 €, Folgemonat −187,21 €" <| fun () ->
            let chain =
                runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 78700L) [ overspentDecember; inputsOf "2032-01-01" [ funded, 50000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 28700L) "laufender Monat"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -187210L) "Folgemonat"

        testCase "Ohne Überziehung zeigen laufender und leerer Folgemonat 100 €, mit 60 € im Folgemonat beide 40 €" <| fun () ->
            let empty = runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 100000L) []
            Expect.equal (toBeBudgetedByBb empty "2031-12-01", toBeBudgetedByBb empty "2032-01-01") (Some 100000L, Some 100000L) "beide 100 €"
            let assigned = runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 100000L) [ inputsOf "2032-01-01" [ funded, 60000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb assigned "2031-12-01", toBeBudgetedByBb assigned "2032-01-01") (Some 40000L, Some 40000L) "beide 40 €"

        testCase "Am Ersten des Folgemonats zählt die Überziehung des Vormonats voll: Vormonat 0, laufender Monat −137,21 €" <| fun () ->
            let chain = runningChain "2032-01-01" "2032-01-01" (startOf "2031-11-01" 78700L) [ overspentDecember ]
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 0L) "Vormonat"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -137210L) "laufender Monat"

        testCase "Decken im Vormonat nach dem Ersten folgt der Kette" <| fun () ->
            let start = startOf "2031-11-01" 78700L
            // Im Dezember zusätzlich S mit 200 € Verfügbar, gedeckt durch einen Zufluss von 200 €: C(Dezember) bleibt 78,70 €.
            let december (categories: (Guid * int64 * int64) list) (uncategorized: int64) =
                { inputsOf "2031-12-01" categories with Inflow = Ok 200000L; Uncategorized = uncategorized }
            let chainOf decemberInputs = runningChain "2032-01-01" "2032-01-01" start [ decemberInputs ]
            let before = chainOf (december [ funded, 200000L, 0L; a, 0L, -58000L; b, 0L, -5000L ] -152910L)
            Expect.equal (toBeBudgetedByBb before "2032-01-01") (Some -137210L) "vor dem Decken"
            let moved = chainOf (december [ funded, 137000L, 0L; a, 58000L, -58000L; b, 5000L, -5000L ] -152910L)
            Expect.equal (toBeBudgetedByBb moved "2032-01-01") (Some -74210L) "(1) 63 € verschoben: +63"
            Expect.equal (carryoverIn moved "2032-01-01" |> Option.bind (Map.tryFind funded)) (Some 137000L) "(1) Vortrag 137 €"
            let categorized = chainOf (december [ funded, 200000L, -152910L; a, 0L, -58000L; b, 0L, -5000L ] 0L)
            Expect.equal (toBeBudgetedByBb categorized "2032-01-01") (Some 15700L) "(2) kategorisiert: 15,70 €"
            Expect.equal (carryoverIn categorized "2032-01-01" |> Option.bind (Map.tryFind funded)) (Some 47090L) "(2) Vortrag 47,09 €"
            let assigned = chainOf (december [ funded, 200000L, 0L; a, 58000L, -58000L; b, 5000L, -5000L ] -152910L)
            Expect.equal (toBeBudgetedByBb assigned "2032-01-01") (Some -137210L) "(3) aus Zu verteilen zugewiesen: gleich"

        testCase "Probe-Stand 8: Minus im laufenden Monat durch Zuweisung, Plus im Folgemonat" <| fun () ->
            let chain =
                runningChain "2031-12-01" "2031-12-01" (startOf "2031-10-01" 300000L)
                    [ inputsOf "2031-11-01" []
                      inputsOf "2031-12-01" [ k, 531500L, 0L ]
                      { inputsOf "2032-01-01" [] with Inflow = Ok 450000L } ]
            Expect.equal (toBeBudgetedByBb chain "2031-11-01") (Some 218500L) "Vormonat"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some -231500L) "laufend"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some 218500L) "Folgemonat"

        testCase "Ein Minus im Folgemonat aus einer Zuweisung unter den Vortrag erhöht den Deckel nicht" <| fun () ->
            let start = { startOf "2031-11-01" 0L with Available = Map.ofList [ k, 20000L ] }
            let chain = runningChain "2031-12-01" "2032-01-01" start [ inputsOf "2032-01-01" [ k, -100000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some 20000L) "Folgemonat 20 €"

        testCase "Ohne Überziehung ist Zu verteilen des Novembers durch das Kettenende gedeckelt" <| fun () ->
            let start = startOf "2031-10-01" 300000L
            let chain = runningChain "2031-12-01" "2031-11-01" start [ inputsOf "2031-11-01" [ k, 200000L, 0L ]; inputsOf "2031-12-01" [ k, 50000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb chain "2031-11-01") (Some 50000L) "min(100, 50)"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 50000L) "der laufende Monat"

        testCase "Für den Ankermonat und davor gibt es keine Werte BBs" <| fun () ->
            let chain = runningChain "2031-11-01" "2031-11-01" (startOf "2031-10-01" 1000L) []
            Expect.isNone (toBeBudgetedByBb chain "2031-10-01") "Ankermonat"
            Expect.isNone (overspentByBb chain "2031-09-01") "davor"
            Expect.isSome (toBeBudgetedByBb chain "2031-11-01") "der Monat danach"

        testCase "Ein gezeigter Monat nach dem Kettenende rechnet mit, ohne Eingaben" <| fun () ->
            let chain = runningChain "2031-11-01" "2032-03-01" (startOf "2031-10-01" 1000L) []
            Expect.equal chain.ChainEnd "2031-12-01" "Kettenende"
            Expect.equal (toBeBudgetedByBb chain "2032-03-01") (Some 1000L) "März"
    ]

// ============================================
// Handler: die Seite liest BBs Kette ab dem Anker
// ============================================

let private inflowId = Guid.Parse "00000000-0000-0000-0000-0000000cf001"
let private uncategorizedId = Guid.Parse "00000000-0000-0000-0000-0000000cf002"
let private everyday = Guid.Parse "00000000-0000-0000-0000-0000000cd001"
let private internalGroup = Guid.Parse "00000000-0000-0000-0000-0000000cd002"

let private t0 = DateTime(2031, 11, 20, 9, 0, 0, DateTimeKind.Utc)

/// Ein eigenes Jahr je Test (ab 3900): `MonthGuard` gilt prozessweit je Monat.
let private yearCounter = ref 0

let private freshYear () : int = 3900 + Threading.Interlocked.Increment yearCounter

let private dayOf (key: string) : DateTime =
    DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)

/// BBs Kategorienliste: Alltag mit K („Essen“) und J („Jahresbeitrag“), dazu die beiden internen Kategorien.
let private listRows : CategoryList.ListedGroup list * CategoryList.ListedCategory list =
    let group id name position : CategoryList.ListedGroup =
        { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }
    let category id groupId name kind position : CategoryList.ListedCategory =
        { Id = YnabCategoryId id; GroupId = Some groupId; Name = name; Kind = kind; Position = position; HiddenInYnab = false; DeletedInYnab = false }
    [ group everyday "Alltag" 1; group internalGroup "Internal Master Category" 0 ],
    [ category k everyday "Essen" CategoryList.Normal 1
      category j everyday "Jahresbeitrag" CategoryList.Normal 2
      category inflowId internalGroup InflowCategoryName CategoryList.ReadyToAssign 1
      category uncategorizedId internalGroup UncategorizedCategoryName CategoryList.Uncategorized 2 ]

/// Ein Anker für `month` mit Stand am Monatsende `endOfMonth`, K mit Verfügbar `available`, dem Unkategorisierten und
/// den Bezugssummen `totals`.
let private anchorOf (month: string) (endOfMonth: int64) (available: int64) (uncategorized: int64) (totals: AnchorTotals) : BudgetAnchor =
    { Month = month
      ReadAt = t0
      InflowCategoryId = inflowId
      EndOfMonthToBeBudgeted = endOfMonth
      Derivation = { ChainEnd = nextMonthKey month; ChainEndToBeBudgeted = endOfMonth; Inflow = 0L; Assigned = 0L; Overspent = 0L }
      Categories = [ ({ Id = k; Name = "Essen"; Available = available } : AnchoredCategory) ]
      Uncategorized = uncategorized
      Totals = totals }

/// Eine eigene Datenbank mit BBs Kategorienliste und dem Anker.
let private chainDb (anchor: BudgetAnchor) =
    let conn, connect = BudgetEventsFixture.isolatedDb ()
    Budgeting.Persistence.createYnabReferenceSchemaOn conn
    CategoryList.createSchemaOn conn
    CategoryList.upsertOn conn listRows
    Budgeting.Persistence.appendAnchorOn conn anchor
    conn, connect

/// Ein Fake-Kassenbuch aus Buchungen (Kategorie oder ohne, Tag, Milliunits): Aktivität und Unkategorisiertes vom ersten
/// bis zum letzten angefragten Monat.
let private ledgerOf (entries: (Guid option * string * int64) list) : QueryHandlers.LedgerInputPort =
    let inRange (days: DateTime list) (day: DateTime) =
        match days with
        | [] -> false
        | _ -> day >= List.min days && day < (List.max days).AddMonths 1
    let monthOf (day: DateTime) = DateTime(day.Year, day.Month, 1)
    { KnownCategories = fun () -> async { return entries |> List.choose (fun (c, _, _) -> c) |> List.distinct }
      MonthlyActivity =
        fun ids days ->
            async {
                return
                    entries
                    |> List.choose (fun (c, day, amount) ->
                        match c with
                        | Some id when List.contains id ids && inRange days (dayOf day) -> Some (id, monthOf (dayOf day), amount)
                        | _ -> None)
                    |> List.groupBy (fun (id, _, _) -> id)
                    |> List.map (fun (id, rows) ->
                        id,
                        rows
                        |> List.groupBy (fun (_, month, _) -> month)
                        |> List.map (fun (month, values) -> month, eur (values |> List.sumBy (fun (_, _, v) -> v))))
                    |> Map.ofList
            }
      UncategorizedByMonth =
        fun days ->
            async {
                return
                    days
                    |> List.map (fun month ->
                        month,
                        entries
                        |> List.filter (fun (c, day, _) -> c.IsNone && monthOf (dayOf day) = month)
                        |> List.sumBy (fun (_, _, v) -> v)
                        |> eur)
            }
      UncategorizedCountByMonth = fun days -> async { return days |> List.map (fun d -> d, 0) }
      InflowFromOutsideByMonth = fun _ -> async { return [] }
      FirstEntryDate =
        fun () -> async { return entries |> List.map (fun (_, day, _) -> dayOf day) |> function [] -> None | days -> Some (List.min days) } }

/// Die Seite ohne Kassenbuch-Aktivität: die Aktivität kommt aus BBs Monat der Kette.
let private noLedger : CommandHandlers.LedgerActivityPort =
    { LoadMonthlyActivity = fun _ _ -> async { return Map.empty }
      LoadFirstEntryDate = fun () -> async { return None } }

let private sourceOf connect (ledger: QueryHandlers.LedgerInputPort) (currentMonth: string) : QueryHandlers.RunningChainSource =
    { Port = QueryHandlers.runningChainPortWith connect ledger; CurrentMonth = currentMonth }

let private read (source: QueryHandlers.RunningChainSource) connect (month: string) : YnabResult<BudgetMonth> =
    QueryHandlers.budgetMonthWithoutYnab source noLedger connect month |> run

let private monthOk (result: YnabResult<BudgetMonth>) : BudgetMonth =
    match result with
    | Ok month -> month
    | Error e -> failtest $"Monat erwartet: {ynabErrorText e}"

let private categoryIn (month: BudgetMonth) (id: Guid) : BudgetCategory =
    month.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = id)

let private handlerTests =
    testList "Kette ab dem Anker (Handler)" [
        // Vorher über das Nachziehen mit YNABs Monat als Vergleich; seit budgeting-tehy1 über das Lesen der Seite.
        testCase "Nachträglich kategorisiert über den Monatswechsel: Verfügbar von K und Zu verteilen folgen dem Kassenbuch, ohne neuen Anker" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            // Beim Lesen des Ankers stand die Buchung von −10 unkategorisiert im Oktober.
            let atAnchor = { noAnchorTotals with Uncategorized = -10000L }
            let conn, connect = chainDb (anchorOf october 100000L 50000L -10000L atAnchor)
            use _ = conn
            // Danach bekommt sie im Kassenbuch die Kategorie K: Verfügbar von K sinkt um 10, Uncategorized hat kein Minus
            // mehr, Zu verteilen trägt keine Überziehung.
            let ledger = ledgerOf [ Some k, $"{y}-10-15", -10000L ]
            let month = read (sourceOf connect ledger november) connect november |> monthOk
            Expect.equal (categoryIn month k).Available (eur 40000L) "Verfügbar von K: 50 − 10"
            Expect.equal month.ToBeBudgeted (eur 100000L) "ohne die Überziehung von −10"
            Expect.equal (conn.ExecuteScalar<int64> "SELECT COUNT(*) FROM events WHERE event_type = 'BudgetAnchoredFromYnab'") 1L "kein neuer Anker"

        testCase "Eine Buchung im Monat nach dem laufenden zählt als Eingabe ihres Monats, die Kette rechnet einen Monat dahinter" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = chainDb (anchorOf october 100000L 0L 0L noAnchorTotals)
            use _ = conn
            // Laufend ist der November, die Buchung von −50 steht im Dezember: Kettenende Januar mit C = 100 − 50.
            let ledger = ledgerOf [ Some k, $"{y}-12-03", -50000L ]
            let month = read (sourceOf connect ledger november) connect november |> monthOk
            Expect.equal month.ToBeBudgeted (eur 50000L) "min(100, 50); mit Kettenende Dezember wären es 100"
    ]

/// Schreibt das Server-Log von `work` in einen Text, wie in `UnderfundedTests`.
let private stderrOf (work: unit -> 'a) : 'a * string =
    let original = Console.Error
    let writer = new IO.StringWriter()
    Console.SetError writer
    try
        let result = work ()
        result, writer.ToString()
    finally
        Console.SetError original

let private logTests =
    // Geteilt: das Server-Log über `Console.SetError` (siehe `TestGroups.InMemoryDb`). Die Kette liest eine eigene
    // Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kette ab dem Anker (Server-Log)" [
        // Vorher kam bei einer scheiternden Kette der Monat aus dem YNAB-Stand; seit budgeting-tehy1 meldet die Seite
        // BBs Zahlen als nicht lesbar. Gegenprobe: in `loadRunningChain` das `with ex` gestrichen, dann wirft das Lesen.
        testCase "Scheitert die Kette, meldet die Seite BBs Zahlen als nicht lesbar und das Server-Log nennt Meldung und Stack" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let readWith (change: QueryHandlers.RunningChainPort -> QueryHandlers.RunningChainPort) =
                let conn, connect = chainDb (anchorOf october 100000L -20000L 0L noAnchorTotals)
                use _ = conn
                let source = sourceOf connect (ledgerOf []) november
                stderrOf (fun () -> read { source with Port = change source.Port } connect november)
            let unreadable : YnabResult<BudgetMonth> = Error (YnabError.LocalReadFailed QueryHandlers.BbMonthUnreadableText)
            let thrown, thrownLog = readWith (fun p -> { p with LoadAnchor = fun () -> failwith "Anker erfunden weg" })
            Expect.equal thrown unreadable "werfender Anker"
            Expect.stringContains thrownLog "Anker erfunden weg" "Meldung der Kette"
            Expect.stringContains thrownLog "BudgetBalanceChainTests" "Stack der Kette"
            let failed, failedLog = readWith (fun p -> { p with LoadAnchor = fun () -> async { return Error "Anker erfunden nicht lesbar" } })
            Expect.equal failed unreadable "scheiternder Anker"
            Expect.stringContains failedLog "Anker erfunden nicht lesbar" "Grund im Log"
    ]

[<Tests>]
let tests =
    testList "Budget: Kette und Kette ab dem Anker" [ chainTests; endOfMonthTests; anchorChainTests; handlerTests; logTests ]
