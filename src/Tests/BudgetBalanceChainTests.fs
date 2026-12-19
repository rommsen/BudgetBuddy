module Tests.BudgetBalanceChainTests

// budgeting-r6c4t und budgeting-f9m2x, ADR 0107 Punkt 1 und 3 mit den Nachträgen: Vortrag und Zu verteilen als reine
// Kette, der Stand am Monatsende und YNABs Lesart, die Rückrechnung ab dem Kettenende, die Kontrollsumme, der
// Ein-Schritt-Rücktest und der Ketten-Rücktest an nachgelesenen YNAB-Monaten. Alle Zahlen und Namen sind erfunden.
//
// Stellen, die den Live-Port anschließen (Test-Doktrin Punkt 3), und ihr Beleg:
// - `ReferenceWorker.referencePortWith`: die Dienst- und Ketten-Tests bauen ihren Port damit auf einer eigenen
//   Datenbank. Lesen, Festhalten der Referenz samt Kettenende, Ersetzen des Vergleichs und die Ereignisse der Monate
//   für das Soll (`loadMonthsEventsWith`) laufen also über die Live-Fassungen aus `Budgeting.Persistence`; eine leere
//   Fassung macht die Zeilen-Tests rot. `QueryHandlers.bbMonthsWith` läuft in den Ketten-Tests echt, nur das
//   Kassenbuch ist ein Fake (`ledgerOf`).
// - `Api.liveReferencePort` und `Api.liveLedgerInputPort`: Wächter `findMissingApiWirings` in StructureGuardTests.fs
//   mit Gegenbeweis je Feld (Datenbank der Anwendung, Settings über `ynabAccessWith`, `YnabClient.getMonth`,
//   `YnabClient.getMonths`, `loadCategoryNames`, `getMonthlyActivityByCategory`, `loadEntriesNotLinkedToYnab`,
//   `getUncategorizedByMonth`, `getAccountBalancesAtMonthEnds`). Die Kassenbuch-Abfragen selbst prüfen
//   TargetCheckQueryTests.fs und LedgerMonthSumsTests.fs.
// - `Program.fs`: Wächter `isReferenceWorkerWired` mit Gegenbeweis in StructureGuardTests.fs, Registrierung nur dort
//   (`findHostedServiceRegistrations`).
// - `initializeBudgetingSchema` legt die Tabellen an: der Test zum API-Weg ruft sie und hält danach Referenz und
//   Vergleich über die Live-Fassungen auf `Persistence.getConnection` fest; ohne `createYnabReferenceSchemaOn` im
//   Start scheitert das Festhalten und der Test wird rot.

open System
open System.Threading
open Microsoft.Data.Sqlite
open Dapper
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain
open Server.Budgeting.TakeoverWorker
open Server.Budgeting.ReferenceWorker

let private run x = Async.RunSynchronously x

let private berlin =
    match Server.ServerConfig.tryResolveBerlinZone () with
    | Ok zone -> zone
    | Error message -> failwith message

let private eur (milliunits: int64) : Money = { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private k = Guid.Parse "00000000-0000-0000-0000-00000000a001"
let private k2 = Guid.Parse "00000000-0000-0000-0000-00000000a002"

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

let private category (id: Guid) (name: string) (assigned: int64) (activity: int64) (available: int64) : YnabMonthCategory =
    { Id = id
      Name = name
      GroupName = "Alltag"
      GroupId = None
      Assigned = eur assigned
      Activity = eur activity
      Available = eur available
      Target = None
      Hidden = false
      Deleted = false
      Internal = false }

let private inflowCategory (activity: int64) : YnabMonthCategory =
    { category (Guid.Parse "00000000-0000-0000-0000-00000000f001") InflowCategoryName 0L activity 0L with
        Internal = true
        GroupName = "Internal Master Category" }

let private uncategorizedCategory (activity: int64) (available: int64) : YnabMonthCategory =
    { category (Guid.Parse "00000000-0000-0000-0000-00000000f002") UncategorizedCategoryName 0L activity available with
        Internal = true
        GroupName = "Internal Master Category" }

let private ynabMonth (month: string) (toBeBudgeted: int64) (categories: YnabMonthCategory list) : YnabMonth =
    { Month = month; ToBeBudgeted = eur toBeBudgeted; Categories = categories }

let private rowOf (key: ComparisonKey) (rows: BalanceComparison list) : BalanceComparison =
    rows |> List.find (fun r -> r.Key = key)

let private milli (money: Money) : int64 = toMilliunits money

/// `compareMonth` mit `month` als Kettenende: der Vormonat startet mit seinem gemeldeten Wert als Stand am Monatsende,
/// das Kettenende ist YNABs Wert von `month`.
let private compareAsLast (previous: YnabMonth) (month: YnabMonth) : BalanceComparison list =
    compareMonth
        (BudgetFigure.Computed (milli month.ToBeBudgeted))
        (balanceOfYnabMonth (BudgetFigure.Computed (milli previous.ToBeBudgeted)) previous)
        (inputsOfYnabMonth month)
        month

/// Eine Referenz aus `months`, das Kettenende ist der letzte.
let private referenceOf (months: YnabMonth list) : YnabReference =
    { Months = months
      FetchedAt = DateTime(2031, 11, 10, 8, 0, 0, DateTimeKind.Utc)
      ChainEnd = months |> List.tryLast |> Option.map (fun m -> m.Month) }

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

        testCase "ausgeblendete und gelöschte Kategorien zählen in die Summe Verfügbar, Inflow nicht, Uncategorized mit Vorzeichen" <| fun () ->
            let hidden = { category k "Versteckt" 0L 0L 4000L with Hidden = true }
            let deleted = { category k2 "Weg" 0L 0L 3000L with Deleted = true }
            let october =
                ynabMonth "2031-10-01" 0L [ hidden; deleted; { inflowCategory 0L with Available = eur 99000L }; uncategorizedCategory -1000L -1000L ]
            Expect.equal (totalAvailable (balanceOfYnabMonth (BudgetFigure.Computed 0L) october)) 6000L "4000 + 3000 − 1000, ohne Inflow"
            let overspent = { hidden with Available = eur -4000L }
            let november = stepMonth (balanceOfYnabMonth (BudgetFigure.Computed 100000L) { october with Categories = [ overspent; deleted ] }) (inputs "2031-11-01" [] 0L)
            Expect.equal (tbb november) 96000L "die Überziehung der ausgeblendeten Kategorie senkt Zu verteilen"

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

        testCase "ein unkategorisierter Zufluss aus YNAB ist kein Zufluss auf Inflow" <| fun () ->
            let month = ynabMonth "2031-10-01" 0L [ inflowCategory 0L; uncategorizedCategory 10000L 10000L ]
            let read = inputsOfYnabMonth month
            Expect.equal read.Inflow (Ok 0L) "Zuflüsse"
            Expect.equal read.Uncategorized 10000L "Unkategorisiertes"

        testCase "eine Ausgabe in K senkt Verfügbar und Vortrag von K, Zu verteilen bleibt; unkategorisiert sinkt Zu verteilen" <| fun () ->
            let start = balance [ k, 50L ] 1000L
            let uncategorized = chainMonths start [ { inputs "2031-10-01" [ k, 0L, 0L ] 0L with Uncategorized = -10L }; inputs "2031-11-01" [ k, 0L, 0L ] 0L ]
            let categorized = chainMonths start [ inputs "2031-10-01" [ k, 0L, -10L ] 0L; inputs "2031-11-01" [ k, 0L, 0L ] 0L ]
            Expect.equal categorized[0].Available[k] 40L "Verfügbar(K, Oktober)"
            Expect.equal categorized[1].Carryover[k] 40L "Vortrag(K, November)"
            Expect.equal (tbb categorized[1]) 1000L "Zu verteilen(November)"
            Expect.equal (tbb uncategorized[1]) 990L "Gegenprobe: unkategorisiert sank Zu verteilen"

        testCase "ohne Inflow-Kategorie ist Zu verteilen nicht gerechnet, der Vortrag schon" <| fun () ->
            let month = ynabMonth "2031-11-01" 0L [ category k "Essen" 0L 0L 30L ]
            let november = stepMonth (balance [ k, 30L ] 0L) (inputsOfYnabMonth month)
            match november.EndOfMonthToBeBudgeted with
            | BudgetFigure.NotComputed reason -> Expect.stringContains reason "fehlt" "Grund"
            | other -> failtest $"nicht gerechnet erwartet: {other}"
            Expect.equal november.Carryover[k] 30L "Vortrag"

        testCase "mit doppelter Inflow-Kategorie ist Zu verteilen nicht gerechnet" <| fun () ->
            let second = { inflowCategory 0L with Id = Guid.Parse "00000000-0000-0000-0000-00000000f003" }
            let month = ynabMonth "2031-11-01" 0L [ inflowCategory 0L; second ]
            match (stepMonth (balance [] 0L) (inputsOfYnabMonth month)).EndOfMonthToBeBudgeted with
            | BudgetFigure.NotComputed reason -> Expect.stringContains reason "2-mal" "Grund"
            | other -> failtest $"nicht gerechnet erwartet: {other}"

        testCase "eine Inflow-Kategorie ohne internal ist keine" <| fun () ->
            let notInternal = { inflowCategory 500L with Internal = false }
            let read = inputsOfYnabMonth (ynabMonth "2031-11-01" 0L [ notInternal ])
            Expect.isError read.Inflow "nur die interne Kategorie zählt"
    ]

