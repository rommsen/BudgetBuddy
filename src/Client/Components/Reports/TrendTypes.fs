/// Der Report „Ausgabenentwicklung“ (budgeting-s0shb, Skizze `design/skizzen/budgeting-s0shb/`): Zeitraum aus vollen
/// Monaten, die zwei Abschnitte, die Ursachen in Worten und die Einzelheiten einer Kategorie. Alles hier ist rein; „heute“
/// kommt als Parameter.
module Components.Reports.TrendTypes

open System
open Shared.Domain
open Shared.Budgeting
open Types
open Client.DesignSystem
open Components.Reports.Types

// ============================================
// Zeitraum: nur volle Monate
// ============================================

/// Höchstens so viele Monate umfasst der Zeitraum (`MaxSpendingTrendMonths` im Server).
[<Literal>]
let MaxTrendMonths = 60

/// Der letzte volle Monat: der vor dem laufenden.
let lastFullMonth (current: MonthIndex) : MonthIndex = current - 1

/// Der Monat, von dem eine Vorgabe rechnet: der letzte volle, bei „Letztes Jahr“ der laufende (im Januar läge es sonst zwei
/// Jahre zurück).
let private anchorOf (current: MonthIndex) (preset: PeriodPreset) : MonthIndex =
    match preset with
    | LastYear -> current
    | _ -> lastFullMonth current

/// Erster und letzter Monat des Zeitraums, beide voll.
let trendRange (current: MonthIndex) (period: Period) : MonthIndex * MonthIndex =
    match period with
    | Preset preset -> periodRange (anchorOf current preset) None period
    | Custom (first, last) -> first, last

/// Die Vorgaben des Menüs. „Dieses Jahr“ fehlt im Januar, der hat noch keinen vollen Monat davor; „Alles“ fehlt immer, weil es
/// dazu keinen Vergleich gibt.
let trendPresets (current: MonthIndex) : PeriodPreset list =
    [ LastThree
      LastSix
      LastTwelve
      if current % 12 > 0 then ThisYear
      LastYear ]

/// Der Satz unten im Zeitraum-Menü.
[<Literal>]
let PeriodNote = "Verglichen wird mit denselben Monaten davor. Der laufende Monat zählt nicht mit."

