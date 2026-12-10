module Tests.ReportsClientTests

// budgeting-jjy6p: die Seite „Reports“ mit dem Report „Einnahmen und Ausgaben“. Zeitraum (Vorgaben, ‹ ›, Frei), die
// Sätze unter dem Kopf, der Kategorienfilter samt Summen, das Klappen je Gerät, Töne und Format der Beträge und das
// Laden mit Nummer unter .NET. Die Aufrufe hinter `update` liegen in Lambdas und laufen hier nie.
// Alle Beträge, Namen und Ids sind erfunden.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Reports.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

/// Monat als Zahl (Jahr, Monat).
let private m (year: int) (month: int) : MonthIndex = year * 12 + month - 1

let private december2026 = m 2026 12
let private march2026 = m 2026 3

let private range (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) =
    let first, last = periodRange current firstBooking period
    monthKeyOf first, monthKeyOf last

// ============================================
// Zeitraum
// ============================================

[<Tests>]
let periodTests =
    testList "Report Einnahmen und Ausgaben: Zeitraum" [
        testCase "die Vorgaben rechnen vom laufenden Monat, „Dieses Jahr“ endet mit ihm" <| fun () ->
            Expect.equal (range december2026 None (Preset LastThree)) ("2026-10-01", "2026-12-01") "3 Monate"
            Expect.equal (range december2026 None (Preset LastSix)) ("2026-07-01", "2026-12-01") "der laufende und die fünf davor"
            Expect.equal (range december2026 None (Preset LastTwelve)) ("2026-01-01", "2026-12-01") "12 Monate"
            Expect.equal (range march2026 None (Preset LastSix)) ("2025-10-01", "2026-03-01") "über den Jahreswechsel"
            Expect.equal (range march2026 None (Preset ThisYear)) ("2026-01-01", "2026-03-01") "Januar bis März"
            Expect.equal (range march2026 None (Preset LastYear)) ("2025-01-01", "2025-12-01") "das ganze Vorjahr"

        testCase "„Alles“ beginnt mit der ersten Buchung und umfasst höchstens 120 Monate" <| fun () ->
            Expect.equal (range december2026 (Some (m 2021 1)) (Preset Everything)) ("2021-01-01", "2026-12-01") "ab Jan 2021"
            Expect.equal (range december2026 (Some (m 2010 5)) (Preset Everything)) ("2017-01-01", "2026-12-01") "die letzten 120 Monate"
            Expect.equal (range december2026 None (Preset Everything)) ("2026-12-01", "2026-12-01") "ohne Buchung nur der laufende Monat"

        testCase "die Vorgaben rücken am Monatsersten weiter" <| fun () ->
            let lastDay = initAt (DateTime(2026, 11, 30))
            let firstDay = initAt (DateTime(2026, 12, 1))
            Expect.equal (queryOf lastDay.CurrentMonth None lastDay.Period) { FirstMonth = "2026-06-01"; LastMonth = "2026-11-01" } "am 30. November"
            Expect.equal (queryOf firstDay.CurrentMonth None firstDay.Period) { FirstMonth = "2026-07-01"; LastMonth = "2026-12-01" } "am 1. Dezember"

        testCase "‹ verschiebt um die Länge nach vorn und macht den Zeitraum frei, › bis höchstens zum laufenden Monat" <| fun () ->
            let earlier = shiftPeriod -1 december2026 None (Preset LastSix)
            Expect.equal earlier (Custom (m 2026 1, m 2026 6)) "Jan bis Jun"
            Expect.equal (periodName earlier) "Frei" "Name im Knopf"
            Expect.equal (shiftPeriod 1 december2026 None earlier) (Custom (m 2026 7, m 2026 12)) "zurück"
            Expect.equal (shiftPeriod 1 december2026 None (Custom (m 2026 4, m 2026 9))) (Custom (m 2026 7, m 2026 12)) "nie über den laufenden Monat"

        testCase "› ist gesperrt, solange der Zeitraum den laufenden Monat enthält" <| fun () ->
            for preset in [ LastThree; LastSix; LastTwelve; ThisYear; Everything ] do
                Expect.isFalse (canShiftLater december2026 None (Preset preset)) (periodName (Preset preset))
            Expect.isTrue (canShiftLater december2026 None (Preset LastYear)) "Letztes Jahr"
            Expect.isTrue (canShiftLater december2026 None (Custom (m 2026 1, m 2026 11))) "endet im November"

        testCase "„Von“ und „Bis“ halten die Reihenfolge und höchstens 120 Monate" <| fun () ->
            let period = Custom (m 2026 7, m 2026 12)
            Expect.equal (withFrom december2026 None period (m 2026 3)) (Custom (m 2026 3, m 2026 12)) "früher beginnen"
            Expect.equal (withFrom december2026 None (Custom (m 2026 1, m 2026 3)) (m 2026 5)) (Custom (m 2026 5, m 2026 5)) "Bis rückt auf Von"
            Expect.equal (withTo december2026 None period (m 2026 4)) (Custom (m 2026 4, m 2026 4)) "Von rückt auf Bis"
            Expect.equal (withTo december2026 None (Custom (m 2010 1, m 2010 2)) (m 2026 12)) (Custom (m 2017 1, m 2026 12)) "Von gekürzt auf 120 Monate"
            Expect.equal (withFrom december2026 None (Custom (m 2026 11, m 2026 12)) (m 2010 1)) (Custom (m 2010 1, m 2019 12)) "Bis gekürzt auf 120 Monate"
            Expect.equal (withTo december2026 None period (m 2027 3)) (Custom (m 2026 7, m 2026 12)) "nie nach dem laufenden Monat"

        testCase "rechts im Menü steht der Zeitraum jeder Vorgabe" <| fun () ->
            let hint = presetHint december2026 (Some (m 2021 1))
            Expect.equal
                ([ LastThree; LastSix; LastTwelve; ThisYear; LastYear; Everything ] |> List.map hint)
                [ "Okt – Dez"; "Jul – Dez"; "Jan – Dez"; "2026"; "2025"; "ab Jan 2021" ]
                "Skizze Board E"
            Expect.equal (presetHint december2026 None Everything) "" "ohne bekannte erste Buchung"

        testCase "der Knopf nennt den Zeitraum kurz, über den Jahreswechsel mit beiden Jahren" <| fun () ->
            Expect.equal (spanText (m 2026 7) (m 2026 12)) "Jul – Dez 2026" "ein Jahr"
            Expect.equal (spanText (m 2025 11) (m 2026 2)) "Nov 2025 – Feb 2026" "zwei Jahre"
            Expect.equal (spanText (m 2026 12) (m 2026 12)) "Dez 2026" "ein Monat"

        testCase "die Monate für „Von“ und „Bis“ reichen von der ersten Buchung bis zum laufenden Monat" <| fun () ->
            let choices = monthChoices december2026 (Some (m 2024 2)) (Preset LastSix)
            Expect.equal (List.head choices, List.last choices) (m 2024 2, december2026) "erste Buchung bis heute"
            let early = monthChoices december2026 None (Custom (m 2020 1, m 2020 3))
            Expect.equal (List.head early) (m 2020 1) "ein früherer Zeitraum bleibt wählbar"
    ]

