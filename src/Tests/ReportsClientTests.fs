module Tests.ReportsClientTests

// budgeting-jjy6p: die Seite „Reports“ mit dem Report „Einnahmen und Ausgaben“. Zeitraum (Vorgaben, ‹ ›, Frei), die
// Sätze unter dem Kopf, der Kategorienfilter samt Summen, das Klappen samt Schalter für alle Gruppen, Töne und Format der Beträge und das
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
                "Beträge in €. Ø über die 5 vollen Monate Jul bis Nov, Dezember läuft und zählt nicht mit. Gelb: deutlich über dem eigenen Ø. Ein Klick auf einen Betrag zeigt seine Buchungen."
                "Skizze Board B"

        testCase "ohne laufenden Monat entfällt dessen Teil, ohne vollen Monat der Teil zum Ø und zu Gelb" <| fun () ->
            Expect.equal
                (noteText [ month "2025-11-01" PastMonth; month "2025-12-01" PastMonth; month "2026-01-01" PastMonth ])
                "Beträge in €. Ø über die 3 vollen Monate Nov 2025 bis Jan 2026. Gelb: deutlich über dem eigenen Ø. Ein Klick auf einen Betrag zeigt seine Buchungen."
                "nur volle Monate, über den Jahreswechsel"
            Expect.equal (noteText [ month "2026-12-01" CurrentMonth ]) "Beträge in €. Dezember läuft und zählt nicht mit. Ein Klick auf einen Betrag zeigt seine Buchungen." "nur der laufende"
            Expect.equal
                (noteText [ month "2026-11-01" PastMonth; month "2026-12-01" CurrentMonth ])
                "Beträge in €. Ø über den vollen Monat Nov, Dezember läuft und zählt nicht mit. Gelb: deutlich über dem eigenen Ø. Ein Klick auf einen Betrag zeigt seine Buchungen."
                "ein voller Monat"

        testCase "am Handy steht der Zeitraum mit dem Hinweis zum Wischen und zu Gelb, ohne vollen Monat ohne Gelb" <| fun () ->
            Expect.equal
                (mobileNoteText (m 2026 7) (m 2026 12) julyToDecember)
                "Jul – Dez 2026, Beträge in €. Nach rechts wischen für ältere Monate. Gelb: deutlich über dem eigenen Ø."
                "Skizze Board C, dazu Gelb wie am PC"
            Expect.equal
                (mobileNoteText (m 2026 12) (m 2026 12) [ month "2026-12-01" CurrentMonth ])
                "Dez 2026, Beträge in €. Nach rechts wischen für ältere Monate."
                "nur der laufende Monat: ohne Ø kein Ausreißer"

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

/// Das Beispiel, wie der Server es rechnet (`Domain.incomeExpenseReport`), damit kein Test das Client-eigene
/// `figuresOf` mit sich selbst vergleicht. „Essen auswärts“ und „Alltag“ haben einen Ø mit halbem Cent (15,005 und
/// 165,005), der kaufmännisch aufrundet.
let private sample : IncomeExpenseReport =
    let day (month: int) = DateTime(2026, month, 1)
    let spent (pairs: (int * decimal) list) = pairs |> List.map (fun (month, amount) -> day month, eur -amount)
    Server.Budgeting.Domain.incomeExpenseReport
        { Months = Server.Budgeting.Domain.reportMonths (day 10) (day 12) (DateOnly(2026, 12, 10))
          FirstBooking = Some (DateTime(2024, 2, 13))
          Income = [ Some "Arbeitgeber", day 10, eur 1000m; Some "Arbeitgeber", day 11, eur 1000m ]
          Groups = [ "Alltag", [ food, "Lebensmittel"; dining, "Essen auswärts" ]; "Mobilität", [ fuel, "Tanken" ] ]
          Activity =
            Map.ofList
                [ food, spent [ 10, 100m; 11, 200m; 12, 50m ]
                  dining, spent [ 10, 30.01m; 12, 9m ]
                  fuel, spent [ 10, 60m; 11, 61m ] ]
          Uncategorized = spent [ 11, 5m ] }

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
            Expect.equal (sample.Expenses.Head.Categories.[1].Figures.Average) (Some (eur 15.01m)) "halber Cent im Beispiel"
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

