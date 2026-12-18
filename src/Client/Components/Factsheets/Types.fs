/// Die Seite der Steckbriefe (Context `factsheets`, ADR 0116, factsheets-rxszj, freigegebene Skizze vom 15.12.2026):
/// Karten nach Kategorie oder nächster Kündigung, Filter nach Art, Sammeltopf, Eingangskorb mit „Keiner nötig“, Panel
/// und BottomSheet zum Lesen, Anlegen, Bearbeiten und Löschen. Hier stehen Modell, Nachrichten und die reinen Funktionen
/// (Reihenfolge, Filter, Texte, Formular), getestet unter .NET.
module Components.Factsheets.Types

open System
open Shared.Budgeting
open Shared.Factsheets
open Client.DesignSystem
open Types

// ============================================
// Wörter
// ============================================

/// Die Art im Fließtext und an den Chips („sonstiger Vertrag“).
let kindLabel (kind: FactsheetKind) : string =
    match kind with
    | Insurance -> "Versicherung"
    | Subscription -> "Abo"
    | OtherContract -> "sonstiger Vertrag"
    | Free -> "frei"

/// Die Art im Umschalter des Formulars, kurz wie in der Skizze („Vertrag“).
let kindShortLabel (kind: FactsheetKind) : string =
    match kind with
    | OtherContract -> "Vertrag"
    | other -> kindLabel other

/// Alle Arten in der Folge der Chips und des Umschalters.
let allKinds: FactsheetKind list = [ Insurance; Subscription; OtherContract; Free ]

/// Der Zustand als Wort („läuft“, „gekündigt“, „beendet“).
let stateLabel (state: FactsheetState) : string =
    match state with
    | Running -> "läuft"
    | Cancelled -> "gekündigt"
    | Ended -> "beendet"

/// Der Zustand für die Plakette der Karte im DS.
let cardState (state: FactsheetState) : Card.FactsheetState =
    match state with
    | Running -> Card.FactsheetState.Running
    | Cancelled -> Card.FactsheetState.Cancelled
    | Ended -> Card.FactsheetState.Ended

/// Die Einheit der Kündigungsfrist im Umschalter.
let noticeUnitLabel (unit: NoticeUnit) : string =
    match unit with
    | NoticeDays -> "Tage"
    | NoticeWeeks -> "Wochen"
    | NoticeMonths -> "Monate"

/// Die Kündigungsfrist als Satzteil: „1 Monat“, „3 Monate“, „6 Wochen“, „14 Tage“.
let noticeText (notice: NoticePeriod) : string =
    let one, many =
        match notice.Unit with
        | NoticeDays -> "Tag", "Tage"
        | NoticeWeeks -> "Woche", "Wochen"
        | NoticeMonths -> "Monat", "Monate"
    if notice.Count = 1 then $"1 {one}" else $"{notice.Count} {many}"

/// „1 Monat“ oder „12 Monate“.
let monthsText (months: int) : string =
    if months = 1 then "1 Monat" else $"{months} Monate"

/// Der Rhythmus des Targets: „im Monat“, „im Jahr“, „alle 3 Monate“, ohne Rhythmus nichts.
let rhythmText (rhythm: TargetRhythm) : string =
    match rhythm with
    | Weeks 1 -> "in der Woche"
    | Weeks n -> $"alle {n} Wochen"
    | Months 1 -> "im Monat"
    | Months n -> $"alle {n} Monate"
    | Years 1 -> "im Jahr"
    | Years n -> $"alle {n} Jahre"
    | NoRhythm -> ""

/// Ein Betrag des Targets: „118,00 €“.
let amountText (goal: Shared.Domain.Money) : string =
    Money.formatAmountText false true goal.Amount goal.Currency

/// Ein Tag als „31.12.2026“.
let dayText (day: DateTime) : string = DateField.formatGermanDate day

/// „heute“, „in 1 Tag“, „in 16 Tagen“; vergangene Tage „vor N Tagen“.
let daysText (days: int) : string =
    if days = 0 then "heute"
    elif days = 1 then "in 1 Tag"
    elif days > 1 then $"in {days} Tagen"
    elif days = -1 then "vor 1 Tag"
    else $"vor {-days} Tagen"

/// Tage von `today` bis `day`.
let daysUntil (today: DateTime) (day: DateTime) : int = int (day.Date - today.Date).TotalDays

/// Der Name eines Steckbriefs: der Anbieter, ein freier Steckbrief ohne Anbieter heißt wie seine Kategorie (Skizze,
/// orange Notiz). Ohne beides „Steckbrief“.
let displayName (view: FactsheetView) : string =
    match view.Factsheet.Provider, view.CategoryName with
    | Some provider, _ -> provider
    | None, Some category -> category
    | None, None -> "Steckbrief"

/// Der Name der Kategorie; fehlt sie in BBs Liste, „Kategorie fehlt“.
let categoryText (view: FactsheetView) : string =
    view.CategoryName |> Option.defaultValue "Kategorie fehlt"

/// Die Person, auf die der Vertrag läuft, sonst „niemand“.
let personText (view: FactsheetView) : string = view.PersonName |> Option.defaultValue "niemand"

// ============================================
// Termin
// ============================================

/// Der Tag, nach dem „nächste Kündigung“ sortiert: Kündigungstag, frühestes Ende, Ende. Ohne Termin `None`.
let deadlineDay (deadline: Deadline) : DateTime option =
    match deadline with
    | CancelBy (_, lastDay) -> Some lastDay
    | CancelAnytime earliestEnd -> Some earliestEnd
    | EndsOn day
    | ExpiredOn day -> Some day
    | NoDeadline -> None

/// Der Termin auf der Karte und die Tage bis dahin. Nur ein Kündigungstag trägt Tage: nur er kann bald sein und in
/// Gelb stehen (`Card.factsheetDue` entscheidet „bald“).
let cardDue (today: DateTime) (deadline: Deadline) : string * int option =
    match deadline with
    | CancelBy (_, lastDay) -> $"Kündigung bis {dayText lastDay}", Some (daysUntil today lastDay)
    | CancelAnytime earliestEnd -> $"jederzeit kündbar · frühestens {dayText earliestEnd}", None
    | EndsOn day -> $"endet am {dayText day}", None
    | ExpiredOn day -> $"abgelaufen am {dayText day}", None
    | NoDeadline -> "kein Termin", None

/// Ist der Termin bald (Kündigungstag in den nächsten 30 Tagen)? Dieselbe Regel wie die Karte (`Card.factsheetDue`).
let isDueSoon (today: DateTime) (deadline: Deadline) : bool =
    let due, days = cardDue today deadline
    snd (Card.factsheetDue due days)

/// Ein Tag kurz: im Kalenderjahr von `today` „31.12.“, sonst mit Jahr „02.03.2027“ (factsheets-zpdet).
let shortDayText (today: DateTime) (day: DateTime) : string =
    if day.Year = today.Year then sprintf "%02d.%02d." day.Day day.Month else dayText day

/// Der kurze Termin rechts in der Zeile zum Steckbrief im Kategorie-Detail des Budgets (factsheets-zpdet). `Soon`: in
/// `attention`, dieselbe Schwelle wie Karte und Detail der Seite (`isDueSoon`, 30 Tage).
type ShortDeadline = { Text: string; Soon: bool }

