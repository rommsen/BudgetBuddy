module Tests.TrendClientTests

// budgeting-s0shb: der Report „Ausgabenentwicklung“ im Client. Zeitraum aus vollen Monaten, Abschnitte, Ursachen in Worten,
// Einzelheiten, Sprünge ins Kassenbuch und der Ablauf (`TrendState.update`, Aufrufe an den Server laufen hier nicht). Alle
// Namen und Beträge sind erfunden.

open System
open Expecto
open Types
open Shared.Domain
open Shared.Budgeting
open Components.Reports.Types
open Components.Reports.TrendTypes

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private m (year: int) (month: int) : MonthIndex = year * 12 + month - 1
let private december, january = m 2026 12, m 2027 1

let private categoryId = Guid "00000000-0000-0000-0000-0000000051a1"
let private bookingId = Guid "00000000-0000-0000-0000-0000000051b1"

let private spending (sum: decimal) : PeriodSpending = { Monthly = [ eur sum ]; Sum = eur sum }

/// Anzahl, Ø und Erstattungen eines Zeitraums.
let private bookings (count: int) (average: decimal) (refunded: decimal) : PeriodBookings =
    { Count = count; AverageAmount = (if count = 0 then None else Some (eur average)); Refunded = eur refunded }

let private rowWith (id: Guid) (name: string) (before: decimal) (now: decimal) bookingsBefore bookingsNow cause : SpendingTrendRow =
    { Name = name
      SpendingBefore = spending before
      SpendingNow = spending now
      Difference = eur (now - before)
      Category = Some { CategoryId = id; Group = "Alltag"; BookingsBefore = bookingsBefore; BookingsNow = bookingsNow; Cause = cause } }

let private row before now bookingsBefore bookingsNow cause = rowWith categoryId "Lebensmittel" before now bookingsBefore bookingsNow cause

let private plainRow (name: string) (before: decimal) (now: decimal) : SpendingTrendRow =
    rowWith (Guid.NewGuid()) name before now (bookings 7 1m 0m) (bookings 7 1m 0m) TooFewBookings

let private uncategorized (before: decimal) (now: decimal) : SpendingTrendRow =
    { Name = "Ohne Kategorie"; SpendingBefore = spending before; SpendingNow = spending now; Difference = eur (now - before); Category = None }

let private breakdown (count: decimal) (average: decimal) (refunds: decimal) (drivers: SpendingDriver list) : SpendingCause =
    BrokenDown { CountPart = eur count; AveragePart = eur average; RefundPart = eur refunds; Drivers = drivers }

let private large : DominantBooking =
    { EntryId = bookingId; Date = DateTime(2026, 6, 14); Payee = Some "Elektro Beispiel"; Amount = eur 649m }

/// Ein Report mit diesen Zeilen, Summen aus den Zeilen.
let private report (rows: SpendingTrendRow list) : SpendingTrendReport =
    { MonthsBefore = [ "2024-12-01" ]
      MonthsNow = [ "2025-12-01" ]
      SumBefore = eur (rows |> List.sumBy (fun r -> r.SpendingBefore.Sum.Amount))
      SumNow = eur (rows |> List.sumBy (fun r -> r.SpendingNow.Sum.Amount))
      Rows = rows
      LedgerStartsIn = None }

let private today = DateTime(2026, 12, 26)
let private step msg model = Components.Reports.TrendState.update msg model
let private update msg model = step msg model |> fst
let private entered = update (Entered today) (initAt today)
let private loadedWith (answer: SpendingTrendReport) = update (Loaded (entered.Load, Ok answer)) entered