let private compareTests =
    testList "Vergleich" [
        testCase "gleiche Werte tragen die Ursache gleich, mit Zerlegung" <| fun () ->
            let previous = ynabMonth "2031-10-01" 1000L [ category k "Essen" 0L 0L 30000L; inflowCategory 0L ]
            let month = ynabMonth "2031-11-01" 1000L [ category k "Essen" 10000L -5000L 35000L; inflowCategory 10000L ]
            let rows = compareAsLast previous month
            let row = rowOf (ComparisonKey.Category k) rows
            Expect.equal (row.Bb, row.Ynab, row.Cause) (Some 30000L, Some 30000L, ComparisonCause.Equal) "Vortrag"
            Expect.contains row.Breakdown ("Zugewiesen BB", 10000L) "Zerlegung"
            Expect.equal (rowOf ComparisonKey.ToBeBudgeted rows).Cause ComparisonCause.Equal "Zu verteilen"

        testCase "eine Differenz unter 10 Milliunits ist Rundung, ab 10 abweichend" <| fun () ->
            let previous = ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ]
            let rounded = ynabMonth "2031-11-01" -12345L [ category k "Essen" 12345L 0L 12350L; inflowCategory 0L ]
            let rows = compareAsLast previous rounded
            Expect.equal (rowOf (ComparisonKey.Category k) rows).Cause ComparisonCause.Rounding "Vortrag YNAB 5, BB 0"
            let off = ynabMonth "2031-11-01" -12355L [ category k "Essen" 12345L 0L 12360L; inflowCategory 0L ]
            let rows = compareAsLast previous off
            Expect.equal (rowOf (ComparisonKey.Category k) rows).Cause ComparisonCause.Unexplained "Vortrag YNAB 15"
            Expect.equal (rowOf ComparisonKey.ToBeBudgeted rows).Cause ComparisonCause.Unexplained "Zu verteilen 10 daneben"

        testCase "ohne Inflow-Kategorie steht Zu verteilen mit Grund im Vergleich" <| fun () ->
            let previous = ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 0L ]
            let month = ynabMonth "2031-11-01" 0L [ category k "Essen" 0L 0L 0L ]
            let row = rowOf ComparisonKey.ToBeBudgeted (compareAsLast previous month)
            Expect.isNone row.Bb "BB rechnet nicht"
            match row.Cause with
            | ComparisonCause.NotComputed reason -> Expect.stringContains reason InflowCategoryName "Grund"
            | other -> failtest $"nicht gerechnet erwartet: {other}"

        testCase "eine andere interne Kategorie mit Aktivität steht mit eigener Ursache im Vergleich" <| fun () ->
            let other = { category k2 "Deferred Income" 0L -700L -700L with Internal = true }
            let previous = ynabMonth "2031-10-01" 0L [ inflowCategory 0L ]
            let month = ynabMonth "2031-11-01" 0L [ inflowCategory 0L; other; { other with Id = Guid.NewGuid(); Activity = eur 0L } ]
            let rows = compareAsLast previous month
            let row = rowOf (ComparisonKey.Category k2) rows
            Expect.equal row.Cause ComparisonCause.InternalWithActivity "Ursache"
            Expect.equal (List.length rows) 2 "ohne Aktivität keine Zeile, Inflow keine Zeile, dazu Zu verteilen"

        testCase "Uncategorized steht mit seinem Vortrag im Vergleich" <| fun () ->
            let previous = ynabMonth "2031-10-01" 0L [ inflowCategory 0L; uncategorizedCategory 10000L 10000L ]
            let month = ynabMonth "2031-11-01" 0L [ inflowCategory 0L; uncategorizedCategory 0L 10000L ]
            let rows = compareAsLast previous month
            let row = rowOf (ComparisonKey.Category (uncategorizedCategory 0L 0L).Id) rows
            Expect.equal (row.Bb, row.Ynab, row.Cause) (Some 10000L, Some 10000L, ComparisonCause.Equal) "Vortrag Uncategorized"

        testCase "eine Kategorie, die YNABs Monat nicht kennt, steht als fehlend im Vergleich" <| fun () ->
            let previous = ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 300L; inflowCategory 0L ]
            let month = ynabMonth "2031-11-01" 0L [ inflowCategory 0L ]
            let row = rowOf (ComparisonKey.Category k) (compareAsLast previous month)
            Expect.equal (row.Bb, row.Ynab, row.Cause) (Some 300L, None, ComparisonCause.MissingInYnab) "fehlt"

        testCase "der Rücktest vergleicht nur aufeinander folgende Monate" <| fun () ->
            let months =
                [ ynabMonth "2031-10-01" 0L [ inflowCategory 0L ]
                  ynabMonth "2031-11-01" 0L [ inflowCategory 0L ]
                  ynabMonth "2032-01-01" 0L [ inflowCategory 0L ] ]
            Expect.equal (oneStepBacktest (referenceOf months) |> List.map fst) [ "2031-11-01" ] "der Januar hat keinen Dezember"

        testCase "die Referenz gilt 7 Tage und nur mit dem laufenden Monat" <| fun () ->
            let at = DateTime(2031, 11, 10, 8, 0, 0, DateTimeKind.Utc)
            let held = Some { Months = [ ynabMonth "2031-11-01" 0L [] ]; FetchedAt = at; ChainEnd = Some "2031-12-01" }
            Expect.isTrue (referenceIsFresh (at.AddDays 6.9) "2031-11-01" held) "frisch"
            Expect.isFalse (referenceIsFresh (at.AddDays 7.0) "2031-11-01" held) "7 Tage alt"
            Expect.isFalse (referenceIsFresh at "2031-12-01" held) "Fenster weitergerückt"
            Expect.isFalse (referenceIsFresh at "2031-11-01" None) "ohne Referenz"
            // budgeting-f9m2x: eine Referenz von vorher kennt ihr Kettenende nicht und wird nach dem Deploy neu gelesen.
            Expect.isFalse (referenceIsFresh at "2031-11-01" (held |> Option.map (fun r -> { r with ChainEnd = None }))) "ohne Kettenende"
            Expect.equal (referenceMonths "2031-11-01" |> List.length) 25 "24 abgeschlossene und der laufende"
            Expect.equal (referenceMonths "2031-11-01" |> List.head) "2029-11-01" "ältester zuerst"

        // Bug: `sameYnabMonth` verglich den ganzen Record samt Target und Gruppen-Id, die die Referenz nicht festhält.
        // Ein Target-Wechsel während des Lesens verwarf alle 26 Aufrufe.
        testCase "die Konsistenzprüfung vergleicht nur, was die Referenz festhält" <| fun () ->
            let first = ynabMonth "2031-10-01" 1000L [ category k "Essen" 100L -50L 50L; inflowCategory 0L ]
            let target = { Goal = eur 200L; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }
            let other =
                { category k "Essen" 100L -50L 50L with
                    GroupId = Some (Guid.Parse "00000000-0000-0000-0000-00000000b001")
                    Target = Some target }
            Expect.isTrue (sameYnabMonth first { first with Categories = [ inflowCategory 0L; other ] }) "nur Target, Gruppen-Id und Folge anders"
            Expect.isFalse
                (sameYnabMonth first { first with Categories = [ { category k "Essen" 100L -50L 60L with Target = other.Target }; inflowCategory 0L ] })
                "anderes Verfügbar"
            Expect.isFalse (sameYnabMonth first { first with ToBeBudgeted = eur 1001L }) "anderes Zu verteilen"
    ]

// ============================================
// Stand am Monatsende, YNABs Lesart, Rückrechnung und Kontrollsumme (budgeting-f9m2x)
// ============================================

let private figure (value: int64) : BudgetFigure = BudgetFigure.Computed value

let private figureOf (figures: Map<string, BudgetFigure>) (month: string) : int64 =
    match figures |> Map.tryFind month with
    | Some (BudgetFigure.Computed value) -> value
    | other -> failtest $"{month}: gerechnet erwartet, war {other}"

let private notComputedReason (figures: Map<string, BudgetFigure>) (month: string) : string =
    match figures |> Map.tryFind month with
    | Some (BudgetFigure.NotComputed reason) -> reason
    | other -> failtest $"{month}: nicht gerechnet erwartet, war {other}"

/// Ein YNAB-Monat mit K (Zugewiesen, Aktivität, Verfügbar) und der Inflow-Kategorie mit dem Zufluss `inflow`.
let private monthWithK (month: string) (reported: int64) (assigned: int64) (activity: int64) (available: int64) (inflow: int64) : YnabMonth =
    ynabMonth month reported [ category k "Essen" assigned activity available; inflowCategory inflow ]

/// BBs Eingaben, die genau zu YNABs Monat passen: Soll gleich YNABs Zugewiesen ohne offene Rückschreibung, Aktivität
/// aus YNAB (auch die der Inflow-Kategorie), Unkategorisiertes aus Uncategorized und die gegebenen Salden.
let private matchingBbMonth (balances: int64) (month: YnabMonth) : BbMonth =
    let isUncategorizedCategory (c: YnabMonthCategory) = c.Internal && c.Name = UncategorizedCategoryName
    { Month = month.Month
      Assignments =
        month.Categories
        |> List.filter (fun c -> not c.Internal)
        |> List.map (fun c -> c.Id, { unassigned with Assigned = milli c.Assigned; Confirmed = milli c.Assigned })
        |> Map.ofList
        |> Some
      Activity =
        month.Categories
        |> List.filter (fun c -> not (isUncategorizedCategory c) && milli c.Activity <> 0L)
        |> List.map (fun c -> c.Id, milli c.Activity)
        |> Map.ofList
      NotInYnab = Map.empty
      Uncategorized = month.Categories |> List.filter isUncategorizedCategory |> List.sumBy (fun c -> milli c.Activity)
      InflowFromOutside = 0L
      AccountBalances = Ok balances }

