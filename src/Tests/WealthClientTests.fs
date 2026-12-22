module Tests.WealthClientTests

// ledger-xk67j: der Report „Vermögen“ im Client. Texte und Veränderungen je Stichtag, Skala und Höhen der Balken und der
// Ablauf (`WealthState.update`, Aufrufe an den Server laufen hier nicht). Alle Namen und Beträge sind erfunden.

open System
open Expecto
open Types
open Shared.Domain
open Components.Reports.Types
open Components.Reports.WealthTypes
open Client.DesignSystem

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private m (year: int) (month: int) : MonthIndex = year * 12 + month - 1

let private giroId = Guid "00000000-0000-0000-0000-0000000067a1"
let private depotId = Guid "00000000-0000-0000-0000-0000000067a2"

let private point (month: MonthIndex) (isToday: bool) (budget: decimal option) (outside: decimal option) : WealthPoint =
    { Month = monthKeyOf month
      IsToday = isToday
      Total = eur ((budget |> Option.defaultValue 0m) + (outside |> Option.defaultValue 0m))
      InBudget = budget |> Option.map eur
      Outside = outside |> Option.map eur
      Accounts = [] }

let private view (yearly: bool) (firstHoldings: DateTime option) (points: WealthPoint list) : WealthView =
    { Yearly = yearly; Points = points; FirstHoldingsDay = firstHoldings; FirstBookingMonth = Some "2018-01-01"; HasAccounts = true }

let private accountAt (onBudget: bool) (stand: WealthStand) : WealthAccount =
    { AccountId = depotId; Name = Some "Depot"; OnBudget = onBudget; Stand = stand }

/// Außerhalb liegt schon ein Depot, aber noch ohne Bestand.
let private awaitingDepot (p: WealthPoint) : WealthPoint = { p with Accounts = [ accountAt false NoHoldingsYet ] }

/// Oktober bis Dezember, das Depot ab November.
let private withDepotStart =
    view false (Some (DateTime(2026, 11, 3)))
        [ point (m 2026 10) false (Some 100m) None |> awaitingDepot
          point (m 2026 11) false (Some 90m) (Some 50m)
          point (m 2026 12) true (Some 130m) (Some 45m) ]

let private october, december = m 2026 10, m 2026 12

