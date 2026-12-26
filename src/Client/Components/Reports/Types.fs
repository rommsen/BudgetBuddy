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

/// Der Monat aus "YYYY-MM-01", `None` bei einem unlesbaren Wert (`monthNumberOf` in Shared).
let tryMonthIndex (key: string) : MonthIndex option = monthNumberOf key

/// Der Monatserste als "YYYY-MM-01" (`monthOfNumber` in Shared).
let monthKeyOf (index: MonthIndex) : string = monthOfNumber index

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

/// Die Beschriftung des Knopfs am Handy, wo neben dem Namen kein Zeitraum steht: ein freier Zeitraum zeigt sich selbst
/// (`span`, „Jan – Dez 2025“), „Frei“ allein sagte nichts.
let periodPhoneName (span: string) (period: Period) : string =
    match period with
    | Custom _ -> span
    | Preset _ -> periodName period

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

/// „Von“ unter „Frei“ für den Zeitraum `first` bis `last`: der neue erste Monat, höchstens `latest`. Liegt „Bis“ davor,
/// rückt es auf „Von“; mehr als `maxMonths` Monate kürzt „Bis“.
let withFromUpTo (maxMonths: int) (latest: MonthIndex) (_, last: MonthIndex) (from: MonthIndex) : Period =
    let from = min from latest
    Custom (from, last |> max from |> min (from + maxMonths - 1))

/// „Bis“ unter „Frei“ für den Zeitraum `first` bis `last`: der neue letzte Monat, höchstens `latest`. Liegt „Von“ danach,
/// rückt es auf „Bis“; mehr als `maxMonths` Monate kürzt „Von“.
let withToUpTo (maxMonths: int) (latest: MonthIndex) (first: MonthIndex, _) (until: MonthIndex) : Period =
    let until = min until latest
    Custom (first |> min until |> max (until - maxMonths + 1), until)

/// „Von“ in „Einnahmen und Ausgaben“ und „Vermögen“: bis zum laufenden Monat, höchstens 120 Monate.
let withFrom (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) (from: MonthIndex) : Period =
    withFromUpTo MaxMonths current (periodRange current firstBooking period) from

/// „Bis“ in „Einnahmen und Ausgaben“ und „Vermögen“: bis zum laufenden Monat, höchstens 120 Monate.
let withTo (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) (until: MonthIndex) : Period =
    withToUpTo MaxMonths current (periodRange current firstBooking period) until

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

/// Was das Zeitraum-Menü (`PeriodMenu`) anbietet: die Vorgaben mit ihrem Zeitraum rechts, „Von“ und „Bis“ des gewählten
/// Zeitraums, die Monate zur Wahl und ein Satz ganz unten.
type PeriodOptions = {
    Presets: (PeriodPreset * string) list
    Range: MonthIndex * MonthIndex
    Choices: MonthIndex list
    Note: string option
}