/// Die Monate, deren Zeile `to-be-budgeted` im Ein-Schritt-Rücktest nicht gleich ist.
let private deviatingToBeBudgeted (months: YnabMonth list) : string list =
    oneStepBacktest (referenceOf months)
    |> List.filter (fun (_, rows) -> (rowOf ComparisonKey.ToBeBudgeted rows).Cause <> ComparisonCause.Equal)
    |> List.map fst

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

        testCase "meldet YNAB den ersten Monat mit 0 und L im Minus, ergibt die Rückrechnung den vollen Stand am Monatsende" <| fun () ->
            let months =
                [ monthWithK "2031-09-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-10-01" 0L 200000L 0L 200000L 0L
                  monthWithK "2031-11-01" -40000L 140000L 0L 340000L 0L ]
            let figures = endOfMonthToBeBudgeted months
            Expect.equal (figureOf figures "2031-09-01") 300000L "September: 300, danach 200 und 140 zugewiesen"
            Expect.equal (figureOf figures "2031-10-01") 100000L "Oktober"
            Expect.equal (figureOf figures "2031-11-01") -40000L "L ist YNABs Wert"

        testCase "eine Überziehung von −50 im Monat vor L geht in die Rückrechnung ein" <| fun () ->
            let months =
                [ monthWithK "2031-10-01" 0L 0L -50000L -50000L 0L
                  monthWithK "2031-11-01" 150000L 0L 0L 0L 0L ]
            Expect.equal (figureOf (endOfMonthToBeBudgeted months) "2031-10-01") 200000L "50 über dem gemeldeten Wert von L"

        testCase "eine Lücke in der Monatsfolge macht alle älteren Monate nicht gerechnet, mit Grund" <| fun () ->
            let months =
                [ monthWithK "2031-07-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-08-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-10-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-11-01" 1000L 0L 0L 0L 0L ]
            let figures = endOfMonthToBeBudgeted months
            Expect.equal (figureOf figures "2031-10-01") 1000L "nach der Lücke gerechnet"
            Expect.stringContains (notComputedReason figures "2031-08-01") "Lücke" "vor der Lücke"
            Expect.stringContains (notComputedReason figures "2031-07-01") "Lücke" "auch der älteste"
            Expect.equal (Map.count figures) 4 "jeder gegebene Monat steht im Ergebnis"

        testCase "ohne Inflow-Kategorie in Monat K sind alle Monate vor K nicht gerechnet, K selbst schon" <| fun () ->
            let months =
                [ monthWithK "2031-08-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-09-01" 0L 0L 0L 0L 0L
                  ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 0L ]
                  monthWithK "2031-11-01" 1000L 0L 0L 0L 0L ]
            let figures = endOfMonthToBeBudgeted months
            Expect.equal (figureOf figures "2031-10-01") 1000L "Oktober"
            Expect.stringContains (notComputedReason figures "2031-09-01") InflowCategoryName "September"
            Expect.stringContains (notComputedReason figures "2031-08-01") InflowCategoryName "August"

        testCase "ein doppelter Monat ist nicht gerechnet, die älteren auch" <| fun () ->
            let months =
                [ monthWithK "2031-09-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-10-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-10-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-11-01" 1000L 0L 0L 0L 0L ]
            let figures = endOfMonthToBeBudgeted months
            Expect.equal (figureOf figures "2031-11-01") 1000L "L"
            Expect.stringContains (notComputedReason figures "2031-10-01") "doppelt" "der doppelte Monat"
            Expect.stringContains (notComputedReason figures "2031-09-01") "doppelt" "davor"

        testCase "eine gelöschte Kategorie mit −20 im ersten Monat zählt als Überziehung" <| fun () ->
            let deleted = { category k2 "Weg" 0L -20000L -20000L with Deleted = true }
            let months = [ ynabMonth "2031-10-01" 0L [ deleted; inflowCategory 0L ]; monthWithK "2031-11-01" 80000L 0L 0L 0L 0L ]
            Expect.equal (figureOf (endOfMonthToBeBudgeted months) "2031-10-01") 100000L "80 + 20"
            Expect.equal (overspentOfYnabMonth months[0]) -20000L "Überziehungen"

        testCase "ein unkategorisierter Zufluss ändert den Stand am Monatsende nicht, ein Minus ohne Kategorie ist eine Überziehung" <| fun () ->
            let withUncategorizedInflow =
                [ monthWithK "2031-10-01" 0L 0L 0L 0L 0L
                  ynabMonth "2031-11-01" 500000L [ category k "Essen" 0L 0L 0L; inflowCategory 0L; uncategorizedCategory 30000L 30000L ] ]
            Expect.equal (figureOf (endOfMonthToBeBudgeted withUncategorizedInflow) "2031-10-01") 500000L "die 30 sind kein Zufluss"
            let withUncategorizedMinus =
                [ ynabMonth "2031-10-01" 0L [ inflowCategory 0L; uncategorizedCategory -10000L -10000L ]
                  monthWithK "2031-11-01" 490000L 0L 0L 0L 0L ]
            Expect.equal (figureOf (endOfMonthToBeBudgeted withUncategorizedMinus) "2031-10-01") 500000L "490 + 10"

        testCase "Rundlauf: die Kette ab dem ältesten Monat mit YNABs Eingaben trifft in jedem Monat die Rückrechnung" <| fun () ->
            let months =
                [ ynabMonth "2031-08-01" 0L [ category k "Essen" 100000L -20000L 80000L; category k2 "Kino" 0L -30000L -30000L; inflowCategory 0L; uncategorizedCategory -5000L -5000L ]
                  ynabMonth "2031-09-01" 0L [ category k "Essen" 50000L -150000L -20000L; category k2 "Kino" 40000L 0L 40000L; inflowCategory 600000L; uncategorizedCategory 5000L 5000L ]
                  ynabMonth "2031-10-01" 0L [ category k "Essen" 30000L -10000L 20000L; category k2 "Kino" 0L -45000L -5000L; inflowCategory 0L; uncategorizedCategory 0L 5000L ]
                  ynabMonth "2031-11-01" 123450L [ category k "Essen" 0L 0L 20000L; category k2 "Kino" 0L 0L 0L; inflowCategory 0L; uncategorizedCategory 0L 5000L ] ]
            let figures = endOfMonthToBeBudgeted months
            let chain = chainMonths (balanceOfYnabMonth figures["2031-08-01"] months[0]) (months |> List.tail |> List.map inputsOfYnabMonth)
            Expect.equal (List.length chain) 3 "drei Schritte"
            for balance in chain do
                Expect.equal balance.EndOfMonthToBeBudgeted figures[balance.Month] balance.Month

        testCase "passen Salden, Summe Verfügbar und Stand am Monatsende zusammen, ist die Lücke 0, auch im Minus, und Inflow ändert sie nicht" <| fun () ->
            Expect.equal (controlSumGap 1000L (balance [ k, 900L ] 100L)) (figure 0L) "passt"
            let withUncategorized = { balance [ k, 900L ] 100L with UncategorizedAvailable = -10L }
            Expect.equal (controlSumGap 1000L withUncategorized) (figure 10L) "die Buchung von −10 fehlt in den Salden"
            Expect.equal (controlSumGap 500L (balance [ k, 700L ] -200L)) (figure 0L) "im Minus"
            let withoutInflow = ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 900L; inflowCategory 0L ]
            let withInflow = ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 900L; { inflowCategory 0L with Available = eur 400L } ]
            Expect.equal (controlSumGap 1000L (balanceOfYnabMonth (figure 100L) withInflow)) (figure 0L) "Inflow mit Verfügbar 400"
            Expect.equal
                (controlSumGap 1000L (balanceOfYnabMonth (figure 100L) withInflow))
                (controlSumGap 1000L (balanceOfYnabMonth (figure 100L) withoutInflow))
                "Inflow ändert die Lücke nicht"
            let notComputed = { balance [] 0L with EndOfMonthToBeBudgeted = BudgetFigure.NotComputed "Grund" }
            Expect.equal (controlSumGap 0L notComputed) (BudgetFigure.NotComputed "Grund") "ohne Stand keine Lücke"

        // Bug (budgeting-r6c4t, erster Lauf in der Produktion): Die Zeile `to-be-budgeted` des Ein-Schritt-Rücktests
        // wich in jedem Monat ab, weil YNABs gemeldetes Zu verteilen des Vormonats als Startwert diente. Für
        // abgeschlossene Monate ist dieser Wert gedeckelt (0, solange das Ende der Kette nicht im Plus ist).
        testCase "Ein-Schritt-Rücktest: meldet YNAB abgeschlossene Monate mit 0 und L im Minus, weicht to-be-budgeted nicht ab" <| fun () ->
            // C: 300 / 100 / −40 / −40; der laufende Monat ist November, L ist Dezember.
            let months (reportedOctober: int64) =
                [ monthWithK "2031-09-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-10-01" reportedOctober 200000L 0L 200000L 0L
                  monthWithK "2031-11-01" -40000L 140000L 0L 340000L 0L
                  monthWithK "2031-12-01" -40000L 0L 0L 340000L 0L ]
            Expect.isEmpty (deviatingToBeBudgeted (months 0L)) "kein Monat weicht ab"
            Expect.equal (deviatingToBeBudgeted (months 25000L)) [ "2031-10-01" ] "meldet YNAB 25 statt 0, weicht genau dieser Monat ab"

        testCase "Ein-Schritt-Rücktest mit L im Plus: Minus im Zwischenmonat und tieferer Zwischenmonat weichen nicht ab" <| fun () ->
            // C 300 / −100 / 150 / 150, YNAB meldet 150 / −100 / 150 / 150.
            let minusBetween =
                [ monthWithK "2031-09-01" 150000L 0L 0L 0L 0L
                  monthWithK "2031-10-01" -100000L 400000L 0L 400000L 0L
                  monthWithK "2031-11-01" 150000L 0L 0L 400000L 250000L
                  monthWithK "2031-12-01" 150000L 0L 0L 400000L 0L ]
            // C 300 / 80 / 250 / 250, YNAB meldet 250 / 80 / 250 / 250.
            let deeperBetween =
                [ monthWithK "2031-09-01" 250000L 0L 0L 0L 0L
                  monthWithK "2031-10-01" 80000L 220000L 0L 220000L 0L
                  monthWithK "2031-11-01" 250000L 0L 0L 220000L 170000L
                  monthWithK "2031-12-01" 250000L 0L 0L 220000L 0L ]
            for months in [ minusBetween; deeperBetween ] do
                Expect.equal (oneStepBacktest (referenceOf months) |> List.length) 3 "drei Monate verglichen"
                Expect.isEmpty (deviatingToBeBudgeted months) "kein Monat weicht ab"

        testCase "fehlt das Kettenende unter den Referenzmonaten, ist to-be-budgeted im Ein-Schritt-Rücktest nicht gerechnet" <| fun () ->
            let months = [ monthWithK "2031-10-01" 0L 0L 0L 0L 0L; monthWithK "2031-11-01" 0L 0L 0L 0L 0L ]
            let rows = oneStepBacktest { referenceOf months with ChainEnd = Some "2031-12-01" } |> List.exactlyOne |> snd
            match (rowOf ComparisonKey.ToBeBudgeted rows).Cause with
            | ComparisonCause.NotComputed reason -> Expect.stringContains reason "2031-12-01" "Grund nennt das Kettenende"
            | other -> failtest $"nicht gerechnet erwartet: {other}"

        testCase "kennt die Referenz ihr Kettenende nicht, ist to-be-budgeted im Ein-Schritt-Rücktest nicht gerechnet" <| fun () ->
            let months = [ monthWithK "2031-10-01" 0L 0L 0L 0L 0L; monthWithK "2031-11-01" 0L 0L 0L 0L 0L ]
            let rows = oneStepBacktest { referenceOf months with ChainEnd = None } |> List.exactlyOne |> snd
            Expect.equal (rowOf ComparisonKey.ToBeBudgeted rows).Cause (ComparisonCause.NotComputed "Kettenende der Referenz unbekannt") "Grund"

        testCase "das Kettenende trägt Eingaben bei Zugewiesen, Aktivität oder negativem Verfügbar, ein leerer Monat keine" <| fun () ->
            Expect.equal (chainEndInputs (monthWithK "2031-12-01" 0L 0L 0L 0L 0L)) [] "leer"
            Expect.equal (chainEndInputs (monthWithK "2031-12-01" 0L 0L 0L 0L 3000L)) [ "Aktivität" ] "Zufluss auf Inflow"
            Expect.equal (chainEndInputs (monthWithK "2031-12-01" 0L 0L -2000L 8000L 0L)) [ "Aktivität" ] "Ausgabe in K"
            Expect.equal (chainEndInputs (monthWithK "2031-12-01" 0L 0L 0L -4000L 0L)) [ "negatives Verfügbar" ] "K im Minus"
            Expect.equal
                (chainEndInputs (monthWithK "2031-12-01" 0L 1000L -6000L -5000L 0L))
                [ "Zugewiesen"; "Aktivität"; "negatives Verfügbar" ]
                "alle drei"

        testCase "die Monate bis zum Kettenende: keiner, einer bis zwölf, ab dreizehn ein Grund" <| fun () ->
            Expect.equal (monthsUntilChainEnd "2031-06-01" "2031-06-01") (Ok []) "L ist der laufende"
            Expect.equal (monthsUntilChainEnd "2031-06-01" "2031-07-01") (Ok [ "2031-07-01" ]) "Normalfall"
            Expect.equal (monthsUntilChainEnd "2031-06-01" "2032-06-01" |> Result.map List.length) (Ok 12) "zwölf"
            Expect.isError (monthsUntilChainEnd "2031-06-01" "2032-07-01") "dreizehn"

        testCase "noch nicht in YNAB: weicht die Aktivität um genau diese Buchungen ab, nennt die Zeile den Grund" <| fun () ->
            let october = ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ]
            let november = ynabMonth "2031-11-01" 0L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ]
            let bbMonth activity notInYnab =
                { Month = "2031-11-01"
                  Assignments = Some Map.empty
                  Activity = Map.ofList [ k, activity ]
                  NotInYnab = Map.ofList [ k, notInYnab ]
                  Uncategorized = 0L
                  InflowFromOutside = 0L
                  AccountBalances = Ok 0L }
            let causeOfK activity notInYnab =
                let result = chainBacktest (referenceOf [ october; november ]) (Map.ofList [ "2031-11-01", bbMonth activity notInYnab ])
                (rowOf (ComparisonKey.Category k) (result.Months |> List.exactlyOne |> snd)).Cause
            Expect.equal (causeOfK -12000L -12000L) ComparisonCause.NotYetInYnab "die Buchung fehlt nur in YNAB"
            Expect.equal (causeOfK -12000L -5000L) ComparisonCause.Unexplained "Gegenprobe: anderer Betrag"

        testCase "weicht das Soll um 5 von YNABs Zugewiesen ab, ist das nur bei offener Rückschreibung deren Ursache, sonst abweichend" <| fun () ->
            let october = ynabMonth "2031-10-01" 0L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ]
            let november = ynabMonth "2031-11-01" 0L [ category k "Essen" 20000L 0L 20000L; inflowCategory 0L ]
            let causeOfK (openWriteBack: Guid option) =
                let state = { unassigned with Assigned = 25000L; Confirmed = 20000L; Open = openWriteBack }
                let bb = { matchingBbMonth 0L november with Assignments = Some (Map.ofList [ k, state ]) }
                let result = chainBacktest (referenceOf [ october; november ]) (Map.ofList [ "2031-11-01", bb ])
                (rowOf (ComparisonKey.Category k) (result.Months |> List.exactlyOne |> snd)).Cause
            Expect.equal (causeOfK None) ComparisonCause.Unexplained "ohne offene Rückschreibung abweichend"
            Expect.equal (causeOfK (Some (Guid.Parse "00000000-0000-0000-0000-00000000b001"))) ComparisonCause.OpenWriteBack "mit offener Rückschreibung"

        // Bug (Review zu budgeting-f9m2x): Fehlte die Übernahme für das Kettenende L, wurde L zum Startmonat und der
        // Ketten-Rücktest schrieb keine Zeile. Nach YNABs Fensterregel hat L keine Eingaben, ohne Übernahme rechnet L
        // mit leerem Soll. Fehlt die Übernahme in einem Monat vor L, beginnt die Kette weiter beim Monat danach
        // (Ketten-Test „fehlt für einen Monat der Kette die Übernahme, beginnt die Kette beim Monat danach …“).
        testCase "fehlt die Übernahme nur für das Kettenende, vergleicht der Ketten-Rücktest bis L und nennt L in den Hinweisen" <| fun () ->
            let october = ynabMonth "2031-10-01" 125000L [ category k "Essen" 100000L -40000L 60000L; inflowCategory 300000L ]
            let november = ynabMonth "2031-11-01" 125000L [ category k "Essen" 20000L -30000L 50000L; inflowCategory 0L ]
            let december = ynabMonth "2031-12-01" 125000L [ category k "Essen" 0L 0L 50000L; inflowCategory 0L ]
            let bbMonths =
                Map.ofList
                    [ "2031-11-01", matchingBbMonth 175000L november
                      "2031-12-01", { matchingBbMonth 175000L december with Assignments = None } ]
            let result = chainBacktest (referenceOf [ october; november; december ]) bbMonths
            Expect.equal (result.Months |> List.map fst) [ "2031-11-01"; "2031-12-01" ] "November und Dezember verglichen"
            let novemberRows = result.Months |> List.head |> snd
            Expect.isTrue (novemberRows |> List.forall (fun r -> r.Cause = ComparisonCause.Equal)) $"November gleich: {novemberRows}"
            Expect.exists result.Notes (fun n -> n.Contains "2031-12-01") "Hinweis nennt L"

        testCase "fehlt das Kettenende in BBs Eingaben ganz, wirft der Ketten-Rücktest nicht und vergleicht bis L" <| fun () ->
            let october = ynabMonth "2031-10-01" 125000L [ category k "Essen" 100000L -40000L 60000L; inflowCategory 300000L ]
            let november = ynabMonth "2031-11-01" 125000L [ category k "Essen" 20000L -30000L 50000L; inflowCategory 0L ]
            let december = ynabMonth "2031-12-01" 125000L [ category k "Essen" 0L 0L 50000L; inflowCategory 0L ]
            let result = chainBacktest (referenceOf [ october; november; december ]) (Map.ofList [ "2031-11-01", matchingBbMonth 175000L november ])
            Expect.equal (result.Months |> List.map fst) [ "2031-11-01"; "2031-12-01" ] "November und Dezember verglichen"
            let decemberRows = result.Months |> List.last |> snd
            Expect.equal (rowOf (ComparisonKey.Category k) decemberRows).Cause ComparisonCause.Equal "K im Dezember"
            match (rowOf ComparisonKey.ControlSum decemberRows).Cause with
            | ComparisonCause.NotComputed _ -> ()
            | other -> failtest $"Kontrollsumme ohne Salden nicht gerechnet erwartet: {other}"
    ]

