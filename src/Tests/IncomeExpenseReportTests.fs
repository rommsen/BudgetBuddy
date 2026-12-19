module Tests.IncomeExpenseReportTests

// budgeting-t5ke3: der Report „Einnahmen und Ausgaben“.
//
//  * reine Domäne: Monate mit ihrer Art, Durchschnitt über die vergangenen Monate, Ausreißer an der Grenze, Summen und Netto
//    (`Server.Budgeting.Domain`);
//  * Prüfung des Zeitraums an der Grenze (`Validation.validateIncomeExpenseQuery`);
//  * Abfrage gegen In-Memory-SQLite: Einnahmen je Payee nur auf „Inflow: Ready to Assign“, Aktivität gleich
//    `getMonthlyActivityByCategory`, Kategorien und Gruppen aus BBs Kategorienliste. Die Jahre 2051 und 2052 gehören
//    nur diesen Tests.
// Alle Beträge, Namen und Ids sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence

module CL = Server.Budgeting.CategoryList

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'T>) = Async.RunSynchronously a
let private day (y: int) (m: int) (d: int) = DateTime(y, m, d)
let private month (y: int) (m: int) = DateTime(y, m, 1)
let private today (y: int) (m: int) (d: int) = DateOnly(y, m, d)

let private amounts (figures: ReportFigures) = figures.ByMonth |> List.map (fun m -> m.Amount)

// Hilfen für die Abfrage gegen das Kassenbuch (unten).