/// Das Menü von „Einnahmen und Ausgaben“ und „Vermögen“: alle Vorgaben, Monate bis zum laufenden, ohne Satz.
let periodOptionsOf (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : PeriodOptions =
    { Presets = presets |> List.map (fun preset -> preset, presetHint current firstBooking preset)
      Range = periodRange current firstBooking period
      Choices = monthChoices current firstBooking period
      Note = None }

/// Die Anfrage an den Report.
let queryOf (current: MonthIndex) (firstBooking: MonthIndex option) (period: Period) : IncomeExpenseQuery =
    let first, last = periodRange current firstBooking period
    { FirstMonth = monthKeyOf first; LastMonth = monthKeyOf last }

// ============================================
// Texte des Kopfs und der Spalten
// ============================================

let private monthsOfKind (kind: MonthKind) (months: ReportMonth list) : MonthIndex list =
    months |> List.filter (fun m -> m.Kind = kind) |> List.choose (fun m -> tryMonthIndex m.Month)

/// Der letzte Satz unter dem Kopf am PC (Skizze Board B, budgeting-rp097).
[<Literal>]
let ClickHint = "Ein Klick auf einen Betrag zeigt seine Buchungen."

/// Der Satz unter dem Kopf am PC: „Beträge in €. Ø über die 5 vollen Monate Jul bis Nov, Dezember läuft und zählt
/// nicht mit. Gelb: deutlich über dem eigenen Ø. Ein Klick auf einen Betrag zeigt seine Buchungen.“ Ohne laufenden
/// Monat entfällt dessen Teil, ohne vollen Monat der Teil zum Ø und der Satz zu Gelb (ohne Ø gibt es keinen
/// Ausreißer).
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
    [ "Beträge in €." ] @ middle @ (if full.IsEmpty then [] else [ "Gelb: deutlich über dem eigenen Ø." ]) @ [ ClickHint ]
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

/// Der Stand des Klappens, solange die Seite offen ist (budgeting-ys1w7). `AllGroups`: der Schalter „Alle Gruppen
/// aufklappen“ oder „zuklappen“, er gilt für jede Gruppe, auch für eine, die erst nach einem Wechsel von Zeitraum oder
/// Filter erscheint. `Toggled`: was ein Tipp auf den Pfeil gegen diesen Stand umgekehrt hat.
type Folds = { AllGroups: bool; Toggled: Set<Fold> }

/// Beim Betreten: die Gruppen zu, nichts umgekehrt.
let initialFolds : Folds = { AllGroups = false; Toggled = Set.empty }

/// Offen ohne Tipp, am PC wie am Handy: „Einnahmen“ zu, „Ausgaben“ offen, eine Gruppe nach dem Schalter (`allGroups`),
/// beim Start zu (eine Zeile mit Summe).
let openByDefault (allGroups: bool) (fold: Fold) : bool =
    match fold with
    | IncomeSection -> false
    | ExpenseSection -> true
    | GroupFold _ -> allGroups

/// Ist ein Teil offen? Der Stand ohne Tipp (`openByDefault`), jeder Tipp auf den Pfeil kehrt ihn um (`Toggled`).
let isOpen (folds: Folds) (fold: Fold) : bool =
    openByDefault folds.AllGroups fold <> folds.Toggled.Contains fold

/// Ein Tipp auf den Pfeil kehrt `fold` um.
let toggleFold (fold: Fold) (folds: Folds) : Folds =
    { folds with Toggled = if folds.Toggled.Contains fold then folds.Toggled.Remove fold else folds.Toggled.Add fold }

/// Sind alle Gruppen offen, die die Tabelle zeigt (`groupNames`)? Bei zugeklapptem Abschnitt „Ausgaben“ nicht, denn dann
/// sieht man keine. Der Knopf im Kopf heißt danach „Alle Gruppen zuklappen“, sonst „Alle Gruppen aufklappen“.
let allGroupsOpen (folds: Folds) (groupNames: string list) : bool =
    isOpen folds ExpenseSection && groupNames |> List.forall (fun name -> isOpen folds (GroupFold name))

/// Der Schalter im Kopf: alle Gruppen auf (`opened`) oder zu, einzelne Tipps auf Gruppen von vorher gelten nicht mehr.
/// „Aufklappen“ öffnet auch einen zugeklappten Abschnitt „Ausgaben“, „Zuklappen“ lässt ihn offen; „Einnahmen“ bleibt,
/// wie es ist.
let setAllGroups (opened: bool) (folds: Folds) : Folds =
    let sections = folds.Toggled |> Set.filter (function GroupFold _ -> false | _ -> true)
    { AllGroups = opened
      // Ohne Umkehrung ist „Ausgaben“ offen (`openByDefault ExpenseSection = true`), deshalb öffnet `Remove` den Abschnitt.
      Toggled = if opened then sections.Remove ExpenseSection else sections }

/// Der Schalter im Kopf: sein Text nach dem Stand und was ein Druck setzt (`Opens`: alle Gruppen auf).
type GroupsToggle = { Text: string; Opens: bool }

/// Der Schalter zu den Gruppen, die die Tabelle zeigt (`groupNames`). Ohne Gruppe keiner: beim Laden, nach einem Fehler
/// und im leeren Zustand „Keine Kategorie gewählt.“ hätte ein Druck keine sichtbare Wirkung außer dem Text.
let groupsToggleFor (folds: Folds) (groupNames: string list) : GroupsToggle option =
    match groupNames with
    | [] -> None
    | names ->
        let allOpen = allGroupsOpen folds names
        Some
            { Text = if allOpen then "Alle Gruppen zuklappen" else "Alle Gruppen aufklappen"
              Opens = not allOpen }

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

/// Ein Betrag wie überall: „48.224,12 €“, im Minus „-12,00 €“ (Reports „Vermögen“ und „Ausgabenentwicklung“).
let moneyText (money: Money) : string =
    Client.DesignSystem.Money.formatAmountText false true money.Amount money.Currency

/// Eine Veränderung mit Vorzeichen: „+4.073,45 €“, „-12,00 €“, ohne Veränderung „0,00 €“.
let changeText (money: Money) : string =
    Client.DesignSystem.Money.formatAmountText (money.Amount <> 0m) true money.Amount money.Currency

// ============================================
// Tabelle
// ============================================

/// Wessen Buchungen eine Zeile zeigt (budgeting-rp097): eine Kategorie der Ausgaben, ein Payee der Einnahmen (`None`:
/// „ohne Payee“) oder „Ohne Kategorie“. Abschnitte, Gruppen und Summen haben keine.
type DrillSubject =
    | CategorySubject of categoryId: Guid
    | PayeeSubject of payee: string option
    | UncategorizedSubject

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

/// Eine Zeile: `Cells` in der Folge der Spalten; leer lässt die Zellen frei (Kopf eines offenen Abschnitts). `Subject`:
/// wessen Buchungen ein Klick auf einen Monatsbetrag oder ein Tipp auf die Zeile zeigt.
type TableRow = { Key: string; Label: string; Kind: TableRowKind; Cells: TableCell list; Subject: DrillSubject option }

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
let tableRows (desktop: bool) (folds: Folds) (noCategory: bool) (report: IncomeExpenseReport) : TableRow list =
    let slots = columnSlots desktop report
    let opened = isOpen folds
    let section key label fold (sum: ReportFigures) : TableRow =
        let isOpenNow = opened fold
        { Key = key
          Label = label
          Kind = SectionRow (fold, isOpenNow)
          Cells = if isOpenNow then [] else cellsOf slots SumLine [] sum
          Subject = None }
    let total key label line figures : TableRow =
        { Key = key; Label = label; Kind = TotalRow; Cells = cellsOf slots line [] figures; Subject = None }
    let expenseItem (depth: int) (row: ExpenseRow) : TableRow =
        { Key = (match row.CategoryId with Some id -> string id | None -> "ohne-kategorie")
          Label = row.Name
          Kind = ItemRow depth
          Cells = cellsOf slots DetailLine row.Outliers row.Figures
          Subject = Some (match row.CategoryId with Some id -> CategorySubject id | None -> UncategorizedSubject) }
    [ yield section "income" "Einnahmen" IncomeSection report.IncomeSum
      if opened IncomeSection then
          for income in report.Income do
              yield
                  // „payee:“ vor einem Namen, „payee-ohne“ ohne Payee: kein Name erreicht den Schlüssel ohne Payee.
                  { Key = (match income.Payee with Some payee -> "payee:" + payee | None -> "payee-ohne")
                    Label = income.Payee |> Option.defaultValue "ohne Payee"
                    Kind = ItemRow 1
                    Cells = cellsOf slots DetailLine [] income.Figures
                    Subject = Some (PayeeSubject income.Payee) }
          yield total "income-sum" "Summe Einnahmen" SumLine report.IncomeSum
      yield section "expenses" "Ausgaben" ExpenseSection report.ExpenseSum
      if opened ExpenseSection then
          if noCategory then
              yield { Key = "no-category"; Label = NoCategoryText; Kind = NoCategoryRow; Cells = []; Subject = None }
          for group in report.Expenses do
              let fold = GroupFold group.Name
              yield
                  { Key = "group-" + group.Name
                    Label = group.Name
                    Kind = GroupRow (fold, opened fold)
                    Cells = cellsOf slots SumLine [] group.Sum
                    Subject = None }
              if opened fold then
                  for row in group.Categories do
                      yield expenseItem 2 row
          match report.Uncategorized with
          | Some row -> yield expenseItem 1 row
          | None -> ()
          yield total "expense-sum" "Summe Ausgaben" SumLine report.ExpenseSum
      yield total "net" "Netto" NetLine report.Net ]

// ============================================
// Buchungen zu einem Betrag (budgeting-rp097)
// ============================================

/// Wo die Buchungen stehen: ab 1280 px (`ReportPanelMinWidth`) im Panel neben der Tabelle (Board B), darunter im Sheet
/// (Board D). Die Hülle
/// folgt der Breite beim Darstellen (`drillShell`), das Modell merkt sie sich nicht.
type DrillShape =
    | DrillPanel
    | DrillSheet

/// Eine Buchung zu einem Betrag, der Betrag im Vorzeichen des Reports: eine Ausgabe positiv, eine Erstattung negativ,
/// eine Einnahme positiv. Bei einem Split nur der Anteil der Kategorie. `Tone` ist die Richtung der Buchung vor dem
/// Umdrehen des Vorzeichens (ledger-gssdy).
type DrillEntry = { EntryId: Guid; Date: DateTime; Payee: string option; Amount: decimal; Tone: Client.DesignSystem.Money.EntryTone }

/// Die gelesenen Buchungen eines Monats und wie viele er hat. „Ohne Kategorie“ liest höchstens
/// `UncategorizedPageSize`, die Zahl kommt dort aus der Antwort (`TotalCount`); eine Kategorie liest alle.
type DrillMonthEntries = { Lines: DrillEntry list; TotalCount: int }

/// Die offenen Buchungen einer Zeile in einem Monat. `IncomeCategory`: die Id von „Inflow: Ready to Assign“ aus der
/// Kategorienliste, für einen Payee nötig (`None`, solange die Liste fehlt).
type Drill = {
    Subject: DrillSubject
    IncomeCategory: Guid option
    Month: MonthIndex
    Entries: RemoteData<DrillMonthEntries>
}

/// Was eine Zeile im Panel und im Sheet zeigt: die Gruppe klein oben („Alltag“, „Einnahmen“, bei „Ohne Kategorie“
/// „Ausgaben“), der Name, ihre Zahlen und Ausreißer aus dem Report.
type DrillRow = { Group: string; Name: string; Figures: ReportFigures; Outliers: string list }

/// Die Zeile zu `subject` im Report (ohne Kategorienfilter), `None`, wenn der Report sie nicht hat.
let drillRow (report: IncomeExpenseReport) (subject: DrillSubject) : DrillRow option =
    match subject with
    | CategorySubject id ->
        report.Expenses
        |> List.tryPick (fun g ->
            g.Categories
            |> List.tryFind (fun c -> c.CategoryId = Some id)
            |> Option.map (fun c -> { Group = g.Name; Name = c.Name; Figures = c.Figures; Outliers = c.Outliers }))
    | PayeeSubject payee ->
        report.Income
        |> List.tryFind (fun i -> i.Payee = payee)
        |> Option.map (fun i -> { Group = "Einnahmen"; Name = payee |> Option.defaultValue "ohne Payee"; Figures = i.Figures; Outliers = [] })
    | UncategorizedSubject ->
        report.Uncategorized
        |> Option.map (fun r -> { Group = "Ausgaben"; Name = r.Name; Figures = r.Figures; Outliers = r.Outliers })

/// Der Monat, mit dem das Sheet beginnt: der neueste volle Monat, ohne vollen Monat der letzte des Zeitraums.
let startMonth (report: IncomeExpenseReport) : MonthIndex option =
    let full = report.Months |> List.filter (fun m -> m.Kind = PastMonth) |> List.choose (fun m -> tryMonthIndex m.Month)
    match full with
    | [] -> report.Months |> List.choose (fun m -> tryMonthIndex m.Month) |> List.tryLast
    | months -> List.tryLast months

/// Der Betrag einer Zeile in einem Monat des Reports (0, wenn der Monat fehlt).
let amountIn (report: IncomeExpenseReport) (row: DrillRow) (month: MonthIndex) : decimal =
    report.Months
    |> List.tryFindIndex (fun m -> m.Month = monthKeyOf month)
    |> Option.bind (fun i -> List.tryItem i row.Figures.ByMonth)
    |> Option.map (fun m -> m.Amount)
    |> Option.defaultValue 0m

/// Ist der Monat ein Ausreißer der Zeile?
let isOutlierIn (row: DrillRow) (month: MonthIndex) : bool = List.contains (monthKeyOf month) row.Outliers

/// Ein Betrag mit „€“: „312,40 €“, „−20,00 €“.
let euroText (amount: decimal) : string = $"{amountText false amount} €"

let private outlierSuffix (outlier: bool) : string = if outlier then ", deutlich über dem Ø" else ""

/// Was der Screenreader an einem Monatsbetrag der Tabelle liest: „Essen auswärts, November 2026, 312,40 €, deutlich über
/// dem Ø, Buchungen zeigen“. Das `aria-label` ersetzt den Inhalt des Knopfs samt dem Wort zum Gelb, deshalb steht es
/// hier (Styleguide §2: Gelb nie ohne Wort).
let cellLabel (rowLabel: string) (month: MonthIndex) (amount: string) (outlier: bool) : string =
    $"{rowLabel}, {monthLabel (monthKeyOf month)}, {amount} €{outlierSuffix outlier}, Buchungen zeigen"

/// Was der Screenreader an einem Monat im Sheet liest: „November 2026, 312,40 €, deutlich über dem Ø, Buchungen zeigen“.
let monthLineLabel (month: MonthIndex) (amount: decimal) (outlier: bool) : string =
    $"{monthLabel (monthKeyOf month)}, {euroText amount}{outlierSuffix outlier}, Buchungen zeigen"

/// Der Satz zum Ø neben dem Betrag: „171,78 € über Ø 140,62 €“ (`withAverage`, im Panel) oder „171,78 € über Ø“ (im
/// Sheet), „… unter Ø …“, gleich dem Ø „genau Ø 140,62 €“ bzw. „genau Ø“. Gelb nur bei einem Ausreißer, sonst gedämpft.
/// Ohne Durchschnitt kein Satz.
let deviationText (withAverage: bool) (amount: decimal) (average: Money option) (outlier: bool) : (string * bool) option =
    average
    |> Option.map (fun avg ->
        let tail = if withAverage then $" {euroText avg.Amount}" else ""
        let difference = amount - avg.Amount
        let text =
            if difference > 0m then $"{euroText difference} über Ø{tail}"
            elif difference < 0m then $"{euroText -difference} unter Ø{tail}"
            else $"genau Ø{tail}"
        text, outlier)

/// Oben klein im Panel: „Alltag · November 2026“.
let panelOverline (row: DrillRow) (month: MonthIndex) : string = $"{row.Group} · {monthLabel (monthKeyOf month)}"

/// „1 Buchung“, „6 Buchungen“.
let entryCountText (count: int) : string = if count = 1 then "1 Buchung" else $"{count} Buchungen"

/// Über den Buchungen eines Monats im Sheet: „November · 6 Buchungen“.
let monthEntriesText (month: MonthIndex) (count: int) : string =
    $"{monthNameLabel (monthKeyOf month)} · {entryCountText count}"

/// Der Weg ins Kassenbuch im Sheet: „Alle 6 im Kassenbuch zeigen →“, ohne bekannte Zahl „Im Kassenbuch zeigen →“.
let sheetLedgerText (count: int option) : string =
    match count with
    | Some n when n > 0 -> $"Alle {n} im Kassenbuch zeigen →"
    | _ -> "Im Kassenbuch zeigen →"

/// Der Weg ins Kassenbuch im Panel.
[<Literal>]
let PanelLedgerText = "Im Kassenbuch zeigen →"

/// Die erste Kachel im Sheet: „Ø 5 volle Monate“, „Ø 1 voller Monat“, ohne vollen Monat „Ø“.
let averageTileLabel (fullMonths: int) : string =
    match fullMonths with
    | 0 -> "Ø"
    | 1 -> "Ø 1 voller Monat"
    | n -> $"Ø {n} volle Monate"

/// Die zweite Kachel im Sheet: „Summe Jul – Dez“, über den Jahreswechsel „Summe Nov 2025 – Feb 2026“, ein Monat „Summe
/// Dez“.
let sumTileLabel (first: MonthIndex) (last: MonthIndex) : string =
    if first = last then $"Summe {shortMonth last}"
    elif yearOf first = yearOf last then $"Summe {shortMonth first} – {shortMonth last}"
    else $"Summe {shortMonthYear first} – {shortMonthYear last}"

/// Ein Monat im Sheet: Name, ob er läuft, Betrag, Länge des Balkens in Prozent des größten Betrags (negative Beträge
/// ohne Balken), Ausreißer.
type MonthBar = { Month: MonthIndex; Label: string; Running: bool; Amount: decimal; Width: float; Outlier: bool }

/// Die Monate einer Zeile im Sheet: volle Monate neueste zuerst, danach der laufende („Dez · läuft“).
let monthBars (report: IncomeExpenseReport) (row: DrillRow) : MonthBar list =
    let months =
        List.zip report.Months (row.Figures.ByMonth |> List.truncate report.Months.Length |> List.map (fun m -> m.Amount))
        |> List.choose (fun (m, amount) -> tryMonthIndex m.Month |> Option.map (fun index -> m, index, amount))
    let largest = months |> List.map (fun (_, _, a) -> a) |> List.fold max 0m
    let bar (month: ReportMonth, index: MonthIndex, amount: decimal) : MonthBar =
        let running = month.Kind = CurrentMonth
        { Month = index
          Label = if running then $"{shortMonth index} · läuft" else shortMonth index
          Running = month.Kind <> PastMonth
          Amount = amount
          Width = if largest > 0m && amount > 0m then float (amount / largest * 100m) else 0.0
          Outlier = month.Kind = PastMonth && List.contains month.Month row.Outliers }
    let full = months |> List.filter (fun (m, _, _) -> m.Kind = PastMonth) |> List.rev
    let rest = months |> List.filter (fun (m, _, _) -> m.Kind <> PastMonth)
    (full @ rest) |> List.map bar

/// Der Name eines Payees zum Vergleich: getrimmt, leer zählt als „ohne Payee“ wie im Server (`payeeKey`).
let private payeeKey (payee: string option) : string option =
    payee |> Option.map (fun p -> p.Trim()) |> Option.filter (fun p -> p <> "")

/// Die Buchungen aus `getCategoryMonthEntries` im Vorzeichen des Reports, neueste zuerst. Ein Payee nimmt aus den
/// Buchungen von „Inflow: Ready to Assign“ nur seine („ohne Payee“: die ohne Payee), eine Kategorie kehrt das Vorzeichen
/// um (Ausgabe positiv).
let entriesOfMonth (subject: DrillSubject) (entries: CategoryMonthEntry list) : DrillMonthEntries =
    let entry (sign: decimal) (e: CategoryMonthEntry) =
        { EntryId = e.EntryId; Date = e.Date; Payee = e.Payee; Amount = sign * e.Amount.Amount
          Tone = Client.DesignSystem.Money.entryTone e.Amount.Amount false }
    let lines =
        match subject with
        | PayeeSubject payee ->
            let wanted = payeeKey payee
            entries |> List.filter (fun e -> payeeKey e.Payee = wanted) |> List.map (entry 1m)
        | CategorySubject _
        | UncategorizedSubject -> entries |> List.map (entry -1m)
        |> List.sortByDescending (fun e -> e.Date)
    { Lines = lines; TotalCount = lines.Length }

/// Die Buchungen „Ohne Kategorie“ aus der Buchungsliste des Kassenbuchs, im Vorzeichen des Reports, neueste zuerst; die
/// Zahl aller Buchungen des Monats aus `TotalCount`, auch wenn die Seite nicht alle trägt.
let entriesOfPage (page: LedgerEntryPage) : DrillMonthEntries =
    { Lines =
        page.Entries
        |> List.map (fun e ->
            { EntryId = e.Id; Date = e.Date; Payee = e.Payee; Amount = -e.Amount.Amount
              Tone = Client.DesignSystem.Money.entryTone e.Amount.Amount e.Removal.IsSome })
        |> List.sortByDescending (fun e -> e.Date)
      TotalCount = page.TotalCount }

/// Erster und letzter Kalendertag eines Monats.
let monthDays (month: MonthIndex) : DateTime * DateTime =
    let first = DateTime(month / 12, month % 12 + 1, 1)
    first, first.AddMonths(1).AddDays(-1.0)

/// Höchstens so viele Buchungen „Ohne Kategorie“ eines Monats liest das Panel.
[<Literal>]
let UncategorizedPageSize = 500

/// Woher die Buchungen kommen: eine Kategorie (für einen Payee „Inflow: Ready to Assign“) über
/// `getCategoryMonthEntries`, „Ohne Kategorie“ über die Buchungsliste des Kassenbuchs mit dem Chip „Ohne Kategorie“ und
/// dem Zeitraum des Monats.
type DrillRequest =
    | MonthEntriesRequest of CategoryMonthQuery
    | UncategorizedRequest of LedgerEntryPageQuery

/// Die Meldung, wenn ein Payee ohne bekannte Kategorie „Inflow: Ready to Assign“ geöffnet wird: was passiert ist und
/// was zu tun ist (Styleguide §8). Die Kategorienliste lädt beim Betreten der Seite; „Erneut laden“ nimmt die Id, sobald
/// sie da ist.
[<Literal>]
let NoIncomeCategoryText =
    "Die Kategorien sind noch nicht geladen. In ein paar Sekunden erneut laden."

/// Die Anfrage zu den Buchungen, `Error` ohne bekannte Kategorie der Einnahmen.
let drillRequest (drill: Drill) : Result<DrillRequest, string> =
    let monthQuery id = MonthEntriesRequest { CategoryId = id; Month = monthKeyOf drill.Month }
    match drill.Subject with
    | CategorySubject id -> Ok (monthQuery id)
    | PayeeSubject _ ->
        match drill.IncomeCategory with
        | Some id -> Ok (monthQuery id)
        | None -> Error NoIncomeCategoryText
    | UncategorizedSubject ->
        let first, last = monthDays drill.Month
        Ok (
            UncategorizedRequest
                { AccountId = None
                  Scope = EveryAccount
                  Page = 0
                  PageSize = UncategorizedPageSize
                  LocallyRemoved = 0
                  IncludeDeleted = false
                  OnlyNeedsReview = false
                  QuestionFor = None
                  WithoutCategory = true
                  CategoryIds = []
                  DateFrom = Some first
                  DateTo = Some last
                  Search = None
                  AmountMin = None
                  AmountMax = None
                  AmountDirection = AllDirections
                  Sort = LedgerSort.defaultSort }
        )

/// Leere Filter fürs Kassenbuch mit dem Zeitraum vom ersten Tag von `first` bis zum letzten von `last`.
let monthFilters (first: MonthIndex) (last: MonthIndex) : Components.Ledger.Types.Filters =
    { Components.Ledger.Types.noFilters with
        DateRange =
            Some ({ Quick = None; From = Some (fst (monthDays first)); To = Some (snd (monthDays last)) } : Components.Ledger.Types.DateRangeFilter) }

/// Die Filter für „Im Kassenbuch zeigen“: Kategorie und Zeitraum des Monats; ein Payee „Inflow: Ready to Assign“ mit
/// der Suche nach seinem Namen („ohne Payee“ ohne Suche, nach einem leeren Payee kann sie nicht filtern); „Ohne
/// Kategorie“ der Chip. Alle übrigen Filter leer. `None` für einen Payee ohne bekannte Kategorie der Einnahmen.
let ledgerFilters (drill: Drill) : Components.Ledger.Types.Filters option =
    let dated = monthFilters drill.Month drill.Month
    match drill.Subject with
    | CategorySubject id -> Some { dated with CategoryIds = Set.singleton id }
    | PayeeSubject payee ->
        drill.IncomeCategory
        |> Option.map (fun id -> { dated with CategoryIds = Set.singleton id; Search = payeeKey payee })
    | UncategorizedSubject -> Some { dated with WithoutCategory = true }

/// Steht „Im Kassenbuch zeigen“ da? Nur mit Filtern fürs Kassenbuch (`ledgerFilters`), also nicht für einen Payee ohne
/// bekannte Kategorie der Einnahmen.
let canShowInLedger (drill: Drill) : bool = (ledgerFilters drill).IsSome

/// Wie viele Buchungen der Monat hat („November · 6 Buchungen“, „Alle 6 im Kassenbuch zeigen →“), `None`, solange sie
/// laden oder fehlen.
let drillEntryCount (drill: Drill) : int option =
    match drill.Entries with
    | Success entries -> Some entries.TotalCount
    | _ -> None

/// Höchstens so viele Buchungen zeigt das Sheet unter den Monaten (Skizze Board D); den Rest zeigt „Alle <n> im
/// Kassenbuch zeigen →“.
[<Literal>]
let SheetEntryLimit = 3

/// Die Buchungen, die eine Hülle zeigt: das Panel alle, das Sheet die ersten drei (`SheetEntryLimit`).
let shownEntries (shell: DrillShape) (entries: DrillEntry list) : DrillEntry list =
    match shell with
    | DrillPanel -> entries
    | DrillSheet -> List.truncate SheetEntryLimit entries

/// Die Id von „Inflow: Ready to Assign“ in der Kategorienliste, aus der die Einnahmen des Reports kommen (der Server
/// rechnet sie aus genau dieser Kategorie). Erkannt am Namen; `None`, solange die Liste fehlt oder sie nicht enthält.
let incomeCategoryOf (categories: YnabCategory list) : Guid option =
    categories
    |> List.tryFind (fun c -> c.Name = readyToAssignCategoryName)
    |> Option.map (fun c -> let (YnabCategoryId id) = c.Id in id)

/// Das Datum einer Buchung im Panel: „03.11.“.
let entryDateText (date: DateTime) : string =
    (string date.Day).PadLeft(2, '0') + "." + (string date.Month).PadLeft(2, '0') + "."

/// Der Name einer Buchung ohne Payee.
[<Literal>]
let NoPayeeText = "ohne Payee"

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
    /// Was offen ist (`isOpen`): der Schalter für alle Gruppen und die einzelnen Tipps.
    Folds: Folds
    Menu: Menu option
    CategorySearch: string
    /// Die offenen Buchungen zu einem Betrag (budgeting-rp097).
    Drill: Drill option
    /// Die Nummer des laufenden Ladens der Buchungen: eine späte Antwort nach einem Wechsel der Zelle gilt nicht.
    DrillLoad: int
}