// ============================================
// Dienst
// ============================================

/// Die Simulation endet hier, nicht im getesteten Code.
exception private SimulationOver

/// Simulierte Zeit ab `start` (UTC). `Delay` zählt hoch und beendet die Simulation, sobald `stop` zutrifft.
type private Sim(start: DateTime, stop: TimeSpan -> TimeSpan -> bool) =
    member val Elapsed = TimeSpan.Zero with get, set
    member val Delays = ResizeArray<TimeSpan>()
    member this.Clock () : DateTime = start + this.Elapsed
    member this.Delay (span: TimeSpan) : Async<unit> =
        async {
            this.Delays.Add span
            this.Elapsed <- this.Elapsed + span
            if stop this.Elapsed span then raise SimulationOver
        }

/// Mitte Juni 2031, 10 Uhr UTC: laufender Monat Juni, die Referenz reicht von Juni 2029 bis Juni 2031 und bis zum
/// Kettenende.
let private june = DateTime(2031, 6, 15, 10, 0, 0, DateTimeKind.Utc)

/// Ein YNAB-Monat mit einer Kategorie, die bis Juni 2031 je Monat 10 € zugewiesen und 5 € ausgegeben hat, und 10 €
/// Zufluss. Danach ohne Eingaben, wie YNABs Monate nach dem laufenden. Die Monate sind untereinander stimmig, der
/// Rücktest findet keine Abweichung.
let private consistentMonth (month: string) : YnabMonth =
    let first = DateTime.ParseExact(month, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
    let n = int64 ((first.Year - 2029) * 12 + first.Month)
    if month > "2031-06-01" then
        ynabMonth month 50000L [ category k "Essen" 0L 0L (5000L * 30L); inflowCategory 0L ]
    else
        ynabMonth month 50000L [ category k "Essen" 10000L -5000L (5000L * n); inflowCategory 10000L ]

/// Fake-YNAB: hält je Monatsaufruf die simulierte Zeit und den Monat fest, dazu die Aufrufe von `GET /months` mit ihrer
/// simulierten Zeit. `Answer` bestimmt die Antwort je Monat, `Known` die von `GET /months` (im Normalfall bis Juli
/// 2031, L = laufender + 1).
type private FakeYnab(sim: Sim) =
    member val Calls = ResizeArray<TimeSpan * string>()
    member val MonthsCalls = 0 with get, set
    member val MonthsCalledAt = ResizeArray<TimeSpan>()
    member val Answer : int -> string -> YnabResult<YnabMonth> = (fun _ month -> Ok (consistentMonth month)) with get, set
    member val Known : YnabResult<string list> = Ok (referenceMonths "2031-06-01" @ [ "2031-07-01" ]) with get, set
    member this.FetchMonth (_: string) (_: YnabBudgetId) (month: string) : Async<YnabResult<YnabMonth>> =
        async {
            this.Calls.Add((sim.Elapsed, month))
            return this.Answer this.Calls.Count month
        }
    member this.FetchMonths (_: string) (_: YnabBudgetId) : Async<YnabResult<string list>> =
        async {
            this.MonthsCalls <- this.MonthsCalls + 1
            this.MonthsCalledAt.Add sim.Elapsed
            return this.Known
        }

let private access () = async { return Ok { Token = "token"; Budget = YnabBudgetId "budget" } : Result<YnabAccess, Server.YnabTarget.NoTarget> }

let private count (conn: SqliteConnection) (sql: string) : int64 = conn.ExecuteScalar<int64> sql

/// Eine eigene Datenbank mit dem Schema wie beim Start.
let private referenceDb () =
    let anchor, connect = BudgetEventsFixture.isolatedDb ()
    Budgeting.Persistence.createYnabReferenceSchemaOn anchor
    anchor, connect

let private dayOf (key: string) : DateTime =
    DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)