/// Der kurze Termin je Fall der Terminregel; ohne Termin `None` (die Zeile zeigt rechts nichts).
let shortDeadline (today: DateTime) (deadline: Deadline) : ShortDeadline option =
    match deadline with
    | CancelBy (_, lastDay) ->
        Some { Text = $"kündigen bis {shortDayText today lastDay}"; Soon = isDueSoon today deadline }
    | CancelAnytime _ -> Some { Text = "jederzeit kündbar"; Soon = false }
    | EndsOn day -> Some { Text = $"endet {shortDayText today day}"; Soon = false }
    | ExpiredOn _ -> Some { Text = "abgelaufen"; Soon = false }
    | NoDeadline -> None

/// Der Termin-Block im Detail: Kopf, Datum groß, Zeile darunter.
type DeadlineBlock = { Head: string; Big: string; Sub: string; Soon: bool }

/// Das Ende der Periode nach `currentEnd` nach der Terminregel: vom gespeicherten „läuft bis“ aus gerechnet
/// (`Shared.Factsheets.periodEnd`), damit der Tag am Monatsende nicht wandert (läuft bis 31.01., ein Monat: nach dem
/// 28.02. der 31.03.). Ohne gespeichertes Datum vom Ende der Periode aus.
let private nextPeriodEnd (runsUntil: DateTime option) (months: int) (currentEnd: DateTime) : DateTime =
    match runsUntil with
    | Some until ->
        let until = until.Date
        let monthsBetween = (currentEnd.Year - until.Year) * 12 + currentEnd.Month - until.Month
        let guess = max 0 (monthsBetween / months)
        [ guess; guess + 1; guess - 1 ]
        |> List.filter (fun n -> n >= 0)
        |> List.tryFind (fun n -> periodEnd until months n = currentEnd.Date)
        |> Option.map (fun n -> periodEnd until months (n + 1))
        |> Option.defaultValue (currentEnd.Date.AddMonths months)
    | None -> currentEnd.Date.AddMonths months

/// Der Termin-Block eines Steckbriefs.
let deadlineBlock (today: DateTime) (factsheet: Factsheet) (deadline: Deadline) : DeadlineBlock =
    match deadline with
    | CancelBy (periodEnd, lastDay) ->
        let days = daysUntil today lastDay
        let soon = isDueSoon today deadline
        let sub =
            match factsheet.RenewsByMonths with
            | Some months when soon ->
                $"{daysText days} · sonst verlängert bis {dayText (nextPeriodEnd factsheet.RunsUntil months periodEnd)}"
            | _ -> $"Periode endet {dayText periodEnd}"
        { Head = "Kündigen bis"; Big = dayText lastDay; Sub = sub; Soon = soon }
    | CancelAnytime earliestEnd ->
        let sub =
            match factsheet.NoticePeriod with
            | Some notice -> $"heute plus {noticeText notice} Frist"
            | None -> ""
        { Head = "Jederzeit kündbar, frühestes Ende"; Big = dayText earliestEnd; Sub = sub; Soon = false }
    | EndsOn day when factsheet.State = Cancelled ->
        { Head = "Gekündigt, endet am"; Big = dayText day; Sub = "danach Steckbrief auf „beendet“ setzen"; Soon = false }
    | EndsOn day -> { Head = "Termin"; Big = dayText day; Sub = "endet, ohne Verlängerung"; Soon = false }
    | ExpiredOn day -> { Head = "Termin"; Big = dayText day; Sub = "abgelaufen"; Soon = false }
    | NoDeadline when factsheet.State = Ended -> { Head = "Termin"; Big = "kein Termin"; Sub = "beendet"; Soon = false }
    | NoDeadline -> { Head = "Termin"; Big = "kein Termin"; Sub = "ohne „läuft bis“ und ohne Frist"; Soon = false }

/// Die Zeile „Ergibt“ im Formular.
let previewText (deadline: Deadline) : string =
    match deadline with
    | CancelBy (_, lastDay) -> $"kündigen bis {dayText lastDay}"
    | CancelAnytime earliestEnd -> $"jederzeit kündbar, frühestens {dayText earliestEnd}"
    | EndsOn day -> $"endet am {dayText day}"
    | ExpiredOn day -> $"abgelaufen am {dayText day}"
    | NoDeadline -> "noch kein Termin"

// ============================================
// Übersicht: Filter, Reihenfolge, Blöcke
// ============================================

/// Die Sortierung der Übersicht. Vorgabe nach Kategorie (Roman 2026-12-15).
type SortOrder =
    | ByCategory
    | ByDeadline

/// Der Filter nach Art.
type KindFilter =
    | AllKinds
    | OnlyKind of FactsheetKind

let isEnded (view: FactsheetView) : bool = view.Factsheet.State = Ended

/// Die Steckbriefe, die nicht beendet sind, in der Folge des Lesemodells.
let activeFactsheets (overview: FactsheetOverview) : FactsheetView list =
    overview.Factsheets |> List.filter (isEnded >> not)

/// Die beendeten Steckbriefe.
let endedFactsheets (overview: FactsheetOverview) : FactsheetView list =
    overview.Factsheets |> List.filter isEnded

/// Passt der Steckbrief zum Filter?
let matchesFilter (filter: KindFilter) (view: FactsheetView) : bool =
    match filter with
    | AllKinds -> true
    | OnlyKind kind -> view.Factsheet.Kind = kind

/// Ein Chip des Filters: Filter, Wort, Zahl.
type KindChip = { Filter: KindFilter; Label: string; Count: int }

/// Die Chips: „Alle“ mit der Zahl der nicht beendeten Steckbriefe, dann je Art mit Zahl. Eine Art mit 0 hat keinen
/// Chip.
let kindChips (overview: FactsheetOverview) : KindChip list =
    let active = activeFactsheets overview
    let byKind =
        allKinds
        |> List.map (fun kind ->
            { Filter = OnlyKind kind
              Label = kindLabel kind
              Count = active |> List.filter (fun v -> v.Factsheet.Kind = kind) |> List.length })
        |> List.filter (fun chip -> chip.Count > 0)
    { Filter = AllKinds; Label = "Alle"; Count = List.length active } :: byKind

/// Ein Block der Übersicht: eine Karte oder ein Sammeltopf (zwei oder mehr gezeigte Steckbriefe an einer Kategorie).
type CardBlock =
    | SingleCard of FactsheetView
    | Pot of categoryId: Guid * members: FactsheetView list

/// Die Blöcke einer Liste in ihrer Folge: ein Sammeltopf steht an der Stelle seines ersten Steckbriefs.
let blocksOf (views: FactsheetView list) : CardBlock list =
    let perCategory = views |> List.countBy (fun v -> v.Factsheet.CategoryId) |> Map.ofList
    let folder (seen: Set<Guid>, blocks: CardBlock list) (view: FactsheetView) =
        let categoryId = view.Factsheet.CategoryId
        if perCategory.[categoryId] >= 2 then
            if seen.Contains categoryId then seen, blocks
            else
                let members = views |> List.filter (fun v -> v.Factsheet.CategoryId = categoryId)
                seen.Add categoryId, Pot (categoryId, members) :: blocks
        else seen, SingleCard view :: blocks
    views |> List.fold folder (Set.empty, []) |> snd |> List.rev

