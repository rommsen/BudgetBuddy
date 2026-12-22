/// Der Report „Vermögen“ (ledger-xk67j, Skizze `design/skizzen/ledger-xk67j/`): Zeitraum, gewählter Stichtag, Texte,
/// Veränderungen und die Höhen der Balken. Alles hier ist rein; „heute“ kommt als Parameter.
module Components.Reports.WealthTypes

open System
open Shared.Domain
open Shared.Budgeting
open Types
open Client.DesignSystem
open Components.Reports.Types

// ============================================
// Modell
// ============================================

type Model = {
    /// Der laufende Monat (Berliner Kalendertag beim Betreten).
    CurrentMonth: MonthIndex
    Period: Period
    /// Der Monat der ersten Buchung aus der letzten Antwort, Beginn von „Alles“.
    FirstBooking: MonthIndex option
    MenuOpen: bool
    Wealth: RemoteData<WealthView>
    /// Die Nummer des laufenden Ladens: eine späte Antwort eines älteren Zeitraums gilt nicht.
    Load: int
    /// Der gewählte Stichtag (Stelle in `WealthView.Points`), `None`: der letzte.
    Selected: int option
}

type Msg =
    /// Die Seite wird betreten, mit dem Berliner Kalendertag: „Letzte 12 Monate“, der letzte Stichtag gewählt.
    | Entered of today: DateTime
    | Loaded of load: int * Result<WealthView, string>
    | RetryLoad
    | ShiftEarlier
    | ShiftLater
    | ChoosePreset of PeriodPreset
    | ChooseCustom
    | ChooseFrom of MonthIndex
    | ChooseTo of MonthIndex
    | OpenMenu
    | CloseMenu
    /// Esc bei offenem Menü: es schließt, der Fokus geht an seinen Auslöser (Styleguide §7.8 Punkt 6).
    | MenuDismissedByEscape
    /// Ein Klick auf einen Balken: Summe, Kacheln und Kontenliste zeigen diesen Stichtag.
    | SelectPoint of index: int
    /// „Heute zeigen“: zurück zum letzten Stichtag, der Fokus geht auf seinen Balken.
    | ShowToday
    /// Ein Konto der Liste: fängt `Client.State` ab und öffnet es im Kassenbuch.
    | OpenAccount of Guid

/// Der Stand beim Betreten.
let initAt (today: DateTime) : Model =
    { CurrentMonth = monthIndexOfDay today
      Period = Preset LastTwelve
      FirstBooking = None
      MenuOpen = false
      Wealth = NotAsked
      Load = 0
      Selected = None }

/// Erster und letzter Monat des gewählten Zeitraums.
let rangeOf (model: Model) : MonthIndex * MonthIndex = periodRange model.CurrentMonth model.FirstBooking model.Period

/// Die Anfrage zum Zeitraum des Modells.
let queryOf (model: Model) : WealthQuery =
    let first, last = rangeOf model
    { FirstMonth = monthKeyOf first; LastMonth = monthKeyOf last }

/// Geht ‹? Nicht, wenn der Zeitraum schon mit der ersten Buchung beginnt: davor gibt es nichts zu zeigen. Ohne bekannte
/// erste Buchung geht es.
let canShiftEarlier (model: Model) : bool =
    let first, _ = rangeOf model
    model.FirstBooking |> Option.forall (fun booking -> first > booking)

// ============================================
// Texte des Kopfs
// ============================================

/// Steht der Zeitraum je Jahresende (`WealthMaxMonthlyPoints`)?
let isYearly (first: MonthIndex) (last: MonthIndex) : bool = last - first + 1 > WealthMaxMonthlyPoints

/// Der Zeitraum neben seinem Namen im Menüknopf: „Jan – Dez 2026“, je Jahresende „2018 – 2026“. Das zweite Jahr ist das
/// des letzten Stichtags: das laufende, wenn der Zeitraum bis heute reicht, sonst das letzte mit Jahresende im Zeitraum.
let periodSpanText (current: MonthIndex) (first: MonthIndex) (last: MonthIndex) : string =
    if isYearly first last then
        let lastYear = if last >= current || last % 12 = 11 then last / 12 else last / 12 - 1
        $"{first / 12} – {lastYear}"
    else
        spanText first last

/// Die Hinweiszeile unter dem Zeitraum. Liegt der laufende Monat nicht im Zeitraum, fehlt „… zeigt heute“.
let noteText (current: MonthIndex) (first: MonthIndex) (last: MonthIndex) : string =
    let withToday = last >= current
    if isYearly first last then
        let today = if withToday then $" {current / 12} zeigt heute." else ""
        $"Stand je Jahresende, weil der Zeitraum länger als 24 Monate ist.{today} Depots zum letzten Kurs des Jahres."
    else
        let today = if withToday then $", {monthNameLabel (monthKeyOf current)} zeigt heute" else ""
        $"Stand je Monatsende{today}. Depots zum letzten Kurs des Monats."