/// Ein Fake-Kassenbuch aus Listen: bekannte Kategorien, Aktivität je (Kategorie, Monat), Unkategorisiertes und Salden je
/// Monat (Milliunits). Nichts ist außerhalb von YNAB.
let private ledgerOf
    (known: Guid list)
    (activity: (Guid * string * int64) list)
    (uncategorized: (string * int64) list)
    (balances: (string * int64) list)
    : Server.Budgeting.QueryHandlers.LedgerInputPort =
    { KnownCategories = fun () -> async { return known }
      MonthlyActivity =
        fun ids days ->
            async {
                let months = days |> List.map monthKeyOf |> Set.ofList
                return
                    activity
                    |> List.filter (fun (id, month, _) -> List.contains id ids && months.Contains month)
                    |> List.groupBy (fun (id, _, _) -> id)
                    |> List.map (fun (id, rows) -> id, rows |> List.map (fun (_, month, value) -> dayOf month, eur value))
                    |> Map.ofList
            }
      EntriesNotInYnab = fun () -> async { return [] }
      UncategorizedByMonth = fun _ -> async { return uncategorized |> List.map (fun (month, value) -> dayOf month, eur value) }
      UncategorizedCountByMonth = fun days -> async { return days |> List.map (fun d -> d, 0) }
      InflowFromOutsideByMonth = fun _ -> async { return [] }
      BalancesAtMonthEnds = fun _ -> async { return balances |> List.map (fun (month, value) -> dayOf month, eur value) }
      FirstEntryDate = fun () -> async { return None } }

/// Ein Kassenbuch ohne Buchungen.
let private emptyLedger = ledgerOf [] [] [] []

/// Die Aktivität aus YNABs Monaten, wie sie ein passendes Kassenbuch trägt (auch die Inflow-Kategorie, ohne
/// Uncategorized).
let private activityOf (months: YnabMonth list) : (Guid * string * int64) list =
    [ for m in months do
          for c in m.Categories do
              if not (c.Internal && c.Name = UncategorizedCategoryName) && milli c.Activity <> 0L then
                  yield c.Id, m.Month, milli c.Activity ]

/// Das Unkategorisierte aus YNABs Monaten.
let private uncategorizedOf (months: YnabMonth list) : (string * int64) list =
    [ for m in months do
          for c in m.Categories do
              if c.Internal && c.Name = UncategorizedCategoryName then
                  yield m.Month, milli c.Activity ]

/// Der Port der Referenz ohne Anker-Lauf: die Settings des Ankers fehlen, er ruft YNAB nicht und schreibt nichts. Den
/// Anker-Lauf prüfen die Tests in BudgetAnchorTests.fs.
let private portOf connect settings (fake: FakeYnab) ledger : ReferencePort =
    let port = referencePortWith connect settings fake.FetchMonth fake.FetchMonths ledger
    { port with Anchor = { port.Anchor with Settings = fun () -> async { return Error Server.YnabTarget.NoTarget.TokenMissing } } }

/// Ein Port ohne YNAB: jeder Aufruf scheitert den Test.
let private offlinePort connect ledger : ReferencePort =
    referencePortWith connect access (fun _ _ _ -> failwith "kein YNAB-Aufruf") (fun _ _ -> failwith "kein YNAB-Aufruf") ledger

let private simulate (port: ReferencePort) (sim: Sim) : string list =
    let logged = ResizeArray<string>()
    try
        runWith port berlin sim.Clock sim.Delay logged.Add |> run
        failtest "die Schleife endet nicht von selbst"
    with SimulationOver -> ()
    List.ofSeq logged

/// Bis zur ersten Wartezeit ab 15 Minuten: das Ende eines Laufs.
let private untilRunEnds = fun (_: TimeSpan) (span: TimeSpan) -> span >= TimeSpan.FromMinutes 15.0

let private oneStepRows = "SELECT COUNT(*) FROM budget_balance_comparisons WHERE kind = 'Rücktest-Einschritt'"