/// Ein Abschnitt der Übersicht: nach Kategorie mit dem Namen der Gruppe als Kopf, nach Kündigung ohne Kopf.
type Section = { Title: string option; Blocks: CardBlock list }

/// Der Kopf eines Abschnitts nach Kategorie: die Gruppe, ohne Gruppe „Ohne Gruppe“.
let groupTitle (view: FactsheetView) : string = view.GroupName |> Option.defaultValue "Ohne Gruppe"

/// Nach Kategorie: Abschnitte je Kategoriegruppe in der Folge der Budget-Seite. Das Lesemodell liefert die Steckbriefe in
/// der Folge von BBs Kategorienliste, also der Gruppen der Budget-Seite; die Gruppen kommen in der Folge ihres ersten
/// Steckbriefs.
let sectionsByCategory (views: FactsheetView list) : Section list =
    let titles = views |> List.map groupTitle |> List.distinct
    titles
    |> List.map (fun title ->
        { Title = Some title
          Blocks = views |> List.filter (fun v -> groupTitle v = title) |> blocksOf })

/// Nach nächster Kündigung: früheste zuerst, gekündigte nach „endet am“, ohne Termin am Ende. Gleiche Tage bleiben in
/// der Folge des Lesemodells.
let sortByDeadline (views: FactsheetView list) : FactsheetView list =
    views
    |> List.sortBy (fun v ->
        match deadlineDay v.Deadline with
        | Some day -> 0, day
        | None -> 1, DateTime.MaxValue)

/// Die Abschnitte der Übersicht für Filter und Sortierung (ohne beendete).
let sectionsOf (sort: SortOrder) (filter: KindFilter) (overview: FactsheetOverview) : Section list =
    let shown = activeFactsheets overview |> List.filter (matchesFilter filter)
    if List.isEmpty shown then []
    else
        match sort with
        | ByCategory -> sectionsByCategory shown
        | ByDeadline -> [ { Title = None; Blocks = blocksOf (sortByDeadline shown) } ]

/// Die beendeten Steckbriefe zum Filter.
let endedShown (filter: KindFilter) (overview: FactsheetOverview) : FactsheetView list =
    endedFactsheets overview |> List.filter (matchesFilter filter)

/// Die drei nächsten Termine im Panel: Kündigungstag, frühestes Ende oder Ende ab heute, streng nach Datum
/// (Abweichung 2 der Task: die Skizze zeigte den 15.01. nach dem 17.01.).
let nextDeadlines (today: DateTime) (overview: FactsheetOverview) : (FactsheetView * DateTime) list =
    activeFactsheets overview
    |> List.choose (fun v ->
        match v.Deadline with
        | CancelBy (_, day)
        | CancelAnytime day
        | EndsOn day when day.Date >= today.Date -> Some (v, day)
        | _ -> None)
    |> List.sortBy snd
    |> List.truncate 3

/// „1 Steckbrief“ oder „N Steckbriefe“.
let factsheetCountText (count: int) : string = Card.factsheetCountLabel count

/// Die Zeile neben dem Kopf: „8 Steckbriefe an 7 Kategorien, 1 beendet“, ohne beendete ohne den letzten Teil.
let countLine (overview: FactsheetOverview) : string =
    let active = activeFactsheets overview
    let categories = active |> List.map (fun v -> v.Factsheet.CategoryId) |> List.distinct |> List.length
    let ended = endedFactsheets overview |> List.length
    let categoryText = if categories = 1 then "1 Kategorie" else $"{categories} Kategorien"
    let head = $"{factsheetCountText (List.length active)} an {categoryText}"
    if ended > 0 then $"{head}, {ended} beendet" else head

/// Wie viele nicht beendete Steckbriefe an der Kategorie hängen (für „gemeinsam für N Steckbriefe“).
let activeOnCategory (overview: FactsheetOverview) (categoryId: Guid) : int =
    activeFactsheets overview |> List.filter (fun v -> v.Factsheet.CategoryId = categoryId) |> List.length

/// Die Kategorien des Eingangskorbs (oder von „Ausgeblendet“) je Gruppe, in der Folge des Lesemodells.
let byGroup (categories: CategoryWithoutFactsheet list) : (string * CategoryWithoutFactsheet list) list =
    categories
    |> List.map (fun c -> c.GroupName)
    |> List.distinct
    |> List.map (fun g -> g, categories |> List.filter (fun c -> c.GroupName = g))

// ============================================
// Links
// ============================================

/// Ein Link wird nur gerendert, wenn er eine absolute `http`- oder `https`-Adresse ist. Der Server lehnt anderes ab,
/// der Client prüft trotzdem (factsheets-rxszj).
let safeLink (url: string option) : string option =
    match url with
    | Some text ->
        let trimmed = text.Trim()
        match Uri.TryCreate(trimmed, UriKind.Absolute) with
        | true, uri when (uri.Scheme = "http" || uri.Scheme = "https") && uri.Host <> "" -> Some trimmed
        | _ -> None
    | None -> None

/// Der Link ohne Schema für die Anzeige („portal.example.org/login“).
let linkText (url: string) : string =
    let withoutScheme =
        if url.StartsWith "https://" then url.Substring 8
        elif url.StartsWith "http://" then url.Substring 7
        else url
    withoutScheme.TrimEnd('/')

// ============================================
// Formular
// ============================================

/// Die Felder des Formulars, an denen eine Meldung stehen kann.
type FormField =
    | CategoryField
    | ProviderField
    | NumberField
    | RunsUntilField
    | RenewsField
    | NoticeField
    | PortalField
    | CancellationField
    | DocumentsField
    | NoteField
    | PersonField

/// Was das Formular gerade tut.
type FormStatus =
    | Editing
    | Saving
    | ConfirmingDelete
    | Deleting

/// Die Werte, die im Formular stehen, ohne Meldungen und Status. Damit vergleicht BB, ob das Formular gegenüber dem
/// Öffnen geändert ist (factsheets-grmc9).
type FormValues = {
    Kind: FactsheetKind
    State: FactsheetState
    CategoryId: Guid option
    Provider: string
    CustomerNumber: string
    RunsUntil: DateField.DateEntry
    RenewsByMonths: string
    NoticeCount: string
    NoticeUnit: NoticeUnit
    PortalUrl: string
    CancellationUrl: string
    DocumentsUrl: string
    Note: string
    PersonId: Guid option
}