[<Tests>]
let periodTests =
    testList "Report Ausgabenentwicklung: Zeitraum" [
        test "Die Vorgaben enden mit dem letzten vollen Monat" {
            let range preset = trendRange december (Preset preset)
            Expect.equal (range LastThree) (m 2026 9, m 2026 11) "3 Monate"
            Expect.equal (range LastSix) (m 2026 6, m 2026 11) "6 Monate"
            Expect.equal (range LastTwelve) (m 2025 12, m 2026 11) "12 Monate"
            Expect.equal (range ThisYear) (m 2026 1, m 2026 11) "Januar bis November"
            Expect.equal (range LastYear) (m 2025 1, m 2025 12) "das ganze Vorjahr"
        }

        test "Im Januar ist „Letztes Jahr“ das gerade beendete, „Dieses Jahr“ fehlt, „Alles“ fehlt immer" {
            Expect.equal (trendRange january (Preset LastYear)) (m 2026 1, m 2026 12) "2026"
            Expect.equal (trendRange january (Preset LastTwelve)) (m 2026 1, m 2026 12) "die letzten zwölf"
            Expect.equal (trendPresets january) [ LastThree; LastSix; LastTwelve; LastYear ] "Januar"
            Expect.equal (trendPresets december) [ LastThree; LastSix; LastTwelve; ThisYear; LastYear ] "Dezember"
            Expect.equal (trendPresets (m 2027 2)) (trendPresets december) "ab Februar wieder da"
            let hints = (trendOptions january None (Preset LastTwelve)).Presets
            Expect.contains hints (LastYear, "2026") "das Menü nennt dasselbe Jahr, das es lädt"
        }

        test "Das Menü nennt je Vorgabe den Zeitraum und unten, womit verglichen wird" {
            let options = trendOptions december None (Preset LastTwelve)
            Expect.equal (options.Presets |> List.map snd) [ "Sep – Nov"; "Jun – Nov"; "Dez – Nov"; "2026"; "2025" ] "Zeiträume"
            Expect.equal options.Range (m 2025 12, m 2026 11) "Von und Bis"
            Expect.equal options.Note (Some PeriodNote) "Satz"
            Expect.equal (List.last options.Choices) (m 2026 11) "der laufende Monat steht nicht zur Wahl"
            Expect.equal (List.head options.Choices) (m 2016 12) "ohne bekannte erste Buchung 120 Monate"
            Expect.equal (List.head (trendOptions december (Some (m 2024 3)) (Preset LastTwelve)).Choices) (m 2024 3) "sonst ab ihr"
        }

        // Die anderen Reports teilen das Menü: ihre Auswahl bleibt, wie sie war.
        test "Das Menü von „Einnahmen und Ausgaben“ und „Vermögen“ behält „Alles“, den laufenden Monat und keinen Satz" {
            let options = periodOptionsOf december (Some (m 2021 1)) (Preset LastSix)
            Expect.equal
                options.Presets
                [ LastThree, "Okt – Dez"; LastSix, "Jul – Dez"; LastTwelve, "Jan – Dez"; ThisYear, "2026"; LastYear, "2025"; Everything, "ab Jan 2021" ]
                "Vorgaben"
            Expect.equal options.Range (m 2026 7, december) "bis zum laufenden Monat"
            Expect.equal (List.head options.Choices, List.last options.Choices) (m 2021 1, december) "Monate"
            Expect.isNone options.Note "ohne Satz"
        }

        test "Vergleichszeitraum und Obergrenze sind die des Servers" {
            Expect.equal MaxTrendMonths Server.Budgeting.Domain.MaxSpendingTrendMonths "Monate"
            let day (month: MonthIndex) = DateTime(month / 12, month % 12 + 1, 1)
            for length in 1..MaxTrendMonths do
                let last = m 2026 11
                let first = last - length + 1
                let before, beforeLast = comparisonRange (first, last)
                Expect.equal (day before, day beforeLast) (Server.Budgeting.Domain.comparisonPeriod (day first) (day last)) $"{length} Monate"
        }

        test "‹ verschiebt um die Länge, › endet beim letzten vollen Monat und ist dort gesperrt" {
            let earlier = update ShiftEarlier entered
            Expect.equal (rangeOf earlier) (m 2024 12, m 2025 11) "ein Jahr früher"
            Expect.isFalse (canShiftLater entered) "› gesperrt"
            Expect.equal (update ShiftLater entered) entered "ein Druck tut nichts"
            Expect.equal (rangeOf (update ShiftLater earlier)) (rangeOf entered) "wieder vor"
            let half = { entered with Period = Custom (m 2026 5, m 2026 10) }
            Expect.equal (rangeOf (update ShiftLater half)) (m 2026 6, m 2026 11) "nie in den laufenden Monat"
        }

        test "‹ ist gesperrt, sobald der Zeitraum mit der ersten Buchung oder davor beginnt" {
            let startingAt booking = { entered with FirstBooking = Some booking }
            Expect.isTrue (canShiftEarlier entered) "ohne bekannte erste Buchung"
            Expect.isTrue (canShiftEarlier (startingAt (m 2025 11))) "einen Monat davor"
            Expect.isFalse (canShiftEarlier (startingAt (m 2025 12))) "genau am Anfang"
            Expect.equal (update ShiftEarlier (startingAt (m 2026 1))) (startingAt (m 2026 1)) "ein Druck tut nichts"
        }

        test "„Von“ und „Bis“ reichen bis zum letzten vollen Monat und höchstens 60 Monate" {
            Expect.equal (rangeOf (update (ChooseTo december) entered)) (m 2025 12, m 2026 11) "nicht der laufende"
            Expect.equal (rangeOf (update (ChooseFrom december) entered)) (m 2026 11, m 2026 11) "auch „Von“ nicht"
            Expect.equal (rangeOf (update (ChooseFrom (m 2020 1)) entered)) (m 2020 1, m 2024 12) "Bis gekürzt auf 60 Monate"
            let long = { entered with Period = Custom (m 2018 1, m 2018 3) }
            Expect.equal (rangeOf (update (ChooseTo (m 2026 11)) long)) (m 2021 12, m 2026 11) "Von gekürzt auf 60 Monate"
        }
    ]