let private workerTests =
    testList "Dienst" [
        testCase "ein Lauf mit L = laufender + 1 liest GET /months einmal, 25 Monate, den Folgemonat und den ersten erneut, im Abstand von 30 Sekunden, und schreibt nur Referenz und Vergleich" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            let logged = simulate (portOf connect access fake emptyLedger) sim
            let calls = List.ofSeq fake.Calls
            Expect.equal fake.MonthsCalls 1 "GET /months einmal"
            Expect.equal (List.length calls) 27 "25 Monate, der Folgemonat und die Konsistenzprüfung"
            Expect.equal (snd calls[25]) "2031-07-01" "der Folgemonat bis L"
            Expect.equal (snd calls[26]) "2029-06-01" "am Ende der erste Monat erneut"
            Expect.isGreaterThanOrEqual (fst calls[0]) (fake.MonthsCalledAt[0] + TimeSpan.FromSeconds 30.0) "Abstand nach GET /months"
            calls |> List.pairwise |> List.iter (fun ((a, _), (b, _)) -> Expect.isGreaterThanOrEqual b (a + TimeSpan.FromSeconds 30.0) "Abstand")
            Expect.equal (sim.Delays |> Seq.last) checkInterval "danach erst wieder zur nächsten Prüfung"
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month") 26L "die Referenz hält 26 Monate"
            Expect.equal (count anchor oneStepRows) 50L "25 Monate mit je zwei Zeilen"
            Expect.equal (count anchor $"{oneStepRows} AND cause <> 'gleich'") 0L "stimmige Monate, auch to-be-budgeted"
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_month_snapshot") 0L "kein YNAB-Stand"
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_month_snapshot_categories") 0L "kein YNAB-Stand je Kategorie"
            Expect.equal (count anchor "SELECT COUNT(*) FROM events") 0L "keine Ereignisse"
            let lines = logged |> List.filter (fun l -> l.StartsWith "Ein-Schritt-Rücktest")
            Expect.equal (List.length lines) 25 "eine Log-Zeile je Monat"
            Expect.stringContains lines[0] "2 Zeilen, 2 gleich" "Anzahlen"
            Expect.isFalse (lines |> List.exists (fun l -> l.Contains "10000" || l.Contains "50000")) "ohne Beträge"
            Expect.isFalse (logged |> List.exists (fun l -> l.StartsWith "YNAB-Referenz: Kettenende")) "L ohne Eingaben: keine Log-Zeile dazu"

        testCase "eine Überziehung im laufenden Monat steckt in der Rückrechnung, mit L = laufender + 1 wie mit L = laufender + 2" <| fun () ->
            // Juni ist um 15 € überzogen. YNAB meldet für L 35 €, am Ende des Juni lagen 50 € bereit.
            let answer (_: int) (month: string) =
                match month with
                | "2031-06-01" -> Ok (ynabMonth month 35000L [ category k "Essen" 10000L -170000L -15000L; inflowCategory 10000L ])
                | "2031-07-01"
                | "2031-08-01" -> Ok (ynabMonth month 35000L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ])
                | _ -> Ok (consistentMonth month)
            let figuresWith (last: string) =
                let anchor, connect = referenceDb ()
                use _ = anchor
                let sim = Sim(june, untilRunEnds)
                let fake = FakeYnab(sim)
                fake.Answer <- answer
                fake.Known <- Ok (referenceMonths "2031-06-01" @ (match last with "2031-08-01" -> [ "2031-07-01"; last ] | _ -> [ last ]))
                simulate (portOf connect access fake emptyLedger) sim |> ignore
                match Budgeting.Persistence.loadYnabReferenceOn anchor with
                | Some reference -> endOfMonthOfReference reference |> Map.filter (fun month _ -> month <= "2031-06-01")
                | None -> failtest "Referenz erwartet"
            let one = figuresWith "2031-07-01"
            let two = figuresWith "2031-08-01"
            Expect.equal (Map.count one) 25 "alle Monate bis zum laufenden"
            Expect.equal one two "L = laufender + 1 und + 2 ergeben dasselbe"
            Expect.equal (figureOf one "2031-06-01") 50000L "35 € am Kettenende plus die Überziehung von 15 €"

        testCase "liegt L mehr als zwölf Monate hinter dem laufenden, liest der Lauf keinen Folgemonat und das Log nennt den Grund" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            fake.Known <- Ok (referenceMonths "2031-06-01" @ [ "2032-07-01" ])
            let logged = simulate (portOf connect access fake emptyLedger) sim
            Expect.equal fake.Calls.Count 26 "25 Monate und die Konsistenzprüfung, kein Folgemonat"
            Expect.exists logged (fun l -> l.Contains "2032-07-01" && l.Contains "13 Monate") "Grund im Log"
            Expect.equal
                (count anchor (oneStepRows + " AND key = 'to-be-budgeted' AND cause LIKE 'nicht gerechnet: Kettenende%'"))
                24L
                "die Rückrechnung rechnet für keinen Monat"

        testCase "trägt L ein Zugewiesen, nennt eine Log-Zeile den Fall ohne Betrag" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            fake.Answer <-
                fun _ month ->
                    if month = "2031-07-01" then Ok (ynabMonth month 40000L [ category k "Essen" 10000L 0L 160000L; inflowCategory 0L ])
                    else Ok (consistentMonth month)
            let logged = simulate (portOf connect access fake emptyLedger) sim
            let line = logged |> List.find (fun l -> l.Contains "Kettenende 2031-07-01 trägt")
            Expect.stringContains line "Zugewiesen" "der Fall"
            Expect.isFalse (line.Contains "10000" || line.Contains "40000" || line.Contains "160000") "ohne Betrag"

        testCase "eine frische Referenz wird nicht neu gelesen, eine 7 Tage alte schon" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let held = { Months = [ consistentMonth "2031-06-01" ]; FetchedAt = june.AddDays -1.0; ChainEnd = Some "2031-07-01" }
            Budgeting.Persistence.holdYnabReferenceOn anchor held
            let sim = Sim(june, fun elapsed _ -> elapsed >= TimeSpan.FromHours 12.0)
            let fake = FakeYnab(sim)
            simulate (portOf connect access fake emptyLedger) sim |> ignore
            Expect.isEmpty fake.Calls "frisch: kein Aufruf"
            Expect.equal fake.MonthsCalls 0 "frisch: auch kein GET /months"
            // Eine eigene Datenbank, damit erst der Lauf die alte Referenz ersetzen muss.
            let anchor, connect = referenceDb ()
            use _ = anchor
            Budgeting.Persistence.holdYnabReferenceOn anchor { held with FetchedAt = june.AddDays -7.0 }
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            simulate (portOf connect access fake emptyLedger) sim |> ignore
            Expect.equal fake.Calls.Count 27 "veraltet: neu gelesen"
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month") 26L "die alte Referenz ist ersetzt"
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month_categories") 52L "je Monat zwei Kategorien"
            Expect.equal (count anchor oneStepRows) 50L "25 Monate mit je zwei Zeilen"
            Expect.equal (count anchor $"{oneStepRows} AND cause <> 'gleich'") 0L "stimmige Monate"

        // budgeting-f9m2x: eine Referenz von vor dem Deploy kennt ihr Kettenende nicht und wird sofort neu gelesen.
        testCase "eine Referenz ohne Kettenende wird neu gelesen" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            Budgeting.Persistence.holdYnabReferenceOn anchor { Months = [ consistentMonth "2031-06-01" ]; FetchedAt = june.AddDays -1.0; ChainEnd = None }
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            simulate (portOf connect access fake emptyLedger) sim |> ignore
            Expect.equal fake.Calls.Count 27 "neu gelesen"
            Expect.equal ((Budgeting.Persistence.loadYnabReferenceOn anchor).Value.ChainEnd) (Some "2031-07-01") "Kettenende festgehalten"

        testCase "ein zweiter Rücktest ersetzt die Zeilen eines Monats, eine verschwundene Kategorie fällt heraus" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let port = offlinePort connect emptyLedger
            let withK2 month = ynabMonth month 0L [ category k "Essen" 0L 0L 100L; category k2 "Kino" 0L 0L 200L; inflowCategory 0L ]
            let withoutK2 month = ynabMonth month 0L [ category k "Essen" 0L 0L 100L; inflowCategory 0L ]
            let inJune = "SELECT COUNT(*) FROM budget_balance_comparisons WHERE month = '2031-06-01' AND kind = 'Rücktest-Einschritt'"
            let logged = ResizeArray<string>()
            Budgeting.Persistence.holdYnabReferenceOn anchor (referenceOf [ withK2 "2031-05-01"; withK2 "2031-06-01" ])
            backtest port (fun () -> june) logged.Add |> run
            Expect.equal (count anchor inJune) 3L "K, K2 und Zu verteilen"
            Budgeting.Persistence.holdYnabReferenceOn anchor (referenceOf [ withoutK2 "2031-05-01"; withoutK2 "2031-06-01" ])
            backtest port (fun () -> june) logged.Add |> run
            Expect.equal (count anchor inJune) 2L "K und Zu verteilen"
            Expect.equal (count anchor ("SELECT COUNT(*) FROM budget_balance_comparisons WHERE key = '" + string k2 + "'")) 0L "keine Zeile von K2"
            Expect.isFalse (logged |> Seq.exists (fun l -> l.Contains "gescheitert")) "kein Fehler im Log"

        testCase "weicht der erneut gelesene erste Monat ab, wird nichts festgehalten und nichts verglichen" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            fake.Answer <-
                fun call month ->
                    let read = consistentMonth month
                    if call = 27 then Ok { read with ToBeBudgeted = eur 1L } else Ok read
            let logged = simulate (portOf connect access fake emptyLedger) sim
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month") 0L "keine Referenz"
            Expect.equal (count anchor "SELECT COUNT(*) FROM budget_balance_comparisons") 0L "kein Vergleich"
            Expect.exists logged (fun l -> l.Contains "2029-06-01" && l.Contains "während des Lesens geändert") "Grund im Log"

        testCase "ein Monat, den YNAB nicht kennt, fehlt in der Referenz" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            fake.Answer <- fun _ month -> if month < "2030-01-01" then Error (YnabError.MonthNotOpen month) else Ok (consistentMonth month)
            simulate (portOf connect access fake emptyLedger) sim |> ignore
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month") 19L "ab Januar 2030 bis L"
            Expect.equal (fake.Calls |> Seq.last |> snd) "2030-01-01" "geprüft wird der erste gelesene Monat"

        // Bug: ein Lauf ohne gelesenen Monat endete als `Refreshed 0` ohne Log-Zeile, der Dienst wartete 6 Stunden stumm.
        testCase "liest der Dienst keinen Monat, steht das im Log und nichts wird festgehalten" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            fake.Answer <- fun _ month -> Error (YnabError.MonthNotOpen month)
            let logged = simulate (portOf connect access fake emptyLedger) sim
            Expect.equal fake.Calls.Count 26 "alle Monate bis L versucht, keine Konsistenzprüfung"
            Expect.contains logged "YNAB-Referenz: kein Monat gelesen, nichts festgehalten" "Log-Zeile"
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month") 0L "keine Referenz"

        testCase "an der Monatsgrenze gilt der Berliner Kalendertag: 22:30 UTC am 30. Juni ist schon Juli" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(DateTime(2031, 6, 30, 22, 30, 0, DateTimeKind.Utc), untilRunEnds)
            let fake = FakeYnab(sim)
            simulate (portOf connect access fake emptyLedger) sim |> ignore
            let months = fake.Calls |> Seq.map snd |> List.ofSeq
            Expect.equal months[0] "2029-07-01" "erster Abruf"
            Expect.equal months[24] "2031-07-01" "laufender Monat"

        testCase "fehlende Settings und 401 stehen einmal je Zustandswechsel im Log, andere Fehler jedes Mal, nur mit Fallnamen" <| fun () ->
            let notConfigured = ReferenceOutcome.Ynab TakeoverOutcome.NotConfigured
            let unauthorized = ReferenceOutcome.Ynab TakeoverOutcome.Unauthorized
            let network = ReferenceOutcome.Ynab (TakeoverOutcome.Failed (TakeoverFailure.Ynab (YnabError.NetworkError "Antwort mit Daten")))
            Expect.isSome (logLine None notConfigured) "Wechsel nach nicht eingerichtet"
            Expect.isNone (logLine (Some notConfigured) notConfigured) "nicht eingerichtet unverändert"
            Expect.isSome (logLine (Some (ReferenceOutcome.Refreshed 25)) unauthorized) "Wechsel nach 401"
            Expect.isNone (logLine (Some unauthorized) unauthorized) "401 unverändert"
            Expect.isSome (logLine (Some network) network) "anderer Fehler jedes Mal"
            Expect.equal (logLine None network) (Some "YNAB-Referenz gescheitert: NetworkError") "mit Fallnamen, ohne Meldung"

        testCase "nach 429 und 401 wartet der Dienst wie die Übernahme, auch wenn schon GET /months scheitert" <| fun () ->
            for error, outcome in [ YnabError.RateLimitExceeded 60, TakeoverOutcome.RateLimited; YnabError.Unauthorized "nein", TakeoverOutcome.Unauthorized ] do
                let anchor, connect = referenceDb ()
                use _ = anchor
                let sim = Sim(june, untilRunEnds)
                let fake = FakeYnab(sim)
                fake.Answer <- fun call month -> if call = 3 then Error error else Ok (consistentMonth month)
                let logged = simulate (portOf connect access fake emptyLedger) sim
                Expect.equal fake.Calls.Count 3 "der Lauf bricht ab"
                Expect.equal (Seq.last sim.Delays) (nextDelay outcome) "Wartezeit wie TakeoverWorker"
                Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month") 0L "nichts festgehalten"
                Expect.isNonEmpty logged "Log-Zeile"
                let anchor, connect = referenceDb ()
                use _ = anchor
                let sim = Sim(june, untilRunEnds)
                let fake = FakeYnab(sim)
                fake.Known <- Error error
                simulate (portOf connect access fake emptyLedger) sim |> ignore
                Expect.isEmpty fake.Calls "ohne Kettenende kein Monatsaufruf"
                Expect.equal (Seq.last sim.Delays) (nextDelay outcome) "GET /months wie GET /months/{m}"

        testCase "ein Fehler beim Speichern des Vergleichs steht im Log und beendet den Dienst nicht" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let sim = Sim(june, untilRunEnds)
            let fake = FakeYnab(sim)
            let port = { portOf connect access fake emptyLedger with SaveComparisons = fun _ _ _ _ -> failwith "Platte voll" }
            let logged = simulate port sim
            Expect.exists logged (fun l -> l.Contains "Ein-Schritt-Rücktest gescheitert") "Log"
            Expect.equal (count anchor "SELECT COUNT(*) FROM ynab_reference_month") 26L "die Referenz bleibt"
    ]