type Msg =
    /// Die Seite wird betreten, mit dem Berliner Kalendertag: „Letzte 6 Monate“, alle Kategorien, „Einnahmen“ und die Gruppen zu.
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
    /// Der Schalter im Kopf: alle Gruppen auf (`true`) oder zu (budgeting-ys1w7).
    | SetAllGroups of opened: bool
    | ToggleCategory of Guid
    | ToggleCategoryGroup of Guid list
    | SelectAllCategories
    | SelectNoCategories
    | SearchCategories of string
    /// Ein Klick auf einen Monatsbetrag (`month`) oder ein Tipp auf eine Zeile (`None`: der neueste volle Monat) öffnet
    /// ihre Buchungen im Panel oder im Sheet. `incomeCategory`: die Id von „Inflow: Ready to Assign“, falls bekannt.
    | OpenDrill of subject: DrillSubject * incomeCategory: Guid option * month: MonthIndex option
    /// Ein Tipp auf einen Monat im Sheet zeigt dessen Buchungen. `incomeCategory`: die Id von „Inflow: Ready to Assign“,
    /// wie die Seite sie jetzt kennt (die Liste kann nach dem Öffnen gekommen sein).
    | ChooseDrillMonth of month: MonthIndex * incomeCategory: Guid option
    | DrillLoaded of load: int * Result<DrillMonthEntries, string>
    /// „Erneut laden“, mit der Id von „Inflow: Ready to Assign“, wie die Seite sie jetzt kennt.
    | RetryDrill of incomeCategory: Guid option
    /// × oder Tipp neben das Sheet.
    | CloseDrill
    /// Esc bei offenem Panel: es schließt, der Fokus geht auf die Zelle, die es geöffnet hat (Styleguide §7.8).
    | DrillDismissedByEscape
    /// „Im Kassenbuch zeigen“: fängt `Client.State` ab und öffnet das Kassenbuch mit `ledgerFilters`.
    | ShowDrillInLedger
    /// Eine Buchung: fängt `Client.State` ab und öffnet `#/ledger/entry/<id>`.
    | OpenDrillEntry of Guid