[<Tests>]
let headTests =
    testList "Report Ausgabenentwicklung: Kopf und Summe" [
        test "Der Satz nennt beide Zeiträume und dass der laufende Monat nicht zählt" {
            Expect.equal (noteText entered) "Dez 2025 – Nov 2026 gegen Dez 2024 – Nov 2025. Dezember läuft und zählt nicht mit." "12 Monate"
            Expect.equal
                (noteText { entered with Period = Custom (m 2025 6, m 2026 11) })
                "Jun 2025 – Nov 2026 gegen Jun 2023 – Nov 2024. Dezember läuft und zählt nicht mit."
                "18 Monate liegen zwei Jahre zurück"
        }

        test "Beginnt das Kassenbuch im Vergleichszeitraum, nennt der Satz den Monat" {
            let note booking = noteText { entered with FirstBooking = Some booking }
            let withStart = " Buchungen gibt es erst ab"
            Expect.stringEnds (note (m 2025 3)) " Buchungen gibt es erst ab Mär 2025." "mitten darin"
            Expect.stringContains (note (m 2025 11)) withStart "im letzten Monat"
            Expect.isFalse ((note (m 2024 12)).Contains withStart) "am Anfang fehlt nichts"
            Expect.isFalse ((note (m 2025 12)).Contains withStart) "danach sagt es der leere Zustand"
        }

        test "Liegt der ganze Vergleichszeitraum vor der ersten Buchung, steht der Grund statt der Listen" {
            let answer start = { report [ plainRow "Strom" 0m 5m ] with LedgerStartsIn = start }
            Expect.equal
                (emptyText entered (answer (Some "2026-01-01")))
                (Some
                    { Title = "Noch nichts zu vergleichen"
                      Reason = "Buchungen gibt es erst ab Jan 2026, für Dez 2024 – Nov 2025 keine." })
                "ohne Vergleich"
            Expect.isSome (emptyText entered (answer (Some "2025-12-01"))) "der Monat nach dem Vergleichszeitraum"
            Expect.isNone (emptyText entered (answer (Some "2025-11-01"))) "ein Monat mit Buchungen reicht"
            Expect.isNone (emptyText entered (answer None)) "volle Historie"
            Expect.equal (emptyText entered (report []) |> Option.map (fun e -> e.Title)) (Some "Keine Ausgaben") "keine Zeile"
        }

        test "Der Anteil steht auf eine Stelle, ohne Summe davor entfällt er" {
            let percent before now = percentText (report [ plainRow "Strom" before now ])
            Expect.equal (percent 21564.46m 24062.70m) (Some "11,6 % mehr als im Zeitraum davor") "mehr"
            Expect.equal (percent 200m 150m) (Some "25,0 % weniger als im Zeitraum davor") "weniger"
            Expect.equal (percent 1000m 1000.5m) (Some "0,1 % mehr als im Zeitraum davor") "kaufmännisch gerundet"
            Expect.equal (percent 20000m 20005m) (Some "fast so viel wie im Zeitraum davor") "0,0 % steht nie da"
            Expect.equal (percent 20000m 19995m) (Some "fast so viel wie im Zeitraum davor") "auch bei weniger"
            Expect.equal (percent 1m 13m) (Some "1.200,0 % mehr als im Zeitraum davor") "Tausenderpunkt"
            Expect.equal (percent 10m 10m) (Some "so viel wie im Zeitraum davor") "gleich viel"
            Expect.isNone (percent 0m 10m) "davor nichts"
            Expect.isNone (percent -5m 10m) "davor mehr erstattet als ausgegeben"
        }
    ]