[<Tests>]
let textTests =
    testList "Report Vermögen: Texte" [
        test "Die Hinweiszeile nennt den laufenden Monat nur, wenn er im Zeitraum liegt, über 24 Monate das Jahr" {
            Expect.equal (noteText december (m 2026 1) december) "Stand je Monatsende, Dezember zeigt heute. Depots zum letzten Kurs des Monats." "mit heute"
            Expect.equal (noteText december (m 2025 1) (m 2025 12)) "Stand je Monatsende. Depots zum letzten Kurs des Monats." "ohne heute"
            Expect.equal
                (noteText december (m 2018 1) december)
                "Stand je Jahresende, weil der Zeitraum länger als 24 Monate ist. 2026 zeigt heute. Depots zum letzten Kurs des Jahres."
                "je Jahresende"
            Expect.equal
                (noteText december (m 2020 1) (m 2025 12))
                "Stand je Jahresende, weil der Zeitraum länger als 24 Monate ist. Depots zum letzten Kurs des Jahres."
                "je Jahresende ohne heute"
        }

        test "24 Monate zeigen Monate, 25 Monate Jahre" {
            Expect.equal (periodSpanText december (m 2025 1) december) "Jan 2025 – Dez 2026" "24"
            Expect.equal (periodSpanText december (m 2024 12) december) "2024 – 2026" "25"
        }

        // Review zu ledger-xk67j: „2023 – 2026“ stand im Knopf, der letzte Balken war Ende 2025.
        test "Über 24 Monate nennt der Knopf das Jahr des letzten Balkens" {
            Expect.equal (periodSpanText december (m 2023 3) (m 2026 5)) "2023 – 2025" "endet mitten im Jahr"
            Expect.equal (periodSpanText december (m 2020 1) (m 2025 12)) "2020 – 2025" "endet im Dezember"
            Expect.equal (periodSpanText (m 2026 5) (m 2024 1) (m 2026 5)) "2024 – 2026" "reicht bis heute"
        }

        test "Am Handy nennt der Knopf bei einem freien Zeitraum die Monate statt „Frei“, eine Vorgabe ihren Namen" {
            Expect.equal (periodPhoneName "Jan – Dez 2025" (Custom (m 2025 1, m 2025 12))) "Jan – Dez 2025" "frei"
            Expect.equal (periodPhoneName "Jan – Dez 2026" (Preset LastTwelve)) "Letzte 12 Monate" "Vorgabe"
        }

        // Review zu ledger-xk67j: ohne ein Konto auf der Seite stand „noch kein Bestand“.
        test "Ohne Konto auf einer Seite steht „kein Konto“, „noch kein Bestand“ nur bei einem Depot ohne Bestand" {
            let empty = view false None [ point october false (Some 100m) None; point december true (Some 130m) None ]
            Expect.equal (sideChange empty 1 false) { Amount = None; Text = "kein Konto" } "Kachel"
            Expect.stringEnds (barAriaLabel false empty.Points.[1]) "außerhalb kein Konto" "Ansage"
            let budgetDepot = { empty.Points.[1] with Accounts = [ accountAt true NoHoldingsYet ] }
            Expect.stringEnds (barAriaLabel false budgetDepot) "außerhalb kein Konto" "das Depot liegt im Budget"
        }

        test "Hatte eine Seite einen Stand und hat am gewählten Stichtag keinen, sagt die Kachel, warum" {
            let ended last = view false None [ point october false None (Some 50m); last ]
            Expect.equal (sideChange (ended (point december true None None)) 1 false) { Amount = None; Text = "kein Konto" } "Konto geschlossen und leer"
            Expect.equal (sideChange (ended (point december true None None |> awaitingDepot)) 1 false) { Amount = None; Text = "noch kein Bestand" } "Geld wieder weg, noch kein Bestand"
        }

        test "Name und Ansage eines Stichtags" {
            let past, today = withDepotStart.Points.[0], withDepotStart.Points.[2]
            Expect.equal (pointName false past, pointName true past, pointName false today) ("Ende Okt 2026", "Ende 2026", "Heute") "über der Summe"
            Expect.equal (barLabel false past, barLabel true past) ("Okt", "2026") "unter dem Balken"
            Expect.equal (barAriaLabel false past) "Ende Okt 2026: 100,00 €, im Budget 100,00 €, außerhalb noch kein Bestand" "ohne Bestand"
            Expect.equal (barAriaLabel false today) "Dezember 2026, läuft: 175,00 €, im Budget 130,00 €, außerhalb 45,00 €" "laufend"
        }

        test "Beginnt das Depot im Zeitraum, steht unter der Summe ein Satz statt eines Vergleichs" {
            let note = totalNote october december withDepotStart
            Expect.equal (note 0) (DepotNote "Ohne Depot, Bestände gibt es erst ab Nov 2026.") "davor"
            Expect.equal (note 1) (DepotNote "Vor Nov 2026 ohne Depot.") "ab dem ersten Bestand"
            Expect.equal (note 2) (DepotNote "Vor Nov 2026 ohne Depot.") "heute"
        }

        test "Beginnt das Depot genau im ersten Monat, steht der Satz und die Linie am ersten Balken" {
            let fromStart = { withDepotStart with FirstHoldingsDay = Some (DateTime(2026, 10, 1)) }
            Expect.equal (totalNote october december fromStart 2) (DepotNote "Vor Okt 2026 ohne Depot.") "Satz"
            Expect.equal (depotLine october december fromStart) (Some (0, "Depot ab Okt 2026")) "Linie"
        }

        test "Beginnt das Depot nicht im Zeitraum, steht die Veränderung der Summe seit dem ersten Stichtag" {
            let expected = TotalChange { Amount = Some (eur 75m); Text = "seit Ende Okt" }
            Expect.equal (totalNote october december { withDepotStart with FirstHoldingsDay = None } 2) expected "ohne Depot"
            Expect.equal (totalNote october december { withDepotStart with FirstHoldingsDay = Some (DateTime(2026, 9, 30)) } 2) expected "Depot schon vorher da"
            Expect.equal
                (totalNote october december { withDepotStart with FirstHoldingsDay = None } 0)
                (TotalChange { Amount = None; Text = "Beginn des Zeitraums" })
                "am ersten Stichtag kein Vergleich"
        }

        test "Eine Kachel vergleicht mit dem ersten eigenen Stichtag im Zeitraum" {
            let budget = sideChange withDepotStart
            Expect.equal (budget 0 true) { Amount = None; Text = "Beginn des Zeitraums" } "Beginn"
            Expect.equal (budget 1 true) { Amount = Some (eur -10m); Text = "seit Ende Okt" } "im Minus"
            Expect.equal (budget 0 false) { Amount = None; Text = "noch kein Bestand" } "noch kein Bestand"
            Expect.equal (budget 1 false) { Amount = None; Text = "erster Monat mit Depot" } "erster Bestand"
            Expect.equal (budget 2 false) { Amount = Some (eur -5m); Text = "seit Ende Nov" } "seit dem ersten Bestand"
        }

        test "Je Jahresende heißt es „dabei seit“ und „seit Ende 2024“, über den Jahreswechsel steht das Jahr dabei" {
            let years =
                view true (Some (DateTime(2026, 7, 2)))
                    [ point (m 2024 12) false (Some 10m) None; point (m 2025 12) false (Some 20m) None; point december true (Some 30m) (Some 5m) ]
            Expect.equal (sideChange years 2 false) { Amount = None; Text = "dabei seit Jul 2026" } "erster Bestand"
            Expect.equal (sideChange years 2 true) { Amount = Some (eur 20m); Text = "seit Ende 2024" } "Jahr"
            let turn = view false None [ point (m 2025 12) false (Some 10m) None; point (m 2026 1) true (Some 12m) None ]
            Expect.equal (sideChange turn 1 true).Text "seit Ende Dez 2025" "anderes Jahr"
        }

        test "Hatte die Seite schon vor dem Depot Geld, heißt der erste Stichtag nicht „erster Monat mit Depot“" {
            let earlier =
                { withDepotStart with Points = point (m 2026 9) false (Some 1m) None :: { withDepotStart.Points.[0] with Outside = Some (eur 7m) } :: withDepotStart.Points.Tail }
            Expect.equal (sideChange earlier 1 false) { Amount = None; Text = "dabei seit Okt 2026" } "aus Buchungen"
        }

        test "Der Kurszeitpunkt: heute mit Uhrzeit, am Monatsende der letzte Kurs, ohne Abruf im Monat der alte Kurs" {
            let at = DepotTimeAt (DateTime(2026, 11, 30, 17, 30, 0))
            let november = point (m 2026 11) false None None
            Expect.equal (priceText false (point december true None None) at) "Kurs vom 30.11. 17:30" "heute"
            Expect.equal (priceText false (point (m 2027 1) true None None) at) "Kurs vom 30.11.2026 17:30" "heute, Kurs aus dem Vorjahr"
            Expect.equal (priceText false november at) "letzter Kurs im Monat, 30.11." "Monatsende"
            Expect.equal (priceText false november (DepotTimeOn (DateTime(2026, 9, 3)))) "Kurs vom 03.09." "kein Abruf im Monat"
            Expect.equal (priceText false (point (m 2027 1) false None None) at) "Kurs vom 30.11.2026" "aus dem Vorjahr"
            Expect.equal (priceText true (point december false None None) at) "letzter Kurs im Jahr, 30.11." "Jahresende"
        }

        test "Die Kontenliste trennt die Seiten, ohne Bestand und ohne Namen steht es da" {
            let p =
                { point december true None None with
                    Accounts =
                        [ { AccountId = giroId; Name = None; OnBudget = true; Stand = StandOf (eur -3m, None) }
                          { AccountId = depotId; Name = Some "Depot"; OnBudget = false; Stand = NoHoldingsYet } ] }
            Expect.equal (accountRows false true p) [ { Id = giroId; Name = "Konto ohne Namen"; Hint = ""; Stand = Some (eur -3m); CanOpen = false } ] "im Budget, das Kassenbuch kennt es nicht"
            Expect.equal (accountRows false false p) [ { Id = depotId; Name = "Depot"; Hint = "noch kein Bestand"; Stand = None; CanOpen = true } ] "außerhalb"
        }

        test "Die Linie zum Depot steht am ersten Stichtag mit Bestand, nur wenn er im Zeitraum beginnt" {
            Expect.equal (depotLine october december withDepotStart) (Some (1, "Depot ab Nov 2026")) "im Zeitraum"
            Expect.isNone (depotLine october december { withDepotStart with FirstHoldingsDay = Some (DateTime(2026, 9, 30)) }) "davor"
            Expect.isNone (depotLine october december { withDepotStart with FirstHoldingsDay = None }) "ohne Depot"
        }
    ]