// ============================================
// Texte
// ============================================

let private month (key: string) (kind: MonthKind) : ReportMonth = { Month = key; Kind = kind }

let private julyToDecember =
    [ for i in 7..11 -> month $"2026-{(string i).PadLeft(2, '0')}-01" PastMonth ] @ [ month "2026-12-01" CurrentMonth ]

[<Tests>]
let textTests =
    testList "Report Einnahmen und Ausgaben: Texte" [
        testCase "der Satz unter dem Kopf nennt Ø, laufenden Monat und Gelb" <| fun () ->
            Expect.equal
                (noteText julyToDecember)
                "Beträge in €. Ø über die 5 vollen Monate Jul bis Nov, Dezember läuft und zählt nicht mit. Gelb: deutlich über dem eigenen Ø."
                "Skizze Board A ohne den Satz zum Klick"

        testCase "ohne laufenden Monat entfällt dessen Teil, ohne vollen Monat der Teil zum Ø und zu Gelb" <| fun () ->
            Expect.equal
                (noteText [ month "2025-11-01" PastMonth; month "2025-12-01" PastMonth; month "2026-01-01" PastMonth ])
                "Beträge in €. Ø über die 3 vollen Monate Nov 2025 bis Jan 2026. Gelb: deutlich über dem eigenen Ø."
                "nur volle Monate, über den Jahreswechsel"
            Expect.equal (noteText [ month "2026-12-01" CurrentMonth ]) "Beträge in €. Dezember läuft und zählt nicht mit." "nur der laufende"
            Expect.equal
                (noteText [ month "2026-11-01" PastMonth; month "2026-12-01" CurrentMonth ])
                "Beträge in €. Ø über den vollen Monat Nov, Dezember läuft und zählt nicht mit. Gelb: deutlich über dem eigenen Ø."
                "ein voller Monat"

        testCase "am Handy steht der Zeitraum mit dem Hinweis zum Wischen" <| fun () ->
            Expect.equal (mobileNoteText (m 2026 7) (m 2026 12)) "Jul – Dez 2026, Beträge in €. Nach rechts wischen für ältere Monate." "Skizze Board C"

        testCase "die Spaltenköpfe: Monat mit Jahr, der laufende mit „· läuft“, Ø mit Zahl der vollen Monate" <| fun () ->
            Expect.equal (monthHeader (month "2026-07-01" PastMonth)) ("Jul 2026", None) "voller Monat"
            Expect.equal (monthHeader (month "2026-12-01" CurrentMonth)) ("Dez", Some "· läuft") "laufender Monat"
            Expect.equal (averageHeader 5) "Ø 5 Mon." "mit vollen Monaten"
            Expect.equal (averageHeader 0) "Ø" "ohne vollen Monat"

        testCase "Beträge ohne €-Zeichen im deutschen Format, Minus als „−“, Netto mit „+“" <| fun () ->
            Expect.equal (amountText false 1150m) "1.150,00" "Tausender"
            Expect.equal (amountText false 1234567.5m) "1.234.567,50" "Millionen"
            Expect.equal (amountText false 0m) "0,00" "Null"
            Expect.equal (amountText false -120m) "−120,00" "Erstattung"
            Expect.equal (amountText true 2876.91m) "+2.876,91" "Netto positiv"
            Expect.equal (amountText true -1335.49m) "−1.335,49" "Netto negativ"
            Expect.equal (amountText true 0m) "0,00" "Netto null ohne Vorzeichen"
            Expect.equal (amountText false 12.345m) "12,35" "halber Cent kaufmännisch"

        testCase "Töne: Null gedämpft, Ausreißer gelb, Erstattung weich ohne Rot, Netto grün und rot" <| fun () ->
            Expect.equal (amountTone false false false 0m) AmountMuted "0,00"
            Expect.equal (amountTone false false true 312.4m) AmountOutlier "Ausreißer"
            Expect.equal (amountTone false false false -120m) AmountSoft "mehr Erstattung als Ausgabe"
            Expect.equal (amountTone false true false 31m) AmountSoft "laufender Monat oder Ø einer Kategorie"
            Expect.equal (amountTone false false false 86m) AmountPlain "gewöhnlich"
            Expect.equal (amountTone true false false 10m) AmountGain "Netto positiv"
            Expect.equal (amountTone true true false -10m) AmountLoss "Netto negativ, auch im laufenden Monat"
    ]