[<Tests>]
let listTests =
    testList "Report Ausgabenentwicklung: Abschnitte" [
        test "Größte Differenz zuerst, ohne Veränderung keine Zeile, beide Summen ergeben die Differenz oben" {
            let answer = report [ plainRow "A" 10m 15m; plainRow "B" 10m 40m; plainRow "C" 7m 7m; plainRow "D" 30m 28m; plainRow "E" 50m 30m; uncategorized 0m 8m ]
            let names section = rowsOf section answer |> List.map (fun r -> r.Name)
            Expect.equal (names MoreSpent) [ "B"; "Ohne Kategorie"; "A" ] "mehr"
            Expect.equal (names LessSpent) [ "E"; "D" ] "weniger"
            let sum section = (sectionSum (rowsOf section answer)).Amount
            Expect.equal (sum MoreSpent, sum LessSpent) (43m, -22m) "Summen"
            Expect.equal (sum MoreSpent + sum LessSpent) (totalDifference answer).Amount "Differenz oben"
            Expect.equal (largestDifference answer) 30m "ein Maßstab für beide"
            Expect.equal (largestDifference (report [ plainRow "A" 10m 15m; plainRow "E" 90m 30m ])) 60m "auch wenn die Abnahme am größten ist"
        }

        test "Ein Abschnitt zeigt zuerst zehn Zeilen, der Knopf nennt den Rest" {
            let rows count = [ for i in 1..count -> plainRow $"K{i}" 0m (decimal i) ]
            Expect.equal (shownRows false (rows 10) |> snd) 0 "zehn passen"
            let shown, hidden = shownRows false (rows 17)
            Expect.equal (shown.Length, hidden) (10, 7) "sieben weitere"
            let all, none = shownRows true (rows 17)
            Expect.equal (all.Length, none) (17, 0) "aufgeklappt"
        }

        test "Balken messen sich am größten Betrag, im Minus steht keiner" {
            Expect.equal (barWidth 200m 200m, barWidth 200m 50m) (100.0, 25.0) "Anteil"
            Expect.equal (barWidth 200m -50m, barWidth 0m 0m) (0.0, 0.0) "ohne Balken"
        }
    ]

[<Tests>]
let causeTests =
    let few = TooFewBookings
    let cases =
        [ "neu", row 0m 756m (bookings 0 0m 0m) (bookings 12 63m 0m) NewCategory, "neu, davor keine Buchung"
          "weggefallen", row 480m 0m (bookings 10 48m 0m) (bookings 0 0m 0m) EndedCategory, "weggefallen, jetzt keine Buchung"
          "jetzt nur eine Erstattung, davor nichts", row 0m -20m (bookings 0 0m 0m) (bookings 0 0m 20m) NewCategory, "nur Erstattungen, davor keine Buchung"
          "davor nur eine Erstattung, jetzt nichts", row -20m 0m (bookings 0 0m 20m) (bookings 0 0m 0m) EndedCategory, "davor nur Erstattungen, jetzt keine Buchung"
          "eine große Buchung jetzt", row 214m 962m (bookings 7 30m 0m) (bookings 9 106m 0m) (MainlyOneBooking large), "vor allem eine Buchung: 649,00 €"
          "eine große Buchung davor", row 962m 214m (bookings 9 106m 0m) (bookings 7 30m 0m) (MainlyOneBooking large), "davor eine große Buchung: 649,00 €"
          "wenige: beides anders", row 284m 490m (bookings 2 141.98m 0m) (bookings 3 163.28m 0m) few, "3 statt 2 Buchungen, Ø 163,28 € statt 141,98 €"
          "wenige: gleich oft", row 612m 688m (bookings 1 612m 0m) (bookings 1 688m 0m) few, "Ø 688,00 € statt 612,00 €, 1 Buchung wie davor"
          "wenige: gleicher Ø", row 50m 100m (bookings 1 50m 0m) (bookings 2 50m 0m) few, "2 statt 1 Buchung, Ø 50,00 € wie davor"
          "wenige: nur die Erstattung anders", row 80m 100m (bookings 2 50m 20m) (bookings 2 50m 0m) few, "2 Buchungen und Ø 50,00 € wie davor"
          "wenige: davor nur Erstattung", row -20m 50m (bookings 0 0m 20m) (bookings 1 50m 0m) few, "1 statt 0 Buchungen"
          "wenige: in beiden nur Erstattungen", row -20m -5m (bookings 0 0m 20m) (bookings 0 0m 5m) few, "nur Erstattungen"
          "öfter", row 707m 1006m (bookings 22 32m 0m) (bookings 31 32m 0m) (breakdown 290m 9m 0m [ ByCount ]), "öfter: 31 statt 22 Buchungen"
          "seltener", row 1551m 1058m (bookings 34 45m 0m) (bookings 22 48m 0m) (breakdown -563m 70m 0m [ ByCount ]), "seltener: 22 statt 34 Buchungen"
          "mehr je Buchung", row 1104m 1416m (bookings 12 92m 0m) (bookings 12 118m 0m) (breakdown 0m 312m 0m [ ByAverage ]), "mehr je Buchung: Ø 118,00 € statt 92,00 €"
          "weniger je Buchung", row 1416m 1104m (bookings 12 118m 0m) (bookings 12 92m 0m) (breakdown 0m -312m 0m [ ByAverage ]), "weniger je Buchung: Ø 92,00 € statt 118,00 €"
          "weniger erstattet", row 100m 200m (bookings 8 50m 300m) (bookings 8 50m 200m) (breakdown 0m 0m 100m [ ByRefunds ]), "weniger erstattet: 200,00 € statt 300,00 €"
          "mehr erstattet", row 200m 100m (bookings 8 50m 200m) (bookings 8 50m 300m) (breakdown 0m 0m -100m [ ByRefunds ]), "mehr erstattet: 300,00 € statt 200,00 €"
          "beides", row 4691m 6157m (bookings 118 39m 0m) (bookings 134 45m 0m) (breakdown 685m 781m 0m [ ByAverage; ByCount ]), "mehr je Buchung und öfter"
          "beides weniger", row 600m 454m (bookings 17 35m 0m) (bookings 15 30m 0m) (breakdown -66m -80m 0m [ ByAverage; ByCount ]), "weniger je Buchung und seltener"
          "alle drei", row 0m 300m (bookings 8 50m 100m) (bookings 9 60m 0m) (breakdown 100m 100m 100m [ ByCount; ByAverage; ByRefunds ]), "öfter, mehr je Buchung und weniger erstattet" ]
    testList "Report Ausgabenentwicklung: Ursachen in Worten" [
        for name, line, expected in cases do
            test $"{name}: „{expected}“" { Expect.equal (causeText line) (Some expected) name }

        test "„Ohne Kategorie“ hat keine Ursache, der Screenreader liest Name, Gruppe, Differenz und Ursache" {
            Expect.isNone (causeText (uncategorized 42.1m 76.8m)) "keine Ursache"
            Expect.equal (rowLabel (uncategorized 42.1m 76.8m)) "Ohne Kategorie, +34,70 €" "ohne"
            Expect.equal (rowLabel (row 480m 0m (bookings 10 48m 0m) (bookings 0 0m 0m) EndedCategory)) "Lebensmittel, Alltag, -480,00 €, weggefallen, jetzt keine Buchung" "mit"
        }
    ]