// ============================================
// Ein Stichtag
// ============================================

/// Ein Betrag wie überall: „48.224,12 €“, im Minus „-12,00 €“.
let moneyText (money: Money) : string = Money.formatAmountText false true money.Amount money.Currency

let NoHoldingsText = "noch kein Bestand"
let NoAccountText = "kein Konto"

/// Der Betrag einer Seite an einem Stichtag: im Budget oder außerhalb.
let sideOf (onBudget: bool) (point: WealthPoint) : Money option = if onBudget then point.InBudget else point.Outside

/// Warum eine Seite an diesem Stichtag keinen Betrag hat: ein Wertpapierkonto wartet auf seinen ersten Bestand, oder dort
/// steht kein Konto.
let private missingText (onBudget: bool) (point: WealthPoint) : string =
    if point.Accounts |> List.exists (fun a -> a.OnBudget = onBudget && a.Stand = NoHoldingsYet) then NoHoldingsText else NoAccountText

/// Der Monat eines Stichtags.
let monthOf (point: WealthPoint) : MonthIndex = tryMonthIndex point.Month |> Option.defaultValue 0

/// Der Stichtag als Text: „Ende Mai 2026“, je Jahresende „Ende 2018“.
let private endOf (yearly: bool) (month: MonthIndex) : string =
    if yearly then $"Ende {month / 12}" else $"Ende {shortMonthYear month}"

/// Der Name über der Summe: „Heute“ oder der Stichtag.
let pointName (yearly: bool) (point: WealthPoint) : string =
    if point.IsToday then "Heute" else endOf yearly (monthOf point)

/// Unter dem Balken: „Jan“, je Jahresende „2018“.
let barLabel (yearly: bool) (point: WealthPoint) : string =
    if yearly then string (monthOf point / 12) else shortMonth (monthOf point)

/// Was der Screenreader an einem Balken liest: Stichtag, Summe, im Budget, außerhalb. Der laufende heißt „Dezember 2026,
/// läuft“.
let barAriaLabel (yearly: bool) (point: WealthPoint) : string =
    let name = if point.IsToday then $"{monthLabel point.Month}, läuft" else endOf yearly (monthOf point)
    let side onBudget = sideOf onBudget point |> Option.map moneyText |> Option.defaultValue (missingText onBudget point)
    $"{name}: {moneyText point.Total}, im Budget {side true}, außerhalb {side false}"

/// Eine Veränderung seit einem früheren Stichtag: der Betrag (`None` ohne Vergleich) und der Text dazu.
type Change = { Amount: Money option; Text: string }

let private difference (earlier: Money) (later: Money) : Money = { later with Amount = later.Amount - earlier.Amount }

/// „seit Ende Jan“, mit Jahr, wenn es ein anderes ist als das des gewählten Stichtags; je Jahresende „seit Ende 2018“.
let private sinceText (yearly: bool) (from: WealthPoint) (shown: WealthPoint) : string =
    let earlier, later = monthOf from, monthOf shown
    if yearly || earlier / 12 <> later / 12 then $"seit {endOf yearly earlier}" else $"seit Ende {shortMonth earlier}"

/// Der Text am ersten Stichtag des Zeitraums, der keinen Vergleich hat.
let PeriodStartText = "Beginn des Zeitraums"

/// Der Monat des ersten Depotbestands.
let private depotMonth (view: WealthView) : MonthIndex option = view.FirstHoldingsDay |> Option.map monthIndexOfDay

/// Der erste Stichtag, der den ersten Depotbestand zeigt.
let private firstPointWithDepot (view: WealthView) : int option =
    depotMonth view |> Option.bind (fun month -> view.Points |> List.tryFindIndex (fun p -> monthOf p >= month))