// ============================================
// Kategorienfilter
// ============================================

let private q4 = [ month "2026-10-01" PastMonth; month "2026-11-01" PastMonth; month "2026-12-01" CurrentMonth ]
let private food, dining, fuel = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()

let private row (id: Guid option) (name: string) (amounts: decimal list) : ExpenseRow =
    { CategoryId = id; Name = name; Figures = figuresOf q4 amounts; Outliers = [] }

let private sample : IncomeExpenseReport =
    let everyday = [ row (Some food) "Lebensmittel" [ 100m; 200m; 50m ]; row (Some dining) "Essen auswärts" [ 30m; 0m; 9m ] ]
    let mobility = [ row (Some fuel) "Tanken" [ 60m; 61m; 0m ] ]
    let sum rows = rows |> List.map (fun r -> r.Figures.ByMonth |> List.map (fun x -> x.Amount)) |> List.reduce (List.map2 (+))
    let income = [ 1000m; 1000m; 0m ]
    let expenses = List.map2 (+) (List.map2 (+) (sum everyday) (sum mobility)) [ 0m; 5m; 0m ]
    { Months = q4
      FullMonths = 2
      FirstBookingMonth = Some "2024-02-01"
      Income = [ { Payee = Some "Arbeitgeber"; Figures = figuresOf q4 income } ]
      IncomeSum = figuresOf q4 income
      Expenses =
        [ { Name = "Alltag"; Categories = everyday; Sum = figuresOf q4 (sum everyday) }
          { Name = "Mobilität"; Categories = mobility; Sum = figuresOf q4 (sum mobility) } ]
      Uncategorized = Some (row None "Ohne Kategorie" [ 0m; 5m; 0m ])
      ExpenseSum = figuresOf q4 expenses
      Net = figuresOf q4 (List.map2 (-) income expenses) }