/// Der Stand beim Betreten.
let initAt (today: DateTime) : Model =
    { CurrentMonth = monthIndexOfDay today
      Period = Preset LastSix
      FirstBooking = None
      Report = NotAsked
      Load = 0
      Excluded = Set.empty
      Categories = []
      Folds = initialFolds
      Menu = None
      CategorySearch = ""
      Drill = None
      DrillLoad = 0 }

/// Der Report, den die Tabelle zeigt (nach dem Kategorienfilter), ohne gelesenen Report keiner. Die Seite rechnet ihn
/// einmal je Render für Kopf und Tabelle.
let shownReport (model: Model) : IncomeExpenseReport option =
    match model.Report with
    | Success report -> Some (withoutCategories model.Excluded report)
    | _ -> None

/// Die Namen der Gruppen im gezeigten Report (`shownReport`), ohne Report keine.
let shownGroupNames (shown: IncomeExpenseReport option) : string list =
    match shown with
    | Some report -> report.Expenses |> List.map (fun group -> group.Name)
    | None -> []

/// Erster und letzter Monat des gewählten Zeitraums.
let rangeOf (model: Model) : MonthIndex * MonthIndex = periodRange model.CurrentMonth model.FirstBooking model.Period

/// Der Schlüssel der Zelle, die das Panel geöffnet hat (`data-report-cell` in `Report.table`): Zeile und Monat.
let cellKey (rowKey: string) (month: MonthIndex) : string = $"{rowKey}|{monthKeyOf month}"