let private labels (rows: TableRow list) = rows |> List.map (fun r -> r.Label)

let private rowNamed (label: string) (rows: TableRow list) = rows |> List.find (fun r -> r.Label = label)

/// Alles offen: „Einnahmen“ umgekehrt, der Schalter auf allen Gruppen.
let private allOpen : Folds = { AllGroups = true; Toggled = Set.ofList [ IncomeSection ] }

let private update msg model = Components.Reports.State.update msg model |> fst

let private run (msgs: Msg list) (model: Model) : Model = msgs |> List.fold (fun current msg -> update msg current) model

let private entered = update (Entered (DateTime(2026, 12, 10))) (initAt (DateTime(2026, 12, 10)))

/// Der Schalter im Kopf, wie die Seite ihn zeigt.
let private toggleOf (model: Model) : GroupsToggle option = groupsToggleFor model.Folds (shownGroupNames (shownReport model))

/// Nach der ersten Antwort: die erste Buchung (Feb 2024) ist bekannt.
let private loaded = update (Loaded (entered.Load, Ok sample)) entered

[<Tests>]
let stateTests =
    testList "Report Einnahmen und Ausgaben: Zustand der Seite" [
        // budgeting-ys1w7: am PC wie am Handy beginnt die Seite mit „Einnahmen“ zu, „Ausgaben“ offen, jede Gruppe zu.
        testCase "beim Start ist am PC wie am Handy „Einnahmen“ zu, „Ausgaben“ offen und jede Gruppe eine Zeile mit Summe" <| fun () ->
            let loadedNow = update (Loaded (entered.Load, Ok sample)) entered
            for desktop in [ true; false ] do
                let device = if desktop then "PC" else "Handy"
                let rows = tableRows desktop loadedNow.Folds false sample
                Expect.equal (rowNamed "Einnahmen" rows).Kind (SectionRow (IncomeSection, false)) $"{device}: Einnahmen zu"
                Expect.isNonEmpty (rowNamed "Einnahmen" rows).Cells $"{device}: Summe im Kopf der Einnahmen"
                Expect.equal (rowNamed "Ausgaben" rows).Kind (SectionRow (ExpenseSection, true)) $"{device}: Ausgaben offen"
                Expect.equal
                    (labels rows)
                    [ "Einnahmen"; "Ausgaben"; "Alltag"; "Mobilität"; "Ohne Kategorie"; "Summe Ausgaben"; "Netto" ]
                    $"{device}: Gruppen zu, keine Kategoriezeilen"
                Expect.equal (rowNamed "Alltag" rows).Kind (GroupRow (GroupFold "Alltag", false)) $"{device}: Gruppe zu"
                Expect.isNonEmpty (rowNamed "Alltag" rows).Cells $"{device}: Gruppe mit Summe"

        // budgeting-ys1w7: der Schalter im Kopf. Die Regel über mehrere Nachrichten prüft `foldWalkTests`.
        testCase "„Alle Gruppen aufklappen“ öffnet jede Gruppe und „Ausgaben“, „Alle Gruppen zuklappen“ schließt nur die Gruppen" <| fun () ->
            let start = update (Loaded (entered.Load, Ok sample)) entered
            Expect.equal (toggleOf start) (Some { Text = "Alle Gruppen aufklappen"; Opens = true }) "beim Start zu"
            let closedSection = run [ ToggleFold ExpenseSection; SetAllGroups true ] start
            Expect.isTrue (isOpen closedSection.Folds ExpenseSection) "Ausgaben wieder offen"
            Expect.equal (toggleOf closedSection) (Some { Text = "Alle Gruppen zuklappen"; Opens = false }) "alle offen"
            let closed = update (SetAllGroups false) closedSection
            Expect.isFalse (isOpen closed.Folds (GroupFold "Alltag")) "Alltag zu"
            Expect.isTrue (isOpen closed.Folds ExpenseSection) "Ausgaben bleiben offen"

        testCase "sind alle Gruppen einzeln offen, heißt der Knopf „zuklappen“, ist eine einzeln zu, wieder „aufklappen“" <| fun () ->
            let start = update (Loaded (entered.Load, Ok sample)) entered
            let each = run [ ToggleFold (GroupFold "Alltag"); ToggleFold (GroupFold "Mobilität") ] start
            Expect.equal (toggleOf each |> Option.map _.Text) (Some "Alle Gruppen zuklappen") "alle einzeln offen"
            let one = update (ToggleFold (GroupFold "Mobilität")) each
            Expect.equal (toggleOf one |> Option.map _.Text) (Some "Alle Gruppen aufklappen") "eine einzeln zu"
            Expect.isFalse
                (allGroupsOpen each.Folds (shownGroupNames (shownReport (update (ToggleCategory fuel) each)) @ [ "Neu" ]))
                "eine neue Gruppe ohne Schalter ist zu"

        testCase "nach „Alle Gruppen aufklappen“ ist auch eine Gruppe offen, die erst ein anderer Zeitraum bringt" <| fun () ->
            let leisure = row (Some (Guid.NewGuid())) "Kino" [ 12m; 0m; 8m ]
            let wider = { sample with Expenses = sample.Expenses @ [ { Name = "Freizeit"; Categories = [ leisure ]; Sum = leisure.Figures } ] }
            let switched = run [ SetAllGroups true; ChoosePreset LastTwelve ] (update (Loaded (entered.Load, Ok sample)) entered)
            let after = update (Loaded (switched.Load, Ok wider)) switched
            Expect.isTrue (isOpen after.Folds (GroupFold "Freizeit")) "Freizeit offen"
            Expect.isTrue (labels (tableRows true after.Folds false wider) |> List.contains "Kino") "Kategoriezeile steht"
            Expect.equal (toggleOf after |> Option.map _.Text) (Some "Alle Gruppen zuklappen") "Knopf: zuklappen"

        // Review zu budgeting-ys1w7: ohne gezeigte Gruppe tat ein Druck nichts außer den Text umzudrehen.
        testCase "den Schalter gibt es nur, wenn die Tabelle eine Gruppe zeigt: nicht beim Laden, nach einem Fehler und ohne gewählte Kategorie" <| fun () ->
            Expect.isNone (toggleOf entered) "beim Laden"
            Expect.isNone (toggleOf (update (Loaded (entered.Load, Error "nicht lesbar")) entered)) "nach einem Fehler"
            let start = update (Loaded (entered.Load, Ok sample)) entered
            Expect.isNone (toggleOf { start with Excluded = Set.ofList [ food; dining; fuel ] }) "„Keine Kategorie gewählt.“"
            Expect.isSome (toggleOf start) "mit Gruppen"
            Expect.isSome (toggleOf { start with Excluded = Set.ofList [ fuel ] }) "eine Gruppe bleibt"

        testCase "beim Betreten: „Letzte 6 Monate“, alle Kategorien, es lädt" <| fun () ->
            Expect.equal entered.Period (Preset LastSix) "Zeitraum"
            Expect.isTrue entered.Excluded.IsEmpty "alle Kategorien"
            Expect.isTrue (RemoteData.isLoading entered.Report) "Skeleton"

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
            Expect.equal changed.Folds.Toggled (Set.ofList [ GroupFold "Alltag" ]) "Klappen bleibt"
            let again = update (Entered (DateTime(2026, 12, 11))) (update (SetAllGroups true) changed)
            Expect.isTrue again.Excluded.IsEmpty "neu: alle Kategorien"
            Expect.equal again.Folds initialFolds "neu: Gruppen zu, nichts umgekehrt"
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

// ============================================
// Klappen über mehrere Nachrichten (budgeting-ys1w7, Doktrin Punkt 20)
// ============================================

/// Die Nachrichten der Aufzählung mit ihrem Namen für das Orakel.
let private foldSteps : (string * Msg) list =
    [ "Tipp Alltag", ToggleFold (GroupFold "Alltag")
      "Tipp Mobilität", ToggleFold (GroupFold "Mobilität")
      "Tipp Ausgaben", ToggleFold ExpenseSection
      "Tipp Einnahmen", ToggleFold IncomeSection
      "Schalter auf", SetAllGroups true
      "Schalter zu", SetAllGroups false ]

/// Alle Folgen der Länge `length` aus `foldSteps`.
let rec private foldSequences (length: int) : (string * Msg) list list =
    if length = 0 then [ [] ] else [ for earlier in foldSequences (length - 1) do for step in foldSteps -> earlier @ [ step ] ]

/// Das Orakel, nur aus den Namen der Schritte und ohne den Code unter Test: Eine Gruppe folgt dem letzten Schalter (ohne
/// Schalter zu), danach kehrt jeder Tipp auf sie um. „Ausgaben“ ist beim Start offen, „Schalter auf“ öffnet den
/// Abschnitt wieder, „Schalter zu“ lässt ihn, wie er ist, danach kehrt jeder Tipp um. „Einnahmen“ ist beim Start zu, nur
/// die Tipps darauf zählen.
let private expectedOpen (names: string list) (part: string) : bool =
    let after (isMark: string -> bool) =
        match names |> List.tryFindIndexBack isMark with
        | Some k -> Some names[k], List.skip (k + 1) names
        | None -> None, names
    let oddTaps (steps: string list) = (steps |> List.filter ((=) $"Tipp {part}") |> List.length) % 2 = 1
    match part with
    | "Ausgaben" -> not (oddTaps (snd (after ((=) "Schalter auf"))))
    | "Einnahmen" -> oddTaps names
    | _ ->
        let lastSwitch, rest = after (fun name -> name.StartsWith "Schalter")
        (lastSwitch = Some "Schalter auf") <> oddTaps rest

[<Tests>]
let foldWalkTests =
    testList "Report Einnahmen und Ausgaben: Klappen über mehrere Nachrichten" [
        testCase "jede Folge bis zur Länge 4 aus Tipps auf Gruppen und Abschnitte und dem Schalter klappt wie das Orakel" <| fun () ->
            let start = update (Loaded (entered.Load, Ok sample)) entered
            let parts = [ "Alltag", GroupFold "Alltag"; "Mobilität", GroupFold "Mobilität"; "Ausgaben", ExpenseSection; "Einnahmen", IncomeSection ]
            for length in 0..4 do
                for steps in foldSequences length do
                    let names = steps |> List.map fst
                    let model = run (steps |> List.map snd) start
                    let label = if names.IsEmpty then "Start" else String.concat " → " names
                    for part, fold in parts do
                        Expect.equal (isOpen model.Folds fold) (expectedOpen names part) $"{label}: {part}"
                    let allOpen = [ "Alltag"; "Mobilität"; "Ausgaben" ] |> List.forall (expectedOpen names)
                    Expect.equal
                        (toggleOf model)
                        (Some
                            { Text = (if allOpen then "Alle Gruppen zuklappen" else "Alle Gruppen aufklappen")
                              Opens = not allOpen })
                        $"{label}: Schalter"
    ]

// ============================================
// Späte Antworten (Doktrin Punkt 20)
// ============================================

/// Ein Wechsel des Zeitraums: nach `Before` (jedes Laden darin bekommt sofort seine Antwort) startet `First` ein Laden,
/// gleich danach `Switch` ein zweites. Die Antwort des ersten kann vor oder nach der des zweiten kommen.
type private PeriodSwitch = { Name: string; Before: Msg list; First: Msg; Switch: Msg }

let private periodSwitches : PeriodSwitch list =
    [ { Name = "‹"; Before = []; First = ShiftEarlier; Switch = ShiftEarlier }
      { Name = "› nach ‹"; Before = []; First = ShiftEarlier; Switch = ShiftLater }
      { Name = "Vorgabe"; Before = []; First = RetryLoad; Switch = ChoosePreset LastTwelve }
      { Name = "Von"; Before = [ ChooseCustom ]; First = ChooseTo (m 2026 11); Switch = ChooseFrom (m 2026 2) }
      { Name = "Bis"; Before = [ ChooseCustom ]; First = ChooseFrom (m 2026 4); Switch = ChooseTo (m 2026 10) }
      { Name = "Erneut laden"; Before = []; First = ChoosePreset LastThree; Switch = RetryLoad }
      { Name = "Betreten"; Before = []; First = ChoosePreset LastTwelve; Switch = Entered (DateTime(2026, 12, 11)) } ]

/// Eine Antwort mit eigener Markierung (Payee „Antwort <n>“): so erkennt der Test, welche Antwort gilt, ohne dem
/// getesteten Code zu glauben. Die erste Buchung bleibt die des Beispiels, damit keine Antwort neu laden lässt.
let private answer (n: int) : IncomeExpenseReport =
    { sample with Income = [ { Payee = Some $"Antwort {n}"; Figures = sample.IncomeSum } ] }

/// Wendet `msgs` an; startet eine davon ein Laden, kommt seine Antwort sofort.
let private settled (msgs: Msg list) (model: Model) : Model =
    msgs
    |> List.fold
        (fun current msg ->
            let next = update msg current
            if next.Load <> current.Load then update (Loaded (next.Load, Ok sample)) next else next)
        model

[<Tests>]
let lateAnswerTests =
    testList "Report Einnahmen und Ausgaben: späte Antworten" [
        for way in periodSwitches do
            testCase $"{way.Name}: es gilt die Antwort des zuletzt angefragten Zeitraums, in jeder Reihenfolge" <| fun () ->
                let before = settled way.Before loaded
                let first = update way.First before
                Expect.notEqual first.Load before.Load "der erste Schritt lädt"
                let second = update way.Switch first
                Expect.notEqual second.Load first.Load "der Wechsel lädt"
                for olderOk in [ true; false ] do
                    for newerOk in [ true; false ] do
                        for newerFirst in [ true; false ] do
                            let older = Loaded (first.Load, (if olderOk then Ok (answer 1) else Error "alt"))
                            let newer = Loaded (second.Load, (if newerOk then Ok (answer 2) else Error "neu"))
                            let final = run (if newerFirst then [ newer; older ] else [ older; newer ]) second
                            let expected = if newerOk then Success (answer 2) else Failure "neu"
                            let case = $"alt {olderOk}, neu {newerOk}, neue zuerst {newerFirst}"
                            Expect.equal final.Report expected case
                            Expect.equal final.Period second.Period $"{case}: Zeitraum"

        testCase "ein gleicher Zeitraum lädt nicht neu" <| fun () ->
            for name, msg in
                [ "gleiche Vorgabe", ChoosePreset LastSix
                  "Von wie bisher", ChooseFrom (m 2026 7)
                  "Bis wie bisher", ChooseTo (m 2026 12)
                  "Frei", ChooseCustom
                  "› gesperrt", ShiftLater ] do
                let after, cmd = Components.Reports.State.update msg loaded
                Expect.equal after.Load loaded.Load $"{name}: keine neue Nummer"
                Expect.equal after.Report loaded.Report $"{name}: Report bleibt"
                Expect.isEmpty cmd $"{name}: kein Aufruf"

        testCase "wählt man „Alles“ vor der ersten Antwort, lädt die Antwort mit der ersten Buchung den ganzen Zeitraum" <| fun () ->
            // Review-Bug zu budgeting-jjy6p: `Loaded Ok` übernahm die erste Buchung, lud aber nicht neu. Der Kopf zeigte
            // „Alles · Feb 2024 – Dez 2026“, die Tabelle nur Dezember.
            let everything = update (ChoosePreset Everything) entered
            let december = { sample with Months = [ month "2026-12-01" CurrentMonth ] }
            let answered = run [ Loaded (entered.Load, Ok sample); Loaded (everything.Load, Ok december) ] everything
            Expect.equal answered.FirstBooking (Some (m 2024 2)) "erste Buchung aus der Antwort"
            Expect.isGreaterThan answered.Load everything.Load "neues Laden"
            Expect.isTrue (RemoteData.isLoading answered.Report) "lädt den ganzen Zeitraum"
            Expect.equal (rangeOf answered) (m 2024 2, december2026) "ab Feb 2024"
            let final, cmd = Components.Reports.State.update (Loaded (answered.Load, Ok sample)) answered
            Expect.equal final.Report (Success sample) "die Antwort gilt"
            Expect.equal final.Load answered.Load "keine Schleife"
            Expect.isEmpty cmd "kein weiterer Aufruf"

        testCase "nach einem Fehler lädt die erste Antwort unter „Alles“ den ganzen Zeitraum" <| fun () ->
            let everything = run [ Loaded (entered.Load, Error "kaputt"); ChoosePreset Everything ] entered
            let answered = update (Loaded (everything.Load, Ok sample)) everything
            Expect.isGreaterThan answered.Load everything.Load "neues Laden"
            Expect.equal (rangeOf answered) (m 2024 2, december2026) "ab Feb 2024"

        testCase "eine Antwort mit erster Buchung lädt nicht neu, wenn der Zeitraum nicht von ihr abhängt" <| fun () ->
            let answered, cmd = Components.Reports.State.update (Loaded (entered.Load, Ok sample)) entered
            Expect.equal answered.Report (Success sample) "Letzte 6 Monate"
            Expect.isEmpty cmd "kein Aufruf"
    ]

// ============================================
// Menüs, Kategorien, leerer Zustand, Bereitschaft
// ============================================

[<Tests>]
let menuTests =
    testList "Report Einnahmen und Ausgaben: Menüs und Kategorien" [
        testCase "Esc bei offenem Menü schließt es und setzt den Fokus über einen Cmd, ohne Menü nichts" <| fun () ->
            let closed, cmd = Components.Reports.State.update MenuDismissedByEscape (update (OpenMenu PeriodMenu) loaded)
            Expect.isNone closed.Menu "zu"
            Expect.isNonEmpty cmd "Fokus auf den Auslöser"
            let same, none = Components.Reports.State.update MenuDismissedByEscape loaded
            Expect.equal same loaded "ohne Menü"
            Expect.isEmpty none "kein Cmd"

        testCase "während ein anderer Zeitraum lädt, bleiben die Kategorien im Menü und „Keine“ wirkt" <| fun () ->
            let reloading = run [ OpenMenu CategoryMenu; ChoosePreset LastTwelve ] loaded
            Expect.isTrue (RemoteData.isLoading reloading.Report) "lädt"
            Expect.equal reloading.Categories (categoriesOf sample) "Kategorien der letzten Antwort"
            Expect.equal (update SelectNoCategories reloading).Excluded (Set.ofList [ food; dining; fuel ]) "alle ab"

        testCase "vor dem ersten Laden tut „Keine“ nichts, der Knopf nennt den Filter allein" <| fun () ->
            Expect.equal (update SelectNoCategories entered).Excluded Set.empty "nichts abgewählt"
            Expect.equal (categoryButtonText Set.empty None) "Alle Kategorien" "ohne Abwahl"
            Expect.equal (categoryButtonText (Set.ofList [ fuel ]) None) "Kategorien" "mit Abwahl, ohne Report"

        testCase "der leere Zustand steht nur, wenn alle Kategorien des Reports abgewählt sind" <| fun () ->
            Expect.isTrue (showsNoCategoryChosen (Set.ofList [ food; dining; fuel ]) sample) "alle ab"
            Expect.isFalse (showsNoCategoryChosen (Set.ofList [ food; dining ]) sample) "eine bleibt"
            Expect.isFalse (showsNoCategoryChosen Set.empty sample) "keine Abwahl"
            Expect.isFalse (showsNoCategoryChosen (Set.ofList [ Guid.NewGuid() ]) sample) "fremde Abwahl"
            Expect.isFalse (showsNoCategoryChosen Set.empty { sample with Expenses = [] }) "ohne Kategorie im Report"

        testCase "die Seite Reports gilt als bereit, sobald der Report nicht mehr lädt" <| fun () ->
            let model (report: RemoteData<IncomeExpenseReport>) : State.Model =
                let settingsModel, _ = Components.Settings.State.init ()
                let rulesModel, _ = Components.Rules.State.init ()
                let ledgerModel, _ = Components.Ledger.State.init ()
                { CurrentPage = Page.Reports
                  Feedback = None
                  Pwa = Pwa.initialState
                  Settings = settingsModel
                  Fetch = Components.Fetch.Types.init
                  Rules = rulesModel
                  Ledger = ledgerModel
                  Budget = Components.Budget.Types.init ()
                  Overview = Components.Overview.Types.init
                  Reports = { loaded with Report = report }
                  Wealth = Components.Reports.WealthTypes.initAt (System.DateTime(2026, 12, 1))
                  Trend = Components.Reports.TrendTypes.initAt (System.DateTime(2026, 12, 1))
                  Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
                  SettingsReturn = Page.Overview; Linking = State.noLinking; BudgetFace = BudgetFace.init }
            Expect.isFalse (State.isPageReady (model Loading)) "lädt"
            Expect.isTrue (State.isPageReady (model (Success sample))) "geladen"
            Expect.isTrue (State.isPageReady (model (Failure "x"))) "Fehler ist auch fertig"
    ]

// ============================================
// Aufbau der Tabelle
// ============================================

/// Die Zelle einer Zeile in der Spalte `key`.
let private cellAt (desktop: bool) (report: IncomeExpenseReport) (key: string) (row: TableRow) : TableCell =
    let index = tableColumns desktop report |> List.findIndex (fun c -> c.Key = key)
    row.Cells.[index]

[<Tests>]
let tableTests =
    testList "Report Einnahmen und Ausgaben: Aufbau der Tabelle" [
        testCase "die Spalten am PC: Monate ältester zuerst, dann Ø und Summe; am Handy Ø, Monate neueste zuerst, Summe" <| fun () ->
            Expect.equal
                (tableColumns true sample |> List.map (fun c -> c.Key))
                [ "2026-10-01"; "2026-11-01"; "2026-12-01"; "avg"; "total" ]
                "PC"
            Expect.equal
                (tableColumns false sample |> List.map (fun c -> c.Key))
                [ "avg"; "2026-12-01"; "2026-11-01"; "2026-10-01"; "total" ]
                "Handy"
            for desktop in [ true; false ] do
                for row in tableRows desktop allOpen false sample do
                    if not row.Cells.IsEmpty then
                        Expect.equal row.Cells.Length 5 $"{row.Label}: eine Zelle je Spalte"

        testCase "„Ohne Kategorie“ steht nach den Gruppen und vor „Summe Ausgaben“, Netto zuletzt" <| fun () ->
            Expect.equal
                (labels (tableRows true allOpen false sample))
                [ "Einnahmen"; "Arbeitgeber"; "Summe Einnahmen"; "Ausgaben"; "Alltag"; "Lebensmittel"; "Essen auswärts"
                  "Mobilität"; "Tanken"; "Ohne Kategorie"; "Summe Ausgaben"; "Netto" ]
                "PC, alles offen"

        testCase "ohne vollen Monat bleibt die Zelle Ø leer" <| fun () ->
            let december = Server.Budgeting.Domain.reportMonths (DateTime(2026, 12, 1)) (DateTime(2026, 12, 1)) (DateOnly(2026, 12, 10))
            let running =
                { sample with
                    Months = december
                    Expenses = [ { Name = "Alltag"; Categories = []; Sum = Server.Budgeting.Domain.reportFigures december [ 50m ] } ] }
            let group = tableRows true allOpen false running |> rowNamed "Alltag"
            Expect.equal (cellAt true running "avg" group) { Text = ""; Tone = AmountMuted } "leer"
            Expect.equal (cellAt true running "2026-12-01" group).Text "50,00" "der laufende Monat steht"

        testCase "Töne: laufender Monat und Ø einer Kategorie gedämpft, Ø einer Summe nicht" <| fun () ->
            let rows = tableRows true allOpen false sample
            let at key label = cellAt true sample key (rowNamed label rows)
            Expect.equal (at "2026-12-01" "Lebensmittel").Tone AmountSoft "laufender Monat"
            Expect.equal (at "2026-11-01" "Lebensmittel").Tone AmountPlain "voller Monat"
            Expect.equal (at "avg" "Lebensmittel") { Text = "150,00"; Tone = AmountSoft } "Ø einer Kategorie"
            Expect.equal (at "avg" "Essen auswärts").Text "15,01" "Ø mit halbem Cent aufgerundet"
            Expect.equal (at "avg" "Alltag") { Text = "165,01"; Tone = AmountPlain } "Ø einer Gruppe"
            Expect.equal (at "avg" "Summe Ausgaben").Tone AmountPlain "Ø der Summe"
            Expect.equal (at "total" "Lebensmittel").Tone AmountPlain "Summe einer Kategorie"

        testCase "gelb steht nur in der Zeile der Ausgabe mit Ausreißer, nicht in ihrer Gruppe oder den Summen" <| fun () ->
            let outlier = { sample with Expenses = sample.Expenses |> List.map (fun g -> { g with Categories = g.Categories |> List.map (fun c -> if c.CategoryId = Some food then { c with Outliers = [ "2026-11-01" ] } else c) }) }
            let rows = tableRows true allOpen false outlier
            let tones = rows |> List.collect (fun r -> r.Cells |> List.mapi (fun i c -> r.Label, i, c.Tone)) |> List.filter (fun (_, _, t) -> t = AmountOutlier)
            Expect.equal (tones |> List.map (fun (label, i, _) -> label, i)) [ "Lebensmittel", 1 ] "nur November bei Lebensmittel"

        testCase "ein zugeklappter Abschnitt zeigt seine Summe in der Kopfzeile, „Summe Einnahmen“ nur offen" <| fun () ->
            // Beim Start ist „Einnahmen“ zu, „Ausgaben“ offen.
            let rows = tableRows false initialFolds false sample
            let income = rowNamed "Einnahmen" rows
            Expect.equal income.Kind (SectionRow (IncomeSection, false)) "zu"
            Expect.equal (cellAt false sample "total" income).Text "2.000,00" "Summe im Kopf"
            Expect.isEmpty (rowNamed "Ausgaben" rows).Cells "offen: ohne Beträge"
            Expect.isFalse (labels rows |> List.contains "Summe Einnahmen") "keine Summenzeile"
            Expect.isFalse (labels rows |> List.contains "Lebensmittel") "Gruppe zu"
            let opened = tableRows false { initialFolds with Toggled = Set.ofList [ IncomeSection; ExpenseSection ] } false sample
            Expect.isEmpty (rowNamed "Einnahmen" opened).Cells "Einnahmen offen: ohne Beträge"
            Expect.isTrue (labels opened |> List.contains "Summe Einnahmen") "Summenzeile"
            Expect.equal (cellAt false sample "total" (rowNamed "Ausgaben" opened)).Text (amountText false sample.ExpenseSum.Total.Amount) "Ausgaben zu: Summe im Kopf"

        testCase "sind alle Kategorien abgewählt, steht unter „Ausgaben“ der leere Zustand, Einnahmen und Netto bleiben" <| fun () ->
            let excluded = Set.ofList [ food; dining; fuel ]
            let rows = tableRows true allOpen (showsNoCategoryChosen excluded sample) (withoutCategories excluded sample)
            Expect.equal
                (labels rows)
                [ "Einnahmen"; "Arbeitgeber"; "Summe Einnahmen"; "Ausgaben"; NoCategoryText; "Ohne Kategorie"; "Summe Ausgaben"; "Netto" ]
                "Zeilen"
            Expect.equal (rowNamed NoCategoryText rows).Kind NoCategoryRow "leerer Zustand"
    ]