let private amounts (figures: ReportFigures) = figures.ByMonth |> List.map (fun x -> x.Amount)

[<Tests>]
let filterTests =
    testList "Report Einnahmen und Ausgaben: Kategorienfilter" [
        testCase "eine abgewählte Kategorie fehlt in der Zeile, der Gruppensumme, der Summe der Ausgaben und im Netto" <| fun () ->
            let shown = withoutCategories (Set.ofList [ dining ]) sample
            let everyday = shown.Expenses.Head
            Expect.equal (everyday.Categories |> List.map (fun c -> c.Name)) [ "Lebensmittel" ] "Zeile weg"
            Expect.equal (amounts everyday.Sum) [ 100m; 200m; 50m ] "Gruppensumme"
            Expect.equal everyday.Sum.Average (Some (eur 150m)) "Ø der Gruppe neu über die vollen Monate"
            Expect.equal (amounts shown.ExpenseSum) [ 160m; 266m; 50m ] "mit Mobilität und „Ohne Kategorie“"
            Expect.equal (amounts shown.Net) [ 840m; 734m; -50m ] "Netto"
            Expect.equal shown.Net.Total (eur 1524m) "Summe Netto"

        testCase "eine Gruppe ohne gewählte Kategorie fällt weg, „Ohne Kategorie“ bleibt" <| fun () ->
            let shown = withoutCategories (Set.ofList [ fuel ]) sample
            Expect.equal (shown.Expenses |> List.map (fun g -> g.Name)) [ "Alltag" ] "Mobilität weg"
            Expect.isSome shown.Uncategorized "bleibt"

        testCase "ohne Abwahl bleibt der Report, wie der Server ihn rechnet" <| fun () ->
            Expect.equal (withoutCategories Set.empty sample) sample "unverändert"

        testCase "der Durchschnitt nach dem Filter rundet wie der Server" <| fun () ->
            let months = Server.Budgeting.Domain.reportMonths (DateTime(2051, 1, 1)) (DateTime(2051, 4, 1)) (DateOnly(2051, 4, 10))
            for values in [ [ 0.01m; 0.02m; 0m; 9m ]; [ -0.01m; -0.02m; 0m; 0m ]; [ 100m; 0.05m; 33.33m; 1m ]; [ 1m; 1m; 1m; 1m ] ] do
                Expect.equal (figuresOf months values) (Server.Budgeting.Domain.reportFigures months values) $"%A{values}"

        testCase "der Knopf zählt die gewählten Kategorien" <| fun () ->
            Expect.equal (categoryButtonText Set.empty (Some sample)) "Alle Kategorien" "alle"
            Expect.equal (categoryButtonText (Set.ofList [ fuel ]) (Some sample)) "2 Kategorien" "zwei"
            Expect.equal (categoryButtonText (Set.ofList [ fuel; dining ]) (Some sample)) "1 Kategorie" "Einzahl"
            Expect.equal (categoryButtonText (Set.ofList [ Guid.NewGuid() ]) (Some sample)) "Alle Kategorien" "fremde Abwahl zählt nicht"
            Expect.equal (selectionCounts (Set.ofList [ fuel ]) sample) (2, 3) "„2 von 3“"

        testCase "ein Gruppen-Kästchen wählt alle ab, wenn alle gewählt sind, sonst alle an" <| fun () ->
            Expect.equal (toggleGroup Set.empty [ food; dining ]) (Set.ofList [ food; dining ]) "alle ab"
            Expect.equal (toggleGroup (Set.ofList [ dining; fuel ]) [ food; dining ]) (Set.ofList [ fuel ]) "teilweise: alle an"
            Expect.equal (groupCountText 3 3) "3" "alle"
            Expect.equal (groupCountText 1 2) "1 von 2" "teilweise"

        testCase "die Suche findet Kategorie und Gruppe ohne Groß- und Kleinschreibung" <| fun () ->
            Expect.isTrue (matchesSearch "essen" "Alltag" "Essen auswärts") "Name"
            Expect.isTrue (matchesSearch " ALLTAG" "Alltag" "Drogerie") "Gruppe"
            Expect.isFalse (matchesSearch "tank" "Alltag" "Drogerie") "kein Treffer"
    ]