// ============================================
// Ketten-Rücktest mit BBs Soll und Kassenbuch (budgeting-f9m2x)
// ============================================

/// Hält im Monats-Stream die Übernahme mit YNABs Zugewiesen fest, wie die Übernahme im Hintergrund.
let private takeOver (conn: SqliteConnection) (month: YnabMonth) : unit =
    match Budgeting.Events.monthIdOf month.Month with
    | Error message -> failtest message
    | Ok monthId ->
        let events = Server.Budgeting.Assignments.takeoverEvents monthId [] month |> List.map (fun e -> june, e)
        Budgeting.Persistence.appendOn conn (Budgeting.Events.MonthStream monthId) events |> ignore

/// Oktober und November 2031 mit K, K2, Inflow und Uncategorized. C: 150 / 130. Mit Dezember (L, ohne Eingaben) ist
/// C(Dezember) 125 (Uncategorized −5 im November), YNAB meldet dann Oktober und November mit 125.
let private chainMonthsOf (withDecember: bool) : YnabMonth list =
    let reported = if withDecember then 125000L else 130000L
    [ ynabMonth "2031-10-01" reported [ category k "Essen" 100000L -40000L 60000L; category k2 "Kino" 50000L 0L 50000L; inflowCategory 300000L; uncategorizedCategory 0L 0L ]
      ynabMonth "2031-11-01" reported [ category k "Essen" 20000L -30000L 50000L; category k2 "Kino" 0L -10000L 40000L; inflowCategory 0L; uncategorizedCategory -5000L -5000L ]
      if withDecember then
          ynabMonth "2031-12-01" 125000L [ category k "Essen" 0L 0L 50000L; category k2 "Kino" 0L 0L 40000L; inflowCategory 0L; uncategorizedCategory 0L 0L ] ]

/// Salden aller Konten, die zu `chainMonthsOf` passen: Summe Verfügbar plus Stand am Monatsende.
let private balancesOf = [ "2031-10-01", 260000L; "2031-11-01", 215000L; "2031-12-01", 215000L ]

/// Hält Referenz und Übernahmen auf einer eigenen Datenbank fest, führt `prepare` aus und rechnet die Rücktests ohne
/// YNAB. Liefert Datenbank und Log.
let private runChain (months: YnabMonth list) (takenOver: YnabMonth list) (ledger: Server.Budgeting.QueryHandlers.LedgerInputPort) (prepare: SqliteConnection -> unit) =
    let anchor, connect = referenceDb ()
    Budgeting.Persistence.holdYnabReferenceOn anchor (referenceOf months)
    for month in takenOver do
        takeOver anchor month
    prepare anchor
    let logged = ResizeArray<string>()
    backtest (offlinePort connect ledger) (fun () -> june) logged.Add |> run
    anchor, List.ofSeq logged

let private chainColumn (conn: SqliteConnection) (column: string) (month: string) (key: string) : string =
    let sql =
        match column with
        | "cause" -> "SELECT cause FROM budget_balance_comparisons WHERE kind = @kind AND month = @month AND key = @key"
        | _ -> "SELECT breakdown FROM budget_balance_comparisons WHERE kind = @kind AND month = @month AND key = @key"
    conn.QuerySingle<string>(sql, {| kind = ChainBacktestKind; month = month; key = key |})

let private chainCauses (conn: SqliteConnection) (month: string) : string list =
    conn.Query<string>("SELECT cause FROM budget_balance_comparisons WHERE kind = @kind AND month = @month", {| kind = ChainBacktestKind; month = month |})
    |> List.ofSeq

let private matchingLedger (months: YnabMonth list) =
    ledgerOf [] (activityOf months) (uncategorizedOf months) balancesOf

let private chainBacktestTests =
    testList "Ketten-Rücktest" [
        testCase "passen Kassenbuch und Soll zu Oktober und November, sind alle Zeilen des Novembers gleich, auch to-be-budgeted und control-sum" <| fun () ->
            let months = chainMonthsOf false
            let anchor, logged = runChain months months (matchingLedger months) ignore
            use _ = anchor
            let causes = chainCauses anchor "2031-11-01"
            Expect.equal (List.length causes) 5 "K, K2, Uncategorized, Zu verteilen und Kontrollsumme"
            Expect.isTrue (causes |> List.forall ((=) "gleich")) $"alle gleich: {causes}"
            Expect.equal (chainColumn anchor "cause" "2031-11-01" "to-be-budgeted") "gleich" "Zu verteilen"
            Expect.equal (chainColumn anchor "cause" "2031-11-01" "control-sum") "gleich" "Kontrollsumme"
            Expect.stringContains (chainColumn anchor "breakdown" "2031-11-01" "control-sum") "Salden=215000; Summe Verfügbar=85000; Zu verteilen BB am Monatsende=130000; Lücke=0" "Zerlegung"
            Expect.isEmpty (chainCauses anchor "2031-10-01") "der Startmonat wird nicht verglichen"
            Expect.contains
                logged
                "Ketten-Rücktest 2031-11-01: 5 Zeilen, 5 gleich, 0 Rundung, 0 abweichend, 0 nicht gerechnet, 0 intern mit Aktivität, 0 fehlt in YNAB, 0 offene Rückschreibung, 0 noch nicht in YNAB, 0 Kategorie unbekannt"
                "Log-Zeile mit Anzahlen, ohne Beträge"

        testCase "fehlt im November eine Buchung von −15 in K, zeigt K im November die Abweichung bei der Aktivität und im Dezember beim Vortrag" <| fun () ->
            let months = chainMonthsOf true
            let activity =
                activityOf months
                |> List.map (fun (id, month, value) -> if id = k && month = "2031-11-01" then id, month, value + 15000L else id, month, value)
            let anchor, _ = runChain months months (ledgerOf [] activity (uncategorizedOf months) balancesOf) ignore
            use _ = anchor
            Expect.stringContains (chainColumn anchor "breakdown" "2031-11-01" (string k)) "Abweichung Aktivität=15000" "November"
            Expect.equal (chainColumn anchor "cause" "2031-11-01" (string k)) "abweichend" "Ursache im November"
            Expect.stringContains (chainColumn anchor "breakdown" "2031-12-01" (string k)) "Abweichung Vortrag=15000" "Dezember"
            Expect.stringContains (chainColumn anchor "breakdown" "2031-12-01" (string k)) "Abweichung Aktivität=0" "keine neue Abweichung"

        testCase "weicht das Soll bei offener Rückschreibung um 5 von YNABs Zugewiesen ab, trägt die Zeile Abweichung und Ursache" <| fun () ->
            let months = chainMonthsOf false
            let openWriteBack (conn: SqliteConnection) =
                let change =
                    Budgeting.Events.BudgetEvent.AssignmentChangedInBb
                        { Month = "2031-11"
                          Lines = [ { LineId = Guid.NewGuid(); CategoryId = k; CategoryName = "Essen"; PreviousAssigned = 20000L; Assigned = 25000L } ] }
                Budgeting.Persistence.appendOn conn (Budgeting.Events.MonthStream "2031-11") [ june, change ] |> ignore
            let anchor, _ = runChain months months (matchingLedger months) openWriteBack
            use _ = anchor
            Expect.stringContains (chainColumn anchor "breakdown" "2031-11-01" (string k)) "Abweichung Zugewiesen=5000" "Zerlegung"
            Expect.equal (chainColumn anchor "cause" "2031-11-01" (string k)) "offene Rückschreibung" "Ursache"
            Expect.equal (chainColumn anchor "cause" "2031-11-01" (string k2)) "gleich" "K2 unberührt"

        testCase "eine Kategorie, die nur im Kassenbuch vorkommt, bekommt die Ursache Kategorie unbekannt" <| fun () ->
            let months = chainMonthsOf false
            let onlyInLedger = Guid.Parse "00000000-0000-0000-0000-00000000a0ff"
            let ledger = ledgerOf [ onlyInLedger ] ((onlyInLedger, "2031-11-01", -7000L) :: activityOf months) (uncategorizedOf months) balancesOf
            let anchor, _ = runChain months months ledger ignore
            use _ = anchor
            Expect.equal (chainColumn anchor "cause" "2031-11-01" (string onlyInLedger)) "Kategorie unbekannt" "Ursache"
            Expect.stringContains (chainColumn anchor "breakdown" "2031-11-01" (string onlyInLedger)) "Aktivität BB=-7000" "Zerlegung"

        testCase "fehlt für einen Monat der Kette die Übernahme, beginnt die Kette beim Monat danach und das Log nennt den Grund" <| fun () ->
            let months = chainMonthsOf true
            let anchor, logged = runChain months [ months[0]; months[2] ] (matchingLedger months) ignore
            use _ = anchor
            Expect.isEmpty (chainCauses anchor "2031-11-01") "der November ist der Startmonat"
            Expect.isTrue (chainCauses anchor "2031-12-01" |> List.forall ((=) "gleich")) "der Dezember ist verglichen"
            Expect.isNonEmpty (chainCauses anchor "2031-12-01") "Zeilen im Dezember"
            Expect.exists logged (fun l -> l.Contains "Übernahme für 2031-11-01 fehlt") "Grund im Log"

        testCase "scheitert das Lesen der Kontosalden, ist control-sum nicht gerechnet, Vortrag und Zu verteilen werden verglichen" <| fun () ->
            let months = chainMonthsOf false
            let ledger = { matchingLedger months with BalancesAtMonthEnds = fun _ -> async { return failwith "Platte weg" } }
            let anchor, _ = runChain months months ledger ignore
            use _ = anchor
            Expect.stringStarts (chainColumn anchor "cause" "2031-11-01" "control-sum") "nicht gerechnet: Kontosalden" "Kontrollsumme mit Grund"
            Expect.equal (chainColumn anchor "cause" "2031-11-01" "to-be-budgeted") "gleich" "Zu verteilen"
            Expect.equal (chainColumn anchor "cause" "2031-11-01" (string k)) "gleich" "Kategorie"

        testCase "Überziehung im laufenden Monat: der Vormonat ist gleich, weil die Kette einen Schritt über den laufenden hinaus rechnet" <| fun () ->
            // Ende Oktober lagen 300 bereit. Im November (laufender Monat) werden 200 zugewiesen und K ist um 150
            // überzogen, das Kettenende im Dezember ist −50. YNAB meldet den Oktober deshalb mit 0.
            let months =
                [ monthWithK "2031-09-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-10-01" 0L 0L 0L 0L 0L
                  monthWithK "2031-11-01" 0L 200000L -350000L -150000L 0L
                  monthWithK "2031-12-01" -50000L 0L 0L 0L 0L ]
            let balances = [ "2031-09-01", 300000L; "2031-10-01", 300000L; "2031-11-01", -50000L; "2031-12-01", -50000L ]
            let anchor, _ = runChain months months (ledgerOf [] (activityOf months) [] balances) ignore
            use _ = anchor
            Expect.equal (chainColumn anchor "cause" "2031-10-01" "to-be-budgeted") "gleich" "Oktober in YNABs Lesart"
            Expect.stringContains (chainColumn anchor "breakdown" "2031-10-01" "to-be-budgeted") "Zu verteilen BB am Monatsende=300000; Kettenende BB=-50000" "Zerlegung"
            Expect.isTrue (chainCauses anchor "2031-12-01" |> List.forall ((=) "gleich")) "auch das Kettenende"
            // Gegenprobe: endete die Kette im November, wäre C(L) = 100 und BB stünde im Oktober bei 100 statt 0.
            Expect.equal (toBeBudgetedAsReported 100000L 300000L) 100000L "ohne den Schritt über den laufenden Monat"

        testCase "beim Start rechnen beide Rücktests aus der gehaltenen Referenz, ohne YNAB aufzurufen" <| fun () ->
            let anchor, connect = referenceDb ()
            use _ = anchor
            let months = chainMonthsOf false
            Budgeting.Persistence.holdYnabReferenceOn anchor { referenceOf months with FetchedAt = june }
            for month in months do
                takeOver anchor month
            let sim = Sim(june, fun _ _ -> true)
            let fake = FakeYnab(sim)
            let none () = async { return Error Server.YnabTarget.NoTarget.TokenMissing }
            let logged = simulate (portOf connect none fake (matchingLedger months)) sim
            Expect.isEmpty fake.Calls "kein GET /months/{m}"
            Expect.equal fake.MonthsCalls 0 "kein GET /months"
            Expect.equal (count anchor "SELECT COUNT(*) FROM budget_balance_comparisons WHERE month = '2031-11-01' AND kind = 'Rücktest-Einschritt'") 4L "Ein-Schritt-Rücktest"
            Expect.equal (count anchor "SELECT COUNT(*) FROM budget_balance_comparisons WHERE month = '2031-11-01' AND kind = 'Rücktest-Kette'") 5L "Ketten-Rücktest"
            Expect.exists logged (fun l -> l.StartsWith "Ein-Schritt-Rücktest 2031-11-01") "Log-Zeile Ein-Schritt"
            Expect.exists logged (fun l -> l.StartsWith "Ketten-Rücktest 2031-11-01") "Log-Zeile Kette"

        testCase "ein Fehler beim Lesen von BBs Eingaben steht im Log, der Ein-Schritt-Rücktest bleibt" <| fun () ->
            let months = chainMonthsOf false
            let ledger = { matchingLedger months with MonthlyActivity = fun _ _ -> async { return failwith "Platte weg" } }
            let anchor, logged = runChain months months ledger ignore
            use _ = anchor
            Expect.exists logged (fun l -> l.StartsWith "Ketten-Rücktest gescheitert") "Log"
            Expect.isFalse (logged |> List.exists (fun l -> l.Contains "Platte weg")) "nur der Text, keine Ausnahme"
            Expect.isEmpty (chainCauses anchor "2031-11-01") "keine Zeilen der Kette"
            Expect.equal (count anchor oneStepRows) 4L "der Ein-Schritt-Rücktest ist gerechnet"
    ]