/// Das Zeitraum-Menü. „Von“ und „Bis“ reichen bis zum letzten vollen Monat; solange die erste Buchung nicht bekannt ist,
/// bis zu 120 Monate zurück.
let trendOptions (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : PeriodOptions =
    let latest = lastFullMonth current
    let range = trendRange current period
    let earliest = firstBooking |> Option.defaultValue (latest - MaxMonths + 1)
    { Presets = trendPresets current |> List.map (fun preset -> preset, presetHint (anchorOf current preset) None preset)
      Range = range
      Choices = monthChoices latest (Some earliest) (Custom range)
      Note = Some PeriodNote }

/// Dieselben Kalendermonate davor, um so wenige ganze Jahre zurück, dass sich beide Zeiträume nicht überschneiden (wie
/// `comparisonPeriod` im Server).
let comparisonRange (first: MonthIndex, last: MonthIndex) : MonthIndex * MonthIndex =
    let back = (last - first + 12) / 12 * 12
    first - back, last - back

// ============================================
// Modell
// ============================================

/// Die zwei Abschnitte der Liste.
type TrendSection =
    | MoreSpent
    | LessSpent

/// Der Zeitraum oder der Vergleichszeitraum.
type TrendSide =
    | SideNow
    | SideBefore

type Model = {
    /// Der laufende Monat (Berliner Kalendertag beim Betreten).
    CurrentMonth: MonthIndex
    Period: Period
    /// Der Monat der ersten Buchung, sobald eine Antwort ihn genannt hat (`LedgerStartsIn`).
    FirstBooking: MonthIndex option
    MenuOpen: bool
    Report: RemoteData<SpendingTrendReport>
    /// Die Nummer des laufenden Ladens: eine späte Antwort eines älteren Zeitraums gilt nicht.
    Load: int
    /// Die Abschnitte, die alle Zeilen zeigen.
    Expanded: Set<TrendSection>
    /// Der Schlüssel der gewählten Zeile (`rowKey`).
    Selected: string option
}

type Msg =
    /// Die Seite wird betreten, mit dem Berliner Kalendertag: die letzten 12 vollen Monate, keine Kategorie gewählt.
    | Entered of today: DateTime
    | Loaded of load: int * Result<SpendingTrendReport, string>
    | RetryLoad
    | ShiftEarlier
    | ShiftLater
    | ChoosePreset of PeriodPreset
    | ChooseCustom
    | ChooseFrom of MonthIndex
    | ChooseTo of MonthIndex
    | OpenMenu
    | CloseMenu
    /// Ein Klick auf eine Zeile öffnet ihre Einzelheiten.
    | SelectRow of key: string
    /// × oder Tipp neben das Sheet: die Einzelheiten schließen, der Fokus geht auf die Zeile.
    | CloseDetail
    /// Esc schließt das Menü, sonst die Einzelheiten, der Fokus geht an den Auslöser (Styleguide §7.8 Punkt 6).
    | DismissedByEscape
    /// „<n> weitere zeigen“: der Abschnitt zeigt alle Zeilen, der Fokus geht auf die erste neue.
    | ShowAllRows of TrendSection
    /// „… im Kassenbuch zeigen“: fängt `Client.State` ab und öffnet das Kassenbuch mit `ledgerFilters`.
    | ShowInLedger of TrendSide
    /// „Die große Buchung“: fängt `Client.State` ab und öffnet `#/ledger/entry/<id>`.
    | OpenBooking of Guid

/// Der Stand beim Betreten.
let initAt (today: DateTime) : Model =
    { CurrentMonth = monthIndexOfDay today
      Period = Preset LastTwelve
      FirstBooking = None
      MenuOpen = false
      Report = NotAsked
      Load = 0
      Expanded = Set.empty
      Selected = None }

/// Erster und letzter Monat des gewählten Zeitraums.
let rangeOf (model: Model) : MonthIndex * MonthIndex = trendRange model.CurrentMonth model.Period

/// Die Anfrage zum Zeitraum des Modells.
let queryOf (model: Model) : SpendingTrendQuery =
    let first, last = rangeOf model
    { FirstMonth = monthKeyOf first; LastMonth = monthKeyOf last }

/// Geht ‹? Wie im Report „Vermögen“ nicht, wenn der Zeitraum schon mit der ersten Buchung oder davor beginnt.
let canShiftEarlier (model: Model) : bool =
    let first, _ = rangeOf model
    model.FirstBooking |> Option.forall (fun booking -> first > booking)

/// Geht ›? Nicht, wenn der Zeitraum mit dem letzten vollen Monat endet.
let canShiftLater (model: Model) : bool = snd (rangeOf model) < lastFullMonth model.CurrentMonth

/// Der Zeitraum um seine Länge verschoben, höchstens bis zum letzten vollen Monat.
let shifted (direction: int) (model: Model) : Period =
    shiftPeriod direction (lastFullMonth model.CurrentMonth) None (Custom (rangeOf model))

// ============================================
// Texte des Kopfs und leere Zustände
// ============================================

/// Ein Zeitraum aus zwei Monaten als Text (`spanText`).
let rangeText (first: MonthIndex, last: MonthIndex) : string = spanText first last

/// Der Satz unter dem Zeitraum: „Dez 2025 – Nov 2026 gegen Dez 2024 – Nov 2025. Dezember läuft und zählt nicht mit.“ Beginnt
/// das Kassenbuch mitten im Vergleichszeitraum, dazu „Buchungen gibt es erst ab Mär 2025.“
let noteText (model: Model) : string =
    let range = rangeOf model
    let firstBefore, lastBefore = comparisonRange range
    let start =
        match model.FirstBooking with
        | Some booking when booking > firstBefore && booking <= lastBefore -> $" Buchungen gibt es erst ab {shortMonthYear booking}."
        | _ -> ""
    $"{rangeText range} gegen {rangeText (firstBefore, lastBefore)}. {monthNameLabel (monthKeyOf model.CurrentMonth)} läuft und zählt nicht mit.{start}"

/// Ein leerer Zustand statt der Listen: Titel und Grund.
type EmptyText = { Title: string; Reason: string }

/// Warum es nichts zu zeigen gibt: der ganze Vergleichszeitraum liegt vor der ersten Buchung, oder in keinem der Zeiträume
/// gibt es Ausgaben. `None`: der Report steht.
let emptyText (model: Model) (report: SpendingTrendReport) : EmptyText option =
    let range = rangeOf model
    let before = comparisonRange range
    match report.LedgerStartsIn |> Option.bind tryMonthIndex with
    | Some start when start > snd before ->
        Some
            { Title = "Noch nichts zu vergleichen"
              Reason = $"Buchungen gibt es erst ab {shortMonthYear start}, für {rangeText before} keine." }
    | _ when report.Rows.IsEmpty ->
        Some { Title = "Keine Ausgaben"; Reason = $"Weder für {rangeText range} noch für {rangeText before} gibt es Ausgaben." }
    | _ -> None

// ============================================
// Karte „Ausgaben insgesamt“
// ============================================

let private euro (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

/// Die Differenz aller Ausgaben, jetzt minus davor.
let totalDifference (report: SpendingTrendReport) : Money = euro (report.SumNow.Amount - report.SumBefore.Amount)

/// „11,6 % mehr als im Zeitraum davor“, kaufmännisch auf eine Stelle; rundet eine Differenz auf 0,0 %, steht „fast so viel“.
/// Liegt die Summe davor nicht über 0, gibt es keinen Anteil und keine Zeile.
let percentText (report: SpendingTrendReport) : string option =
    let before = report.SumBefore.Amount
    let difference = (totalDifference report).Amount
    if before <= 0m then None
    elif difference = 0m then Some "so viel wie im Zeitraum davor"
    else
        let tenths = int (roundHalfUp (abs difference * 1000m / before))
        let direction = if difference > 0m then "mehr" else "weniger"
        if tenths = 0 then Some "fast so viel wie im Zeitraum davor"
        else Some (Money.formatCount (tenths / 10) + "," + string (tenths % 10) + " % " + direction + " als im Zeitraum davor")

// ============================================
// Abschnitte und Zeilen
// ============================================

/// So viele Zeilen zeigt ein Abschnitt, bis „<n> weitere zeigen“ gedrückt ist.
[<Literal>]
let CollapsedRows = 10

/// Der Schlüssel einer Zeile: die Id der Kategorie, „ohne-kategorie“ für „Ohne Kategorie“.
let rowKey (row: SpendingTrendRow) : string =
    match row.Category with
    | Some category -> string category.CategoryId
    | None -> "ohne-kategorie"

/// Die Zeilen eines Abschnitts, größte Differenz zuerst. Kategorien mit Differenz 0 stehen in keinem.
let rowsOf (section: TrendSection) (report: SpendingTrendReport) : SpendingTrendRow list =
    match section with
    | MoreSpent -> report.Rows |> List.filter (fun r -> r.Difference.Amount > 0m) |> List.sortBy (fun r -> -r.Difference.Amount)
    | LessSpent -> report.Rows |> List.filter (fun r -> r.Difference.Amount < 0m) |> List.sortBy (fun r -> r.Difference.Amount)

/// Die Summe eines Abschnitts über alle seine Zeilen, auch die noch nicht gezeigten.
let sectionSum (rows: SpendingTrendRow list) : Money = euro (rows |> List.sumBy (fun r -> r.Difference.Amount))

/// Die gezeigten Zeilen und wie viele noch fehlen.
let shownRows (expanded: bool) (rows: SpendingTrendRow list) : SpendingTrendRow list * int =
    if expanded then rows, 0 else List.truncate CollapsedRows rows, max 0 (rows.Length - CollapsedRows)

/// Die größte Differenz beider Abschnitte: sie füllt den Balken, alle anderen messen sich an ihr.
let largestDifference (report: SpendingTrendReport) : decimal =
    report.Rows |> List.fold (fun largest r -> max largest (abs r.Difference.Amount)) 0m

/// Der Anteil von `amount` an `largest` in Prozent, 0 ohne Betrag oder im Minus.
let barWidth (largest: decimal) (amount: decimal) : float =
    if largest > 0m && amount > 0m then float (amount / largest * 100m) else 0.0

/// Mehr ausgegeben (gelb) oder weniger (grün)?
let sectionOf (row: SpendingTrendRow) : TrendSection = if row.Difference.Amount < 0m then LessSpent else MoreSpent

// ============================================
// Ursachen in Worten
// ============================================

/// „31 statt 22 Buchungen“; das Wort richtet sich nach der letzten Zahl.
let private countsText (before: int) (now: int) : string =
    let noun = if before = 1 then "Buchung" else "Buchungen"
    $"{now} statt {before} {noun}"

let private bothAverages (category: ComparedCategory) : (Money * Money) option =
    match category.BookingsBefore.AverageAmount, category.BookingsNow.AverageAmount with
    | Some before, Some now -> Some (before, now)
    | _ -> None

/// Anzahl und Ø ohne Ursache: „3 statt 2 Buchungen, Ø 163,28 € statt 141,98 €“; was gleich blieb, steht am Ende mit „wie
/// davor“.
let private countAndAverageText (category: ComparedCategory) : string =
    let before, now = category.BookingsBefore.Count, category.BookingsNow.Count
    match bothAverages category with
    | Some (averageBefore, averageNow) when before = now && averageBefore <> averageNow ->
        $"Ø {moneyText averageNow} statt {moneyText averageBefore}, {entryCountText now} wie davor"
    | Some (averageBefore, averageNow) when averageBefore <> averageNow ->
        $"{countsText before now}, Ø {moneyText averageNow} statt {moneyText averageBefore}"
    | Some (_, average) when before = now -> $"{entryCountText now} und Ø {moneyText average} wie davor"
    | Some (_, average) -> $"{countsText before now}, Ø {moneyText average} wie davor"
    | None when before = now -> "nur Erstattungen"
    | None -> countsText before now

/// Ein Teil der Zerlegung in Worten, `more`: die Kategorie kostet durch ihn mehr.
let private driverText (more: bool) (driver: SpendingDriver) : string =
    match driver, more with
    | ByCount, true -> "öfter"
    | ByCount, false -> "seltener"
    | ByAverage, true -> "mehr je Buchung"
    | ByAverage, false -> "weniger je Buchung"
    | ByRefunds, true -> "weniger erstattet"
    | ByRefunds, false -> "mehr erstattet"

/// Die Zahlen zu einem einzelnen Teil: „31 statt 22 Buchungen“, „Ø 118,00 € statt 92,00 €“, „124,50 € statt 319,00 €“.
let private driverFigures (category: ComparedCategory) (driver: SpendingDriver) : string option =
    match driver with
    | ByCount -> Some (countsText category.BookingsBefore.Count category.BookingsNow.Count)
    | ByAverage -> bothAverages category |> Option.map (fun (before, now) -> $"Ø {moneyText now} statt {moneyText before}")
    | ByRefunds -> Some $"{moneyText category.BookingsNow.Refunded} statt {moneyText category.BookingsBefore.Refunded}"

/// Die Ursache einer Zeile in Worten, `None` bei „Ohne Kategorie“. Ein Teil allein nennt seine Zahlen, mehrere stehen mit
/// „und“ nebeneinander, der größte zuerst. Eine Kategorie, die nur in einem der Zeiträume Erstattungen und keine Ausgaben
/// hat, steht mit umgekehrter Richtung da und heißt nicht „neu“ oder „weggefallen“.
let causeText (row: SpendingTrendRow) : string option =
    let more = sectionOf row = MoreSpent
    row.Category
    |> Option.map (fun category ->
        match category.Cause with
        | NewCategory when more -> "neu, davor keine Buchung"
        | NewCategory -> "nur Erstattungen, davor keine Buchung"
        | EndedCategory when more -> "davor nur Erstattungen, jetzt keine Buchung"
        | EndedCategory -> "weggefallen, jetzt keine Buchung"
        | MainlyOneBooking booking when more -> $"vor allem eine Buchung: {moneyText booking.Amount}"
        | MainlyOneBooking booking -> $"davor eine große Buchung: {moneyText booking.Amount}"
        | TooFewBookings -> countAndAverageText category
        | BrokenDown breakdown ->
            match breakdown.Drivers with
            | [] -> countAndAverageText category
            | [ driver ] ->
                match driverFigures category driver with
                | Some figures -> $"{driverText more driver}: {figures}"
                | None -> driverText more driver
            | [ first; second ] -> $"{driverText more first} und {driverText more second}"
            | first :: rest -> driverText more first + ", " + (rest |> List.map (driverText more) |> String.concat " und "))

/// Was der Screenreader an einer Zeile liest: „Lebensmittel, Alltag, +1.466,21 €, mehr je Buchung und öfter“.
let rowLabel (row: SpendingTrendRow) : string =
    [ Some row.Name; row.Category |> Option.map (fun c -> c.Group); Some (changeText row.Difference); causeText row ] |> List.choose id |> String.concat ", "

// ============================================
// Einzelheiten einer Zeile
// ============================================

/// Die gewählte Zeile, `None` ohne Wahl oder ohne Report.
let selectedRow (model: Model) : SpendingTrendRow option =
    match model.Report, model.Selected with
    | Success report, Some key -> report.Rows |> List.tryFind (fun r -> rowKey r = key)
    | _ -> None

/// Oben klein in den Einzelheiten: die Gruppe, bei „Ohne Kategorie“ „Ausgaben“ wie im Report „Einnahmen und Ausgaben“.
let overlineOf (row: SpendingTrendRow) : string =
    row.Category |> Option.map (fun c -> c.Group) |> Option.defaultValue "Ausgaben"

/// Neben der Differenz: „mehr als davor“, „weniger als davor“.
let directionText (row: SpendingTrendRow) : string =
    match sectionOf row with
    | MoreSpent -> "mehr als davor"
    | LessSpent -> "weniger als davor"

/// Eine Zeile der Tabelle „Davor“ und „Jetzt“.
type CompareLine = { Label: string; Before: string; Now: string }

/// Summe, Buchungen, Ø je Buchung und, wenn es in einem der Zeiträume welche gibt, die Erstattungen. „Ohne Kategorie“ hat nur
/// die Summe.
let compareLines (row: SpendingTrendRow) : CompareLine list =
    let averageText (bookings: PeriodBookings) = bookings.AverageAmount |> Option.map moneyText |> Option.defaultValue "–"
    [ { Label = "Summe"; Before = moneyText row.SpendingBefore.Sum; Now = moneyText row.SpendingNow.Sum }
      match row.Category with
      | Some { BookingsBefore = before; BookingsNow = now } ->
          { Label = "Buchungen"; Before = Money.formatCount before.Count; Now = Money.formatCount now.Count }
          { Label = "Ø je Buchung"; Before = averageText before; Now = averageText now }
          if before.Refunded.Amount <> 0m || now.Refunded.Amount <> 0m then
              { Label = "Erstattet"; Before = moneyText before.Refunded; Now = moneyText now.Refunded }
      | None -> () ]

/// Die Teile der Zerlegung in Euro („öfter gebucht +685,65 €“), Teile mit 0 fehlen; leer ohne Zerlegung.
let causeParts (row: SpendingTrendRow) : (string * string) list =
    match row.Category with
    | Some { Cause = BrokenDown breakdown } ->
        [ ByCount, breakdown.CountPart; ByAverage, breakdown.AveragePart; ByRefunds, breakdown.RefundPart ]
        |> List.filter (fun (_, part) -> part.Amount <> 0m)
        |> List.map (fun (driver, part) ->
            let text = driverText (part.Amount > 0m) driver
            (if driver = ByCount then $"{text} gebucht" else text), changeText part)
    | _ -> []

/// „Die große Buchung“: die Buchung, die den Unterschied vor allem ausmacht. Die Überschrift nennt Monat und Jahr, weil sie
/// aus beiden Zeiträumen stammen kann. `Label` liest der Screenreader.
type LargeBooking = { EntryId: Guid; Heading: string; Day: string; Payee: string; Amount: string; Label: string }

let largeBooking (row: SpendingTrendRow) : LargeBooking option =
    match row.Category with
    | Some { Cause = MainlyOneBooking booking } ->
        let payee = booking.Payee |> Option.defaultValue NoPayeeText
        let amount, day = moneyText booking.Amount, entryDateText booking.Date
        Some
            { EntryId = booking.EntryId
              Heading = $"Die große Buchung, {monthLabel (monthKeyOf (monthIndexOfDay booking.Date))}"
              Day = day
              Payee = payee
              Amount = amount
              Label = $"{payee}, {amount}, {day}{booking.Date.Year}, im Kassenbuch öffnen" }
    | _ -> None

/// Ein Monat in „Je Monat“: Name, Jahr (nur über zwölf Monate, am ersten und an jedem Januar), beide Beträge und die Längen
/// ihrer Balken in Prozent des größten Betrags der Zeile.
type TrendMonth = {
    Key: string
    Label: string
    Year: string option
    Before: string
    Now: string
    BeforeWidth: float
    NowWidth: float
}

/// Die Monate des Zeitraums, ältester zuerst. Ein Monat mit Netto-Erstattung hat keinen Balken und einen Betrag im Minus.
let monthLines (report: SpendingTrendReport) (row: SpendingTrendRow) : TrendMonth list =
    let largest = row.SpendingBefore.Monthly @ row.SpendingNow.Monthly |> List.fold (fun largest money -> max largest money.Amount) 0m
    let amountAt (index: int) (spending: PeriodSpending) = List.tryItem index spending.Monthly |> Option.defaultValue (euro 0m)
    let text (money: Money) = Money.formatAmountText false false money.Amount money.Currency
    let long = report.MonthsNow.Length > 12
    report.MonthsNow
    |> List.choose tryMonthIndex
    |> List.mapi (fun index month ->
        let before, now = amountAt index row.SpendingBefore, amountAt index row.SpendingNow
        { Key = monthKeyOf month
          Label = shortMonth month
          Year = if long && (index = 0 || month % 12 = 0) then Some (string (month / 12)) else None
          Before = text before
          Now = text now
          BeforeWidth = barWidth largest before.Amount
          NowWidth = barWidth largest now.Amount })

/// Der Zeitraum einer Seite, `SideBefore`: der Vergleichszeitraum.
let sideRange (model: Model) (side: TrendSide) : MonthIndex * MonthIndex =
    match side with
    | SideNow -> rangeOf model
    | SideBefore -> comparisonRange (rangeOf model)

/// „Dez 2025 – Nov 2026 im Kassenbuch zeigen →“.
let ledgerText (model: Model) (side: TrendSide) : string = $"{rangeText (sideRange model side)} im Kassenbuch zeigen →"

/// Die Filter für den Sprung ins Kassenbuch: genau die gewählte Kategorie (oder der Chip „Ohne Kategorie“) und der Zeitraum.
/// `None` ohne gewählte Zeile.
let ledgerFilters (model: Model) (side: TrendSide) : Components.Ledger.Types.Filters option =
    selectedRow model
    |> Option.map (fun row ->
        let first, last = sideRange model side
        let dated = monthFilters first last
        match row.Category with
        | Some category -> { dated with CategoryIds = Set.singleton category.CategoryId }
        | None -> { dated with WithoutCategory = true })

// ============================================
// Fokus
// ============================================

/// Der CSS-Selektor der Zeile mit `key` (`data-trend-row`).
let rowSelector (key: string) : string = $"[data-trend-row=\"{key}\"]"

/// Wohin der Fokus geht, wenn Esc etwas schließt: ein offenes Menü an seinen Knopf, sonst offene Einzelheiten an ihre Zeile;
/// `None`, wenn nichts offen ist.
let escapeTarget (model: Model) : string option =
    if model.MenuOpen then Some $"[data-testid=\"{menuTrigger PeriodMenu}\"]" else model.Selected |> Option.map rowSelector
