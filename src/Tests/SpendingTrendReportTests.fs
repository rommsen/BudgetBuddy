module Tests.SpendingTrendReportTests

// budgeting-cjv3s: der Report „Ausgabenentwicklung“.
//
//  * reine Domäne: Vergleichszeitraum, Ursache mit ihren Grenzen, Zerlegung, Zeilen und Summen (`Server.Budgeting.Domain`);
//  * Prüfung des Zeitraums an der Grenze (`Validation.validateSpendingTrendQuery`);
//  * Abfrage gegen In-Memory-SQLite: dieselben Beträge wie der Report „Einnahmen und Ausgaben“. Die Jahre 2081 und 2082
//    gehören nur diesen Tests.
// Alle Beträge, Namen und Ids sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain
open Server.Budgeting.QueryHandlers
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence

module CL = Server.Budgeting.CategoryList

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'T>) = Async.RunSynchronously a
let private day (y: int) (m: int) (d: int) = DateTime(y, m, d)
let private month (y: int) (m: int) = DateTime(y, m, 1)

/// Ein Anteil mit dem Vorzeichen des Kassenbuchs: Ausgabe negativ, Erstattung positiv.
let private share (date: DateTime) (amount: decimal) : CategoryEntryShare =
    { EntryId = newEntryId (); Day = date; Payee = None; Amount = eur amount }

let private nowDay, private beforeDay = day 2082 3 5, day 2081 3 5

/// Die Ursache aus Beträgen davor und jetzt.
let private causeOf (before: decimal list) (now: decimal list) : SpendingCause =
    spendingCause (before |> List.map (share beforeDay)) (now |> List.map (share nowDay))

let private times (count: int) (amount: decimal) = List.replicate count amount

// Hilfen für die Abfrage gegen das Kassenbuch (unten).

