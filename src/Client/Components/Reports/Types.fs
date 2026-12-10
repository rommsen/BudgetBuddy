/// Die Seite „Reports“ mit dem Report „Einnahmen und Ausgaben“ (budgeting-jjy6p): Zeitraum, Kategorienfilter, Klappen,
/// Texte und das Laden. Alles hier ist rein; der laufende Monat kommt als Parameter (Berliner Kalendertag).
module Components.Reports.Types

open System
open Shared.Domain
open Shared.Budgeting
open Types

// ============================================
// Monate
// ============================================

/// Ein Monat als fortlaufende Zahl (Jahr · 12 + Monat − 1): so rechnen Verschieben und Länge ohne Kalender.
type MonthIndex = int

/// Der Monat eines Kalendertags.
let monthIndexOfDay (day: DateTime) : MonthIndex = day.Year * 12 + day.Month - 1

/// Der Monat aus "YYYY-MM-01", `None` bei einem unlesbaren Wert.
let tryMonthIndex (key: string) : MonthIndex option =
    match key.Split '-' with
    | [| yyyy; mm; _ |] ->
        match Int32.TryParse yyyy, Int32.TryParse mm with
        | (true, year), (true, month) when month >= 1 && month <= 12 -> Some (year * 12 + month - 1)
        | _ -> None
    | _ -> None

/// Der Monatserste als "YYYY-MM-01", ohne Formatangabe wie `:D2` (Fable-Falle, `.claude/rules/fable-pitfalls.md`).
let monthKeyOf (index: MonthIndex) : string =
    (string (index / 12)).PadLeft(4, '0') + "-" + (string (index % 12 + 1)).PadLeft(2, '0') + "-01"

let private yearOf (index: MonthIndex) : int = index / 12

/// "Jul" aus dem Monat.
let shortMonth (index: MonthIndex) : string = shortMonthLabel (monthKeyOf index)

/// "Jul 2026" aus dem Monat.
let shortMonthYear (index: MonthIndex) : string = $"{shortMonth index} {yearOf index}"

/// Ein Zeitraum als Text: „Dez 2026“, im selben Jahr „Jul – Dez 2026“, sonst „Nov 2025 – Feb 2026“.
let spanText (first: MonthIndex) (last: MonthIndex) : string =
    if first = last then shortMonthYear last
    elif yearOf first = yearOf last then $"{shortMonth first} – {shortMonthYear last}"
    else $"{shortMonthYear first} – {shortMonthYear last}"

// ============================================
// Zeitraum
// ============================================

/// Die Vorgaben des Zeitraum-Menüs. Sie bleiben relativ zum laufenden Monat und rücken am Monatsersten weiter.
type PeriodPreset =
    | LastThree
    | LastSix
    | LastTwelve
    | ThisYear
    | LastYear
    | Everything

/// Der gewählte Zeitraum: eine Vorgabe oder „Frei“ mit erstem und letztem Monat.
type Period =
    | Preset of PeriodPreset
    | Custom of first: MonthIndex * last: MonthIndex

/// Die Vorgaben in der Folge des Menüs (Skizze Board E).
let presets : PeriodPreset list = [ LastThree; LastSix; LastTwelve; ThisYear; LastYear; Everything ]

/// Höchstens so viele Monate liest der Report (`getIncomeExpenseReport`).
[<Literal>]
let MaxMonths = 120