[<Tests>]
let detailTests =
    testList "Report Ausgabenentwicklung: Einzelheiten" [
        test "Die Tabelle nennt Erstattungen nur, wenn es welche gibt, und ohne Buchung keinen Ø" {
            let lines line = compareLines line |> List.map (fun l -> l.Label, l.Before, l.Now)
            Expect.equal
                (lines (row 0m 756m (bookings 0 0m 0m) (bookings 12 63m 0m) NewCategory))
                [ "Summe", "0,00 €", "756,00 €"; "Buchungen", "0", "12"; "Ø je Buchung", "–", "63,00 €" ]
                "ohne Erstattung"
            Expect.equal
                (lines (row 1051m 1190m (bookings 26 52.72m 319m) (bookings 24 54.79m 0m) TooFewBookings) |> List.last)
                ("Erstattet", "319,00 €", "0,00 €")
                "Erstattung nur davor"
            Expect.equal (lines (uncategorized 42.1m 76.8m)) [ "Summe", "42,10 €", "76,80 €" ] "„Ohne Kategorie“ nur die Summe"
        }

        test "Die Zerlegung nennt jeden Teil in seiner Richtung, Teile mit 0 fehlen" {
            let line = row 1051.82m 1190.41m (bookings 26 52.72m 319m) (bookings 24 54.79m 124.5m) (breakdown -107.51m 51.6m 194.5m [ ByRefunds; ByAverage ])
            Expect.equal (causeParts line) [ "seltener gebucht", "-107,51 €"; "mehr je Buchung", "+51,60 €"; "weniger erstattet", "+194,50 €" ] "drei Teile"
            let single = row 1104m 1416m (bookings 12 92m 0m) (bookings 12 118m 0m) (breakdown 0m 312m 0m [ ByAverage ])
            Expect.equal (causeParts single) [ "mehr je Buchung", "+312,00 €" ] "ein Teil"
            Expect.isEmpty (causeParts (row 1m 2m (bookings 1 1m 0m) (bookings 1 2m 0m) TooFewBookings)) "ohne Zerlegung"
        }

        test "„Die große Buchung“ gibt es nur, wenn eine Buchung den Unterschied ausmacht" {
            let bookingOf booking = largeBooking (row 1m 900m (bookings 1 1m 0m) (bookings 1 900m 0m) (MainlyOneBooking booking))
            Expect.equal
                (bookingOf large)
                (Some
                    { EntryId = bookingId
                      Heading = "Die große Buchung, Juni 2026"
                      Day = "14.06."
                      Payee = "Elektro Beispiel"
                      Amount = "649,00 €"
                      Label = "Elektro Beispiel, 649,00 €, 14.06.2026, im Kassenbuch öffnen" })
                "Überschrift mit Jahr, Zeile und Vorlesetext"
            Expect.equal
                (bookingOf { large with Payee = None } |> Option.map (fun b -> b.Payee, b.Label))
                (Some ("ohne Payee", "ohne Payee, 649,00 €, 14.06.2026, im Kassenbuch öffnen"))
                "ohne Payee"
            Expect.isNone (largeBooking (row 0m 900m (bookings 0 0m 0m) (bookings 1 900m 0m) NewCategory)) "neu"
            Expect.isNone (largeBooking (uncategorized 0m 900m)) "„Ohne Kategorie“"
        }

        test "Je Monat stehen beide Beträge, die Balken im Maßstab der Zeile, eine Netto-Erstattung ohne Balken" {
            let monthly amounts = { Monthly = amounts |> List.map eur; Sum = eur (List.sum amounts) }
            let line = { uncategorized 0m 0m with SpendingBefore = monthly [ 1200m; -230.12m ]; SpendingNow = monthly [ 300m; 600m ] }
            let answer = { report [ line ] with MonthsNow = [ "2025-12-01"; "2026-01-01" ] }
            let lines = monthLines answer line
            Expect.equal (lines |> List.map (fun l -> l.Label, l.Before, l.Now)) [ "Dez", "1.200,00", "300,00"; "Jan", "-230,12", "600,00" ] "Beträge"
            Expect.equal (lines |> List.map (fun l -> l.BeforeWidth, l.NowWidth)) [ 100.0, 25.0; 0.0, 50.0 ] "Balken"
            Expect.isTrue (lines |> List.forall (fun l -> l.Year.IsNone)) "bis zwölf Monate ohne Jahr"
        }

        test "Bei genau zwölf Monaten steht kein Jahr" {
            let months = [ for i in m 2025 12 .. m 2026 11 -> monthKeyOf i ]
            let line = uncategorized 0m 1m
            Expect.isTrue (monthLines { report [ line ] with MonthsNow = months } line |> List.forall (fun l -> l.Year.IsNone)) "die Vorbelegung"
        }

        test "Über zwölf Monate steht das Jahr am ersten Monat und an jedem Januar" {
            let months = [ for i in m 2025 11 .. m 2026 11 -> monthKeyOf i ]
            let same = { Monthly = months |> List.map (fun _ -> eur 1m); Sum = eur 13m }
            let line = { uncategorized 0m 0m with SpendingBefore = same; SpendingNow = same }
            let years = monthLines { report [ line ] with MonthsNow = months } line |> List.choose (fun l -> l.Year |> Option.map (fun y -> l.Label, y))
            Expect.equal years [ "Nov", "2025"; "Jan", "2026" ] "Jahre"
        }

        test "Die Einzelheiten nennen Gruppe und Richtung" {
            let more, less = row 1m 2m (bookings 1 1m 0m) (bookings 1 2m 0m) TooFewBookings, uncategorized 2m 1m
            Expect.equal (overlineOf more, directionText more) ("Alltag", "mehr als davor") "Kategorie"
            Expect.equal (overlineOf less, directionText less) ("Ausgaben", "weniger als davor") "„Ohne Kategorie“"
        }
    ]