/// Das Formular zum Anlegen oder Bearbeiten. Die Zahlen stehen als Text, wie getippt. `Target` trägt die Id: bei einem
/// neuen Steckbrief vergeben beim Öffnen (factsheets-grmc9), jedes Speichern dieses Formulars schickt sie mit.
type FactsheetForm = {
    Target: FactsheetSaveTarget
    Kind: FactsheetKind
    State: FactsheetState
    CategoryId: Guid option
    Provider: string
    CustomerNumber: string
    RunsUntil: DateField.DateEntry
    RenewsByMonths: string
    NoticeCount: string
    NoticeUnit: NoticeUnit
    PortalUrl: string
    CancellationUrl: string
    DocumentsUrl: string
    Note: string
    PersonId: Guid option
    /// Die Werte beim Öffnen: neu leer mit vorbelegter Kategorie, bearbeiten der gespeicherte Steckbrief. Gehört ins
    /// Formular, weil das Lesemodell während des Bearbeitens neu gelesen wird.
    Opened: FormValues
    /// Meldungen am Feld, alle auf einmal.
    Errors: Map<FormField, string list>
    /// Meldungen, die zu keinem Feld gehören (etwa keine Antwort vom Server).
    GeneralErrors: string list
    Status: FormStatus
}

/// Die Werte, die gerade im Formular stehen.
let formValues (form: FactsheetForm) : FormValues =
    { Kind = form.Kind
      State = form.State
      CategoryId = form.CategoryId
      Provider = form.Provider
      CustomerNumber = form.CustomerNumber
      RunsUntil = form.RunsUntil
      RenewsByMonths = form.RenewsByMonths
      NoticeCount = form.NoticeCount
      NoticeUnit = form.NoticeUnit
      PortalUrl = form.PortalUrl
      CancellationUrl = form.CancellationUrl
      DocumentsUrl = form.DocumentsUrl
      Note = form.Note
      PersonId = form.PersonId }

/// Ein Formular mit diesen Werten, frisch geöffnet: die Werte sind zugleich der Stand beim Öffnen.
let private openedWith (target: FactsheetSaveTarget) (values: FormValues) : FactsheetForm =
    { Target = target
      Kind = values.Kind
      State = values.State
      CategoryId = values.CategoryId
      Provider = values.Provider
      CustomerNumber = values.CustomerNumber
      RunsUntil = values.RunsUntil
      RenewsByMonths = values.RenewsByMonths
      NoticeCount = values.NoticeCount
      NoticeUnit = values.NoticeUnit
      PortalUrl = values.PortalUrl
      CancellationUrl = values.CancellationUrl
      DocumentsUrl = values.DocumentsUrl
      Note = values.Note
      PersonId = values.PersonId
      Opened = values
      Errors = Map.empty
      GeneralErrors = []
      Status = Editing }

/// Weicht ein Feld vom Stand beim Öffnen ab? Ein zurückgetippter Wert zählt nicht als Änderung.
let formChanged (form: FactsheetForm) : bool = formValues form <> form.Opened

/// Die Id eines gespeicherten Steckbriefs, den das Formular bearbeitet; `None` beim Anlegen.
let existingId (form: FactsheetForm) : Guid option =
    match form.Target with
    | ExistingFactsheet id -> Some id
    | NewFactsheet _ -> None

/// Ein neuer Steckbrief unter `id` (beim Öffnen vergeben), die Kategorie aus dem Korb vorbelegt. Vorgabe Versicherung
/// und läuft wie in der Skizze.
let newForm (id: Guid) (categoryId: Guid option) : FactsheetForm =
    openedWith
        (NewFactsheet id)
        { Kind = Insurance
          State = Running
          CategoryId = categoryId
          Provider = ""
          CustomerNumber = ""
          RunsUntil = DateField.EmptyDate
          RenewsByMonths = ""
          NoticeCount = ""
          NoticeUnit = NoticeMonths
          PortalUrl = ""
          CancellationUrl = ""
          DocumentsUrl = ""
          Note = ""
          PersonId = None }

/// Das Formular eines gespeicherten Steckbriefs.
let formOf (factsheet: Factsheet) : FactsheetForm =
    let text (value: string option) = value |> Option.defaultValue ""
    openedWith
        (ExistingFactsheet factsheet.Id)
        { Kind = factsheet.Kind
          State = factsheet.State
          CategoryId = Some factsheet.CategoryId
          Provider = text factsheet.Provider
          CustomerNumber = text factsheet.CustomerNumber
          RunsUntil =
            match factsheet.RunsUntil with
            | Some day -> DateField.ValidDate day.Date
            | None -> DateField.EmptyDate
          RenewsByMonths = factsheet.RenewsByMonths |> Option.map string |> Option.defaultValue ""
          NoticeCount = factsheet.NoticePeriod |> Option.map (fun n -> string n.Count) |> Option.defaultValue ""
          NoticeUnit = factsheet.NoticePeriod |> Option.map (fun n -> n.Unit) |> Option.defaultValue NoticeMonths
          PortalUrl = text factsheet.PortalUrl
          CancellationUrl = text factsheet.CancellationUrl
          DocumentsUrl = text factsheet.DocumentsUrl
          Note = text factsheet.Note
          PersonId = factsheet.PersonId }

/// Die Meldung für eine Zahl, die keine ganze Zahl ohne Vorzeichen ist.
let wholeNumberText = "Nur Ziffern, etwa 12."

/// Die Meldung ohne gewählte Kategorie.
let categoryMissingText = "Eine Kategorie wählen."

let private optionalText (text: string) : string option =
    if String.IsNullOrWhiteSpace text then None else Some (text.Trim())

/// Eine ganze Zahl ohne Vorzeichen aus dem Feld: leer `Ok None`, Ziffern `Ok (Some n)`, sonst die Meldung.
let parseWholeNumber (text: string) : Result<int option, string> =
    let trimmed = text.Trim()
    if trimmed = "" then Ok None
    elif trimmed.Length <= 6 && trimmed |> Seq.forall Char.IsDigit then Ok (Some (int trimmed))
    else Error wholeNumberText

/// Die Werte, die die Terminregel braucht, soweit das Formular sie schon lesbar hat. Ein unlesbares Feld zählt als
/// leer.
let formDeadlineParts (form: FactsheetForm) : DateTime option * int option * NoticePeriod option =
    let runsUntil =
        match form.RunsUntil with
        | DateField.ValidDate day -> Some day.Date
        | _ -> None
    let renews =
        match parseWholeNumber form.RenewsByMonths with
        | Ok (Some months) when months > 0 -> Some months
        | _ -> None
    let notice =
        match parseWholeNumber form.NoticeCount with
        | Ok (Some count) when count > 0 -> Some { Count = count; Unit = form.NoticeUnit }
        | _ -> None
    runsUntil, renews, notice

/// Die Zeile „Ergibt“: dieselbe Terminregel wie das Lesemodell (`Shared.Factsheets.deadlineFor`), `today` ist der
/// Berliner Kalendertag.
let formPreview (today: DateTime) (form: FactsheetForm) : Deadline =
    let runsUntil, renews, notice = formDeadlineParts form
    deadlineFor today form.State runsUntil renews notice