let private observed (accountId: LedgerAccountId) (date: DateTime) (amount: decimal) (category: Guid option) : EntryObservedInYnabPayload = {
    AccountId = accountId
    YnabTransactionId = $"ynab-cjv3s-{Guid.NewGuid()}"
    ImportId = None
    Date = date
    Amount = eur amount
    Payee = Some "Markt Cjv3s"
    Memo = None
    Category = category |> Option.map (fun id -> { CategoryId = YnabCategoryId id; CategoryName = "K" })
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private seedWith (extra: LedgerEventBody list) (payload: EntryObservedInYnabPayload) : EntryId =
    let id = newEntryId ()
    EntryObservedInYnab payload :: extra
    |> List.map (fun body ->
        { EntryId = id; OccurredAt = DateTime(2082, 12, 1, 0, 0, 0, DateTimeKind.Utc); Actor = YnabMirror; Body = body })
    |> appendAndApply
    |> run
    id

let private seed (payload: EntryObservedInYnabPayload) : unit = seedWith [] payload |> ignore

let private initialize () =
    Persistence.initializeDatabase ()
    Ledger.Persistence.initializeLedgerSchema ()

let private account (axis: BudgetAxis) : LedgerAccount =
    { Id = LedgerAccountId (Guid.NewGuid()); Name = "Konto Cjv3s"; Kind = BankAccount; BudgetAxis = axis; Link = BbOwned; Closed = false }

let private categoryList (inflowId: Guid) (categories: (Guid * string) list) : CL.CategoryList =
    let groupId = Guid.NewGuid()
    let listed (id: Guid) (name: string) (kind: CL.CategoryKind) (position: int) : CL.ListedCategory =
        { Id = YnabCategoryId id; GroupId = Some groupId; Name = name; Kind = kind; Position = position; HiddenInYnab = false; DeletedInYnab = false }
    { Groups =
        [ { Group = { Id = groupId; Name = "Alltag"; Position = 0; HiddenInYnab = false; DeletedInYnab = false }
            Categories =
              listed inflowId InflowCategoryName CL.ReadyToAssign 0
              :: (categories |> List.mapi (fun i (id, name) -> listed id name CL.Normal (i + 1))) } ]
      Ungrouped = [] }

/// Die Quellen des Reports mit fester Kategorienliste, das Kassenbuch echt.
let private portOf (list: CL.CategoryList) : SpendingTrendPort =
    { liveSpendingTrendPort with LoadCategoryList = fun () -> async { return Ok list } }

// ============================================
// Vergleichszeitraum
// ============================================

[<Tests>]
let comparisonTests =
    testList "Report Ausgabenentwicklung: Vergleichszeitraum" [
        for label, period, expected in
            [ "1 Monat: ein Jahr zurück", (month 2026 11, month 2026 11), (month 2025 11, month 2025 11)
              "12 Monate: ein Jahr zurück, die Zeiträume grenzen aneinander", (month 2025 12, month 2026 11), (month 2024 12, month 2025 11)
              "13 Monate: zwei Jahre zurück", (month 2025 11, month 2026 11), (month 2023 11, month 2024 11)
              "24 Monate: zwei Jahre zurück", (month 2024 12, month 2026 11), (month 2022 12, month 2024 11)
              "25 Monate: drei Jahre zurück", (month 2024 11, month 2026 11), (month 2021 11, month 2023 11)
              "über den Jahreswechsel dieselben Kalendermonate", (month 2025 11, month 2026 2), (month 2024 11, month 2025 2) ] do
            testCase label <| fun () -> Expect.equal (period ||> comparisonPeriod) expected "Vergleichszeitraum"
    ]

// ============================================
// Ursache
// ============================================

let private breakdownOf (cause: SpendingCause) : SpendingBreakdown =
    match cause with
    | BrokenDown parts -> parts
    | other -> failtestf "Zerlegung erwartet, war %A" other

[<Tests>]
let causeTests =
    testList "Report Ausgabenentwicklung: Ursache" [
        testCase "ohne Buchung davor neu, ohne Buchung jetzt weggefallen, auch wenn eine Buchung alles ausmacht" <| fun () ->
            Expect.equal (causeOf [] [ -100m ]) NewCategory "neu"
            Expect.equal (causeOf [ -100m ] []) EndedCategory "weggefallen"

        testCase "eine Erstattung davor ist eine Buchung: die Kategorie ist nicht neu" <| fun () ->
            Expect.equal (causeOf [ 5m ] [ -10m; -10m; -10m; -10m ]) TooFewBookings "keine Ausgabe davor, aber eine Buchung"

        testCase "eine Buchung mit genau der Hälfte der Differenz ist die Ursache, 1 Cent darunter nicht" <| fun () ->
            // D = 100: 50 gegen 49,99.
            match causeOf [ -10m ] [ -50m; -30m; -30m ] with
            | MainlyOneBooking booking -> Expect.equal booking.Amount (eur 50m) "die größte Ausgabe, positiv"
            | other -> failtestf "eine Buchung erwartet, war %A" other
            Expect.equal (causeOf [ -10m ] [ -49.99m; -30.01m; -30m ]) TooFewBookings "1 Cent unter der Hälfte"

        testCase "eine Ausgabe von genau der Hälfte im anderen Zeitraum hebt die eine Buchung auf, 1 Cent darunter nicht" <| fun () ->
            Expect.equal (causeOf [ -50m ] [ -100m ]) TooFewBookings "50 von 100"
            match causeOf [ -49.99m ] [ -100m ] with
            | MainlyOneBooking booking -> Expect.equal booking.Amount (eur 100m) "49,99 von 100"
            | other -> failtestf "eine Buchung erwartet, war %A" other

        testCase "ein Jahresbeitrag in beiden Zeiträumen ist nicht die eine Buchung" <| fun () ->
            Expect.equal (causeOf [ -612m ] [ -688m ]) TooFewBookings "der Beitrag stand auch davor"

        testCase "eine Abnahme durch einen großen Kauf davor nennt diesen Kauf mit Tag, Payee und Id" <| fun () ->
            let large = { share (day 2081 4 17) -1290m with Payee = Some " Werkstatt Erfunden " }
            let cause = spendingCause [ share beforeDay -60m; large ] [ share nowDay -80m ]
            let (EntryId id) = large.EntryId
            Expect.equal
                cause
                (MainlyOneBooking { EntryId = id; Date = day 2081 4 17; Payee = Some "Werkstatt Erfunden"; Amount = eur 1290m })
                "der Kauf im Vergleichszeitraum"

        testCase "auch bei einer Abnahme trägt die eine Buchung mindestens die Hälfte" <| fun () ->
            // D = −110, die größte Ausgabe davor sind 30.
            Expect.equal (causeOf (times 4 -30m) [ -10m ]) TooFewBookings "30 von 110"

        testCase "bei gleich großen Buchungen nennt die Ursache die neueste" <| fun () ->
            match spendingCause [ share beforeDay -5m ] [ share (day 2082 3 9) -100m; share (day 2082 3 1) -100m ] with
            | MainlyOneBooking booking -> Expect.equal booking.Date (day 2082 3 9) "die spätere"
            | other -> failtestf "eine Buchung erwartet, war %A" other

        testCase "ohne Payee an der großen Buchung fehlt er in der Ursache" <| fun () ->
            match spendingCause [ share beforeDay -5m ] [ { share nowDay -300m with Payee = Some "  " } ] with
            | MainlyOneBooking booking -> Expect.isNone booking.Payee "leer zählt als fehlend"
            | other -> failtestf "eine Buchung erwartet, war %A" other

        testCase "die eine Buchung gewinnt vor der Zerlegung, auch bei vielen Ausgaben" <| fun () ->
            match causeOf (times 8 -10m) (-500m :: times 8 -10m) with
            | MainlyOneBooking booking -> Expect.equal booking.Amount (eur 500m) "großer Kauf"
            | other -> failtestf "eine Buchung erwartet, war %A" other

        testCase "mit 5 Ausgaben in einem Zeitraum keine Ursache, mit 6 in beiden eine Zerlegung" <| fun () ->
            Expect.equal (causeOf (times 5 -10m) (times 20 -10m)) TooFewBookings "5 davor"
            Expect.equal (causeOf (times 20 -10m) (times 5 -10m)) TooFewBookings "5 jetzt"
            Expect.equal (breakdownOf (causeOf (times 6 -10m) (times 20 -10m))).Drivers [ ByCount ] "6 davor"
            Expect.equal (breakdownOf (causeOf (times 20 -10m) (times 6 -10m))).Drivers [ ByCount ] "6 jetzt, seltener"

        testCase "eine Erstattung zählt nicht als Ausgabe: 5 Ausgaben und eine Erstattung sind zu wenige" <| fun () ->
            Expect.equal (causeOf (5m :: times 5 -10m) (times 20 -10m)) TooFewBookings "5 Ausgaben"

        testCase "die Zerlegung nennt Anzahl, Betrag je Buchung und Erstattungen in Euro" <| fun () ->
            // Davor 10 zu Ø 10 und 30 erstattet, jetzt 12 zu Ø 15 und 5 erstattet: D = 175 − 70 = 105.
            let parts = breakdownOf (causeOf (30m :: times 10 -10m) (5m :: times 12 -15m))
            Expect.equal (parts.CountPart, parts.AveragePart, parts.RefundPart) (eur 25m, eur 55m, eur 25m) "2 · 12,50, 5 · 11, 30 − 5"
            Expect.equal parts.Drivers [ ByAverage ] "25 von 105 ist weniger als ein Drittel"

        testCase "ein Teil mit genau einem Drittel zählt zur Ursache, knapp darunter nicht, größter zuerst" <| fun () ->
            // Ø bleibt 10, 2 Buchungen mehr sind 20; weniger erstattet sind 40: D = 60, die Anzahl trägt genau ein Drittel.
            let exact = breakdownOf (causeOf (40m :: times 6 -10m) (times 8 -10m))
            Expect.equal exact.Drivers [ ByRefunds; ByCount ] "20 von 60, Erstattungen zuerst"
            let below = breakdownOf (causeOf (40.01m :: times 6 -10m) (times 8 -10m))
            Expect.equal below.Drivers [ ByRefunds ] "20 von 60,01"

        testCase "die Drittel-Grenze gilt auch bei einer Abnahme" <| fun () ->
            // Spiegelbild der Zerlegung oben: D = −105, Anzahl und Erstattungen tragen je −25, der Betrag je Buchung −55.
            let parts = breakdownOf (causeOf (5m :: times 12 -15m) (30m :: times 10 -10m))
            Expect.equal parts.Drivers [ ByAverage ] "25 von 105 ist weniger als ein Drittel"

        testCase "genau ein Drittel gilt auch, wenn die Ø nicht aufgehen" <| fun () ->
            // Ø 10/7 in beiden Zeiträumen, 7 Buchungen mehr sind genau 10, weniger erstattet 20: D = 30.
            let seven = [ -1m; -1m; -1m; -1m; -2m; -2m; -2m ]
            let parts = breakdownOf (causeOf (20m :: seven) (seven @ seven))
            Expect.equal parts.Drivers [ ByRefunds; ByCount ] "10 von 30"

        testCase "ein Teil gegen die Richtung der Differenz ist keine Ursache" <| fun () ->
            // Seltener (−30), aber teurer (+90): D = +60.
            let parts = breakdownOf (causeOf (times 10 -10m) (times 8 -20m))
            Expect.equal (parts.CountPart, parts.AveragePart) (eur -30m, eur 90m) "−2 · 15 und 10 · 9"
            Expect.equal parts.Drivers [ ByAverage ] "nur der Betrag je Buchung"

        testCase "ohne Differenz gibt es keine eine Buchung und keine treibenden Teile" <| fun () ->
            Expect.equal (causeOf [ -100m ] [ -60m; -40m ]) TooFewBookings "D = 0 mit wenigen Buchungen"
            let parts = breakdownOf (causeOf (times 6 -20m) (times 12 -10m))
            Expect.equal parts.Drivers [] "D = 0"
            Expect.equal (parts.CountPart, parts.AveragePart, parts.RefundPart) (eur 90m, eur -90m, eur 0m) "die Teile heben sich auf"

        testProperty "die drei Teile stehen auf Cent und ergeben zusammen genau die Differenz" <| fun (before: int16 list) (now: int16 list) ->
            // Mindestens 6 gleich große Ausgaben je Zeitraum, damit keine einzelne überwiegt, dazu beliebige Anteile.
            let cents (values: int16 list) = values |> List.filter (fun v -> v <> 0s) |> List.map (fun v -> decimal v / 100m)
            let before, now = times 6 -400m @ cents before, times 7 -400.01m @ cents now
            match causeOf before now with
            | BrokenDown parts ->
                let amounts = [ parts.CountPart.Amount; parts.AveragePart.Amount; parts.RefundPart.Amount ]
                Expect.equal (List.sum amounts) (List.sum before - List.sum now) "Summe der Teile"
                Expect.isTrue (amounts |> List.forall (fun a -> Math.Round(a, 2) = a)) "auf Cent"
            | other -> failtestf "Zerlegung erwartet, war %A" other
    ]

// ============================================
// Report aus seinen Eingaben
// ============================================

let private inputs (groups: (string * (Guid * string) list) list) (shares: (Guid * CategoryEntryShare list) list) : SpendingTrendInputs =
    { First = month 2082 1
      Last = month 2082 3
      FirstBooking = Some (day 2080 5 2)
      Groups = groups
      Shares = Map.ofList shares
      Uncategorized = [] }

[<Tests>]
let reportTests =
    testList "Report Ausgabenentwicklung: Zeilen und Summen" [
        testCase "eine Zeile trägt Gruppe, Summen, Monate, Anzahl, Ø und Erstattungen beider Zeiträume" <| fun () ->
            let food = Guid.NewGuid()
            let report =
                spendingTrendReport
                    (inputs
                        [ "Alltag", [ food, "Lebensmittel" ] ]
                        [ food,
                          [ share (day 2081 1 1) -10m
                            share (day 2081 3 31) -10.01m
                            share (day 2081 3 31) -10m
                            share (day 2082 1 31) -40m
                            share (day 2082 2 1) 15m
                            // Zwischen den Zeiträumen, danach und ein Anteil von 0: zählen nicht.
                            share (day 2081 4 1) -500m
                            share (day 2082 4 1) -500m
                            share (day 2082 1 3) 0m ] ])
            Expect.equal report.MonthsBefore [ "2081-01-01"; "2081-02-01"; "2081-03-01" ] "Vergleichszeitraum"
            Expect.equal report.MonthsNow [ "2082-01-01"; "2082-02-01"; "2082-03-01" ] "Zeitraum"
            Expect.equal
                report.Rows
                [ { Name = "Lebensmittel"
                    SpendingBefore = { Monthly = [ eur 10m; eur 0m; eur 20.01m ]; Sum = eur 30.01m }
                    SpendingNow = { Monthly = [ eur 40m; eur -15m; eur 0m ]; Sum = eur 25m }
                    Difference = eur -5.01m
                    Category =
                      Some
                          { CategoryId = food
                            Group = "Alltag"
                            BookingsBefore = { Count = 3; AverageAmount = Some (eur 10m); Refunded = eur 0m }
                            BookingsNow = { Count = 1; AverageAmount = Some (eur 40m); Refunded = eur 15m }
                            Cause = TooFewBookings } } ]
                "die Zeile"

        testCase "nur Erstattungen: die Kategorie steht drin, ohne Ø" <| fun () ->
            let refunded, silent, zero = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let report =
                spendingTrendReport
                    (inputs
                        [ "G", [ refunded, "Erstattet"; silent, "Ohne Buchung"; zero, "Nur 0" ] ]
                        [ refunded, [ share (day 2082 1 5) 20m ]; zero, [ share (day 2082 1 5) 0m ] ])
            match report.Rows with
            | [ { Name = "Erstattet"; Category = Some category } as row ] ->
                Expect.equal row.Difference (eur -20m) "Erstattung mindert"
                Expect.equal category.BookingsNow { Count = 0; AverageAmount = None; Refunded = eur 20m } "keine Ausgabe, kein Ø"
                Expect.equal category.Cause NewCategory "davor keine Buchung"
            | other -> failtestf "nur die Kategorie mit Erstattung erwartet, war %A" other

        testCase "heben sich Ausgabe und Erstattung auf, steht die Kategorie trotzdem drin" <| fun () ->
            let id = Guid.NewGuid()
            let report = spendingTrendReport (inputs [ "G", [ id, "K" ] ] [ id, [ share (day 2082 1 5) -20m; share (day 2082 1 6) 20m ] ])
            Expect.equal (report.Rows |> List.map (fun r -> r.Name, r.Difference)) [ "K", eur 0m ] "mit Differenz 0"

        testCase "größte Zunahme zuerst, größte Abnahme zuletzt, bei Gleichstand nach Name, „Ohne Kategorie“ dazwischen" <| fun () ->
            let ids = List.init 4 (fun _ -> Guid.NewGuid())
            let report =
                spendingTrendReport
                    { inputs
                        [ "A", [ ids.[0], "Weniger"; ids.[1], "Zebra" ]; "B", [ ids.[2], "Affe"; ids.[3], "Mehr" ] ]
                        [ ids.[0], [ share (day 2081 1 5) -90m ]
                          ids.[1], [ share (day 2082 1 5) -10m ]
                          ids.[2], [ share (day 2082 1 5) -10m ]
                          ids.[3], [ share (day 2082 1 5) -70m ] ] with
                        Uncategorized = [ month 2081 2, eur -5m; month 2082 2, eur -25m ] }
            Expect.equal
                (report.Rows |> List.map (fun r -> r.Name, r.Difference.Amount))
                [ "Mehr", 70m; "Ohne Kategorie", 20m; "Affe", 10m; "Zebra", 10m; "Weniger", -90m ]
                "Folge"
            Expect.equal (report.SumBefore, report.SumNow) (eur 95m, eur 115m) "Summen mit „Ohne Kategorie“"
            Expect.isNone (report.Rows |> List.find (fun r -> r.Name = "Ohne Kategorie")).Category "keine Ursache, nur Summen"

        testCase "ohne unkategorisierte Beträge keine Zeile „Ohne Kategorie“" <| fun () ->
            let report = spendingTrendReport { inputs [] [] with Uncategorized = [ month 2081 2, eur 0m; month 2082 2, eur 0m ] }
            Expect.isEmpty report.Rows "leer"

        testCase "beginnt das Kassenbuch nach dem Anfang des Vergleichszeitraums, steht der Monat der ersten Buchung da" <| fun () ->
            let startsIn first = (spendingTrendReport { inputs [] [] with FirstBooking = first }).LedgerStartsIn
            Expect.equal (startsIn (Some (day 2081 2 1))) (Some "2081-02-01") "im zweiten Monat"
            Expect.equal (startsIn (Some (day 2081 1 31))) None "im ersten Monat"
            Expect.equal (startsIn (Some (day 2079 6 1))) None "lange davor"
            Expect.equal (startsIn None) None "ohne Buchung"

        testProperty "die Differenzen aller Zeilen ergeben zusammen die Differenz der Summen" <| fun (amounts: (byte * byte * int16) list) ->
            let ids = List.init 4 (fun _ -> Guid.NewGuid())
            let entries =
                amounts
                |> List.map (fun (category, position, cents) ->
                    let date = (month 2081 1).AddMonths(int position % 16)
                    int category % 5, date, decimal cents / 100m)
            let sharesOf index =
                entries |> List.filter (fun (i, _, _) -> i = index) |> List.map (fun (_, date, amount) -> share date amount)
            let report =
                spendingTrendReport
                    { inputs
                        [ "G", ids |> List.mapi (fun i id -> id, $"K{i}") ]
                        (ids |> List.mapi (fun i id -> id, sharesOf i)) with
                        Uncategorized =
                            entries |> List.filter (fun (i, _, _) -> i = 4) |> List.map (fun (_, date, amount) -> date, eur amount) }
            let within (first: DateTime) (last: DateTime) =
                -(entries |> List.filter (fun (_, d, _) -> d >= first && d <= last) |> List.sumBy (fun (_, _, a) -> a))
            let expected = within (month 2082 1) (month 2082 3) - within (month 2081 1) (month 2081 3)
            Expect.equal (report.Rows |> List.sumBy (fun r -> r.Difference.Amount)) expected "Zeilen gegen die Buchungen"
            Expect.equal (report.SumNow.Amount - report.SumBefore.Amount) expected "Summen gegen die Buchungen"
    ]

// ============================================
// Grenze
// ============================================

[<Tests>]
let validationTests =
    let validate first last =
        Server.Validation.validateSpendingTrendQuery (DateOnly(2026, 12, 26)) { FirstMonth = first; LastMonth = last }
    testList "Report Ausgabenentwicklung: Prüfung des Zeitraums" [
        testCase "bis zum Monat vor dem laufenden geht es, der laufende wird abgelehnt" <| fun () ->
            Expect.equal (validate "2026-11-01" "2026-11-01") (Ok (month 2026 11, month 2026 11)) "November"
            Expect.equal (validate "2026-11-01" "2026-12-01") (Error [ "Der letzte Monat 2026-12-01 ist noch nicht vorbei." ]) "Dezember läuft"

        testCase "60 Monate gehen, 61 werden abgelehnt" <| fun () ->
            Expect.isOk (validate "2021-12-01" "2026-11-01") "60 Monate"
            Expect.equal
                (validate "2021-11-01" "2026-11-01")
                (Error [ "Der Zeitraum umfasst 61 Monate, höchstens 60 sind möglich." ])
                "61 Monate"

        testCase "alle Fehler zugleich" <| fun () ->
            match validate "2027-02-01" "2027-01-01" with
            | Error [ order; running ] ->
                Expect.stringContains order "liegt nach dem letzten" "Folge"
                Expect.stringContains running "noch nicht vorbei" "letzter Monat"
            | other -> failtestf "zwei Gründe erwartet, war %A" other
            match validate "2026-01-15" "kein-monat" with
            | Error [ first; last ] ->
                Expect.stringContains first "'2026-01-15'" "erster Monat"
                Expect.stringContains last "'kein-monat'" "letzter Monat"
            | other -> failtestf "zwei Gründe erwartet, war %A" other

        testCase "ein Zeitraum ohne Vergleichsjahr im Kalender wird abgelehnt statt zu werfen" <| fun () ->
            Expect.equal (validate "0001-01-01" "0001-02-01") (Error [ "Vor 0001-01-01 gibt es keinen Zeitraum zum Vergleichen." ]) "Jahr 1"
            Expect.isOk (validate "0002-01-01" "0002-12-01") "Jahr 2 hat Jahr 1"
    ]

// ============================================
// Abfrage gegen das Kassenbuch
// ============================================

[<Tests>]
let queryTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`). Isolation über eigene Kategorie-Ids und die Jahre 2081 und
    // 2082 (das Unkategorisierte zählt über alle Buchungen).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Report Ausgabenentwicklung: Abfrage (SQLite)" [
        testCase "Summen je Kategorie, „Ohne Kategorie“ und Summe der Ausgaben gleichen „Einnahmen und Ausgaben“ in beiden Zeiträumen" <| fun () ->
            initialize ()
            let budget, depot = account InBudget, account OutsideBudget
            for a in [ budget; depot ] do saveAccount a |> run
            let inflowId, food, fuel = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let list = categoryList inflowId [ food, "Lebensmittel"; fuel, "Tanken" ]
            let book date amount category = seed (observed budget.Id date amount category)
            let transferOut date amount category =
                seed { observed budget.Id date amount category with TransferAccountId = Some depot.Id }
            for year, factor in [ 2081, 1m; 2082, 2m ] do
                book (day year 1 1) (-100m * factor) (Some food)
                book (day year 3 31) (-7.5m * factor) (Some food)
                // Erstattung.
                book (day year 2 6) 10m (Some food)
                // Eine Buchung mit zwei Zeilen derselben Kategorie, einer anderen und einer ohne.
                seed
                    { observed budget.Id (day year 2 7) (-100m * factor) (Some food) with
                        Splits =
                            [ { Target = ToCategory (YnabCategoryId food, "L"); Amount = eur (-30m * factor); Memo = None }
                              { Target = ToCategory (YnabCategoryId food, "L"); Amount = eur (-20m * factor); Memo = None }
                              { Target = ToCategory (YnabCategoryId fuel, "T"); Amount = eur (-45m * factor); Memo = None }
                              { Target = Uncategorized; Amount = eur (-5m * factor); Memo = None } ] }
                // Gelöscht.
                seedWith [ EntryDeletionObservedInYnab ] (observed budget.Id (day year 2 8) -999m (Some food)) |> ignore
                // Übertrag aus dem Budget hinaus, mit und ohne Kategorie, und von außerhalb hinein.
                transferOut (day year 3 3) (-200m * factor) (Some fuel)
                transferOut (day year 3 4) (-60m * factor) None
                transferOut (day year 3 5) 80m (Some fuel)
                // Auf dem Konto außerhalb.
                seed (observed depot.Id (day year 3 6) -33m (Some food))
                // Einnahme und Unkategorisiertes.
                book (day year 1 28) 3000m (Some inflowId)
                book (day year 2 11) (-9m * factor) None
                // Der Tag nach dem Zeitraum.
                book (day year 4 1) -777m (Some food)

            let trend = spendingTrendReportWith (portOf list) (month 2082 1) (month 2082 3) |> run |> Result.defaultWith failwith
            let incomeExpense (year: int) =
                let port = { liveIncomeExpensePort with LoadCategoryList = fun () -> async { return Ok list } }
                incomeExpenseReportWith port (DateOnly(2083, 1, 1)) (month year 1) (month year 3) |> run |> Result.defaultWith failwith
            for year, sum, spendingOf in
                [ 2081, trend.SumBefore, (fun (r: SpendingTrendRow) -> r.SpendingBefore)
                  2082, trend.SumNow, (fun (r: SpendingTrendRow) -> r.SpendingNow) ] do
                let reference = incomeExpense year
                let expected =
                    (reference.Expenses |> List.collect (fun g -> g.Categories)) @ Option.toList reference.Uncategorized
                    |> List.map (fun r -> r.Name, (r.Figures.ByMonth, r.Figures.Total))
                Expect.equal
                    (trend.Rows |> List.map (fun r -> r.Name, ((spendingOf r).Monthly, (spendingOf r).Sum)) |> Map.ofList)
                    (Map.ofList expected)
                    $"Zeilen {year}"
                Expect.equal sum reference.ExpenseSum.Total $"Summe der Ausgaben {year}"
            // Von Hand, damit nicht beide Reports denselben Fehler machen.
            Expect.equal
                (trend.Rows |> List.map (fun r -> r.Name, r.SpendingBefore.Sum.Amount, r.SpendingNow.Sum.Amount))
                [ "Tanken", 245m, 490m; "Lebensmittel", 147.5m, 305m; "Ohne Kategorie", 74m, 148m ]
                "ohne gelöschte, ohne Zugang von außerhalb, ohne Einnahmen"
            let food = trend.Rows |> List.pick (fun r -> if r.Name = "Lebensmittel" then r.Category else None)
            Expect.equal food.BookingsBefore { Count = 3; AverageAmount = Some (eur 52.5m); Refunded = eur 10m } "zwei Split-Zeilen sind eine Ausgabe"

        testCase "die große Buchung kommt mit Id, Tag, Payee und nur ihrem Anteil" <| fun () ->
            initialize ()
            let budget = account InBudget
            saveAccount budget |> run
            let inflowId, home, other = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            seed (observed budget.Id (day 2081 7 2) -20m (Some home))
            let (EntryId purchase) =
                seedWith
                    []
                    { observed budget.Id (day 2082 7 9) -700m (Some home) with
                        Payee = Some "Elektro Erfunden"
                        Splits =
                            [ { Target = ToCategory (YnabCategoryId home, "H"); Amount = eur -649m; Memo = None }
                              { Target = ToCategory (YnabCategoryId other, "O"); Amount = eur -51m; Memo = None } ] }
            let trend =
                spendingTrendReportWith (portOf (categoryList inflowId [ home, "Haushaltsgeräte" ])) (month 2082 7) (month 2082 7)
                |> run
                |> Result.defaultWith failwith
            Expect.equal
                (trend.Rows |> List.choose (fun r -> r.Category |> Option.map (fun c -> c.Cause)))
                [ MainlyOneBooking { EntryId = purchase; Date = day 2082 7 9; Payee = Some "Elektro Erfunden"; Amount = eur 649m } ]
                "der Kauf"

        testCase "jede Quelle wird einmal gelesen, gleich wie viele Kategorien und Monate" <| fun () ->
            let reads (categories: int) (first: DateTime) (last: DateTime) =
                let calls = ResizeArray<string>()
                let counted name value = async { calls.Add name; return value }
                let list = categoryList (Guid.NewGuid()) (List.init categories (fun i -> Guid.NewGuid(), $"K{i}"))
                let port =
                    { LoadCategoryList = fun () -> counted "Kategorien" (Ok list)
                      EntryShares = fun _ _ _ -> counted "Anteile" Map.empty
                      UncategorizedByMonth = fun _ -> counted "Unkategorisiertes" []
                      FirstEntryDate = fun () -> counted "erste Buchung" None }
                spendingTrendReportWith port first last |> run |> ignore
                List.ofSeq calls
            let expected = [ "Kategorien"; "Anteile"; "Unkategorisiertes"; "erste Buchung" ]
            Expect.equal (reads 1 (month 2082 1) (month 2082 1)) expected "eine Kategorie, ein Monat"
            Expect.equal (reads 40 (month 2078 1) (month 2082 12)) expected "40 Kategorien, 60 Monate"

        testCase "die erste Buchung im Kassenbuch kommt als Beginn im Report an" <| fun () ->
            initialize ()
            let port = { portOf (categoryList (Guid.NewGuid()) []) with FirstEntryDate = fun () -> async { return Some (day 2081 2 9) } }
            let trend = spendingTrendReportWith port (month 2082 1) (month 2082 3) |> run |> Result.defaultWith failwith
            Expect.equal trend.LedgerStartsIn (Some "2081-02-01") "der Vergleichszeitraum beginnt im Januar 2081"

        testCase "ist eine Quelle nicht lesbar, kommt eine Meldung statt eines halben Reports" <| fun () ->
            initialize ()
            let port = portOf (categoryList (Guid.NewGuid()) [])
            let failing () : Async<'T> = async { return failwith "Kassenbuch gesperrt" }
            for label, broken in
                [ "Anteile", { port with EntryShares = fun _ _ _ -> failing () }
                  "Unkategorisiertes", { port with UncategorizedByMonth = fun _ -> failing () }
                  "erste Buchung", { port with FirstEntryDate = fun () -> failing () } ] do
                Expect.equal (spendingTrendReportWith broken (month 2082 1) (month 2082 1) |> run) (Error SpendingTrendUnreadableText) label
            let withoutList = { port with LoadCategoryList = fun () -> async { return Error "Liste fehlt" } }
            Expect.equal (spendingTrendReportWith withoutList (month 2082 1) (month 2082 1) |> run) (Error "Liste fehlt") "Kategorienliste"

        testCase "der Endpoint misst den laufenden Monat am Berliner Kalendertag" <| fun () ->
            // Belegt den Anschluss der Uhr in `budgetApiWith`: um 23:30 UTC am 31.03. ist in Berlin schon April, der März
            // also voll. Mit dem UTC-Tag würde er abgelehnt.
            initialize ()
            do
                use conn = Persistence.getConnection ()
                CL.createSchemaOn conn
            let api =
                Server.Api.budgetApiWith asRoman
                    (fun _ -> failwith "der Report plant keinen Befehl")
                    (fun () -> DateTime(2082, 3, 31, 23, 30, 0, DateTimeKind.Utc))
                    (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            Expect.isOk (api.getSpendingTrendReport { FirstMonth = "2082-03-01"; LastMonth = "2082-03-01" } |> run) "März ist voll"
            Expect.isError (api.getSpendingTrendReport { FirstMonth = "2082-04-01"; LastMonth = "2082-04-01" } |> run) "April läuft"
    ]