// ============================================
// API-Weg: getBudgetMonth und syncBudgetMonth bleiben unberührt
// ============================================

let private apiTests =
    // Geteilt: die In-Memory-DB der Anwendung (der API-Weg liest sie, der Rücktest schreibt hinein). Isolation über
    // eigene Monate (Jahr 3950) und neue Kategorie-Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "API-Weg" [
        testCase "nach dem Start halten Referenz und Vergleich auf der Datenbank der Anwendung, ein scheiterndes Speichern lässt getBudgetMonth und syncBudgetMonth unverändert" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let a = Guid.NewGuid()
            let month = "3950-03-01"
            let t0 = DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc)
            let ynab : Server.Budgeting.CommandHandlers.YnabPort =
                { FetchMonth = fun key -> async { return Ok (ynabMonth key 1000L [ category a "Bücher" 2000L 0L 2000L; inflowCategory 0L ]) }
                  SetAssigned = fun _ _ _ -> async { return Ok () }
                  WriteGoal = fun _ _ -> async { return Ok () }
                  FetchCategoryGoals = fun () -> async { return Ok [] } }
            let frame = BudgetEventsFixture.framePortOf [ month ] []
            let setting (key: string) = async { return (if key = Server.YnabTarget.WithoutYnabSettingKey then None else Some $"wert-{key}") }
            let api = Server.Api.budgetApiWith setting (fun _ _ -> ynab) (fun _ _ -> frame) (fun () -> t0) TimeZoneInfo.Utc
            let before = api.getBudgetMonth month |> run
            // Das erste Nachziehen beobachtet den Monat, ab dem zweiten ist der Stand frisch.
            api.syncBudgetMonth month |> run |> ignore
            let syncBefore = api.syncBudgetMonth month |> run
            // Der echte Rundlauf über die Live-Fassungen: ohne die Tabellen aus `initializeBudgetingSchema` scheitert
            // schon das Festhalten der Referenz.
            let port = offlinePort global.Persistence.getConnection emptyLedger
            let reference = { Months = [ consistentMonth "3950-02-01"; consistentMonth month ]; FetchedAt = t0; ChainEnd = Some month }
            Expect.equal (port.HoldReference reference |> run) (Ok ()) "Referenz festgehalten"
            let appCount (sql: string) =
                use conn = global.Persistence.getConnection ()
                count conn sql
            Expect.equal (appCount "SELECT COUNT(*) FROM ynab_reference_month WHERE month LIKE '3950-%'") 2L "zwei Monate"
            Expect.equal (appCount "SELECT COUNT(*) FROM ynab_reference_month_categories WHERE month LIKE '3950-%'") 4L "je Monat zwei Kategorien"
            let logged = ResizeArray<string>()
            backtest port (fun () -> t0) logged.Add |> run
            Expect.exists logged (fun l -> l.StartsWith $"Ein-Schritt-Rücktest {month}:") "Rücktest gerechnet"
            let inMonth = $"SELECT COUNT(*) FROM budget_balance_comparisons WHERE month = '{month}' AND kind = '{OneStepBacktestKind}'"
            Expect.equal (appCount inMonth) 2L "Vergleich festgehalten"
            // Der März ist übernommen (das Nachziehen oben), der Ketten-Rücktest vergleicht ihn ab dem Februar.
            let chainInMonth = $"SELECT COUNT(*) FROM budget_balance_comparisons WHERE month = '{month}' AND kind = '{ChainBacktestKind}'"
            Expect.isGreaterThan (appCount chainInMonth) 0L "Ketten-Rücktest festgehalten"
            let chainBefore = appCount chainInMonth
            // Das echte Speichern scheitert: ein Trigger nur für diesen Monat bricht jedes Einfügen ab. Andere Monate
            // und andere Tests berührt er nicht, am Ende fällt er wieder weg.
            let trigger = "bb_test_r6c4t_comparisons_fail"
            let onApp (sql: string) =
                use conn = global.Persistence.getConnection ()
                conn.Execute sql |> ignore
            onApp
                $"""CREATE TRIGGER {trigger} BEFORE INSERT ON budget_balance_comparisons
                    WHEN NEW.month = '{month}' BEGIN SELECT RAISE(ABORT, 'Platte voll'); END"""
            try
                logged.Clear()
                backtest port (fun () -> t0) logged.Add |> run
                Expect.exists logged (fun l -> l.StartsWith $"Ein-Schritt-Rücktest {month} gescheitert") "der Fehler steht im Log"
                Expect.equal (appCount inMonth) 2L "die Zeilen von vorher bleiben, die Transaktion fällt zurück"
                Expect.equal (appCount chainInMonth) chainBefore "auch die der Kette"
                Expect.equal (api.getBudgetMonth month |> run) before "getBudgetMonth unverändert"
                Expect.equal (api.syncBudgetMonth month |> run) syncBefore "syncBudgetMonth unverändert"
                Expect.isOk before "der Monat ist lesbar"
                // budgeting-f9m2x: auch ein Fehler im Ketten-Rücktest (BBs Eingaben nicht lesbar) lässt beide unberührt.
                logged.Clear()
                let failing = { emptyLedger with MonthlyActivity = fun _ _ -> async { return failwith "Platte weg" } }
                backtest (offlinePort global.Persistence.getConnection failing) (fun () -> t0) logged.Add |> run
                Expect.exists logged (fun l -> l.StartsWith "Ketten-Rücktest gescheitert") "der Fehler im Vergleich steht im Log"
                Expect.equal (api.getBudgetMonth month |> run) before "getBudgetMonth unverändert nach dem Fehler im Vergleich"
                Expect.equal (api.syncBudgetMonth month |> run) syncBefore "syncBudgetMonth unverändert nach dem Fehler im Vergleich"
            finally
                onApp $"DROP TRIGGER IF EXISTS {trigger}"
    ]

// budgeting-r6c4t, budgeting-f9m2x
[<Tests>]
let tests =
    testList "Budget: Kette, Ein-Schritt-Rücktest und Ketten-Rücktest" [ chainTests; compareTests; endOfMonthTests; workerTests; chainBacktestTests; apiTests ]