/// Das Feld zu einer Meldung des Servers (`Server.Validation.validateFactsheet`, Sätze aus `Shared.Factsheets`). Ein
/// unbekannter Satz gehört zu keinem Feld.
let fieldOfError (message: string) : FormField option =
    if message = FactsheetCategoryUnknownText || message = FactsheetCategoryNotAnchorableText then Some CategoryField
    elif message = FactsheetPersonUnknownText then Some PersonField
    elif message = FactsheetProviderRequiredText || message = FactsheetProviderTooLongText then Some ProviderField
    elif message = FactsheetCustomerNumberTooLongText then Some NumberField
    elif message = FactsheetRunsUntilOutOfRangeText then Some RunsUntilField
    elif message = FactsheetRenewsByMonthsText then Some RenewsField
    elif message = FactsheetNoticeNotPositiveText || message = FactsheetNoticeTooLongText then Some NoticeField
    elif message = FactsheetPortalUrlInvalidText || message = FactsheetPortalUrlTooLongText then Some PortalField
    elif message = FactsheetCancellationUrlInvalidText || message = FactsheetCancellationUrlTooLongText then
        Some CancellationField
    elif message = FactsheetDocumentsUrlInvalidText || message = FactsheetDocumentsUrlTooLongText then Some DocumentsField
    elif message = FactsheetNoteTooLongText then Some NoteField
    else None

let private noticeMax (unit: NoticeUnit) : int =
    match unit with
    | NoticeMonths -> 24
    | NoticeWeeks -> 104
    | NoticeDays -> 730

/// Prüft das Formular im Client, mit denselben Sätzen wie der Server, damit alle Meldungen auf einmal stehen. Ergebnis
/// ist der Steckbrief zum Speichern oder alle Meldungen.
let formToSave (form: FactsheetForm) : Result<FactsheetSave, string list> =
    let provider = optionalText form.Provider
    let customerNumber = optionalText form.CustomerNumber
    let portal = optionalText form.PortalUrl
    let cancellation = optionalText form.CancellationUrl
    let documents = optionalText form.DocumentsUrl
    let note = optionalText form.Note
    let renews = parseWholeNumber form.RenewsByMonths
    let noticeCount = parseWholeNumber form.NoticeCount
    let tooLong (max: int) (text: string) (value: string option) =
        match value with
        | Some v when v.Length > max -> [ text ]
        | _ -> []
    let urlErrors (invalidText: string) (tooLongText: string) (value: string option) =
        match value with
        | Some v when v.Length > FactsheetUrlMaxLength -> [ tooLongText ]
        | Some _ when (safeLink value).IsNone -> [ invalidText ]
        | _ -> []
    let errors =
        [ if form.CategoryId.IsNone then categoryMissingText
          if isContractLike form.Kind && provider.IsNone then FactsheetProviderRequiredText
          yield! tooLong FactsheetProviderMaxLength FactsheetProviderTooLongText provider
          yield! tooLong FactsheetCustomerNumberMaxLength FactsheetCustomerNumberTooLongText customerNumber
          match form.RunsUntil with
          | DateField.InvalidDate _ -> DateField.invalidHint
          | DateField.ValidDate day when day.Year < 1900 || day.Year > 2999 -> FactsheetRunsUntilOutOfRangeText
          | _ -> ()
          match renews with
          | Error message -> $"„Verlängert sich um“: {message}"
          | Ok (Some months) when months < 1 || months > RenewsByMonthsMax -> FactsheetRenewsByMonthsText
          | Ok _ -> ()
          match noticeCount with
          | Error message -> $"Kündigungsfrist: {message}"
          | Ok (Some count) when count <= 0 -> FactsheetNoticeNotPositiveText
          | Ok (Some count) when count > noticeMax form.NoticeUnit -> FactsheetNoticeTooLongText
          | Ok _ -> ()
          yield! urlErrors FactsheetPortalUrlInvalidText FactsheetPortalUrlTooLongText portal
          yield! urlErrors FactsheetCancellationUrlInvalidText FactsheetCancellationUrlTooLongText cancellation
          yield! urlErrors FactsheetDocumentsUrlInvalidText FactsheetDocumentsUrlTooLongText documents
          yield! tooLong FactsheetNoteMaxLength FactsheetNoteTooLongText note ]
    match errors, form.CategoryId, renews, noticeCount with
    | [], Some categoryId, Ok renewsValue, Ok noticeValue ->
        Ok
            { Target = form.Target
              CategoryId = categoryId
              Kind = form.Kind
              State = form.State
              Provider = provider
              CustomerNumber = customerNumber
              RunsUntil =
                match form.RunsUntil with
                | DateField.ValidDate day -> Some day.Date
                | _ -> None
              RenewsByMonths = renewsValue
              NoticePeriod = noticeValue |> Option.map (fun count -> { Count = count; Unit = form.NoticeUnit })
              PortalUrl = portal
              CancellationUrl = cancellation
              DocumentsUrl = documents
              Note = note
              PersonId = form.PersonId }
    | _ -> Error errors

/// Die Meldungen des Clients, die nicht aus dem Server stammen, gehören auch an ihr Feld.
let fieldOfClientError (message: string) : FormField option =
    if message = categoryMissingText then Some CategoryField
    elif message = DateField.invalidHint then Some RunsUntilField
    elif message.StartsWith "„Verlängert sich um“: " then Some RenewsField
    elif message.StartsWith "Kündigungsfrist: " then Some NoticeField
    else fieldOfError message

/// Verteilt Meldungen aus Client und Server auf ihre Felder.
let withErrors (messages: string list) (form: FactsheetForm) : FactsheetForm =
    let byField, general =
        messages
        |> List.fold
            (fun (byField: Map<FormField, string list>, general) message ->
                match fieldOfClientError message with
                | Some field ->
                    let existing = byField |> Map.tryFind field |> Option.defaultValue []
                    byField.Add(field, existing @ [ message ]), general
                | None -> byField, general @ [ message ])
            (Map.empty, [])
    { form with Errors = byField; GeneralErrors = general }

/// Die Meldungen an einem Feld.
let errorsAt (field: FormField) (form: FactsheetForm) : string list =
    form.Errors |> Map.tryFind field |> Option.defaultValue []

/// Die Felder in der Folge des Formulars, von oben nach unten.
let formFieldOrder: FormField list =
    [ CategoryField; ProviderField; NumberField; RunsUntilField; RenewsField; NoticeField; PortalField; CancellationField
      DocumentsField; NoteField; PersonField ]

/// Die Id eines Felds im DOM; das Label zeigt per `for` darauf, die Meldung darunter trägt `Input.fieldErrorId`.
let formFieldId (field: FormField) : string =
    let name =
        match field with
        | CategoryField -> "category"
        | ProviderField -> "provider"
        | NumberField -> "number"
        | RunsUntilField -> "runs-until"
        | RenewsField -> "renews"
        | NoticeField -> "notice"
        | PortalField -> "portal"
        | CancellationField -> "cancellation"
        | DocumentsField -> "documents"
        | NoteField -> "note"
        | PersonField -> "person"
    $"factsheet-field-{name}"

/// Die Id der Hülle um das Datumsfeld „läuft bis“: Bei einer ungültigen Eingabe steht der Hinweis im Datumsfeld selbst
/// (`DateField`), diese Hülle wird dann ins Bild gerollt.
let runsUntilBoxId = "factsheet-field-runs-until-box"

/// Das erste Feld mit Meldung in der Folge des Formulars (factsheets-n5b2z); `None`, wenn nur Meldungen ohne Feld
/// stehen.
let firstErrorField (form: FactsheetForm) : FormField option =
    formFieldOrder |> List.tryFind (fun field -> not (List.isEmpty (errorsAt field form)))