/// Der Schlüssel der Zeile in der Tabelle zu einem Subjekt, wie `tableRows` ihn vergibt.
let rowKeyOf (subject: DrillSubject) : string =
    match subject with
    | CategorySubject id -> string id
    | PayeeSubject (Some payee) -> "payee:" + payee
    | PayeeSubject None -> "payee-ohne"
    | UncategorizedSubject -> "ohne-kategorie"

/// Der CSS-Selektor der Zelle mit `key` (`cellKey`); Anführungszeichen und Backslash in einem Payee sind maskiert.
let cellSelector (key: string) : string =
    let escaped = key.Replace("\\", "\\\\").Replace("\"", "\\\"")
    $"[data-report-cell=\"{escaped}\"]"

/// Ab dieser Fensterbreite stehen die Buchungen zu einem Betrag im Panel neben der Tabelle. Die Reports weichen von den
/// 1024 px der anderen Panels ab (Styleguide §7.6): die Tabelle mit fester Namensspalte braucht neben dem Panel die
/// Breite, bei 1024 px blieb für die Beträge kaum Platz (Entscheidung Roman, Review zu budgeting-rp097).
[<Literal>]
let ReportPanelMinWidth = 1280.0

/// Steht bei dieser Fensterbreite das Panel (ab `ReportPanelMinWidth`)?
let reportPanelFits (viewportWidth: float) : bool = viewportWidth >= ReportPanelMinWidth