let private observed (date: DateTime) (amount: decimal) (payee: string option) (category: CategoryRef option) : EntryObservedInYnabPayload = {
    AccountId = LedgerAccountId (Guid.NewGuid())
    YnabTransactionId = $"ynab-t5ke3-{Guid.NewGuid()}"
    ImportId = None
    Date = date
    Amount = eur amount
    Payee = payee
    Memo = None
    Category = category
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private event (body: LedgerEventBody) (entryId: EntryId) : LedgerEvent =
    { EntryId = entryId; OccurredAt = DateTime(2052, 12, 1, 0, 0, 0, DateTimeKind.Utc); Actor = YnabMirror; Body = body }

let private seed (events: EntryId -> LedgerEvent list) : unit =
    appendAndApply (events (newEntryId ())) |> run

let private seedObserved (payload: EntryObservedInYnabPayload) : unit =
    seed (fun e -> [ event (EntryObservedInYnab payload) e ])

let private initialize () =
    Persistence.initializeDatabase ()
    Ledger.Persistence.initializeLedgerSchema ()

let private listedGroup (id: Guid) (name: string) (position: int) : CL.ListedGroup =
    { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }

let private listed (groupId: Guid option) (id: Guid) (name: string) (kind: CL.CategoryKind) (position: int) : CL.ListedCategory =
    { Id = YnabCategoryId id; GroupId = groupId; Name = name; Kind = kind; Position = position; HiddenInYnab = false; DeletedInYnab = false }

/// Die Quellen des Reports mit fester Kategorienliste und Reihenfolge, das Kassenbuch echt.
let private portOf (list: CL.CategoryList) (layout: CategoryLayout) : Server.Budgeting.QueryHandlers.IncomeExpensePort =
    { LoadCategoryList = fun () -> async { return Ok list }
      LoadCategoryLayout = fun () -> async { return Ok layout }
      MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory
      PayeeShares = Ledger.QueryHandlers.getPayeeSharesByMonth
      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth
      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }

// ============================================
// Domäne
// ============================================

/// Drei Monate Januar bis März 2051, der März läuft.
let private q1Running = reportMonths (month 2051 1) (month 2051 3) (today 2051 3 15)

[<Tests>]
let domainTests =
    testList "Report Einnahmen und Ausgaben: Domäne" [
        testCase "jeder Monat des Zeitraums steht drin, nur der Monat des heutigen Tags läuft" <| fun () ->
            Expect.equal
                q1Running
                [ { Month = "2051-01-01"; Kind = PastMonth }
                  { Month = "2051-02-01"; Kind = PastMonth }
                  { Month = "2051-03-01"; Kind = CurrentMonth } ]
                "März läuft"

        testCase "Durchschnitt über die vollen Monate, ein Monat ohne Buchung zählt mit 0, der laufende nicht" <| fun () ->
            let f = reportFigures q1Running [ 90m; 0m; 500m ]
            Expect.equal f.Average (Some (eur 45m)) "(90 + 0) / 2, März zählt nicht"
            Expect.equal f.Total (eur 590m) "die Summe schließt den laufenden Monat ein"

        testCase "Zeitraum ganz in der Vergangenheit: alle Monate sind voll" <| fun () ->
            let months = reportMonths (month 2051 1) (month 2051 3) (today 2051 6 1)
            let f = reportFigures months [ 10m; 0m; 20m ]
            Expect.equal f.Average (Some (eur 10m)) "(10 + 0 + 20) / 3"
            Expect.isTrue (months |> List.forall (fun m -> m.Kind = PastMonth)) "alle vergangen"

        testCase "Zeitraum nur aus dem laufenden Monat: kein Durchschnitt, kein Ausreißer, null volle Monate" <| fun () ->
            let months = reportMonths (month 2051 3) (month 2051 3) (today 2051 3 2)
            let report =
                incomeExpenseReport
                    { Months = months
                      FirstBooking = None
                      Income = [ Some "Arbeitgeber", month 2051 3, eur 1000m ]
                      Groups = [ "Alltag", [ Guid.NewGuid(), "Lebensmittel" ] ]
                      Activity = Map.empty
                      Uncategorized = [ month 2051 3, eur -500m ] }
            Expect.equal report.FullMonths 0 "kein voller Monat"
            Expect.isNone report.IncomeSum.Average "kein Durchschnitt"
            Expect.equal report.Uncategorized.Value.Outliers [] "kein Ausreißer"
            Expect.equal report.Net.Total (eur 500m) "Netto 1000 - 500"

        testCase "Durchschnitt auf Cent gerundet" <| fun () ->
            let months = reportMonths (month 2051 1) (month 2051 3) (today 2051 6 1)
            Expect.equal (reportFigures months [ 100m; 0m; 0m ]).Average (Some (eur 33.33m)) "100 / 3"

        testCase "Ausreißer: 1,5-fach und 50 € darüber ist einer, 1 Cent weniger nicht" <| fun () ->
            // Durchschnitt 100: die Grenze ist 150 (1,5-fach und 50 darüber fallen zusammen).
            Expect.isTrue (isOutlier 100m 150m) "genau an der Grenze"
            Expect.isFalse (isOutlier 100m 149.99m) "1 Cent darunter"
            // Durchschnitt 40: 1,5-fach wäre 60, 50 € darüber verlangt 90.
            Expect.isTrue (isOutlier 40m 90m) "50 € darüber"
            Expect.isFalse (isOutlier 40m 89.99m) "1 Cent unter 50 € darüber"
            // Durchschnitt 200: 50 € darüber wäre 250, das 1,5-Fache verlangt 300.
            Expect.isTrue (isOutlier 200m 300m) "1,5-fach"
            Expect.isFalse (isOutlier 200m 299.99m) "1 Cent unter dem 1,5-Fachen"

        testCase "Durchschnitt 0 ergibt keinen Ausreißer" <| fun () ->
            Expect.isFalse (isOutlier 0m 1000m) "Durchschnitt 0"
            Expect.isFalse (isOutlier -10m 1000m) "Durchschnitt unter 0"

        testCase "Ausreißer nur in vollen Monaten, der laufende Monat nie" <| fun () ->
            // Januar bis April, April läuft: Durchschnitt (100 + 100 + 250) / 3 = 150, Grenze 225.
            let months = reportMonths (month 2051 1) (month 2051 4) (today 2051 4 10)
            let f = reportFigures months [ 100m; 100m; 250m; 900m ]
            Expect.equal (outlierMonths months f) [ "2051-03-01" ] "März ja, der laufende April nicht"

        // Regressionstest (Review zu budgeting-t5ke3): künftige Monate zählten als volle Monate, gingen mit 0 in den
        // Durchschnitt und in `FullMonths` ein, drückten den Durchschnitt und machten aus einem normalen Monat einen
        // Ausreißer.
        testCase "Zeitraum reicht über den laufenden Monat hinaus: nur vergangene Monate sind voll" <| fun () ->
            // Januar bis April, Februar läuft, März und April liegen in der Zukunft (im April schon eine Buchung).
            let months = reportMonths (month 2051 1) (month 2051 4) (today 2051 2 15)
            let food = Guid.NewGuid()
            let report =
                incomeExpenseReport
                    { Months = months
                      FirstBooking = None
                      Income = []
                      Groups = [ "Alltag", [ food, "Lebensmittel" ] ]
                      Activity = Map.ofList [ food, [ month 2051 1, eur -300m; month 2051 2, eur -50m; month 2051 4, eur -20m ] ]
                      Uncategorized = [] }
            let row = report.Expenses.Head.Categories.Head
            Expect.equal report.FullMonths 1 "nur der Januar ist voll"
            Expect.equal row.Figures.Average (Some (eur 300m)) "Durchschnitt nur über den Januar"
            Expect.equal row.Outliers [] "der Januar ist kein Ausreißer gegen sich selbst"
            Expect.equal row.Figures.Total (eur 370m) "die Summe schließt laufenden und künftigen Monat ein"
            Expect.equal (amounts row.Figures) [ 300m; 50m; 0m; 20m ] "künftige Monate stehen mit ihren Beträgen in der Zeile"

        testCase "eine Kategoriezeile trägt den vollen Monat mit Ausreißer, nicht den großen laufenden Monat" <| fun () ->
            // Januar bis April, April läuft: Durchschnitt (100 + 100 + 250) / 3 = 150, Grenze 225.
            let months = reportMonths (month 2051 1) (month 2051 4) (today 2051 4 10)
            let fuel = Guid.NewGuid()
            let report =
                incomeExpenseReport
                    { Months = months
                      FirstBooking = None
                      Income = []
                      Groups = [ "Alltag", [ fuel, "Tanken" ] ]
                      Activity =
                        Map.ofList
                            [ fuel, [ month 2051 1, eur -100m; month 2051 2, eur -100m; month 2051 3, eur -250m; month 2051 4, eur -900m ] ]
                      Uncategorized = [] }
            Expect.equal report.Expenses.Head.Categories.Head.Outliers [ "2051-03-01" ] "März ja, der laufende April nicht"

        testCase "Einnahmen je Payee, größte Summe zuerst; ohne Payee in einer Zeile" <| fun () ->
            let report =
                incomeExpenseReport
                    { Months = q1Running
                      FirstBooking = None
                      Income =
                        [ Some "Arbeitgeber", month 2051 1, eur 2000m
                          Some "Arbeitgeber", month 2051 2, eur 2000m
                          Some "Kindergeld", month 2051 1, eur 250m
                          None, month 2051 2, eur 5m
                          Some "  ", month 2051 3, eur 7m
                          Some "Arbeitgeber", month 2051 3, eur -100m ]
                      Groups = []
                      Activity = Map.empty
                      Uncategorized = [] }
            Expect.equal
                (report.Income |> List.map (fun r -> r.Payee, amounts r.Figures))
                [ Some "Arbeitgeber", [ 2000m; 2000m; -100m ]
                  Some "Kindergeld", [ 250m; 0m; 0m ]
                  None, [ 0m; 5m; 7m ] ]
                "nach Summe, leerer Payee zählt als ohne Payee"
            Expect.equal (amounts report.IncomeSum) [ 2250m; 2005m; -93m ] "Summe je Monat"

        testCase "Ausgaben positiv, Erstattung im Minus, Kategorien ohne Beträge und leere Gruppen fehlen" <| fun () ->
            let food, fuel, unused, refund, emptyGroupCat = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let report =
                incomeExpenseReport
                    { Months = q1Running
                      FirstBooking = None
                      Income = [ Some "Arbeitgeber", month 2051 1, eur 1000m ]
                      Groups =
                        [ "Alltag", [ food, "Lebensmittel"; unused, "Ungenutzt"; fuel, "Tanken" ]
                          "Leer", [ emptyGroupCat, "Nichts" ]
                          "Sonstiges", [ refund, "Erstattet" ] ]
                      Activity =
                        Map.ofList
                            [ food, [ month 2051 1, eur -300m; month 2051 3, eur -40m ]
                              fuel, [ month 2051 2, eur -60m ]
                              // Ausgabe und Erstattung heben sich auf: keine Beträge, die Kategorie fehlt.
                              unused, [ month 2051 1, eur 0m ]
                              refund, [ month 2051 2, eur 25m ] ]
                      Uncategorized = [ month 2051 1, eur 0m ] }
            Expect.equal
                (report.Expenses |> List.map (fun g -> g.Name, g.Categories |> List.map (fun c -> c.Name, amounts c.Figures)))
                [ "Alltag", [ "Lebensmittel", [ 300m; 0m; 40m ]; "Tanken", [ 0m; 60m; 0m ] ]
                  "Sonstiges", [ "Erstattet", [ 0m; -25m; 0m ] ] ]
                "Vorzeichen umgekehrt, Folge der Eingabe"
            Expect.equal (amounts report.Expenses.Head.Sum) [ 300m; 60m; 40m ] "Summe der Gruppe"
            Expect.isNone report.Uncategorized "ohne Beträge keine Zeile „Ohne Kategorie“"
            Expect.equal (amounts report.ExpenseSum) [ 300m; 35m; 40m ] "Summe der Ausgaben"
            Expect.equal (amounts report.Net) [ 700m; -35m; -40m ] "Netto Einnahmen minus Ausgaben"
            Expect.equal report.Net.Average (Some (eur 332.5m)) "Netto-Durchschnitt über Januar und Februar"
            Expect.equal report.FullMonths 2 "zwei volle Monate"

        testCase "eine Kategorie ohne bekannte Gruppe steht in „Ohne Gruppe“ am Ende, eine interne nicht" <| fun () ->
            let groupId, food, loose, intern = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let list : CL.CategoryList =
                { Groups = [ { Group = listedGroup groupId "Alltag" 0; Categories = [ listed (Some groupId) food "Lebensmittel" CL.Normal 0 ] } ]
                  Ungrouped = [ listed None loose "Lose" CL.Normal 0; listed None intern "Intern" CL.OtherInternal 1 ] }
            Expect.equal
                (Server.Budgeting.QueryHandlers.reportGroupsOf emptyCategoryLayout list)
                [ "Alltag", [ food, "Lebensmittel" ]; "Ohne Gruppe", [ loose, "Lose" ] ]
                "„Ohne Gruppe“ als letzte Gruppe, nur mit der normalen Kategorie"

        testCase "Unkategorisiertes steht als „Ohne Kategorie“ und zählt in die Ausgaben" <| fun () ->
            let report =
                incomeExpenseReport
                    { Months = q1Running
                      FirstBooking = None
                      Income = []
                      Groups = []
                      Activity = Map.empty
                      Uncategorized = [ month 2051 2, eur -12m ] }
            let row = report.Uncategorized.Value
            Expect.equal (row.CategoryId, row.Name, amounts row.Figures) (None, "Ohne Kategorie", [ 0m; 12m; 0m ]) "Zeile"
            Expect.equal (amounts report.ExpenseSum) [ 0m; 12m; 0m ] "in der Summe der Ausgaben"
    ]

// ============================================
// Grenze
// ============================================

[<Tests>]
let validationTests =
    testList "Report Einnahmen und Ausgaben: Prüfung des Zeitraums" [
        testCase "ein gültiger Zeitraum wird zu zwei Monatsersten" <| fun () ->
            Expect.equal
                (Server.Validation.validateIncomeExpenseQuery { FirstMonth = "2051-01-01"; LastMonth = "2051-01-01" })
                (Ok (month 2051 1, month 2051 1))
                "ein Monat"

        testCase "erster Monat nach dem letzten wird abgelehnt" <| fun () ->
            match Server.Validation.validateIncomeExpenseQuery { FirstMonth = "2051-03-01"; LastMonth = "2051-02-01" } with
            | Error [ message ] -> Expect.stringContains message "liegt nach dem letzten" "Grund"
            | other -> failtestf "erwartet eine Ablehnung, war %A" other

        testCase "120 Monate gehen, 121 werden abgelehnt" <| fun () ->
            Expect.isOk (Server.Validation.validateIncomeExpenseQuery { FirstMonth = "2041-01-01"; LastMonth = "2050-12-01" }) "120 Monate"
            match Server.Validation.validateIncomeExpenseQuery { FirstMonth = "2041-01-01"; LastMonth = "2051-01-01" } with
            | Error [ message ] -> Expect.stringContains message "121 Monate, höchstens 120" "Grund"
            | other -> failtestf "erwartet eine Ablehnung, war %A" other

        testCase "kein Monatserster wird abgelehnt, beide Fehler zugleich" <| fun () ->
            match Server.Validation.validateIncomeExpenseQuery { FirstMonth = "2051-01-15"; LastMonth = "kein-monat" } with
            | Error errors ->
                Expect.equal errors.Length 2 "beide Monate gemeldet"
                Expect.stringContains errors.[0] "'2051-01-15'" "erster Monat"
                Expect.stringContains errors.[1] "'kein-monat'" "letzter Monat"
            | Ok _ -> failtest "erwartet eine Ablehnung"
    ]

// ============================================
// Abfrage gegen das Kassenbuch
// ============================================

[<Tests>]
let queryTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`). Isolation über eigene Kategorie-Ids und die Jahre 2051 und
    // 2052 (das Unkategorisierte zählt über alle Buchungen).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Report Einnahmen und Ausgaben: Abfrage (SQLite)" [
        testCase "liefert Einnahmen je Payee, Ausgaben je Gruppe in BBs Reihenfolge und „Ohne Kategorie“, ohne YNAB" <| fun () ->
            initialize ()
            let inflowId, uncatId = Guid.NewGuid(), Guid.NewGuid()
            let everyday, savings, internalGroup = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let food, fuel, hidden, deactivated, silent, otherInternal =
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let cat (id: Guid) (name: string) = Some { CategoryId = YnabCategoryId id; CategoryName = name }
            let list : CL.CategoryList =
                { Groups =
                    [ { Group = listedGroup internalGroup "Internal Master Category" 0
                        Categories =
                          [ listed (Some internalGroup) inflowId InflowCategoryName CL.ReadyToAssign 0
                            listed (Some internalGroup) uncatId UncategorizedCategoryName CL.Uncategorized 1
                            listed (Some internalGroup) otherInternal "Intern" CL.OtherInternal 2 ] }
                      { Group = listedGroup everyday "Alltag" 1
                        Categories =
                          [ listed (Some everyday) food "Lebensmittel" CL.Normal 0
                            listed (Some everyday) fuel "Tanken" CL.Normal 1
                            { listed (Some everyday) hidden "Ausgeblendet" CL.Normal 2 with HiddenInYnab = true }
                            listed (Some everyday) silent "Ohne Buchung" CL.Normal 3 ] }
                      { Group = listedGroup savings "Sparen" 2
                        Categories = [ listed (Some savings) deactivated "Deaktiviert" CL.Normal 0 ] } ]
                  Ungrouped = [] }
            // BBs Reihenfolge in „Alltag“: Tanken vor Lebensmittel. „Deaktiviert“ ist in BB deaktiviert.
            let layout =
                { emptyCategoryLayout with
                    Deactivated = Set.ofList [ deactivated ]
                    Orders = Map.ofList [ everyday, [ fuel; food ] ] }

            // Einnahmen: Arbeitgeber im Januar und Februar, ein Zufluss ohne Payee, ein Split mit Inflow-Anteil.
            seedObserved (observed (day 2051 1 28) 3000m (Some "Arbeitgeber T5ke3") (cat inflowId InflowCategoryName))
            seedObserved (observed (day 2051 2 27) 3100m (Some "Arbeitgeber T5ke3") (cat inflowId InflowCategoryName))
            seedObserved (observed (day 2051 2 3) 40m None (cat inflowId InflowCategoryName))
            // Monatsgrenze: der letzte Tag des letzten Monats gehört dazu, der Erste des Folgemonats nicht.
            seedObserved (observed (day 2051 3 31) 50m (Some "Arbeitgeber T5ke3") (cat inflowId InflowCategoryName))
            seedObserved (observed (day 2051 4 1) 777m (Some "Arbeitgeber T5ke3") (cat inflowId InflowCategoryName))
            seedObserved
                { observed (day 2051 1 10) 150m (Some "Kasse T5ke3") (cat food "Split") with
                    Splits =
                        [ { Target = ToCategory (YnabCategoryId inflowId, InflowCategoryName); Amount = eur 200m; Memo = None }
                          { Target = ToCategory (YnabCategoryId food, "Lebensmittel"); Amount = eur -30m; Memo = None }
                          // Ein Übertrag in einer Split-Zeile zählt weder als Einnahme noch als Ausgabe.
                          { Target = ToTransfer (YnabAccountId (Guid.NewGuid()), "Bargeld"); Amount = eur -20m; Memo = None } ] }
            // Eine in YNAB gelöschte Einnahme zählt nicht.
            seed (fun e ->
                [ event (EntryObservedInYnab (observed (day 2051 2 15) 999m (Some "Gelöscht T5ke3") (cat inflowId InflowCategoryName))) e
                  event EntryDeletionObservedInYnab e ])
            // Ein Übertrag zwischen Budget-Konten ohne Kategorie ist keine Einnahme und nichts Unkategorisiertes.
            seedObserved
                { observed (day 2051 2 20) 500m (Some "Übertrag T5ke3") None with
                    TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid()))
                    TransferYnabTransactionId = Some "gegenbuchung-t5ke3" }

            // Ausgaben.
            seedObserved (observed (day 2051 1 5) -100m (Some "Markt T5ke3") (cat food "Lebensmittel"))
            seedObserved (observed (day 2051 2 5) -80m (Some "Markt T5ke3") (cat food "Lebensmittel"))
            seedObserved (observed (day 2051 2 6) 10m (Some "Markt T5ke3") (cat food "Lebensmittel"))
            seedObserved (observed (day 2051 3 2) -55m (Some "Tankstelle T5ke3") (cat fuel "Tanken"))
            seedObserved (observed (day 2051 1 9) -12m (Some "Versteckt T5ke3") (cat hidden "Ausgeblendet"))
            seedObserved (observed (day 2051 2 9) -70m (Some "Bank T5ke3") (cat deactivated "Deaktiviert"))
            seedObserved (observed (day 2051 3 9) -5m (Some "Intern T5ke3") (cat otherInternal "Intern"))
            seedObserved (observed (day 2051 2 11) -9m (Some "Unklar T5ke3") None)
            // Außerhalb des Zeitraums.
            seedObserved (observed (day 2052 4 1) -1000m (Some "Später T5ke3") (cat food "Lebensmittel"))

            let report =
                // Die erste Buchung überhaupt liegt vor dem Zeitraum: sie ist der Beginn von „Alles“ (budgeting-jjy6p).
                let port = { portOf list layout with FirstEntryDate = fun () -> async { return Some (day 2050 7 14) } }
                Server.Budgeting.QueryHandlers.incomeExpenseReportWith port (today 2051 3 20) (month 2051 1) (month 2051 3)
                |> run
                |> Result.defaultWith failwith

            Expect.equal (report.Months |> List.map (fun m -> m.Kind)) [ PastMonth; PastMonth; CurrentMonth ] "März läuft"
            Expect.equal
                (report.Income |> List.map (fun r -> r.Payee, amounts r.Figures))
                [ Some "Arbeitgeber T5ke3", [ 3000m; 3100m; 50m ]
                  Some "Kasse T5ke3", [ 200m; 0m; 0m ]
                  None, [ 0m; 40m; 0m ] ]
                "nur Inflow, Split-Anteil, ohne Payee in einer Zeile, ohne Überträge und gelöschte, bis zum letzten Tag des Zeitraums"
            Expect.equal
                (report.Expenses |> List.map (fun g -> g.Name, g.Categories |> List.map (fun c -> c.Name, amounts c.Figures)))
                [ "Alltag", [ "Tanken", [ 0m; 0m; 55m ]; "Lebensmittel", [ 130m; 70m; 0m ]; "Ausgeblendet", [ 12m; 0m; 0m ] ]
                  "Sparen", [ "Deaktiviert", [ 0m; 70m; 0m ] ] ]
                "BBs Reihenfolge, ausgeblendete und deaktivierte mit Aktivität, ohne interne und ohne Kategorie ohne Buchung"
            Expect.equal
                (report.Uncategorized |> Option.map (fun r -> r.Name, amounts r.Figures))
                (Some ("Ohne Kategorie", [ 0m; 9m; 0m ]))
                "Unkategorisiertes"
            Expect.equal (amounts report.ExpenseSum) [ 142m; 149m; 55m ] "Summe der Ausgaben mit „Ohne Kategorie“"
            Expect.equal (amounts report.Net) [ 3058m; 2991m; -5m ] "Netto"
            Expect.equal report.FullMonths 2 "Januar und Februar"
            Expect.equal report.FirstBookingMonth (Some "2050-07-01") "Monat der ersten Buchung aus dem Port, unabhängig vom Zeitraum"

        testCase "die Ausgaben einer Kategorie gleichen der Aktivität auf der Budget-Seite mit umgekehrtem Vorzeichen" <| fun () ->
            initialize ()
            let inflowId, groupId = Guid.NewGuid(), Guid.NewGuid()
            let a, b = Guid.NewGuid(), Guid.NewGuid()
            let cat (id: Guid) = Some { CategoryId = YnabCategoryId id; CategoryName = "K" }
            seedObserved (observed (day 2052 5 3) -17.5m (Some "P") (cat a))
            seedObserved (observed (day 2052 5 20) 4m (Some "P") (cat a))
            seedObserved
                { observed (day 2052 6 7) -100m (Some "P") (cat b) with
                    Splits =
                        [ { Target = ToCategory (YnabCategoryId a, "A"); Amount = eur -60m; Memo = None }
                          { Target = ToCategory (YnabCategoryId b, "B"); Amount = eur -40m; Memo = None } ] }
            let list : CL.CategoryList =
                { Groups =
                    [ { Group = listedGroup groupId "G" 0
                        Categories =
                          [ listed (Some groupId) inflowId InflowCategoryName CL.ReadyToAssign 0
                            listed (Some groupId) a "A" CL.Normal 1
                            listed (Some groupId) b "B" CL.Normal 2 ] } ]
                  Ungrouped = [] }
            let firstDays = [ month 2052 5; month 2052 6 ]
            let report =
                Server.Budgeting.QueryHandlers.incomeExpenseReportWith (portOf list emptyCategoryLayout) (today 2052 7 1) (month 2052 5) (month 2052 6)
                |> run
                |> Result.defaultWith failwith
            let activity = Ledger.QueryHandlers.getMonthlyActivityByCategory [ a; b ] firstDays |> run
            for id in [ a; b ] do
                let row = report.Expenses.Head.Categories |> List.find (fun c -> c.CategoryId = Some id)
                let expected =
                    firstDays
                    |> List.map (fun m ->
                        activity.[id] |> List.filter (fun (d, _) -> d = m) |> List.sumBy (fun (_, money) -> -money.Amount))
                Expect.equal (amounts row.Figures) expected $"Kategorie {id}"

        testCase "ist die erste Buchung nicht lesbar, kommt der Report trotzdem, ohne erste Buchung" <| fun () ->
            // Review zu budgeting-jjy6p: scheiterte `FirstEntryDate`, scheiterte der ganze Report. Die erste Buchung ist
            // nur der Beginn von „Alles“, wie die Reihenfolge ein Best-Effort-Teil.
            initialize ()
            let inflowId, groupId, food = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            seedObserved (observed (day 2053 2 3) -21m (Some "P") (Some { CategoryId = YnabCategoryId food; CategoryName = "L" }))
            let list : CL.CategoryList =
                { Groups =
                    [ { Group = listedGroup groupId "G" 0
                        Categories =
                          [ listed (Some groupId) inflowId InflowCategoryName CL.ReadyToAssign 0
                            listed (Some groupId) food "L" CL.Normal 1 ] } ]
                  Ungrouped = [] }
            let reportWith (firstEntry: unit -> Async<DateTime option>) =
                Server.Budgeting.QueryHandlers.incomeExpenseReportWith
                    { portOf list emptyCategoryLayout with FirstEntryDate = firstEntry }
                    (today 2053 3 15)
                    (month 2053 2)
                    (month 2053 3)
                |> run
            let failing = reportWith (fun () -> async { return failwith "Kassenbuch gesperrt" })
            let unknown = reportWith (fun () -> async { return None })
            Expect.isOk failing "der Report kommt"
            Expect.equal failing unknown "wie ohne erste Buchung"
            Expect.equal (failing |> Result.map (fun r -> r.Expenses.Head.Categories.Head.Figures.Total.Amount)) (Ok 21m) "mit den Ausgaben"

        testCase "ohne „Inflow: Ready to Assign“ in BBs Kategorienliste ein Fehler statt leerer Einnahmen" <| fun () ->
            initialize ()
            let result =
                Server.Budgeting.QueryHandlers.incomeExpenseReportWith
                    (portOf { Groups = []; Ungrouped = [] } emptyCategoryLayout)
                    (today 2052 7 1)
                    (month 2052 5)
                    (month 2052 6)
                |> run
            Expect.equal result (Error Server.Budgeting.QueryHandlers.InflowCategoryMissingText) "Meldung"

        testCase "der Endpoint nimmt als laufenden Monat den des Berliner Kalendertags" <| fun () ->
            // Belegt den Anschluss der Uhr in `budgetApiWith` (`today ()`, Berliner Tag): mit dem UTC-Tag liefe um
            // 23:30 UTC am 31.03. noch der März. Liest über `liveIncomeExpensePort` die geteilte Datenbank, deshalb eine
            // eigene Inflow-Kategorie in einer ausgeblendeten, gelöschten Gruppe, die kein Picker anbietet.
            initialize ()
            let groupId, inflowId = Guid.NewGuid(), Guid.NewGuid()
            do
                use conn = Persistence.getConnection ()
                CL.createSchemaOn conn
                CL.upsertOn
                    conn
                    ([ { listedGroup groupId "Internal Master Category T5ke3" 999 with HiddenInYnab = true; DeletedInYnab = true } ],
                     [ { listed (Some groupId) inflowId InflowCategoryName CL.ReadyToAssign 0 with HiddenInYnab = true; DeletedInYnab = true } ])
            let api =
                Server.Api.budgetApiWith
                    (fun _ -> async { return None })
                    (fun _ _ -> failwith "kein YNAB")
                    (fun _ _ -> failwith "kein YNAB")
                    (fun () -> DateTime(2051, 3, 31, 23, 30, 0, DateTimeKind.Utc))
                    (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            match api.getIncomeExpenseReport { FirstMonth = "2051-03-01"; LastMonth = "2051-04-01" } |> run with
            | Ok report ->
                Expect.equal (report.Months |> List.map (fun m -> m.Month, m.Kind)) [ "2051-03-01", PastMonth; "2051-04-01", CurrentMonth ] "April läuft"
            | Error message -> failtest $"Report erwartet, war: {message}"
    ]