/// Was nach einer Ablehnung ins Bild kommt: das Feld bekommt den Fokus (Selektor), die Meldung (Id) wird gerollt.
let errorTarget (form: FactsheetForm) (field: FormField) : string * string =
    let reveal =
        match field, form.RunsUntil with
        | RunsUntilField, DateField.InvalidDate _ -> runsUntilBoxId
        | _ -> Input.fieldErrorId (formFieldId field)
    $"#{formFieldId field}", reveal

/// Was das Formular dem Datumsfeld „läuft bis“ übergibt (factsheets-n5b2z). `Invalid` hängt nur an einer ungültigen
/// Eingabe: dann hält das Feld den getippten Text (`DateField.syncedText`) und zeigt „Datum als TT.MM.JJJJ“ selbst.
/// `Text` ist die getippte Eingabe, mit der das Feld beim neuen Zeichnen beginnt. `GroupError` sind die übrigen
/// Meldungen am Feld (etwa ein Jahr außerhalb 1900 bis 2999); der Hinweis des Datumsfelds steht dort nie ein zweites
/// Mal.
type RunsUntilInput = { Value: DateTime option; Invalid: bool; Text: string option; GroupError: string option }

let runsUntilInput (form: FactsheetForm) : RunsUntilInput =
    let errors = errorsAt RunsUntilField form
    { Value =
        match form.RunsUntil with
        | DateField.ValidDate day -> Some day
        | _ -> None
      Invalid = (match form.RunsUntil with DateField.InvalidDate _ -> true | _ -> false)
      Text = (match form.RunsUntil with DateField.InvalidDate text -> Some text | _ -> None)
      GroupError =
        match errors |> List.filter (fun message -> message <> DateField.invalidHint) with
        | [] -> None
        | messages -> Some (String.Join(" ", messages)) }

/// Eine Änderung im Formular.
type FormChange =
    | SetKind of FactsheetKind
    | SetState of FactsheetState
    | SetCategory of Guid option
    | SetProvider of string
    | SetCustomerNumber of string
    | SetRunsUntil of DateField.DateEntry
    | SetRenewsByMonths of string
    | SetNoticeCount of string
    | SetNoticeUnit of NoticeUnit
    | SetPortalUrl of string
    | SetCancellationUrl of string
    | SetDocumentsUrl of string
    | SetNote of string
    | SetPerson of Guid option

/// Wendet eine Änderung an. Die Meldungen bleiben stehen, bis zum nächsten Speichern.
let applyChange (change: FormChange) (form: FactsheetForm) : FactsheetForm =
    match change with
    | SetKind kind -> { form with Kind = kind }
    | SetState state -> { form with State = state }
    | SetCategory categoryId -> { form with CategoryId = categoryId }
    | SetProvider text -> { form with Provider = text }
    | SetCustomerNumber text -> { form with CustomerNumber = text }
    | SetRunsUntil entry -> { form with RunsUntil = entry }
    | SetRenewsByMonths text -> { form with RenewsByMonths = text }
    | SetNoticeCount text -> { form with NoticeCount = text }
    | SetNoticeUnit unit -> { form with NoticeUnit = unit }
    | SetPortalUrl text -> { form with PortalUrl = text }
    | SetCancellationUrl text -> { form with CancellationUrl = text }
    | SetDocumentsUrl text -> { form with DocumentsUrl = text }
    | SetNote text -> { form with Note = text }
    | SetPerson personId -> { form with PersonId = personId }

/// Die Kategorien, an die das Formular einen Steckbrief hängen kann: der Eingangskorb, die ausgeblendeten und die
/// Kategorien vorhandener Steckbriefe (ein Sammeltopf bekommt so einen weiteren), je einmal, nach Gruppe und Name in
/// der Folge des Lesemodells.
let categoryChoices (overview: FactsheetOverview) : CategoryWithoutFactsheet list =
    let fromFactsheets =
        overview.Factsheets
        |> List.choose (fun v ->
            match v.CategoryName, v.Anchor with
            | Some name, (Active | DeactivatedInBb) ->
                Some { CategoryId = v.Factsheet.CategoryId; CategoryName = name; GroupName = groupTitle v; Target = v.Target }
            | _ -> None)
    let all = fromFactsheets @ overview.CategoriesWithoutFactsheet @ overview.NoFactsheetNeeded
    let groups = all |> List.map (fun c -> c.GroupName) |> List.distinct
    groups
    |> List.collect (fun g ->
        all
        |> List.filter (fun c -> c.GroupName = g)
        |> List.distinctBy (fun c -> c.CategoryId)
        |> List.sortBy (fun c -> c.CategoryName))

// ============================================
// Zeile im Kategorie-Detail des Budgets (factsheets-zpdet)
// ============================================

/// Die Zeile zwischen Kopf und Tabs im Kategorie-Detail des Budgets (Skizze „Budget-Inspektor“). Das Budget kennt die
/// Steckbriefe nicht: die Wurzel rechnet die Zeile aus dem Lesemodell und reicht sie fertig hinein.
type InspectorRow =
    /// Das Lesemodell lädt: der Platz der Zeile bleibt frei (Skeleton in ihrer Höhe).
    | RowLoading
    /// Keine Zeile: Lesefehler, „Keiner nötig“ oder eine Kategorie, an die kein Steckbrief darf.
    | NoRow
    /// Genau ein nicht beendeter Steckbrief: Name und kurzer Termin, führt zu ihm.
    | OneFactsheet of factsheetId: Guid * name: string * due: ShortDeadline option
    /// Mehrere: „N Steckbriefe: A, B“, führt zum Sammeltopf der Übersicht.
    | SeveralFactsheets of text: string
    /// Keiner (oder nur beendete): „+ Steckbrief anlegen“.
    | CreateFactsheet

/// Darf an die Kategorie dieses Steckbriefs ein Steckbrief (Art `Normal`, nicht in YNAB gelöscht, in BBs Liste)? Das
/// Lesemodell sagt es über den Anker; deaktivierte Kategorien bleiben erlaubt wie im Server (`anchorCategoryIds`).
let private anchorable (view: FactsheetView) : bool =
    match view.Anchor with
    | Active
    | DeactivatedInBb -> true
    | DeletedInYnab
    | NotInCategoryList -> false

/// Die Zeile für eine Kategorie aus dem geladenen Lesemodell. Gezählt werden die nicht beendeten Steckbriefe; nur beendete
/// zählen als keiner (Anbieterwechsel). Eine Kategorie ohne Steckbrief bekommt „+ Steckbrief anlegen“ nur, wenn sie im
/// Eingangskorb steht (aktiv, `Normal`, nicht gelöscht, nicht „Keiner nötig“).
let inspectorRowOf (today: DateTime) (overview: FactsheetOverview) (categoryId: Guid) : InspectorRow =
    let onCategory = overview.Factsheets |> List.filter (fun v -> v.Factsheet.CategoryId = categoryId)
    let notNeeded = overview.NoFactsheetNeeded |> List.exists (fun c -> c.CategoryId = categoryId)
    let inInbox = overview.CategoriesWithoutFactsheet |> List.exists (fun c -> c.CategoryId = categoryId)
    let running = onCategory |> List.filter (isEnded >> not)
    if notNeeded || not (List.forall anchorable onCategory) then
        NoRow
    else
        match running with
        | [ one ] -> OneFactsheet (one.Factsheet.Id, displayName one, shortDeadline today one.Deadline)
        | _ :: _ :: _ ->
            let names = running |> List.map displayName |> String.concat ", "
            SeveralFactsheets $"{factsheetCountText (List.length running)}: {names}"
        | [] when inInbox || not (List.isEmpty onCategory) -> CreateFactsheet
        | [] -> NoRow