/// Erster und letzter Monat eines Zeitraums. `current`: der laufende Monat. „Alles“ beginnt mit dem Monat der ersten
/// Buchung (`firstBooking`, ohne Buchung der laufende Monat) und umfasst höchstens die letzten 120 Monate. „Dieses
/// Jahr“ endet mit dem laufenden Monat.
let periodRange (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : MonthIndex * MonthIndex =
    let january = current - current % 12
    match period with
    | Preset LastThree -> current - 2, current
    | Preset LastSix -> current - 5, current
    | Preset LastTwelve -> current - 11, current
    | Preset ThisYear -> january, current
    | Preset LastYear -> january - 12, january - 1
    | Preset Everything ->
        let first = firstBooking |> Option.defaultValue current |> min current
        max first (current - MaxMonths + 1), current
    | Custom (first, last) -> first, last

/// Der Name eines Zeitraums im Knopf und im Menü.
let periodName (period: Period) : string =
    match period with
    | Preset LastThree -> "Letzte 3 Monate"
    | Preset LastSix -> "Letzte 6 Monate"
    | Preset LastTwelve -> "Letzte 12 Monate"
    | Preset ThisYear -> "Dieses Jahr"
    | Preset LastYear -> "Letztes Jahr"
    | Preset Everything -> "Alles"
    | Custom _ -> "Frei"

/// Der Zeitraum einer Vorgabe rechts im Menü, gedämpft: „Jul – Dez“, „2026“, „2025“, „ab Jan 2021“. Ohne bekannte erste
/// Buchung steht bei „Alles“ nichts.
let presetHint (current: MonthIndex) (firstBooking: MonthIndex option) (preset: PeriodPreset) : string =
    let first, last = periodRange current firstBooking (Preset preset)
    match preset with
    | LastThree
    | LastSix
    | LastTwelve -> $"{shortMonth first} – {shortMonth last}"
    | ThisYear
    | LastYear -> string (yearOf last)
    | Everything ->
        match firstBooking with
        | Some _ -> $"ab {shortMonthYear first}"
        | None -> ""

/// Verschiebt den Zeitraum um seine Länge: `-1` nach vorn (früher), `+1` zurück (später), nie über den laufenden Monat
/// hinaus. Das Ergebnis ist „Frei“.
let shiftPeriod (direction: int) (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : Period =
    let first, last = periodRange current firstBooking period
    let length = last - first + 1
    let shiftedLast = min current (last + direction * length)
    Custom (shiftedLast - length + 1, shiftedLast)

/// Geht › („Späterer Zeitraum“)? Nicht, solange der Zeitraum den laufenden Monat enthält.
let canShiftLater (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : bool =
    let _, last = periodRange current firstBooking period
    last < current

/// „Von“ unter „Frei“: der neue erste Monat. Liegt „Bis“ davor, rückt es auf „Von“; mehr als 120 Monate kürzt „Bis“.
let withFrom (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) (from: MonthIndex) : Period =
    let _, last = periodRange current firstBooking period
    let from = min from current
    Custom (from, last |> max from |> min (from + MaxMonths - 1))

/// „Bis“ unter „Frei“: der neue letzte Monat. Liegt „Von“ danach, rückt es auf „Bis“; mehr als 120 Monate kürzt „Von“.
let withTo (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) (until: MonthIndex) : Period =
    let first, _ = periodRange current firstBooking period
    let until = min until current
    Custom (first |> min until |> max (until - MaxMonths + 1), until)

/// Die Monate der Auswahl „Von“ und „Bis“, ältester zuerst: ab der ersten Buchung (oder dem Beginn des Zeitraums, wenn
/// der früher liegt, mindestens zwölf Monate zurück) bis zum laufenden Monat, höchstens 120.
let monthChoices (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : MonthIndex list =
    let first, _ = periodRange current firstBooking period
    let start =
        [ Some first; firstBooking; Some (current - 11) ]
        |> List.choose id
        |> List.min
        |> max (current - MaxMonths + 1)
    [ start..current ]

/// Die Anfrage an den Report.
let queryOf (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : IncomeExpenseQuery =
    let first, last = periodRange current firstBooking period
    { FirstMonth = monthKeyOf first; LastMonth = monthKeyOf last }

// ============================================
// Texte des Kopfs und der Spalten
// ============================================

let private monthsOfKind (kind: MonthKind) (months: ReportMonth list) : MonthIndex list =
    months |> List.filter (fun m -> m.Kind = kind) |> List.choose (fun m -> tryMonthIndex m.Month)

/// Der Satz unter dem Kopf am PC: „Beträge in €. Ø über die 5 vollen Monate Jul bis Nov, Dezember läuft und zählt
/// nicht mit. Gelb: deutlich über dem eigenen Ø.“ Ohne laufenden Monat entfällt dessen Teil, ohne vollen Monat der
/// Teil zum Ø und der Satz zu Gelb (ohne Ø gibt es keinen Ausreißer).
let noteText (months: ReportMonth list) : string =
    let full = monthsOfKind PastMonth months
    let running = monthsOfKind CurrentMonth months |> List.tryHead
    let average =
        match full with
        | [] -> None
        | [ single ] -> Some $"Ø über den vollen Monat {shortMonth single}"
        | _ ->
            let first, last = List.head full, List.last full
            let span =
                if yearOf first = yearOf last then $"{shortMonth first} bis {shortMonth last}"
                else $"{shortMonthYear first} bis {shortMonthYear last}"
            Some $"Ø über die {full.Length} vollen Monate {span}"
    let runningPart = running |> Option.map (fun m -> $"{monthNameLabel (monthKeyOf m)} läuft und zählt nicht mit")
    let middle =
        match average, runningPart with
        | Some a, Some r -> [ $"{a}, {r}." ]
        | Some a, None -> [ $"{a}." ]
        | None, Some r -> [ $"{r}." ]
        | None, None -> []
    [ "Beträge in €." ] @ middle @ (if full.IsEmpty then [] else [ "Gelb: deutlich über dem eigenen Ø." ])
    |> String.concat " "

/// Der Satz unter dem Kopf am Handy: „Jul – Dez 2026, Beträge in €. Nach rechts wischen für ältere Monate. Gelb:
/// deutlich über dem eigenen Ø.“ Ohne vollen Monat entfällt der Satz zu Gelb wie am PC (`noteText`).
let mobileNoteText (first: MonthIndex) (last: MonthIndex) (months: ReportMonth list) : string =
    let yellow = if (monthsOfKind PastMonth months).IsEmpty then "" else " Gelb: deutlich über dem eigenen Ø."
    $"{spanText first last}, Beträge in €. Nach rechts wischen für ältere Monate.{yellow}"

/// Kopf einer Monatsspalte: „Jul 2026“, der laufende Monat „Dez“ mit dem Zusatz „· läuft“.
let monthHeader (month: ReportMonth) : string * string option =
    match tryMonthIndex month.Month with
    | Some index when month.Kind = CurrentMonth -> shortMonth index, Some "· läuft"
    | Some index -> shortMonthYear index, None
    | None -> month.Month, None

/// Kopf der Spalte Durchschnitt: „Ø 5 Mon.“, ohne vollen Monat nur „Ø“.
let averageHeader (fullMonths: int) : string =
    if fullMonths > 0 then $"Ø {fullMonths} Mon." else "Ø"

// ============================================
// Kategorienfilter
// ============================================

/// Die Kategorien des Reports je Gruppe (Id und Name), in der Folge der Tabelle. „Ohne Kategorie“ ist keine Kategorie
/// und bleibt immer stehen.
let categoriesOf (report: IncomeExpenseReport) : (string * (Guid * string) list) list =
    report.Expenses
    |> List.map (fun g -> g.Name, g.Categories |> List.choose (fun c -> c.CategoryId |> Option.map (fun id -> id, c.Name)))

/// Gewählte und alle Kategorien aus den Gruppen des Menüs (`categoriesOf`).
let selectionCountsOf (excluded: Set<Guid>) (groups: (string * (Guid * string) list) list) : int * int =
    let ids = groups |> List.collect (snd >> List.map fst)
    ids |> List.filter (fun id -> not (excluded.Contains id)) |> List.length, ids.Length

/// Gewählte und alle Kategorien des Reports.
let selectionCounts (excluded: Set<Guid>) (report: IncomeExpenseReport) : int * int =
    selectionCountsOf excluded (categoriesOf report)

/// Steht unter „Ausgaben“ der leere Zustand „Keine Kategorie gewählt.“? Ja, wenn der Report Kategorien hat und alle
/// abgewählt sind (Entscheidung Roman, Review zu budgeting-jjy6p). Ohne Kategorie im Report gibt es nichts zu wählen.
let showsNoCategoryChosen (excluded: Set<Guid>) (report: IncomeExpenseReport) : bool =
    match selectionCounts excluded report with
    | 0, total -> total > 0
    | _ -> false

/// Der Knopf der Kategorien: „Alle Kategorien“, sonst „<n> Kategorien“ („1 Kategorie“). Vor dem ersten Laden gilt der
/// Filter allein.
let categoryButtonText (excluded: Set<Guid>) (report: IncomeExpenseReport option) : string =
    match report with
    | None when excluded.IsEmpty -> "Alle Kategorien"
    | None -> "Kategorien"
    | Some report ->
        match selectionCounts excluded report with
        | selected, total when selected = total -> "Alle Kategorien"
        | 1, _ -> "1 Kategorie"
        | selected, _ -> $"{selected} Kategorien"

/// Die Zahl rechts an einer Gruppe im Kategorien-Menü: „3“, wenn alle gewählt sind, sonst „1 von 3“.
let groupCountText (selected: int) (total: int) : string =
    if selected = total then string total else $"{selected} von {total}"

/// Passt eine Kategorie zur Suche? Name oder Gruppe enthalten den Text, ohne Groß- und Kleinschreibung.
let matchesSearch (search: string) (groupName: string) (name: string) : bool =
    let needle = search.Trim().ToLowerInvariant()
    needle = "" || name.ToLowerInvariant().Contains needle || groupName.ToLowerInvariant().Contains needle

/// Schaltet eine Gruppe im Kategorien-Menü: sind alle ihre Kategorien gewählt, werden alle abgewählt, sonst alle gewählt.
let toggleGroup (excluded: Set<Guid>) (ids: Guid list) : Set<Guid> =
    if ids |> List.forall (fun id -> not (excluded.Contains id)) then Set.union excluded (Set.ofList ids)
    else Set.difference excluded (Set.ofList ids)

// ============================================
// Zahlen nach dem Filter
// ============================================

/// Die Zahlen einer Zeile aus ihren Beträgen je Monat, wie im Server (`Domain.reportFigures`): Summe über alle Monate,
/// Durchschnitt über die vollen (vergangenen), auf Cent kaufmännisch gerundet; ohne vollen Monat keiner.
let figuresOf (months: ReportMonth list) (amounts: decimal list) : ReportFigures =
    let euro amount = { Amount = amount; Currency = "EUR" }
    let full = List.zip months amounts |> List.filter (fun (m, _) -> m.Kind = PastMonth) |> List.map snd
    { ByMonth = amounts |> List.map euro
      Total = euro (List.sum amounts)
      Average =
        match full with
        | [] -> None
        | values -> Some (euro (roundHalfUp (List.sum values / decimal values.Length * 100m) / 100m)) }

let private columnSums (months: ReportMonth list) (rows: decimal list list) : decimal list =
    rows |> List.fold (List.map2 (+)) (months |> List.map (fun _ -> 0m))

let private amountsOf (figures: ReportFigures) : decimal list = figures.ByMonth |> List.map (fun m -> m.Amount)

/// Der Report ohne die abgewählten Kategorien: sie fehlen in den Zeilen, in der Summe ihrer Gruppe, in der Summe der
/// Ausgaben und im Netto. Eine Gruppe ohne gewählte Kategorie fällt weg. Ohne Abwahl bleibt der Report, wie er ist.
let withoutCategories (excluded: Set<Guid>) (report: IncomeExpenseReport) : IncomeExpenseReport =
    if excluded.IsEmpty then
        report
    else
        let months = report.Months
        let kept (row: ExpenseRow) = row.CategoryId |> Option.forall (fun id -> not (excluded.Contains id))
        let groups =
            report.Expenses
            |> List.choose (fun g ->
                match g.Categories |> List.filter kept with
                | [] -> None
                | rows -> Some { g with Categories = rows; Sum = figuresOf months (columnSums months (rows |> List.map (fun r -> amountsOf r.Figures))) })
        let expenses =
            columnSums
                months
                ((groups |> List.map (fun g -> amountsOf g.Sum)) @ (report.Uncategorized |> Option.map (fun r -> amountsOf r.Figures) |> Option.toList))
        { report with
            Expenses = groups
            ExpenseSum = figuresOf months expenses
            Net = figuresOf months (List.map2 (-) (amountsOf report.IncomeSum) expenses) }

// ============================================
// Klappen
// ============================================

/// Was sich in der Tabelle auf- und zuklappen lässt.
type Fold =
    | IncomeSection
    | ExpenseSection
    | GroupFold of name: string

/// Offen beim Start: am PC alles, am Handy nur der Abschnitt „Ausgaben“ (Einnahmen und Gruppen je eine Zeile mit Summe).
let openByDefault (desktop: bool) (fold: Fold) : bool = desktop || fold = ExpenseSection

/// Ist ein Teil offen? Der Stand beim Start nach Gerät, jeder Tipp auf den Pfeil kehrt ihn um (`Toggled`).
let isOpen (desktop: bool) (toggled: Set<Fold>) (fold: Fold) : bool =
    openByDefault desktop fold <> toggled.Contains fold

// ============================================
// Töne der Beträge
// ============================================

/// Wie ein Betrag einer Zeile aussieht, unabhängig vom Gerät.
type AmountTone =
    | AmountPlain
    | AmountSoft
    | AmountMuted
    | AmountOutlier
    | AmountGain
    | AmountLoss

/// Der Ton eines Betrags. 0,00 gedämpft; Ausreißer gelb (nur Ausgabenzeilen reichen `outlier` herein); im laufenden
/// Monat und in der Spalte Ø weicher; ein negativer Betrag einer Ausgabenzeile (mehr Erstattung als Ausgabe) weicher,
/// ohne Rot. Netto: positiv grün, negativ rot (`net`).
let amountTone (net: bool) (soft: bool) (outlier: bool) (amount: decimal) : AmountTone =
    if net then (if amount > 0m then AmountGain elif amount < 0m then AmountLoss else AmountMuted)
    elif outlier then AmountOutlier
    elif amount = 0m then AmountMuted
    elif soft || amount < 0m then AmountSoft
    else AmountPlain

/// Ein Betrag im Report: deutsches Format ohne €-Zeichen, Minus als „−“; Netto mit „+“ vor einem positiven Betrag.
let amountText (net: bool) (amount: decimal) : string =
    let cents = roundHalfUp (abs amount * 100m) |> int64
    let integer = string (cents / 100L)
    let grouped =
        integer
        |> Seq.rev
        |> Seq.chunkBySize 3
        |> Seq.map (fun chunk -> String(Array.rev chunk))
        |> Seq.rev
        |> String.concat "."
    let text = $"{grouped},{(string (cents % 100L)).PadLeft(2, '0')}"
    if cents = 0L then text
    elif amount < 0m then $"−{text}"
    elif net then $"+{text}"
    else text

// ============================================
// Tabelle
// ============================================

/// Eine Spalte nach der ersten: ein Monat (Stelle in `Months`), der Durchschnitt oder die Summe.
type ColumnSlot =
    | MonthSlot of index: int * month: ReportMonth
    | AverageSlot
    | TotalSlot

/// Die Spalten: am PC die Monate ältester zuerst, dann Ø und Summe; am Handy Ø, die Monate neueste zuerst, dann Summe
/// (Skizze Board A und C).
let columnSlots (desktop: bool) (report: IncomeExpenseReport) : ColumnSlot list =
    let months = report.Months |> List.mapi (fun i m -> MonthSlot (i, m))
    if desktop then months @ [ AverageSlot; TotalSlot ] else [ AverageSlot ] @ List.rev months @ [ TotalSlot ]

/// Kopf einer Spalte: Schlüssel („2026-07-01“, „avg“, „total“), Text, Zusatz („· läuft“), laufender Monat, Linie davor
/// (am PC vor Ø) und ein `title`.
type TableColumn = {
    Key: string
    Label: string
    Note: string option
    Running: bool
    Divider: bool
    Title: string option
}

let private columnOf (desktop: bool) (report: IncomeExpenseReport) (slot: ColumnSlot) : TableColumn =
    match slot with
    | MonthSlot (_, month) ->
        let label, note = monthHeader month
        { Key = month.Month; Label = label; Note = note; Running = month.Kind = CurrentMonth; Divider = false; Title = None }
    | AverageSlot ->
        let full = report.Months |> List.filter (fun m -> m.Kind = PastMonth)
        let title =
            match full with
            | [] -> None
            | _ -> Some $"Durchschnitt über {shortMonthLabel (List.head full).Month} bis {shortMonthLabel (List.last full).Month}"
        { Key = "avg"; Label = averageHeader report.FullMonths; Note = None; Running = false; Divider = desktop; Title = title }
    | TotalSlot -> { Key = "total"; Label = "Summe"; Note = None; Running = false; Divider = false; Title = None }

/// Die Köpfe der Spalten nach der ersten, in der Folge von `columnSlots`.
let tableColumns (desktop: bool) (report: IncomeExpenseReport) : TableColumn list =
    columnSlots desktop report |> List.map (columnOf desktop report)

/// Eine Zelle: der Text des Betrags (leer: kein Ø ohne vollen Monat) und sein Ton.
type TableCell = { Text: string; Tone: AmountTone }

/// Die Art einer Zeile. Abschnitt und Gruppe tragen, was sie klappen, und ob sie offen sind; `NoCategoryRow` ist der
/// leere Zustand, wenn alle Kategorien abgewählt sind.
type TableRowKind =
    | SectionRow of fold: Fold * isOpen: bool
    | GroupRow of fold: Fold * isOpen: bool
    | ItemRow of depth: int
    | TotalRow
    | NoCategoryRow

/// Eine Zeile: `Cells` in der Folge der Spalten; leer lässt die Zellen frei (Kopf eines offenen Abschnitts).
type TableRow = { Key: string; Label: string; Kind: TableRowKind; Cells: TableCell list }

/// Die Art einer Zeile für die Töne: eine Zeile darunter (Ø gedämpft), eine Summe oder Netto.
type private Line =
    | DetailLine
    | SumLine
    | NetLine

/// Die Zellen einer Zeile in der Folge der Spalten. `outliers`: die Monate mit gelber Zelle (nur Ausgabenzeilen).
let private cellsOf (slots: ColumnSlot list) (line: Line) (outliers: string list) (figures: ReportFigures) : TableCell list =
    let net = line = NetLine
    let cell soft outlier (amount: decimal) : TableCell =
        { Text = amountText net amount; Tone = amountTone net soft outlier amount }
    slots
    |> List.map (fun slot ->
        match slot with
        | MonthSlot (index, month) ->
            let amount = figures.ByMonth |> List.tryItem index |> Option.map (fun m -> m.Amount) |> Option.defaultValue 0m
            cell (month.Kind <> PastMonth) (List.contains month.Month outliers) amount
        | AverageSlot ->
            match figures.Average with
            | Some average -> cell (line = DetailLine) false average.Amount
            | None -> { Text = ""; Tone = AmountMuted }
        | TotalSlot -> cell false false figures.Total.Amount)

/// Der Satz des leeren Zustands unter „Ausgaben“.
[<Literal>]
let NoCategoryText = "Keine Kategorie gewählt."

/// Die Zeilen der Tabelle: Einnahmen je Payee mit Summe, Ausgaben je Gruppe mit ihren Kategorien, „Ohne Kategorie“, die
/// Summe der Ausgaben und Netto. Ein zugeklappter Abschnitt zeigt seine Summe in der Kopfzeile, „Summe Einnahmen“ steht
/// nur bei offenem Abschnitt. `noCategory`: alle Kategorien sind abgewählt, unter „Ausgaben“ steht zuerst der leere
/// Zustand. `report` ist der Report nach dem Filter (`withoutCategories`).
let tableRows (desktop: bool) (toggled: Set<Fold>) (noCategory: bool) (report: IncomeExpenseReport) : TableRow list =
    let slots = columnSlots desktop report
    let opened = isOpen desktop toggled
    let section key label fold (sum: ReportFigures) : TableRow =
        let isOpenNow = opened fold
        { Key = key
          Label = label
          Kind = SectionRow (fold, isOpenNow)
          Cells = if isOpenNow then [] else cellsOf slots SumLine [] sum }
    let total key label line figures : TableRow =
        { Key = key; Label = label; Kind = TotalRow; Cells = cellsOf slots line [] figures }
    let expenseItem (depth: int) (row: ExpenseRow) : TableRow =
        { Key = (match row.CategoryId with Some id -> string id | None -> "ohne-kategorie")
          Label = row.Name
          Kind = ItemRow depth
          Cells = cellsOf slots DetailLine row.Outliers row.Figures }
    [ yield section "income" "Einnahmen" IncomeSection report.IncomeSum
      if opened IncomeSection then
          for income in report.Income do
              yield
                  // „payee:“ vor einem Namen, „payee-ohne“ ohne Payee: kein Name erreicht den Schlüssel ohne Payee.
                  { Key = (match income.Payee with Some payee -> "payee:" + payee | None -> "payee-ohne")
                    Label = income.Payee |> Option.defaultValue "ohne Payee"
                    Kind = ItemRow 1
                    Cells = cellsOf slots DetailLine [] income.Figures }
          yield total "income-sum" "Summe Einnahmen" SumLine report.IncomeSum
      yield section "expenses" "Ausgaben" ExpenseSection report.ExpenseSum
      if opened ExpenseSection then
          if noCategory then
              yield { Key = "no-category"; Label = NoCategoryText; Kind = NoCategoryRow; Cells = [] }
          for group in report.Expenses do
              let fold = GroupFold group.Name
              yield
                  { Key = "group-" + group.Name
                    Label = group.Name
                    Kind = GroupRow (fold, opened fold)
                    Cells = cellsOf slots SumLine [] group.Sum }
              if opened fold then
                  for row in group.Categories do
                      yield expenseItem 2 row
          match report.Uncategorized with
          | Some row -> yield expenseItem 1 row
          | None -> ()
          yield total "expense-sum" "Summe Ausgaben" SumLine report.ExpenseSum
      yield total "net" "Netto" NetLine report.Net ]

// ============================================
// Modell
// ============================================

/// Das offene Menü im Kopf.
type Menu =
    | PeriodMenu
    | CategoryMenu

/// Die `data-testid` des Knopfs, der ein Menü öffnet.
let menuTrigger (menu: Menu) : string =
    match menu with
    | PeriodMenu -> "report-period"
    | CategoryMenu -> "report-categories"

/// Wohin der Fokus nach einer Taste im Kopf geht: Esc bei offenem Menü schließt es und gibt den Fokus an dessen
/// Auslöser (Styleguide §7.8 Punkt 6); jede andere Taste und Esc ohne Menü ändern nichts.
let escapeFocusTarget (key: string) (menu: Menu option) : string option =
    match key, menu with
    | "Escape", Some open' -> Some (menuTrigger open')
    | _ -> None

type Model = {
    /// Der laufende Monat (Berliner Kalendertag beim Betreten).
    CurrentMonth: MonthIndex
    Period: Period
    /// Der Monat der ersten Buchung aus der letzten Antwort, Beginn von „Alles“.
    FirstBooking: MonthIndex option
    Report: RemoteData<IncomeExpenseReport>
    /// Die Nummer des laufenden Ladens: eine späte Antwort eines älteren Zeitraums gilt nicht.
    Load: int
    /// Abgewählte Kategorien; neue Kategorien eines anderen Zeitraums sind gewählt.
    Excluded: Set<Guid>
    /// Die Kategorien des letzten gelesenen Reports (`categoriesOf`), für das Kategorien-Menü und „Keine“: sie bleiben
    /// stehen, während ein anderer Zeitraum lädt, damit das offene Menü nicht leer wird.
    Categories: (string * (Guid * string) list) list
    /// Umgekehrt gegen den Stand beim Start (`isOpen`).
    Toggled: Set<Fold>
    Menu: Menu option
    CategorySearch: string
}

type Msg =
    /// Die Seite wird betreten, mit dem Berliner Kalendertag: „Letzte 6 Monate“, alle Kategorien, alles offen nach Gerät.
    | Entered of today: DateTime
    | Loaded of load: int * Result<IncomeExpenseReport, string>
    | RetryLoad
    | ShiftEarlier
    | ShiftLater
    | ChoosePreset of PeriodPreset
    | ChooseCustom
    | ChooseFrom of MonthIndex
    | ChooseTo of MonthIndex
    | OpenMenu of Menu
    | CloseMenu
    /// Esc bei offenem Menü: es schließt, der Fokus geht an seinen Auslöser (`escapeFocusTarget`).
    | MenuDismissedByEscape
    | ToggleFold of Fold
    | ToggleCategory of Guid
    | ToggleCategoryGroup of Guid list
    | SelectAllCategories
    | SelectNoCategories
    | SearchCategories of string

/// Der Stand beim Betreten.
let initAt (today: DateTime) : Model =
    { CurrentMonth = monthIndexOfDay today
      Period = Preset LastSix
      FirstBooking = None
      Report = NotAsked
      Load = 0
      Excluded = Set.empty
      Categories = []
      Toggled = Set.empty
      Menu = None
      CategorySearch = "" }

/// Erster und letzter Monat des gewählten Zeitraums.
let rangeOf (model: Model) : MonthIndex * MonthIndex = periodRange model.CurrentMonth model.FirstBooking model.Period