/// Balken ab Monat `start`, der letzte läuft, Balken `selected` ist gewählt.
let private monthBars (start: MonthIndex) (count: int) (selected: int) : Stats.StackedBar list =
    barsOf (view false None [ for i in 0 .. count - 1 -> point (start + i) (i = count - 1) (Some 1m) None ]) selected

let private phoneNames (bars: Stats.StackedBar list) : string list =
    List.zip bars (Stats.stackedPhoneTexts bars) |> List.filter (fun (_, t) -> t.ShowsName) |> List.map (fun (b, _) -> b.Label)

/// Die zweite Zeile am Handy mit dem Namen ihres Balkens.
let private phoneNotes (bars: Stats.StackedBar list) : string list =
    List.zip bars (Stats.stackedPhoneTexts bars)
    |> List.filter (fun (b, t) -> t.ShowsNote && (b.Year.IsSome || b.Running))
    |> List.map (fun (b, _) -> b.Label + " " + (b.Year |> Option.defaultValue Stats.RunningMonthText))

[<Tests>]
let scaleTests =
    testList "Report Vermögen: Skala und Höhen" [
        test "Die Skala beginnt bei 0 und geht in runden Schritten bis über die größte Summe" {
            let points = [ point october false (Some 48224.12m) None; point december true (Some 52297.57m) (Some 19159.73m) ]
            Expect.equal (scaleOf points) { Min = 0m; Max = 80000m; Step = 20000m } "wie in der Skizze"
            Expect.equal (axisOf (scaleOf points)).Ticks [ "0", 0.0; "20.000", 25.0; "40.000", 50.0; "60.000", 75.0; "80.000", 100.0 ] "Beschriftung"
            let bar = barsOf (view false None points) 1 |> List.last
            Expect.floatClose Accuracy.low bar.Lower 65.37 "im Budget"
            Expect.floatClose Accuracy.low bar.Upper 23.95 "außerhalb"
        }

        test "Eine negative Summe zieht die Skala unter 0, ihr Segment hängt nach unten" {
            let points = [ point october false (Some -300m) (Some 500m); point december true (Some 700m) None ]
            let scale = scaleOf points
            Expect.equal scale { Min = -500m; Max = 1000m; Step = 500m } "unter 0"
            let axis = axisOf scale
            Expect.equal (axis.Ticks |> List.map fst) [ "-500"; "0"; "500"; "1.000" ] "Beschriftung"
            Expect.floatClose Accuracy.medium axis.Zero 33.3333 "Nulllinie auf einem Drittel"
            let first = barsOf (view false None points) 1 |> List.head
            Expect.floatClose Accuracy.medium first.Lower -20.0 "hängt nach unten"
            Expect.floatClose Accuracy.medium first.Upper 33.3333 "steht nach oben"
        }

        test "Sind alle Summen 0 oder nur im Minus, bleibt die Skala lesbar" {
            Expect.equal (scaleOf [ point december true (Some 0m) None ]) { Min = 0m; Max = 1m; Step = 1m } "alles 0"
            Expect.equal (scaleOf [ point december true (Some -40m) None ]) { Min = -40m; Max = 0m; Step = 10m } "nur im Minus"
        }

        test "Nur eine Skala unter 0 hat eine Nulllinie" {
            let lines (scale: Scale) = let axis = axisOf scale in axis.Ticks |> List.filter (snd >> Stats.isStackedZeroLine axis) |> List.map fst
            Expect.equal (lines { Min = -500m; Max = 1000m; Step = 500m }) [ "0" ] "unter 0"
            Expect.isEmpty (lines { Min = 0m; Max = 1000m; Step = 500m }) "ab 0"
        }

        test "Am Handy steht ab zehn Balken jeder zweite Name, vom letzten an gezählt, und der gewählte immer" {
            let shown count selected = phoneNames (monthBars (december - count + 1) count selected)
            Expect.equal (shown 9 8) [ "Apr"; "Mai"; "Jun"; "Jul"; "Aug"; "Sep"; "Okt"; "Nov"; "Dez" ] "neun: alle"
            Expect.equal (shown 10 9) [ "Apr"; "Jun"; "Aug"; "Okt"; "Dez" ] "zehn: jeder zweite"
            Expect.equal (shown 12 4) [ "Feb"; "Apr"; "Mai"; "Jun"; "Aug"; "Okt"; "Dez" ] "der gewählte dazu"
        }

        // Review zu ledger-xk67j: bei 13 bis 24 Balken kam jeder Name zweimal vor, ohne Jahr.
        test "Ab dreizehn Monaten steht am ersten Balken und an jedem Januar das Jahr, bis zwölf und je Jahresende nicht" {
            let years bars = bars |> List.choose (fun (b: Stats.StackedBar) -> b.Year |> Option.map (fun y -> b.Label, y))
            Expect.isEmpty (years (monthBars (m 2026 1) 12 11)) "zwölf"
            Expect.equal (years (monthBars (m 2025 12) 13 12)) [ "Dez", "2025"; "Jan", "2026" ] "dreizehn"
            Expect.equal (years (monthBars (m 2025 1) 24 23)) [ "Jan", "2025"; "Jan", "2026" ] "vierundzwanzig"
            let yearly = view true None [ for i in 0..12 -> point (m (2014 + i) 12) false (Some 1m) None ]
            Expect.isEmpty (years (barsOf yearly 12)) "je Jahresende"
        }

        test "Am Handy steht über zwölf Balken jeder dritte Name mit jedem Januar, der gewählte räumt die Namen neben sich" {
            Expect.equal (phoneNames (monthBars (m 2025 1) 24 23)) [ "Jan"; "Apr"; "Jul"; "Okt"; "Jan"; "Apr"; "Jul"; "Dez" ] "Dezember gewählt"
            Expect.equal (phoneNames (monthBars (m 2025 2) 23 22)) [ "Feb"; "Jul"; "Okt"; "Jan"; "Apr"; "Jul"; "Dez" ] "der erste räumt den April"
            Expect.equal (phoneNotes (monthBars (m 2025 2) 23 13)) [ "Feb 2025"; "Jan 2026"; "Dez läuft" ] "das Jahr am Januar bleibt neben dem gewählten März"
        }

        // Alle Zeiträume von 13 bis 24 Monaten, jeder Beginn, jeder gewählte Balken: Texte einer Zeile brauchen am Handy
        // drei Balken Abstand, jeder Januar behält sein Jahr und seinen Namen, solange kein Nachbar gewählt ist.
        test "Am Handy überlappt sich über zwölf Balken nichts, und jeder Januar ist zu lesen" {
            for start in m 2025 1 .. m 2025 12 do
                for count in 13..24 do
                    for selected in 0 .. count - 1 do
                        let bars = monthBars start count selected
                        let texts = Stats.stackedPhoneTexts bars
                        let at pick = List.zip bars texts |> List.indexed |> List.filter (snd >> pick) |> List.map fst
                        let names = at (fun (_, t) -> t.ShowsName)
                        let notes = at (fun (b, t) -> t.ShowsNote && (b.Year.IsSome || b.Running))
                        for row in [ names; notes ] do
                            Expect.all (List.pairwise row) (fun (a, b) -> b - a >= 3) $"Abstand ab {start}, {count} Balken, gewählt {selected}"
                        Expect.contains names selected "der gewählte"
                        for i in 0 .. count - 1 do
                            if (start + i) % 12 = 0 then
                                Expect.contains notes i "Jahr am Januar"
                                if i = selected || abs (i - selected) > 2 then Expect.contains names i "Name am Januar"
        }

        test "Pfeile tragen den Fokus bis zu den Rändern, andere Tasten nicht" {
            Expect.equal (Stats.stackedKeyTarget "ArrowLeft" 0 3, Stats.stackedKeyTarget "ArrowRight" 2 3) (Some 0, Some 2) "Rand"
            Expect.equal (Stats.stackedKeyTarget "ArrowRight" 0 3, Stats.stackedKeyTarget "End" 0 3) (Some 1, Some 2) "weiter"
            Expect.isNone (Stats.stackedKeyTarget "Enter" 1 3) "Enter wählt der Knopf selbst"
        }
    ]