/// Die Veränderung einer Seite („Im Budget“, „Außerhalb“) seit ihrem ersten Stichtag mit Stand im Zeitraum. An diesem
/// Stichtag selbst sagt der Text, warum es keinen Vergleich gibt: Beginn des Zeitraums, „erster Monat mit Depot“ oder ab
/// wann die Seite dabei ist. Ohne Betrag sagt er, was fehlt (`missingText`).
let sideChange (view: WealthView) (index: int) (onBudget: bool) : Change =
    let side = sideOf onBudget
    let firstWithStand = view.Points |> List.tryFindIndex (fun p -> (side p).IsSome)
    match firstWithStand, List.tryItem index view.Points with
    | Some start, Some shown when start <= index ->
        match List.tryItem start view.Points, side shown with
        | Some from, Some now when start < index ->
            { Amount = side from |> Option.map (fun before -> difference before now); Text = sinceText view.Yearly from shown }
        | _, None -> { Amount = None; Text = missingText onBudget shown }
        | _ when start = 0 -> { Amount = None; Text = PeriodStartText }
        | _ ->
            let text =
                match depotMonth view with
                | Some month when firstPointWithDepot view = Some start ->
                    if view.Yearly then $"dabei seit {shortMonthYear month}" else "erster Monat mit Depot"
                | _ when view.Yearly -> $"dabei seit {monthOf shown / 12}"
                | _ -> $"dabei seit {shortMonthYear (monthOf shown)}"
            { Amount = None; Text = text }
    | _, Some shown -> { Amount = None; Text = missingText onBudget shown }
    | _, None -> { Amount = None; Text = "" }

/// Was unter der Summe steht: der Satz zum Depot, wenn dessen Bestände im Zeitraum beginnen (die Summe trägt dann keinen
/// Vergleich, sonst sähe das neue Depot wie ein Gewinn aus), sonst die Veränderung seit dem ersten Stichtag.
type TotalNote =
    | DepotNote of string
    | TotalChange of Change

/// `first` und `last`: der Zeitraum. `index`: der gewählte Stichtag.
let totalNote (first: MonthIndex) (last: MonthIndex) (view: WealthView) (index: int) : TotalNote =
    let shown = List.tryItem index view.Points
    match depotMonth view, shown with
    | Some month, Some point when month >= first && month <= last ->
        if monthOf point < month then DepotNote $"Ohne Depot, Bestände gibt es erst ab {shortMonthYear month}."
        else DepotNote $"Vor {shortMonthYear month} ohne Depot."
    | _ ->
        match List.tryHead view.Points, shown with
        | Some from, Some point when index > 0 ->
            TotalChange { Amount = Some (difference from.Total point.Total); Text = sinceText view.Yearly from point }
        | _ -> TotalChange { Amount = None; Text = PeriodStartText }

let private pad2 (n: int) : string = (string n).PadLeft(2, '0')

/// Der Satz unter einem Wertpapierkonto: heute „Kurs vom 21.12. 17:30“, an einem Monats- oder Jahresende „letzter Kurs im
/// Monat, 31.07.“. Ist der Kurs älter als dieser Zeitraum (kein Abruf im Monat), „Kurs vom 30.09.“, aus einem anderen Jahr
/// mit Jahr.
let priceText (yearly: bool) (point: WealthPoint) (pricedAt: DepotTimeView) : string =
    let day, time =
        match pricedAt with
        | DepotTimeAt at -> at, $" {pad2 at.Hour}:{pad2 at.Minute}"
        | DepotTimeOn day -> day, ""
    let date = $"{pad2 day.Day}.{pad2 day.Month}."
    let month = monthOf point
    let sameYear = day.Year = month / 12
    if point.IsToday then
        if sameYear then $"Kurs vom {date}{time}" else $"Kurs vom {date}{day.Year}{time}"
    elif yearly && sameYear then $"letzter Kurs im Jahr, {date}"
    elif not yearly && monthIndexOfDay day = month then $"letzter Kurs im Monat, {date}"
    elif sameYear then $"Kurs vom {date}"
    else $"Kurs vom {date}{day.Year}"

/// Eine Zeile der Kontenliste. `CanOpen`: führt sie ins Kassenbuch? Ein Konto ohne Zeile (ohne Namen) kennt das
/// Kassenbuch nicht, es öffnete still das Standardkonto.
type AccountRow = { Id: Guid; Name: string; Hint: string; Stand: Money option; CanOpen: bool }

let NamelessAccountText = "Konto ohne Namen"

/// Die Zeilen einer Seite an einem Stichtag, in der Folge der Antwort.
let accountRows (yearly: bool) (onBudget: bool) (point: WealthPoint) : AccountRow list =
    point.Accounts
    |> List.filter (fun a -> a.OnBudget = onBudget)
    |> List.map (fun a ->
        let hint, stand =
            match a.Stand with
            | NoHoldingsYet -> NoHoldingsText, None
            | StandOf (amount, None) -> "", Some amount
            | StandOf (amount, Some at) -> priceText yearly point at, Some amount
        { Id = a.AccountId
          Name = a.Name |> Option.defaultValue NamelessAccountText
          Hint = hint
          Stand = stand
          CanOpen = a.Name.IsSome })

/// Der gewählte Stichtag (Stelle in `Points`): der gewählte, sonst der letzte.
let selectedIndex (model: Model) (view: WealthView) : int =
    let last = view.Points.Length - 1
    match model.Selected with
    | Some index when index >= 0 && index <= last -> index
    | _ -> last