/// Die Zeile je Zustand des Lesemodells: lädt es (oder ist es noch nicht gefragt), steht der Platzhalter; scheitert es,
/// fehlt die Zeile ohne Meldung.
let inspectorRow (overview: RemoteData<FactsheetOverview>) (today: DateTime) (categoryId: Guid) : InspectorRow =
    match overview with
    | NotAsked
    | Loading -> RowLoading
    | Failure _ -> NoRow
    | Success loaded -> inspectorRowOf today loaded categoryId

// ============================================
// Modell
// ============================================

/// Womit die Seite betreten wird, wenn ein Sprung aus dem Budget sie öffnet oder der Rückweg zu ihr führt
/// (factsheets-zpdet). Das Betreten verbraucht es.
type EntryTarget =
    /// Der Steckbrief gewählt, im Panel (am Handy im Sheet).
    | OpenFactsheet of factsheetId: Guid
    /// Die Übersicht ohne Filter, nach Kategorie; sie rollt zum Sammeltopf der Kategorie und hebt ihn kurz hervor.
    | ShowPot of categoryId: Guid
    /// „Neuer Steckbrief“ mit vorbelegter Kategorie, wie „+ Steckbrief“ im Eingangskorb.
    | NewFactsheetFor of categoryId: Guid
    /// Zurück an den Ausgangspunkt: gewählter Steckbrief, Sortierung und Filter nach Art bleiben, das Lesemodell kommt
    /// still neu.
    | BackToPage

/// Wohin ein Tipp auf die Zeile im Kategorie-Detail führt: einer zum Steckbrief, mehrere zum Sammeltopf der Kategorie,
/// keiner zu „Neuer Steckbrief“ mit vorbelegter Kategorie. Platzhalter und keine Zeile führen nirgendwohin.
let inspectorRowTarget (categoryId: Guid) (row: InspectorRow) : EntryTarget option =
    match row with
    | OneFactsheet (factsheetId, _, _) -> Some (OpenFactsheet factsheetId)
    | SeveralFactsheets _ -> Some (ShowPot categoryId)
    | CreateFactsheet -> Some (NewFactsheetFor categoryId)
    | RowLoading
    | NoRow -> None

/// Wohin ein Weg das geänderte Formular verlassen will, solange die Rückfrage „Eingaben verwerfen?“ steht
/// (factsheets-grmc9). „Verwerfen“ führt genau das aus.
type FormLeave =
    /// Eine andere Karte wählen.
    | ToCard of factsheetId: Guid
    /// „+ Steckbrief“ im Kopf oder im Eingangskorb, mit der vorbelegten Kategorie.
    | ToNewForm of categoryId: Guid option
    /// Ein Sprung aus dem Budget (ein Steckbrief, Sammeltopf, „+ Steckbrief anlegen“).
    | ToEntry of EntryTarget
    /// Schließen: „Abbrechen“, ✕, Esc und Wischen.
    | ToClosed

/// Was das Panel rechts (am Handy das Sheet) zeigt.
type Panel =
    | Idle
    | Reading of factsheetId: Guid
    | Form of FactsheetForm

type Model = {
    Overview: RemoteData<FactsheetOverview>
    Persons: RemoteData<Person list>
    /// Der Berliner Kalendertag beim Betreten.
    Today: DateTime
    Sort: SortOrder
    Filter: KindFilter
    Panel: Panel
    EndedOpen: bool
    /// Die aufgeklappten Gruppen des Eingangskorbs.
    OpenInboxGroups: Set<string>
    /// „Ausgeblendet (N)“ aufgeklappt.
    NotNeededOpen: bool
    /// Am Handy: der Korb als Sheet offen.
    InboxSheetOpen: bool
    /// Kategorien, für die „Keiner nötig“ oder „Zurückholen“ unterwegs ist.
    Pending: Set<Guid>
    /// Ein gescheitertes oder unbeantwortetes „Keiner nötig“ oder „Zurückholen“, als Satz im Korb. Ein gescheitertes
    /// Löschen steht im Formular (`GeneralErrors`), ein gescheitertes Nachlesen in `RereadError`.
    ActionError: string option
    /// Ein gescheitertes stilles Nachlesen (nach Speichern, Löschen, „Keiner nötig“, „Zurückholen“), als Satz unter dem
    /// Kopf der Seite. Der zuletzt gelesene Stand bleibt stehen.
    RereadError: string option
    /// Die Nummer des jüngsten Lesens des Lesemodells. Eine Antwort mit anderer Nummer ist überholt und wird verworfen.
    OverviewReadVersion: int
    /// Die Nummer des Lesens, das beim Betreten startete: nur dessen Antwort klappt die erste Gruppe des Korbs auf.
    FirstReadVersion: int option
    /// Das Feld „Kategorie“ des Formulars hat die Auswahl offen (`CategoryPicker`).
    CategoryPickerOpen: bool
    /// Womit das nächste Betreten die Seite öffnet (factsheets-zpdet), `None` von vorn.
    EntryTarget: EntryTarget option
    /// Der Sammeltopf dieser Kategorie ist das Ziel eines Sprungs: die Seite rollt ihn ins Bild und hebt ihn kurz hervor.
    HighlightPot: Guid option
    /// Die Rückfrage „Eingaben verwerfen?“ steht, mit dem Weg, den „Verwerfen“ ausführt (factsheets-grmc9).
    Leaving: FormLeave option
    /// Ein Sprung aus dem Budget kam, während Speichern oder Löschen lief: er wartet auf die Antwort. Gelingt sie, öffnet
    /// sich das Ziel; scheitert sie, verfällt es (factsheets-grmc9).
    AfterWrite: EntryTarget option
}

let initAt (today: DateTime) : Model =
    { Overview = NotAsked
      Persons = NotAsked
      Today = today
      Sort = ByCategory
      Filter = AllKinds
      Panel = Idle
      EndedOpen = false
      OpenInboxGroups = Set.empty
      NotNeededOpen = false
      InboxSheetOpen = false
      Pending = Set.empty
      ActionError = None
      RereadError = None
      OverviewReadVersion = 0
      FirstReadVersion = None
      CategoryPickerOpen = false
      EntryTarget = None
      HighlightPot = None
      Leaving = None
      AfterWrite = None }

/// Warum ein Speichern nicht durchging: der Server hat abgelehnt (mit seinen Sätzen) oder es kam keine Antwort, dann
/// ist der Ausgang offen und die Seite liest neu.
type SaveFailure =
    | Rejected of string list
    | NoAnswer