let private today = DateTime(2026, 12, 22)
let private step msg model = Components.Reports.WealthState.update msg model
let private update msg model = step msg model |> fst
let private entered = update (Entered today) (initAt today)
let private loaded = update (Loaded (entered.Load, Ok withDepotStart)) entered

[<Tests>]
let stateTests =
    testList "Report Vermögen: Zustand" [
        test "Beim Betreten laden die letzten 12 Monate, der letzte Stichtag ist gewählt" {
            Expect.equal (queryOf entered) { FirstMonth = "2026-01-01"; LastMonth = "2026-12-01" } "Zeitraum"
            Expect.isTrue (RemoteData.isLoading entered.Wealth) "lädt"
            Expect.equal (selectedIndex loaded withDepotStart) 2 "heute"
            Expect.isFalse (showsTodayButton withDepotStart 2) "ohne „Heute zeigen“"
        }

        test "Ein Klick auf einen Balken wählt den Stichtag ohne neue Anfrage, „Heute zeigen“ führt zurück" {
            let chosen, cmd = step (SelectPoint 0) loaded
            Expect.isEmpty cmd "keine Anfrage"
            Expect.equal (selectedIndex chosen withDepotStart, showsTodayButton withDepotStart 0) (0, true) "gewählt"
            Expect.equal (selectedIndex (update ShowToday chosen) withDepotStart) 2 "wieder heute"
            let past = { withDepotStart with Points = withDepotStart.Points |> List.take 2 }
            Expect.isFalse (showsTodayButton past 0) "reicht der Zeitraum nicht bis heute, gibt es kein Heute"
        }

        test "‹ und › stehen erst ab dreizehn Balken und gehen je einen Stichtag, am Anfang und Ende nicht weiter" {
            let months count = view false None [ for i in 1..count -> point (december - count + i) (i = count) (Some 1m) None ]
            Expect.equal (showsPointSteps (months 12), showsPointSteps (months 13)) (false, true) "Grenze"
            let steps index = steppedPoint Report.Earlier (months 13) index, steppedPoint Report.Later (months 13) index
            Expect.equal (steps 5) (Some 4, Some 6) "dazwischen"
            Expect.equal (steps 0) (None, Some 1) "am Anfang"
            Expect.equal (steps 12) (Some 11, None) "am Ende"
        }

        test "Ein neuer Zeitraum lädt neu und hebt die Wahl auf, eine späte Antwort des alten gilt nicht" {
            let chosen = update (SelectPoint 0) loaded
            let moved, cmd = step (ChoosePreset LastThree) { chosen with MenuOpen = true }
            Expect.isNonEmpty cmd "lädt"
            Expect.isFalse moved.MenuOpen "Menü zu"
            Expect.isNone moved.Selected "Wahl aufgehoben"
            Expect.equal (update (Loaded (chosen.Load, Error "alt")) moved) moved "alte Antwort"
            let same, none = step (ChoosePreset LastTwelve) loaded
            Expect.isEmpty none "derselbe Zeitraum lädt nicht"
            Expect.equal same.Wealth loaded.Wealth "Stand bleibt"
        }

        test "„Alles“ beginnt mit der ersten Buchung, ‹ geht dort nicht weiter zurück" {
            let everything = update (ChoosePreset Everything) loaded
            Expect.equal (queryOf everything) { FirstMonth = "2018-01-01"; LastMonth = "2026-12-01" } "ab der ersten Buchung"
            Expect.isFalse (canShiftEarlier everything) "‹ gesperrt"
            Expect.equal (update ShiftEarlier everything) everything "ein Druck tut nichts"
            Expect.isTrue (canShiftEarlier loaded) "bei zwölf Monaten geht ‹"
            Expect.equal (rangeOf (update ShiftEarlier loaded)) (m 2025 1, m 2025 12) "eine Länge früher"
            Expect.equal (update ShiftLater loaded) loaded "› im laufenden Monat gesperrt"
        }

        test "› geht nach ‹ wieder vor bis zum laufenden Monat" {
            let earlier = update ShiftEarlier loaded
            let later, cmd = step ShiftLater earlier
            Expect.isNonEmpty cmd "lädt"
            Expect.equal (queryOf later) { FirstMonth = "2026-01-01"; LastMonth = "2026-12-01" } "wieder die letzten zwölf Monate"
        }

        test "„Frei“ behält den Zeitraum, „Von“ und „Bis“ ändern ihn und laden ihn" {
            let custom, none = step ChooseCustom loaded
            Expect.isEmpty none "derselbe Zeitraum lädt nicht"
            Expect.equal custom.Period (Custom (m 2026 1, december)) "frei mit denselben Monaten"
            let from, cmd = step (ChooseFrom (m 2025 3)) custom
            Expect.isNonEmpty cmd "Von lädt"
            Expect.equal (queryOf from) { FirstMonth = "2025-03-01"; LastMonth = "2026-12-01" } "ab März 2025"
            let until, cmd = step (ChooseTo (m 2026 5)) from
            Expect.isNonEmpty cmd "Bis lädt"
            Expect.equal (queryOf until) { FirstMonth = "2025-03-01"; LastMonth = "2026-05-01" } "bis Mai 2026"
        }

        // Wie im Report „Einnahmen und Ausgaben“: kennt die Seite die erste Buchung noch nicht, bringt sie die Antwort.
        test "Verschiebt die Antwort den Beginn von „Alles“, lädt die Seite einmal nach" {
            let blind = update (ChoosePreset Everything) entered
            let answered, cmd = step (Loaded (blind.Load, Ok withDepotStart)) blind
            Expect.isNonEmpty cmd "lädt den neuen Zeitraum"
            Expect.equal (rangeOf answered) (m 2018 1, december) "ab 2018"
            let final, none = step (Loaded (answered.Load, Ok withDepotStart)) answered
            Expect.isEmpty none "danach nicht noch einmal"
            Expect.isTrue (RemoteData.isSuccess final.Wealth) "steht"
        }

        test "Nach einem Fehler lädt „Erneut laden“ denselben Zeitraum" {
            let failed = update (Loaded (entered.Load, Error "nicht lesbar")) entered
            Expect.equal failed.Wealth (Failure "nicht lesbar") "Meldung"
            let again, cmd = step RetryLoad failed
            Expect.isNonEmpty cmd "lädt"
            Expect.equal (queryOf again) (queryOf failed) "derselbe Zeitraum"
        }

        test "Ein Konto der Liste öffnet das Kassenbuch mit diesem Konto" {
            let _, cmd = State.update (State.WealthMsg (OpenAccount giroId)) (RootModelFixture.rootModel ReportsWealth)
            let messages = Collections.Generic.List<State.Msg>()
            cmd |> List.iter (fun effect -> effect messages.Add)
            Expect.equal (List.ofSeq messages) [ State.OpenLedgerAccount (Components.Ledger.Types.OneAccount giroId) ] "OpenLedgerAccount"
        }
    ]