let private dispatched (cmd: Elmish.Cmd<State.Msg>) : State.Msg list =
    let messages = Collections.Generic.List<State.Msg>()
    cmd |> List.iter (fun effect -> effect messages.Add)
    List.ofSeq messages

[<Tests>]
let stateTests =
    let food = row 100m 150m (bookings 7 10m 0m) (bookings 8 12m 0m) (breakdown 20m 30m 0m [ ByAverage; ByCount ])
    let answer = report [ food; uncategorized 9m 1m ]
    let loaded = loadedWith answer
    let selected = update (SelectRow (rowKey food)) loaded
    let root (trend: Model) = { RootModelFixture.rootModel ReportsTrend with Trend = trend }
    let range (first: DateTime) (last: DateTime) =
        Some ({ Quick = None; From = Some first; To = Some last } : Components.Ledger.Types.DateRangeFilter)
    testList "Report Ausgabenentwicklung: Zustand" [
        test "Beim Betreten laden die letzten 12 vollen Monate, keine Kategorie ist gewählt" {
            Expect.equal (queryOf entered) { FirstMonth = "2025-12-01"; LastMonth = "2026-11-01" } "Zeitraum"
            Expect.isTrue (RemoteData.isLoading entered.Report) "lädt"
            Expect.isNone entered.Selected "keine Wahl"
            Expect.contains
                (dispatched (State.pageLoadCmd ReportsTrend) |> List.map (function State.TrendMsg (Entered _) -> "Entered" | _ -> "anderes"))
                "Entered"
                "die Route lädt den Report"
        }

        test "Ein neuer Zeitraum lädt, schließt die Einzelheiten und klappt zu, eine späte Antwort des alten gilt nicht" {
            let busy = update (ShowAllRows MoreSpent) selected
            let moved, cmd = step (ChoosePreset LastThree) { busy with MenuOpen = true }
            Expect.isNonEmpty cmd "lädt"
            Expect.isFalse moved.MenuOpen "Menü zu"
            Expect.isNone moved.Selected "Wahl aufgehoben"
            Expect.isTrue moved.Expanded.IsEmpty "zugeklappt"
            Expect.equal (update (Loaded (busy.Load, Ok answer)) moved) moved "alte Antwort"
            let same, none = step (ChoosePreset LastTwelve) selected
            Expect.isEmpty none "derselbe Zeitraum lädt nicht"
            Expect.equal same.Selected selected.Selected "die Wahl bleibt"
        }

        test "In jeder Reihenfolge zählt nur die Antwort auf die zuletzt gestellte Anfrage" {
            // Jede Folge von drei Schritten aus Betreten, Zeitraumwechsel und „Erneut laden“, danach die Antworten aller
            // Anfragen, die letzte zuerst oder zuletzt, die alten gelungen oder gescheitert.
            let steps =
                [ "Betreten", (fun _ -> Entered today)
                  "Zeitraum", (fun (model: Model) -> ChoosePreset (if model.Period = Preset LastThree then LastSix else LastThree))
                  "Erneut laden", (fun _ -> RetryLoad) ]
            let current = report [ uncategorized 1m 2m ]
            for a in steps do
                for b in steps do
                    for c in steps do
                        let final, loads =
                            [ a; b; c ]
                            |> List.fold
                                (fun (model, loads) (_, message) ->
                                    let next = update (message model) model
                                    next, next.Load :: loads)
                                (entered, [ entered.Load ])
                        let label = [ a; b; c ] |> List.map fst |> String.concat ", "
                        Expect.equal (List.distinct loads) loads $"{label}: jede Anfrage hat ihre eigene Nummer"
                        for late in [ Ok answer; Error "veraltet" ] do
                            let old = loads.Tail |> List.map (fun load -> Loaded (load, late))
                            let latest = Loaded (final.Load, Ok current)
                            for order in [ latest :: old; old @ [ latest ] ] do
                                let shown = order |> List.fold (fun model message -> update message model) final
                                Expect.equal shown.Report (Success current) label
        }

        test "Die Seite ist bereit, sobald der Report nicht mehr lädt" {
            Expect.isFalse (State.isPageReady (root entered)) "lädt"
            Expect.isTrue (State.isPageReady (root loaded)) "geladen"
            Expect.isTrue (State.isPageReady (root { entered with Report = Failure "x" })) "Fehler ist auch fertig"
        }

        test "„Frei“ behält die Monate ohne neue Anfrage" {
            let custom, none = step ChooseCustom loaded
            Expect.isEmpty none "keine Anfrage"
            Expect.equal custom.Period (Custom (m 2025 12, m 2026 11)) "dieselben Monate"
        }

        test "Nach einem Fehler lädt „Erneut laden“ denselben Zeitraum" {
            let failed = update (Loaded (entered.Load, Error "nicht lesbar")) entered
            Expect.equal failed.Report (Failure "nicht lesbar") "Meldung"
            let again, cmd = step RetryLoad failed
            Expect.isNonEmpty cmd "lädt"
            Expect.equal (queryOf again) (queryOf failed) "derselbe Zeitraum"
        }

        test "Die erste Buchung bleibt bekannt, auch wenn eine spätere Antwort sie nicht nennt" {
            let known = loadedWith { answer with LedgerStartsIn = Some "2025-03-01" }
            Expect.equal known.FirstBooking (Some (m 2025 3)) "genannt"
            let moved = update (ChoosePreset LastThree) known
            Expect.equal (update (Loaded (moved.Load, Ok answer)) moved).FirstBooking (Some (m 2025 3)) "behalten"
        }

        test "Eine Zeile öffnet ihre Einzelheiten ohne neue Anfrage" {
            let opened, cmd = step (SelectRow (rowKey food)) { loaded with MenuOpen = true }
            Expect.isEmpty cmd "keine Anfrage"
            Expect.equal (selectedRow opened) (Some food) "die Zeile"
            Expect.isFalse opened.MenuOpen "das Menü schließt"
            Expect.equal (selectedRow (update (SelectRow "ohne-kategorie") opened)) (Some (uncategorized 9m 1m)) "„Ohne Kategorie“"
            let closed, focus = step CloseDetail opened
            Expect.isNone (selectedRow closed) "× schließt"
            Expect.isNonEmpty focus "der Fokus geht zurück auf die Zeile"
            Expect.isEmpty (step CloseDetail closed |> snd) "ohne Wahl kein Fokus"
        }

        test "Esc schließt zuerst das Menü, dann die Einzelheiten, und nennt den Auslöser für den Fokus" {
            let both = { selected with MenuOpen = true }
            Expect.equal (escapeTarget both) (Some "[data-testid=\"report-period\"]") "Menüknopf"
            let menuClosed = update DismissedByEscape both
            Expect.equal (menuClosed.MenuOpen, menuClosed.Selected) (false, selected.Selected) "nur das Menü"
            Expect.equal (escapeTarget menuClosed) (Some $"[data-trend-row=\"{categoryId}\"]") "die Zeile"
            let closed = update DismissedByEscape menuClosed
            Expect.isNone closed.Selected "die Einzelheiten"
            Expect.isNone (escapeTarget closed) "nichts mehr offen"
        }

        test "„<n> weitere zeigen“ klappt nur seinen Abschnitt auf" {
            let opened = update (ShowAllRows LessSpent) loaded
            Expect.equal opened.Expanded (Set.singleton LessSpent) "nur dieser"
        }

        test "Beide Sprünge öffnen das Kassenbuch mit genau der Kategorie und ihrem Zeitraum, ohne die Filter von vorher" {
            let start =
                { root selected with
                    Ledger =
                        { (root selected).Ledger with
                            OnlyNeedsReview = true
                            Filters = { Components.Ledger.Types.noFilters with Search = Some "Rewe"; AmountMin = Some 5m } } }
            for side, first, last in
                [ SideNow, DateTime(2025, 12, 1), DateTime(2026, 11, 30)
                  SideBefore, DateTime(2024, 12, 1), DateTime(2025, 11, 30) ] do
                let model, cmd = State.update (State.TrendMsg (ShowInLedger side)) start
                Expect.equal
                    model.Ledger.Filters
                    { Components.Ledger.Types.noFilters with CategoryIds = Set.singleton categoryId; DateRange = range first last }
                    $"{side}"
                Expect.isFalse model.Ledger.OnlyNeedsReview "Chip „Zu prüfen“ aus"
                Expect.contains (dispatched cmd) (State.NavigateTo Ledger) "ins Kassenbuch, ein neuer Eintrag im Verlauf"
        }

        test "„Ohne Kategorie“ springt mit dem Chip, ohne gewählte Zeile bleibt die Seite stehen" {
            let chosen = update (SelectRow "ohne-kategorie") loaded
            Expect.equal
                (ledgerFilters chosen SideNow)
                (Some { Components.Ledger.Types.noFilters with WithoutCategory = true; DateRange = range (DateTime(2025, 12, 1)) (DateTime(2026, 11, 30)) })
                "Chip und Zeitraum"
            Expect.isEmpty (dispatched (State.update (State.TrendMsg (ShowInLedger SideNow)) (root loaded) |> snd)) "nichts"
        }

        test "Die Sprünge nennen ihren Zeitraum" {
            Expect.equal (ledgerText selected SideNow) "Dez 2025 – Nov 2026 im Kassenbuch zeigen →" "jetzt"
            Expect.equal (ledgerText selected SideBefore) "Dez 2024 – Nov 2025 im Kassenbuch zeigen →" "davor"
        }

        test "Die große Buchung öffnet sich im Kassenbuch" {
            let _, cmd = State.update (State.TrendMsg (OpenBooking bookingId)) (root selected)
            Expect.equal (dispatched cmd) [ State.NavigateTo (LedgerEntry bookingId) ] "die Buchung"
        }
    ]