// ============================================
// Klappen und Laden
// ============================================

let private update msg model = Components.Reports.State.update msg model |> fst

let private run (msgs: Msg list) (model: Model) : Model = msgs |> List.fold (fun current msg -> update msg current) model

let private entered = update (Entered (DateTime(2026, 12, 10))) (initAt (DateTime(2026, 12, 10)))

[<Tests>]
let stateTests =
    testList "Report Einnahmen und Ausgaben: Zustand der Seite" [
        testCase "am PC ist beim Start alles offen, am Handy nur „Ausgaben“; ein Tipp kehrt es um" <| fun () ->
            for fold in [ IncomeSection; ExpenseSection; GroupFold "Alltag" ] do
                Expect.isTrue (isOpen true Set.empty fold) $"PC %A{fold}"
            Expect.isFalse (isOpen false Set.empty IncomeSection) "Handy Einnahmen zu"
            Expect.isFalse (isOpen false Set.empty (GroupFold "Alltag")) "Handy Gruppe zu"
            Expect.isTrue (isOpen false Set.empty ExpenseSection) "Handy Ausgaben offen"
            let toggled = run [ ToggleFold (GroupFold "Alltag") ] entered
            Expect.isTrue (isOpen false toggled.Toggled (GroupFold "Alltag")) "Handy aufgeklappt"
            Expect.isFalse (isOpen true toggled.Toggled (GroupFold "Alltag")) "PC zugeklappt"

        testCase "beim Betreten: „Letzte 6 Monate“, alle Kategorien, es lädt" <| fun () ->
            Expect.equal entered.Period (Preset LastSix) "Zeitraum"
            Expect.isTrue entered.Excluded.IsEmpty "alle Kategorien"
            Expect.isTrue (RemoteData.isLoading entered.Report) "Skeleton"

        testCase "eine späte Antwort eines älteren Zeitraums gilt nicht, in jeder Reihenfolge" <| fun () ->
            let older = { sample with FirstBookingMonth = Some "2020-01-01" }
            let newer = { sample with FirstBookingMonth = Some "2024-02-01" }
            let first = entered.Load
            let switched = update (ChoosePreset LastTwelve) entered
            let second = switched.Load
            Expect.notEqual first second "neue Nummer"
            for answers in [ [ Loaded (first, Ok older); Loaded (second, Ok newer) ]; [ Loaded (second, Ok newer); Loaded (first, Ok older) ] ] do
                let final = run answers switched
                Expect.equal final.Report (Success newer) "die Antwort des neuen Zeitraums"
                Expect.equal final.FirstBooking (Some (m 2024 2)) "erste Buchung aus ihr"
            let failedLate = run [ Loaded (second, Ok newer); Loaded (first, Error "kaputt") ] switched
            Expect.equal failedLate.Report (Success newer) "ein später Fehler ebenso nicht"

        testCase "ein Fehler zeigt „Erneut laden“, das lädt denselben Zeitraum mit neuer Nummer" <| fun () ->
            let failed = update (Loaded (entered.Load, Error "nicht lesbar")) entered
            Expect.equal failed.Report (Failure "nicht lesbar") "Fehler"
            let retried = update RetryLoad failed
            Expect.isTrue (RemoteData.isLoading retried.Report) "lädt"
            Expect.equal retried.Period failed.Period "gleicher Zeitraum"
            Expect.isGreaterThan retried.Load failed.Load "neue Nummer"

        testCase "eine Vorgabe schließt das Menü; › tut nichts, solange der laufende Monat drin ist" <| fun () ->
            let chosen = run [ OpenMenu PeriodMenu; ChoosePreset LastThree ] entered
            Expect.isNone chosen.Menu "Menü zu"
            Expect.equal chosen.Period (Preset LastThree) "gewählt"
            Expect.equal (update ShiftLater chosen) chosen "gesperrt"
            let earlier = update ShiftEarlier chosen
            Expect.equal earlier.Period (Custom (m 2026 7, m 2026 9)) "‹"
            Expect.equal (update ShiftLater earlier).Period (Custom (m 2026 10, m 2026 12)) "›"

        testCase "„Frei“ übernimmt den aktuellen Zeitraum ohne neues Laden" <| fun () ->
            let custom = update ChooseCustom entered
            Expect.equal custom.Period (Custom (m 2026 7, m 2026 12)) "Jul bis Dez"
            Expect.equal custom.Load entered.Load "kein neues Laden"

        testCase "Kategorien, offene Gruppen und Zeitraum bleiben beim Wechsel des Zeitraums, Betreten beginnt neu" <| fun () ->
            let loaded = update (Loaded (entered.Load, Ok sample)) entered
            let changed = run [ ToggleCategory fuel; ToggleFold (GroupFold "Alltag"); ChoosePreset LastThree ] loaded
            Expect.equal changed.Excluded (Set.ofList [ fuel ]) "Abwahl bleibt"
            Expect.equal changed.Toggled (Set.ofList [ GroupFold "Alltag" ]) "Klappen bleibt"
            let again = update (Entered (DateTime(2026, 12, 11))) changed
            Expect.isTrue again.Excluded.IsEmpty "neu: alle Kategorien"
            Expect.isTrue again.Toggled.IsEmpty "neu: Stand des Geräts"
            Expect.equal again.Period (Preset LastSix) "neu: Letzte 6 Monate"
            Expect.isGreaterThan again.Load changed.Load "eine Antwort von vorher gilt nicht mehr"

        testCase "Esc bei offenem Menü gibt den Fokus an dessen Auslöser, sonst nichts" <| fun () ->
            Expect.equal (escapeFocusTarget "Escape" (Some PeriodMenu)) (Some "report-period") "Zeitraum"
            Expect.equal (escapeFocusTarget "Escape" (Some CategoryMenu)) (Some "report-categories") "Kategorien"
            Expect.isNone (escapeFocusTarget "Escape" None) "ohne Menü"
            Expect.isNone (escapeFocusTarget "Enter" (Some PeriodMenu)) "andere Taste"

        testCase "„Keine“ wählt alle Kategorien des Reports ab, „Alle“ wieder an" <| fun () ->
            let loaded = update (Loaded (entered.Load, Ok sample)) entered
            let none = update SelectNoCategories loaded
            Expect.equal none.Excluded (Set.ofList [ food; dining; fuel ]) "alle ab"
            Expect.equal (categoryButtonText none.Excluded (Some sample)) "0 Kategorien" "Knopf"
            Expect.isTrue (update SelectAllCategories none).Excluded.IsEmpty "alle an"
    ]