/// Welche Hülle die offenen Buchungen zeigt, `None` ohne offene Buchungen: ab 1280 px (`reportPanelFits`) das Panel,
/// darunter das Sheet, nach der Breite beim Darstellen. Wechselt die Breite, zeigt die andere Hülle denselben Monat.
let drillShell (viewportWidth: float) (model: Model) : DrillShape option =
    model.Drill |> Option.map (fun _ -> if reportPanelFits viewportWidth then DrillPanel else DrillSheet)

/// Wohin der Fokus geht, wenn Esc das Panel schließt: bei offenen Buchungen ohne offenes Menü auf die Zelle, die sie
/// geöffnet hat (`cellKey`); ein offenes Menü nimmt Esc selbst (`escapeFocusTarget`), dann `None`. Die Taste prüft der
/// Hörer der Seite, der nur lauscht, solange das Panel steht; das Sheet schließt selbst.
let drillEscapeTarget (model: Model) : string option =
    match model.Menu, model.Drill with
    | None, Some drill -> Some (cellKey (rowKeyOf drill.Subject) drill.Month)
    | _ -> None

/// Ein Monatsbetrag, der Buchungen öffnet: wessen, welcher Monat, ob seine Buchungen gerade im Panel stehen (Rahmen im
/// Akzent), und was der Screenreader liest.
type CellTarget = { Subject: DrillSubject; Month: MonthIndex; Selected: bool; Label: string }

/// Die Zellen einer Zeile in der Folge der Spalten (`slots`), die Buchungen öffnen (am PC): nur die Monatsbeträge einer
/// Zeile mit Subjekt (Kategorie, Payee, „Ohne Kategorie“), nicht Ø und Summe, nicht Abschnitte, Gruppen und Summen
/// (dann die leere Liste). Gewählt ist die Zelle, deren Buchungen das Panel zeigt (`shell`), nicht beim Sheet.
let cellTargets (shell: DrillShape option) (drill: Drill option) (slots: ColumnSlot list) (row: TableRow) : CellTarget option list =
    match row.Kind, row.Subject with
    | ItemRow _, Some subject ->
        List.zip slots (row.Cells |> List.truncate slots.Length)
        |> List.map (fun (slot, cell) ->
            match slot with
            | MonthSlot (_, month) ->
                tryMonthIndex month.Month
                |> Option.map (fun index ->
                    { Subject = subject
                      Month = index
                      Selected = shell = Some DrillPanel && drill |> Option.exists (fun d -> d.Subject = subject && d.Month = index)
                      Label = cellLabel row.Label index cell.Text (cell.Tone = AmountOutlier) })
            | AverageSlot
            | TotalSlot -> None)
    | _ -> []