/// Steht „Heute zeigen“ neben dem Namen? Wenn ein früherer Stichtag gewählt ist und der Zeitraum bis heute reicht.
let showsTodayButton (view: WealthView) (index: int) : bool =
    index < view.Points.Length - 1 && (List.tryLast view.Points |> Option.exists (fun p -> p.IsToday))

/// Stehen am Handy ‹ und › neben dem Namen des Stichtags? Bei mehr als zwölf Balken: dort ist ein Balken schmaler als
/// ein Finger (Entscheidung Roman 2026-12-22).
let showsPointSteps (view: WealthView) : bool = view.Points.Length > Stats.MaxWideBars

/// Der Stichtag vor oder nach dem gewählten, `None` am Anfang und am Ende: dann ist der Knopf gesperrt.
let steppedPoint (step: Report.Step) (view: WealthView) (index: int) : int option =
    let next =
        match step with
        | Report.Earlier -> index - 1
        | Report.Later -> index + 1
    if next >= 0 && next < view.Points.Length then Some next else None

// ============================================
// Skala und Höhen
// ============================================

/// Die Skala links: runde Schritte von `Min` (0, bei einer negativen Summe darunter) bis `Max`.
type Scale = { Min: decimal; Max: decimal; Step: decimal }

/// Der nächste runde Schritt (1, 2 oder 5 mal eine Zehnerpotenz) ab `raw`, mindestens 1 €.
let private roundStep (raw: decimal) : decimal =
    let rec grow (power: decimal) =
        match [ power; 2m * power; 5m * power ] |> List.tryFind (fun step -> step >= raw) with
        | Some step -> step
        | None -> grow (10m * power)
    grow 1m

let private amountOf (money: Money option) : decimal = money |> Option.map (fun m -> m.Amount) |> Option.defaultValue 0m

/// Die Skala zu allen Stichtagen: positive Segmente stapeln sich nach oben, negative hängen nach unten.
let scaleOf (points: WealthPoint list) : Scale =
    let sides = points |> List.map (fun p -> [ amountOf p.InBudget; amountOf p.Outside ])
    let top = 0m :: (sides |> List.map (List.sumBy (max 0m))) |> List.max
    let bottom = 0m :: (sides |> List.map (List.sumBy (min 0m))) |> List.min
    let step = roundStep ((top - bottom) / 4m)
    let up = ceil (top / step) * step
    let down = floor (bottom / step) * step
    { Min = down; Max = (if up = down then step else up); Step = step }

/// Die Höhe eines Betrags in Prozent der Skala, unter 0 für ein Segment, das nach unten hängt.
let private percentOf (scale: Scale) (amount: decimal) : float = float (amount / (scale.Max - scale.Min) * 100m)

/// Die Skala für den Baustein: je Schritt Text und Höhe über dem unteren Rand, dazu die Höhe der Nulllinie.
let axisOf (scale: Scale) : Stats.StackedAxis =
    let steps = int ((scale.Max - scale.Min) / scale.Step)
    { Ticks = [ for i in 0..steps -> let value = scale.Min + decimal i * scale.Step in Money.formatCount (int value), percentOf scale (value - scale.Min) ]
      Zero = percentOf scale -scale.Min }

/// Das Jahr unter einem Balken: ab dem dreizehnten Monat kommen Namen doppelt vor, dann trägt es der erste Balken und
/// jeder Januar. Je Jahresende steht das Jahr schon als Name da.
let private yearUnder (view: WealthView) (index: int) (point: WealthPoint) : string option =
    let month = monthOf point
    if not view.Yearly && view.Points.Length > Stats.MaxWideBars && (index = 0 || month % 12 = 0) then Some (string (month / 12)) else None

/// Die Balken in der Folge der Stichtage.
let barsOf (view: WealthView) (index: int) : Stats.StackedBar list =
    let scale = scaleOf view.Points
    view.Points
    |> List.mapi (fun i point ->
        { Key = point.Month
          Label = barLabel view.Yearly point
          Year = yearUnder view i point
          AriaLabel = barAriaLabel view.Yearly point
          Running = point.IsToday
          Selected = (i = index)
          Lower = percentOf scale (amountOf point.InBudget)
          Upper = percentOf scale (amountOf point.Outside) })

/// Die Linie „Depot ab Jul 2026“ am ersten Stichtag mit Depotbestand, wenn dieser im Zeitraum beginnt.
let depotLine (first: MonthIndex) (last: MonthIndex) (view: WealthView) : (int * string) option =
    match depotMonth view, firstPointWithDepot view with
    | Some month, Some index when month >= first && month <= last -> Some (index, $"Depot ab {shortMonthYear month}")
    | _ -> None