type Msg =
    /// Die Seite wird betreten: von vorn mit dem Berliner Tag, Lesemodell und Personen lesen. Ein offenes Formular
    /// bleibt mit seinen Eingaben stehen.
    | Entered of today: DateTime
    /// „Wiederholen“ nach einem Ladefehler oder einem gescheiterten Nachlesen.
    | Reload
    /// Die Antwort auf das Lesen mit der Nummer `version` (`OverviewReadVersion`).
    | OverviewLoaded of version: int * Result<FactsheetOverview, string>
    | PersonsLoaded of Result<Person list, string>
    /// „Nochmal laden“ am Feld „läuft auf“, nachdem die Personen nicht geladen werden konnten.
    | ReloadPersons
    | SortChanged of SortOrder
    | FilterChanged of KindFilter
    /// Klick auf eine Karte: wählt sie, ein zweiter Klick wählt ab.
    | CardClicked of Guid
    /// Abwählen: „‹ Übersicht“, ✕ und Esc.
    | CloseDetail
    | StartNew of categoryId: Guid option
    | StartEdit
    | CancelForm
    | FormChanged of FormChange
    | OpenCategoryPicker
    | CloseCategoryPicker
    /// Eine Kategorie aus der Auswahl im Formular: setzt das Feld und schließt die Auswahl.
    | CategoryPicked of Guid
    | Save
    /// Die Antwort auf das Speichern des Formulars mit dieser Id (`saveTargetId`).
    | Saved of formId: Guid * Result<Guid, SaveFailure>
    | AskDelete
    | CancelDelete
    | ConfirmDelete
    /// Die Antwort auf das Löschen des Steckbriefs, den dieses Formular zeigt.
    | Deleted of formId: Guid * Result<unit, string>
    /// „Verwerfen“ in der Rückfrage „Eingaben verwerfen?“: führt den angefragten Weg aus.
    | DiscardChanges
    /// „Abbrechen“ oder Esc in der Rückfrage: das Formular bleibt mit allen Eingaben, der Weg verfällt.
    | KeepChanges
    | MarkNotNeeded of categoryId: Guid
    | Marked of categoryId: Guid * Result<unit, string list>
    | Unmark of categoryId: Guid
    | Unmarked of categoryId: Guid * Result<unit, string>
    | ToggleEnded
    | ToggleInboxGroup of string
    | ToggleNotNeeded
    | OpenInboxSheet
    | CloseInboxSheet
    /// Ein Sprung oder der Rückweg kündigt das nächste Betreten an (factsheets-zpdet).
    | EnterWith of EntryTarget
    /// Der Sammeltopf steht im Bild: die Hervorhebung endet nach kurzer Zeit.
    | PotRevealed
    /// Der Zeitgeber der Hervorhebung des Sammeltopfs dieser Kategorie ist abgelaufen. Gilt nur, solange noch dieser
    /// Topf hervorgehoben ist: ein alter Zeitgeber räumt eine neue Hervorhebung nicht ab.
    | PotHighlightEnded of categoryId: Guid
    /// „Kategorie „X“ im Budget ›“ im Detail: die Wurzel öffnet das Budget im laufenden Monat auf der Kategorie.
    | ShowCategoryInBudget of categoryId: Guid
    /// „Buchungen der Kategorie ›“ im Detail: die Wurzel öffnet das Kassenbuch, alle Konten, nur diese Kategorie.
    | ShowCategoryEntries of categoryId: Guid

/// Eine Sprung-Zeile unter den Feldern eines Steckbriefs: Kennung, Text und Nachricht.
type JumpRow = { TestId: string; Label: string; Msg: Msg }

/// Die Sprung-Zeilen im Detail eines Steckbriefs: zur Kategorie im Budget (nur bei einer aktiven Kategorie, das Budget
/// zeigt die anderen nicht) und zu ihren Buchungen im Kassenbuch.
let jumpRowsOf (view: FactsheetView) : JumpRow list =
    let categoryId = view.Factsheet.CategoryId
    [ match view.Anchor, view.CategoryName with
      | AnchorState.Active, Some name ->
          { TestId = "factsheet-jump-budget"; Label = $"Kategorie „{name}“ im Budget"; Msg = ShowCategoryInBudget categoryId }
      | _ -> ()
      { TestId = "factsheet-jump-entries"; Label = "Buchungen der Kategorie"; Msg = ShowCategoryEntries categoryId } ]

/// Der gewählte Steckbrief, wenn das Panel einen zeigt.
let selectedView (model: Model) : FactsheetView option =
    match model.Panel, model.Overview with
    | Reading id, Success overview -> overview.Factsheets |> List.tryFind (fun v -> v.Factsheet.Id = id)
    | _ -> None

/// Wie das Feld „läuft auf“ im Formular steht. Ohne geladene Personen ist es gesperrt, damit es nicht „niemand“ zeigt,
/// während der Steckbrief eine Person trägt und mit ihr gespeichert würde.
type PersonFieldState =
    | PersonsReady of Person list
    | PersonsPending
    | PersonsFailed of message: string

let personFieldState (persons: RemoteData<Person list>) : PersonFieldState =
    match persons with
    | Success list -> PersonsReady list
    | Failure message -> PersonsFailed $"Die Personen ließen sich nicht laden. {message}"
    | NotAsked
    | Loading -> PersonsPending

/// Ist das Formular gerade unterwegs (Speichern oder Löschen)? Dann sind Schließen, Abbrechen und Löschen gesperrt.
let formBusy (form: FactsheetForm) : bool =
    match form.Status with
    | Saving
    | Deleting -> true
    | _ -> false

/// Läuft im Formular eine Eingabe, die ein Neuladen der App verlöre (ADR 0057 Punkt 3, factsheets-grmc9)? Ein
/// geändertes Formular und ein laufendes Speichern oder Löschen; ein unverändertes Formular nicht.
let inputActive (model: Model) : bool =
    match model.Panel with
    | Form form -> formBusy form || formChanged form
    | Reading _
    | Idle -> false

/// Der Satz „Betrag und Rhythmus kommen aus dem Target der Kategorie“ im Formular (factsheets-n5b2z).
type TargetSentence =
    /// Ohne gewählte Kategorie fehlt der Satz.
    | NoCategoryChosen
    /// „Kategorie ohne Target“: im laufenden Monat hat die Kategorie keines.
    | CategoryWithoutTarget
    | CategoryTarget of FactsheetTarget

/// Das Target der gewählten Kategorie, aus den Kategorien des Formulars (`categoryChoices`): auch für eine Kategorie
/// ohne Steckbrief und eine mit „Keiner nötig“.
let targetSentence (overview: FactsheetOverview) (form: FactsheetForm) : TargetSentence =
    match form.CategoryId with
    | None -> NoCategoryChosen
    | Some id ->
        let fromChoices = categoryChoices overview |> List.tryFind (fun c -> c.CategoryId = id) |> Option.bind (fun c -> c.Target)
        // Eine Kategorie, die nicht mehr in BBs Liste steht, fehlt in der Auswahl; ihr Steckbrief trägt das Target.
        let fromFactsheets () =
            overview.Factsheets |> List.tryFind (fun v -> v.Factsheet.CategoryId = id) |> Option.bind (fun v -> v.Target)
        match fromChoices |> Option.orElseWith fromFactsheets with
        | Some target -> CategoryTarget target
        | None -> CategoryWithoutTarget
