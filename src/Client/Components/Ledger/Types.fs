/// Modell und Nachrichten der Kassenbuch-Seite (ledger-q5w9c, seitenweise Liste und
/// Kontostaende-Leiste ledger-b1xwe).
///
/// Die Seite liest Kontostaende, Buchungen seitenweise (ein Konto oder alle) und die
/// Historie einer Buchung. Einen Spiegel-Lauf stößt sie nicht an (ynab-sync-km6rx).
module Components.Ledger.Types

open System
open Fable.Core
open Shared.Domain
open Types
open Client

module ListKeys = Client.DesignSystem.ListKeys

/// Wie viele Buchungen eine Seite traegt (AC5, ledger-b1xwe). Ein Modul-Wert statt
/// eines Literals: `RunLoadEntriesPage` und die Tests teilen sich diese eine Zahl.
let pageSize = 100

/// Der Konto-Filter der Liste: „Alle im Budget“ (`AllAccounts`, nur Konten im Budget, ledger-k4d2r) ist ein eigener Eintrag, kein Schalter
/// (Entscheidung bei der Verfeinerung, siehe Task-Notes). Er traegt die Summe der Konten im Budget
/// und steht immer zuerst in der Kontostaende-Leiste.
type AccountFilter =
    | AllAccounts
    | OneAccount of Guid

/// Der Filter, mit dem ein Eintrag aus „Zu tun“ das Kassenbuch öffnet (ledger-s1weh).
type QuickFilterPreset =
    /// Chip „Zu prüfen“.
    | PresetNeedsReview
    /// Chip „An dich“ bzw. „An <Name>“: offene Fragen an diesen Nutzer (ledger-p2hd0).
    | PresetQuestionFor of UserId

// ============================================
// Filterleiste und Summenzeile (ledger-j8xq4)
// ============================================
// Die fünf Such-Filter aus `ledger-vgfw3` (ADR 0036) bekommen hier ihre Bedienung:
// Chips, Kategorienauswahl mit Mehrfachauswahl (Click-Commit, ADR 0005/Styleguide
// 7.1), Zeitraum-Schnellwahl, Payee-Vorschläge, Memo- und Betrags-Suchfelder.

/// Die Schnellwahl der Zeitraum-Auswahl (Handoff Screen 2.5/2.12).
type DateQuick =
    | ThisMonth
    | LastMonth
    | ThisYear
    | Last12Months

/// Kurzform der Schnellwahl für den Chip ("12 Monate", Handoff-Tabelle
/// "Chip-Beschriftung im Aktivzustand").
let dateQuickLabel (quick: DateQuick) : string =
    match quick with
    | ThisMonth -> "Dieser Monat"
    | LastMonth -> "Letzter Monat"
    | ThisYear -> "Dieses Jahr"
    | Last12Months -> "12 Monate"

/// Reine Entscheidung: welchen Von/Bis-Bereich eine Schnellwahl einträgt (Handoff
/// 2.5: "Die Schnellwahl füllt Von/Bis mit"). `today` kommt von außen, damit die
/// Funktion ohne Systemzeit-Mocking testbar bleibt (wie `formatEntryDate`).
let quickDateRange (today: DateTime) (quick: DateQuick) : DateTime * DateTime =
    match quick with
    | ThisMonth -> DateTime(today.Year, today.Month, 1), today.Date
    | LastMonth ->
        let firstOfThisMonth = DateTime(today.Year, today.Month, 1)
        let lastOfLastMonth = firstOfThisMonth.AddDays(-1.0)
        DateTime(lastOfLastMonth.Year, lastOfLastMonth.Month, 1), lastOfLastMonth
    | ThisYear -> DateTime(today.Year, 1, 1), today.Date
    | Last12Months -> today.Date.AddMonths(-12), today.Date

/// Der Zeitraum-Filter im Entwurf wie im committeten Zustand: `Quick` ist gesetzt,
/// solange eine Schnellwahl zuletzt gewählt wurde (für den Chip-Kurztext); Von/Bis
/// von Hand geändert setzt `Quick` auf `None`, ohne Von/Bis zu löschen.
type DateRangeFilter = {
    Quick: DateQuick option
    From: DateTime option
    To: DateTime option
}

let emptyDateRange : DateRangeFilter = { Quick = None; From = None; To = None }

/// Der committete Zustand der Such-Filter (ADR 0036). Mehrfachauswahl bei
/// der Kategorie (Oder-Verknüpfung), sonst je Kriterium höchstens ein Wert.
type Filters = {
    CategoryIds: Guid Set
    DateRange: DateRangeFilter option
    /// Die freie Suche (ledger-d9z3n): Teiltext in Payee, Memo oder Kategoriename, auf dem Server.
    /// Sie ersetzt die früheren Filter Payee und Memo.
    Search: string option
    /// Höhe ohne Vorzeichen, von und bis (ADR 0095).
    AmountMin: decimal option
    AmountMax: decimal option
    /// Umschalter „Alle | Ausgaben | Einnahmen“ unter dem Betrag (ADR 0095), wirkt auch ohne Betrag.
    AmountDirection: AmountDirection
    /// Chip "Ohne Kategorie" (ADR 0048): reiner Toggle wie `OnlyNeedsReview`. Zählt
    /// nicht zu `hasAnyFilter`; `ClearAllFilters` setzt ihn zurück (ledger-d9z3n).
    WithoutCategory: bool
    /// Chips „An dich“ und „An <Name>“ (ledger-p2hd0): offene Fragen an diesen Nutzer, höchstens einer. Zählt nicht zu
    /// `hasAnyFilter`; `ClearAllFilters` setzt ihn zurück (ledger-d9z3n).
    QuestionFor: UserId option
}

let noFilters : Filters = {
    CategoryIds = Set.empty
    DateRange = None
    Search = None
    AmountMin = None
    AmountMax = None
    AmountDirection = AllDirections
    WithoutCategory = false
    QuestionFor = None
}

/// Die Filter für „Ohne Kategorie“ eines Monats (Ursache und Zeile in „Braucht dich“ der Budget-Seite, budgeting-hv4t8):
/// Chip „Ohne Kategorie“ und der Zeitraum vom Ersten bis zum letzten Tag des Monats "YYYY-MM-01", alle übrigen Filter
/// leer. `None` für einen unlesbaren Monat.
let uncategorizedInMonth (month: string) : Filters option =
    Shared.Budgeting.monthNumberOf month
    |> Option.map (fun number ->
        let first = DateTime(number / 12, number % 12 + 1, 1)
        { noFilters with
            WithoutCategory = true
            DateRange = Some { Quick = None; From = Some first; To = Some (first.AddMonths(1).AddDays(-1.0)) } })

/// Was im Text eines Betrags-Suchfelds steht (ledger-dn4vy): nichts, ein lesbarer Betrag oder etwas
/// Unlesbares. Die Unterscheidung braucht der Filter: leer nimmt ihn weg, unlesbar lässt ihn stehen.
type AmountFilterText =
    | AmountTextEmpty
    | AmountTextValue of decimal
    | AmountTextUnreadable

/// Liest den Text eines Betrags-Suchfelds: leer (nach `Trim()`) ist `AmountTextEmpty`, sonst ein
/// geparster Wert, deutsches Komma wie Punkt gleichermaßen akzeptiert (Roman tippt üblicherweise
/// Komma). Der Filter vergleicht die Höhe ohne Vorzeichen (ADR 0095), ein Vorzeichen ist deshalb
/// unlesbar: die Richtung kommt aus dem Umschalter „Alle | Ausgaben | Einnahmen“. Ein nicht lesbarer Text (z. B. "abc") ist `AmountTextUnreadable`, statt eine Ausnahme zu
/// werfen: die Eingabe bleibt am Feld sichtbar (`AmountMinDraft`/`AmountMaxDraft`) und gilt dort als
/// ungültig, der Filter bleibt unverändert (`amountFilterValue`).
let parseAmountFilterText (text: string) : AmountFilterText =
    let trimmed = if isNull text then "" else text.Trim()
    if trimmed = "" then
        AmountTextEmpty
    else
        match
            Decimal.TryParse(
                trimmed.Replace(",", "."),
                System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture
            )
        with
        | true, value -> AmountTextValue value
        | false, _ -> AmountTextUnreadable

/// Der Text eines Betragsfelds im Filter ohne Vorzeichen (ADR 0095): „-“, „+“ und das typografische
/// Minus fallen weg, der Rest bleibt, wie er getippt wurde.
let withoutAmountSign (text: string) : string =
    if isNull text then "" else text.Replace("-", "").Replace("+", "").Replace("\u2212", "")

/// Der Wert einer Filtergrenze nach einer Eingabe: leer nimmt die Grenze weg, ein lesbarer Betrag
/// gilt, ein unlesbarer lässt die bisherige Grenze `current` stehen (ledger-dn4vy).
let amountFilterValue (current: decimal option) (text: string) : decimal option =
    match parseAmountFilterText text with
    | AmountTextEmpty -> None
    | AmountTextValue value -> Some value
    | AmountTextUnreadable -> current

/// Der Entwurf eines Betragsfelds entspricht der übernommenen Grenze `committed` (ledger-awf5b): leer gegen
/// keine Grenze, ein lesbarer Wert gegen dieselbe Grenze als Dezimalvergleich (12,5 = 12.50). Ein unlesbarer
/// Text entspricht nie, er steht als Fehler am Feld und gilt als laufende Eingabe.
let amountDraftMatches (committed: decimal option) (draft: string) : bool =
    match parseAmountFilterText draft, committed with
    | AmountTextEmpty, None -> true
    | AmountTextValue value, Some limit -> value = limit
    | _ -> false

/// Das Betragsfeld des Filters ist ungültig: sein Text ist weder leer noch ein lesbarer Betrag. Gilt
/// sofort beim Tippen, nicht erst nach der Verzögerung.
let amountFilterTextInvalid (text: string) : bool =
    parseAmountFilterText text = AmountTextUnreadable

/// Der Anzeigetext eines geparsten Betrags im Suchfeld, wenn ein Popover neu
/// geöffnet wird (Rückrichtung von `parseAmountFilterText`). Immer mit Punkt
/// (Invariant Culture): reiner Bearbeitungstext, keine Geld-Anzeige (die
/// benutzt `Money.formatAmountText`).
let formatAmountDraft (value: decimal) : string =
    value.ToString(System.Globalization.CultureInfo.InvariantCulture)

let hasCategoryFilter (f: Filters) = not (Set.isEmpty f.CategoryIds)
let hasDateFilter (f: Filters) = f.DateRange.IsSome
let hasSearch (f: Filters) = f.Search.IsSome
let hasAmountFilter (f: Filters) = f.AmountMin.IsSome || f.AmountMax.IsSome
let hasDirectionFilter (f: Filters) = f.AmountDirection <> AllDirections

/// Die Namen der gewählten Kategorien in Listenreihenfolge der Kategorien; unbekannte Ids entfallen. Eine Stelle
/// für die Chips am Handy (`activeFilters`) und die Filterleiste am PC.
let selectedCategoryNames (categories: YnabCategory list) (ids: Guid Set) : string list =
    categories
    |> List.filter (fun c -> let (YnabCategoryId g) = c.Id in ids.Contains g)
    |> List.map (fun c -> c.Name)

/// Ist mindestens einer der Such-Filter oder die Suche aktiv? Steuert, ob die Summenzeile
/// über der Liste steht (AC „Summenzeile erscheint genau dann..."). Der Chip
/// "Zu prüfen (n)" und der Schalter "Gelöschte zeigen" zählen bewusst nicht mit:
/// beide sind eigene, ältere Bedienelemente außerhalb dieser Filter.
let hasAnyFilter (f: Filters) : bool =
    hasCategoryFilter f || hasDateFilter f || hasSearch f || hasAmountFilter f || hasDirectionFilter f

/// Steht die Summenzeile über der Liste? Eigenes Prädikat neben `hasAnyFilter` (ledger-v9rq3):
/// die Chips "Zu prüfen" und "Ohne Kategorie" zeigen Treffer und Summe wie die fünf
/// Such-Filter, bleiben aber außerhalb von `hasAnyFilter`, weil „Filter löschen“ und der
/// Leerzustand "Kein Treffer" an dessen Bedeutung hängen.
let hasSummaryFilter (onlyNeedsReview: bool) (f: Filters) : bool =
    hasAnyFilter f || onlyNeedsReview || f.WithoutCategory

/// Tag und Monat ohne Jahr („09.12.“), der eine Formatierer dafür im Kassenbuch.
let dayMonthText (d: DateTime) : string = Client.DesignSystem.DateField.formatDayMonth d

let private plainDate (d: DateTime) : string =
    d.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture)

let private plainAmount (value: decimal) : string =
    (formatAmountDraft value).Replace(".", ",")

/// Die Richtung als Wort (Chip und Summenzeile): „Ausgaben“, „Einnahmen“, bei „Alle“ nichts.
let directionText (direction: AmountDirection) : string option =
    match direction with
    | AllDirections -> None
    | OnlyOutflows -> Some "Ausgaben"
    | OnlyInflows -> Some "Einnahmen"

/// Die Wahl im Umschalter „Alle | Ausgaben | Einnahmen“, in dieser Reihenfolge (ADR 0095).
let directionOptions : (AmountDirection * string) list =
    [ AllDirections, "Alle"; OnlyOutflows, "Ausgaben"; OnlyInflows, "Einnahmen" ]

/// Der Filter in Worten für die PC-Summenzeile (Tafeln Ablauf 1 und 2): Konto, Chips,
/// Kategorien, Zeitraum, Suche, Betrag, getrennt durch " · ". `scope` ist der
/// Kontoname oder "alle Konten im Budget"; `categoryNames` die Namen der gewählten Kategorien.
let filterPlainText (scope: string) (onlyNeedsReview: bool) (categoryNames: string list) (f: Filters) : string =
    [ yield scope
      if onlyNeedsReview then yield "zu prüfen"
      if f.WithoutCategory then yield "ohne Kategorie"
      if not (List.isEmpty categoryNames) then yield String.Join(", ", categoryNames)
      match f.DateRange with
      | Some r ->
          match r.Quick, r.From, r.To with
          | Some Last12Months, _, _ -> yield "letzte 12 Monate"
          | Some ThisMonth, _, _ -> yield "dieser Monat"
          | Some LastMonth, _, _ -> yield "letzter Monat"
          | Some ThisYear, _, _ -> yield "dieses Jahr"
          | None, Some a, Some b -> yield $"{plainDate a} bis {plainDate b}"
          | None, Some a, None -> yield $"ab {plainDate a}"
          | None, None, Some b -> yield $"bis {plainDate b}"
          | None, None, None -> ()
      | None -> ()
      match f.Search with
      | Some text -> yield $"Suche: {text}"
      | None -> ()
      match f.AmountMin, f.AmountMax with
      | Some a, Some b -> yield $"Betrag {plainAmount a} bis {plainAmount b}"
      | Some a, None -> yield $"Betrag ab {plainAmount a}"
      | None, Some b -> yield $"Betrag bis {plainAmount b}"
      | None, None -> ()
      match directionText f.AmountDirection with
      | Some text -> yield text
      | None -> () ]
    |> String.concat " · "

/// Ein gesetzter Filter als Chip unter Suche und Filter-Knopf (ledger-d9z3n), in der Reihenfolge
/// der Chips. Jeder trägt ein „×“, das genau diesen Filter zurücknimmt.
[<RequireQualifiedAccess>]
type ActiveFilter =
    | NeedsReview
    | Question of UserId
    | WithoutCategory
    | Category
    | Date
    | Amount
    /// Die Richtung „Ausgaben“ oder „Einnahmen“ (ADR 0095), hinter dem Betrag.
    | Direction
    /// Eine andere Sortierung als „Datum, neueste zuerst“.
    | Sort
    /// „Gelöschte zeigen“ ist an.
    | WithDeleted

let private shortDate (d: DateTime) : string =
    d.ToString("dd.MM.yy", System.Globalization.CultureInfo.InvariantCulture)

/// Der Zeitraum kurz (Chip und Zeile „Zeitraum“ im Filter-Sheet): der Name der Schnellwahl,
/// sonst der freie Bereich.
let dateRangeShortText (range: DateRangeFilter) : string =
    match range.Quick, range.From, range.To with
    | Some quick, _, _ -> dateQuickLabel quick
    | None, Some a, Some b -> $"{shortDate a} bis {shortDate b}"
    | None, Some a, None -> $"ab {shortDate a}"
    | None, None, Some b -> $"bis {shortDate b}"
    | None, None, None -> "alle"

/// Der Betragsfilter als Bereich für den Chip: „Betrag 5 bis 50 €“, „Betrag ab 5 €“, „Betrag bis 50 €“.
let amountRangeText (f: Filters) : string option =
    match f.AmountMin, f.AmountMax with
    | Some a, Some b -> Some $"Betrag {plainAmount a} bis {plainAmount b} €"
    | Some a, None -> Some $"Betrag ab {plainAmount a} €"
    | None, Some b -> Some $"Betrag bis {plainAmount b} €"
    | None, None -> None

/// Der Text des Kategorie-Chips: ein Name, bei mehreren die Anzahl. `categoryNames` sind die Namen
/// der gewählten Kategorien; ist ein Name unbekannt (Kategorien noch nicht geladen), steht die Anzahl.
let categoryFilterChipText (selectedCount: int) (categoryNames: string list) : string =
    match categoryNames with
    | [ name ] when selectedCount = 1 -> $"Kategorie: {name}"
    | _ -> $"Kategorie: {selectedCount}"

/// Der Name des Filters für Fragen an einen Nutzer (ledger-p2hd0): gleich im Filter-Sheet, am Chip am PC und am aktiven
/// Chip. Solange die Nutzer laden, „Fragen“.
let questionFilterLabel (users: QuestionUsers) (asked: UserId) : string =
    match askedName users asked with
    | Some name -> $"An {name}"
    | None -> "Fragen"

/// Für wen es einen Filter gibt: zuerst der Nutzer dieses Geräts, dann alle anderen. Solange die Nutzer fehlen, steht nur
/// der gesetzte Filter (`selected`) da, damit man ihn sieht und ausschalten kann.
let questionFilterUsers (users: QuestionUsers) (selected: UserId option) : UserId list =
    let known =
        if List.isEmpty users.Others then []
        else Option.toList users.Me @ (users.Others |> List.map (fun user -> user.Id))
    known @ (selected |> Option.filter (fun asked -> not (List.contains asked known)) |> Option.toList)

/// Die gesetzten Filter als Chips (ledger-d9z3n), in fester Reihenfolge: „Zu prüfen“, „An <Name>“,
/// „Ohne Kategorie“, Kategorie, Zeitraum, Betrag, Richtung, Sortierung, „mit Gelöschten“. `sortLabel` ist der
/// Text einer anderen Sortierung als der Standard, sonst `None`. Die Suche steht im Feld, nicht hier.
let activeFilterChips
    (users: QuestionUsers)
    (onlyNeedsReview: bool)
    (includeDeleted: bool)
    (sortLabel: string option)
    (categoryNames: string list)
    (f: Filters)
    : (ActiveFilter * string) list =
    [ if onlyNeedsReview then ActiveFilter.NeedsReview, "Zu prüfen"
      match f.QuestionFor with
      | Some asked -> ActiveFilter.Question asked, questionFilterLabel users asked
      | None -> ()
      if f.WithoutCategory then ActiveFilter.WithoutCategory, "Ohne Kategorie"
      if hasCategoryFilter f then ActiveFilter.Category, categoryFilterChipText (Set.count f.CategoryIds) categoryNames
      match f.DateRange with
      | Some range -> ActiveFilter.Date, dateRangeShortText range
      | None -> ()
      match amountRangeText f with
      | Some text -> ActiveFilter.Amount, text
      | None -> ()
      match directionText f.AmountDirection with
      | Some text -> ActiveFilter.Direction, text
      | None -> ()
      match sortLabel with
      | Some label -> ActiveFilter.Sort, label
      | None -> ()
      if includeDeleted then ActiveFilter.WithDeleted, "mit Gelöschten" ]

/// Die Zahl am Knopf „Filter (n)“: so viele Chips stehen darunter. Die Suche zählt nicht, sie steht
/// sichtbar im Feld daneben (Prototyp).
let filterButtonText (count: int) : string =
    if count > 0 then $"Filter ({count})" else "Filter"

/// Welcher Leerzustand gilt für eine leere Liste (ledger-v9rq3).
[<RequireQualifiedAccess>]
type EmptyListKind =
    /// Nur "Zu prüfen" aktiv: es gibt nichts mehr zu prüfen.
    | AllReviewed
    /// Nur "Ohne Kategorie" aktiv: alles hat eine Kategorie.
    | AllCategorized
    /// Nur "Ohne Kategorie" aktiv, an einem Konto außerhalb des Budgets: dort hat keine Buchung eine Kategorie.
    | NothingToCategorize
    /// Filter aktiv, aber kein Treffer.
    | NoMatch
    /// Kein Filter: das Konto hat keine Buchungen.
    | NoEntries

/// Der Leerzustand der gewählten Sicht. `isOnBudget` ist `accountOnBudget`: „Ohne Kategorie“ hat an einem Konto außerhalb
/// des Budgets nie einen Treffer (ledger-k4d2r). Rein.
let emptyListKind
    (isOnBudget: Guid -> bool)
    (selected: AccountFilter option)
    (onlyNeedsReview: bool)
    (f: Filters)
    : EmptyListKind =
    let outside =
        match selected with
        | Some (OneAccount id) -> not (isOnBudget id)
        | Some AllAccounts
        | None -> false
    if hasAnyFilter f then EmptyListKind.NoMatch
    elif onlyNeedsReview && f.WithoutCategory then EmptyListKind.NoMatch
    elif onlyNeedsReview then EmptyListKind.AllReviewed
    elif f.WithoutCategory && outside then EmptyListKind.NothingToCategorize
    elif f.WithoutCategory then EmptyListKind.AllCategorized
    else EmptyListKind.NoEntries

/// Die Aktion im leeren Zustand (ledger-rb3xw, styleguide §7.12): „Filter löschen“ bei einem Filter ohne Treffer
/// und bei „Ohne Kategorie“ an einem Konto außerhalb des Budgets,
/// „Abrufen“ ohne jeden Filter (Import direkt ins Kassenbuch, ADR 0093).
[<RequireQualifiedAccess>]
type EmptyListAction =
    | ClearFilters
    | Fetch

/// Welche Aktion ein leerer Zustand anbietet. „Alles geprüft“ und „Alles kategorisiert“ sind erledigt, ohne Aktion.
let emptyListAction (kind: EmptyListKind) : EmptyListAction option =
    match kind with
    | EmptyListKind.NoMatch
    | EmptyListKind.NothingToCategorize -> Some EmptyListAction.ClearFilters
    | EmptyListKind.NoEntries -> Some EmptyListAction.Fetch
    | EmptyListKind.AllReviewed
    | EmptyListKind.AllCategorized -> None

/// "Zuletzt verwendet" im Kategorie-Filter: höchstens so viele Kategorien, je Gerät gemerkt.
let maxRecentCategories = 5

/// Die gerade angewendeten Kategorien rücken nach vorn, Doppelte entfallen, gekappt auf
/// `maxRecentCategories`. Eine leere Auswahl ändert nichts.
let pushRecentCategories (applied: Guid Set) (recent: Guid list) : Guid list =
    if Set.isEmpty applied then recent
    else
        (Set.toList applied @ recent) |> List.distinct |> List.truncate maxRecentCategories

/// Eine im Kategorie-Picker vergebene Kategorie rückt an die Spitze derselben Liste, die der
/// Kategorie-Filter nutzt (ledger-d4msf). "Ohne Kategorie" (`None`) ändert die Liste nicht.
let rememberPickedCategory (picked: YnabCategoryId option) (recent: Guid list) : Guid list =
    match picked with
    | Some (YnabCategoryId id) -> pushRecentCategories (Set.singleton id) recent
    | None -> recent

/// Die gemerkten Kategorien als Ids für den Kategorie-Picker
let recentPickerIds (recent: Guid list) : YnabCategoryId list =
    recent |> List.map YnabCategoryId

let serializeRecentCategories (ids: Guid list) : string =
    ids |> List.map string |> String.concat ","

let parseRecentCategories (text: string) : Guid list =
    if String.IsNullOrWhiteSpace text then []
    else
        text.Split(',')
        |> Array.toList
        |> List.choose (fun part ->
            match Guid.TryParse(part.Trim()) with
            | true, g -> Some g
            | _ -> None)
        |> List.distinct
        |> List.truncate maxRecentCategories

/// "Übernehmen" in der Kategorienauswahl ist gesperrt, solange der Entwurf dem aktiven Filter gleicht.
let categoryApplyDisabled (draft: Guid Set) (applied: Guid Set) : bool = draft = applied

let recentCategoriesStorageKey = "bb.ledger.recentCategoryFilter"

[<Emit("window.localStorage.getItem($0)")>]
let private storageGet (key: string) : string = jsNative

[<Emit("window.localStorage.setItem($0, $1)")>]
let private storageSet (key: string) (value: string) : unit = jsNative

/// Liest die gemerkten Kategorien aus dem Browser; ohne Browser (Tests) oder bei gesperrtem
/// Speicher bleibt die Liste leer.
let readRecentCategories () : Guid list =
    try
        parseRecentCategories (storageGet recentCategoriesStorageKey)
    with _ ->
        []

let writeRecentCategories (ids: Guid list) : unit =
    try
        storageSet recentCategoriesStorageKey (serializeRecentCategories ids)
    with _ ->
        ()

/// Die Chips der Filterleiste, in fester Reihenfolge (PC, Handoff Screen 2.9).
/// `NeedsReviewChip` ist der bestehende Chip "Zu prüfen (n)" (ADR 0032): er zählt
/// zur Chip-Reihenfolge dazu (Handoff: "„Zu prüfen (7)" rutscht dahinter"), aber
/// nicht zu `hasAnyFilter`.
type ChipId =
    | NeedsReviewChip
    /// „An dich“ bzw. „An <Name>“, je Nutzer einer (ledger-p2hd0).
    | QuestionChip of UserId
    | CategoryChip
    | WithoutCategoryChip
    | DateChip
    | AmountChip

/// Was das Filter-Sheet unter 1024 px zeigt (ledger-npqcb, Styleguide §7.15): die Filter oder an ihrer Stelle eine
/// Auswahl. Sheets werden nicht gestapelt; Kategorie, Zeitraum und Sortieren ersetzen den Inhalt und führen nach der
/// Wahl oder mit „Zurück“ zu den Filtern. Abgeleitet aus `FilterSheetOpen`, `OpenPopover` und `SortSheetOpen`
/// (`Components.Ledger.State.filterSheetView`), die auch die Entwürfe der Auswahl tragen.
type FilterSheetView =
    | FilterSheetClosed
    | FilterSheetFilters
    | FilterSheetCategory
    | FilterSheetDate
    | FilterSheetSort

let chipOrder (users: QuestionUsers) (questionFor: UserId option) : ChipId list =
    [ NeedsReviewChip
      yield! questionFilterUsers users questionFor |> List.map QuestionChip
      WithoutCategoryChip
      CategoryChip
      DateChip
      AmountChip ]

/// Steht „Filter löschen“ in der Filterleiste am PC (ledger-cnaz3, Prototyp Version 17 `ledgerDesk`)? Sobald ein
/// Filter, einer der Umschalter oder die Suche gesetzt ist.
let clearFiltersChipVisible (onlyNeedsReview: bool) (f: Filters) : bool =
    hasAnyFilter f || onlyNeedsReview || f.QuestionFor.IsSome || f.WithoutCategory

/// Der Text des Chips „Kategorie“ am PC (ledger-cnaz3): ohne Auswahl „Kategorie“, mit einer „Kategorie: <Name>“,
/// mit mehreren der erste Name und die Zahl der übrigen („Kategorie: Strom +2“).
let categoryChipText (names: string list) : string =
    match names with
    | [] -> "Kategorie"
    | [ name ] -> $"Kategorie: {name}"
    | first :: rest -> $"Kategorie: {first} +{List.length rest}"

// ============================================
// Prüfvermerk an der Zeile (ledger-r777c, ADR 0050)
// ============================================

/// Der Zustand der Schaltfläche einer Zeile, solange ein Aufruf läuft oder der
/// Befehl selbst scheiterte.
type ReviewMarkRowState =
    /// Der Befehl ist unterwegs.
    | ReviewMarkSending
    /// Der Befehl selbst scheiterte: abgelehnt (unbekannte Buchung oder eine, die nicht mehr zählt) oder abgebrochen.
    | ReviewMarkCommandFailed of FailureLine

/// Das Wort im Badge der gelben Leiste und des Hinweises an der Zeile nach einem Abbruch (ledger-y73w7).
let unclearHintTitle = "Unklar"

/// Ein gescheitertes „Buchung anlegen“. Steht die Buchung schon im Kassenbuch, ohne „Nicht angelegt“ (Roman, 2026-12-30).
let captureFailureLine (failure: Client.CallFailure) : FailureLine =
    match failure with
    | Client.CallRefused reason when reason = bookingAlreadyRecordedText ->
        { Tone = FeedbackError; Title = bookingAlreadyRecordedTitle; Reason = bookingAlreadyRecordedHint }
    | failure -> FailureLine.ofFailure "Nicht angelegt" "die Buchung angelegt ist" failure

/// Ein gescheiterter Befehl als Meldung an einem Feld: abgelehnt nur der Grund oder mit `refusedText`, unklar der ganze Satz.
let failureAtField (refusedText: FailureLine -> string) (line: FailureLine) : Client.DesignSystem.ErrorDisplay.FieldProblem =
    if FailureLine.isUnclear line then Client.DesignSystem.ErrorDisplay.FieldProblem.Unclear (FailureLine.sentence line)
    else Client.DesignSystem.ErrorDisplay.FieldProblem.Refused (refusedText line)

/// Der Hinweis an der Zeile und in der Leiste des Details zu einem gescheiterten Befehl: abgelehnt rot unter `refused`,
/// abgebrochen gelb unter „Unklar“ mit dem ganzen Satz. Rein.
let private commandHint (refused: string) (line: FailureLine) : FailureLine =
    if FailureLine.isUnclear line then { line with Title = unclearHintTitle; Reason = FailureLine.sentence line }
    else { line with Title = refused }

/// Ist die Buchung mit diesem Prüfvermerk noch zu prüfen? Dieselbe Regel wie am Server
/// (`Ledger.Domain.needsReview`): nicht bestätigt oder noch offen (`Uncleared`).
let needsReviewOf (state: ReviewMarkState) : bool =
    not state.IsApproved || state.ClearedState = ReviewUncleared

/// Die Beschriftung der Aktionsfläche hinter der Zeile beim Wischen nach rechts.
let swipeActionLabel = "Geprüft"

/// Die Beschriftung der Toast-Aktion.
let undoToastLabel = "Rückgängig"

/// Der Knopf einer Meldung nach einem gescheiterten Laden (ledger-gwr9j): „Erneut“.
let retryLabel = "Erneut"

/// Der Ton einer Meldung zur Art eines Toasts von heute.
let feedbackToneOf (toastType: ToastType) : FeedbackTone =
    match toastType with
    | ToastSuccess -> FeedbackOk
    | ToastWarning -> FeedbackWarning
    | ToastError -> FeedbackError
    | ToastInfo -> FeedbackInfo

/// Eine Meldung ohne Knopf.
let feedbackNote (tone: FeedbackTone) (action: string) (detail: string option) : FeedbackNote =
    { Tone = tone; Action = action; Detail = detail; Act = None }

/// Die Meldung nach dem Wisch (ledger-gwr9j, Skizze 22): „✓ Geprüft“, darunter der Payee (ohne Payee die Anzeige der
/// Liste „ohne Payee“), dazu „Rückgängig“ mit dem Vorzustand aus der Antwort.
let swipeReviewedFeedback (payee: string option) (entryId: Guid) (previous: Shared.Domain.ReviewMarkState) : FeedbackNote =
    { Tone = FeedbackOk
      Action = "Geprüft"
      Detail = Some (payee |> Option.defaultValue "ohne Payee")
      Act = Some { Label = undoToastLabel; Kind = UndoReviewMark (entryId, previous) } }

/// Ein Befehl ist gescheitert: rot, oben was nicht ging, darunter der Grund.
let failedFeedback (action: string) (reason: string) : FeedbackNote =
    feedbackNote FeedbackError action (Some reason)

/// Was nach einem gescheiterten „Rückgängig“ dasteht; `unclear` wie in `FailureLine.ofFailure`.
let undoFailureLine (unclear: string) (failure: CallFailure) : FailureLine =
    FailureLine.ofFailure "Rückgängig nicht möglich" unclear failure

/// Der Grund, aus dem jede Aktion an einer wartenden Buchung gesperrt ist („doppelt?“, ADR 0093
/// Punkt 6), oder `None`, wenn sie nicht wartet. Erster Zweig jeder Sperre im Kassenbuch. Rein.
let heldLockReason (entry: LedgerEntryView) : string option =
    entry.PossibleDuplicate |> Option.map (fun _ -> possibleDuplicateLockedText)

/// Wirkt der Wisch auf diese Zeile? Nur eine zu prüfende Zeile, die noch zählt
/// nimmt den Prüfvermerk an; auf einer geprüften Zeile bleibt es bei `NoChange`, ohne
/// Aufruf und ohne Toast.
let swipeAppliesTo (entry: LedgerEntryView) : bool =
    entry.NeedsReview && entry.Removal.IsNone && (heldLockReason entry).IsNone

/// Welchen Hinweis trägt die Zeile? Nur ein Befehlsfehler (`ReviewMarkCommandFailed`).
let reviewMarkHintFor (rowState: ReviewMarkRowState option) : FailureLine option =
    match rowState with
    | Some (ReviewMarkCommandFailed line) -> Some (commandHint "Prüfvermerk nicht gesetzt" line)
    | _ -> None

// ============================================
// Kategorie ändern im Detail (ledger-sfab0, ADR 0055)
// ============================================

/// Eine Zeile der Karte "Budget nach dem Wechsel" (Tafel Ablauf 4, 4.3).
type CategoryChangeHintRow = { Label: string; OldText: string option; NewText: string option }

/// Der Zustand der Kategorie einer Zeile, solange ein Aufruf läuft oder der Befehl selbst
/// scheiterte.
type CategoryRowState =
    /// Der Befehl (Ändern oder Rückgängig) ist unterwegs.
    | CategorySending
    /// Der Befehl selbst scheiterte: abgelehnt (unbekannte Buchung oder eine, die nicht mehr zählt) oder abgebrochen.
    | CategoryCommandFailed of FailureLine

/// Welchen Hinweis trägt die Buchung? Nur ein Befehlsfehler. Rein, wie `reviewMarkHintFor`.
let categoryHintFor (rowState: CategoryRowState option) : FailureLine option =
    match rowState with
    | Some (CategoryCommandFailed line) -> Some (commandHint "Kategorie nicht geändert" line)
    | _ -> None

// ============================================
// Bestätigung am Feld im Detail (ledger-p5y9s, Regel R3 Platz 1, ADR 0098)
// ============================================

/// Unter welchem Feld des Details die Bestätigung steht.
type DetailNoteField =
    /// Unter „Kategorie“: Kategorie, Übertrag und eine aufgehobene Aufteilung.
    | AtCategory
    /// Unter den Zeilen der Aufteilung (`Detail.splitCard`).
    | AtSplits
    /// Am Betrag oben im Detail (Sheet „Betrag“, Aufteilung mit neuem Betrag, ADR 0092).
    | AtAmount
    /// Unter dem Memo-Block (ledger-enjex).
    | AtMemo
    /// Unter der Zeile „Payee“ (ledger-enjex).
    | AtPayee
    /// Unter dem Knopf „<Name> fragen“ in der Knopfzeile (ledger-enjex, ledger-p2hd0). Ohne Text leuchtet nur der Knopf.
    | AtAsk
    /// Am Platz des Blocks „<Name> fragt dich“ oben im Detail, nach „Erledigt“ (ledger-p2hd0).
    | AtQuestion

/// Die eine Bestätigung im offenen Detail (Sheet am Handy, Panel am PC): sie steht unter dem Feld, das sich geändert
/// hat, ohne Zeitlimit, bis die nächste Aktion im Detail sie ersetzt oder das Detail schließt. Schließt es mit
/// „Rückgängig“, wandert sie in die Leiste (am PC in den Toast), dafür trägt sie Aktion und Detail der Leiste mit.
type DetailNote = {
    EntryId: Guid
    Field: DetailNoteField
    Tone: FeedbackTone
    /// Der Text unter dem Feld („Geändert“, „Nicht geändert: Grund“), ohne Zeichen.
    Text: string
    /// Die Rücknahme; dieselbe Art wie früher im Toast (`UndoCategory`, `UndoTransfer`, `UndoSplit`).
    Undo: ToastActionKind option
    /// Obere Zeile der Leiste, wenn die Meldung keinen Platz im Detail hat.
    BarAction: string
    /// Untere Zeile der Leiste (Payee oder Grund).
    BarDetail: string option
    /// Leuchtet das Feld noch? Nur nach einer Änderung, nicht bei einem Fehler.
    Flashing: bool
    /// Die Nummer der Bestätigung: das Ende des Leuchtens gilt nur für die eigene.
    Version: int
}

/// So lange leuchtet das Feld (`Feedback.flash`, Keyframes `feedbackFlash`, 0,7 s). Ohne Bewegung steht der Ring
/// so lange (`prefers-reduced-motion` in styles.css).
let detailNoteFlashMs = 700

/// Die zweite Zeile der Leiste nach einer Änderung: der Payee, ohne Payee die Anzeige der Liste.
let private notePayee (payee: string option) : string option =
    Some (payee |> Option.filter (fun p -> not (String.IsNullOrWhiteSpace p)) |> Option.defaultValue "ohne Payee")

let private changeNote entryId field tone text undo barAction barDetail : DetailNote =
    { EntryId = entryId
      Field = field
      Tone = tone
      Text = text
      Undo = undo
      BarAction = barAction
      BarDetail = barDetail
      Flashing = true
      Version = 0 }

/// Ein Fehler am Feld: rot, ohne Leuchten und ohne Rückgängig. `action` ist die obere Zeile der Leiste
/// („Kategorie nicht geändert“), `fieldText` der Anfang unter dem Feld („Nicht geändert“).
let failedDetailNote (entryId: Guid) (field: DetailNoteField) (fieldText: string) (action: string) (reason: string) : DetailNote =
    { changeNote entryId field FeedbackError $"{fieldText}: {reason}" None action (Some reason) with Flashing = false }

/// Ein gescheiterter Befehl am Feld: abgelehnt wie `failedDetailNote`, abgebrochen gelb mit dem ganzen Satz.
let commandFailedNote (entryId: Guid) (field: DetailNoteField) (fieldText: string) (line: FailureLine) : DetailNote =
    if FailureLine.isUnclear line then
        let bar = FailureLine.note line
        { changeNote entryId field line.Tone (FailureLine.sentence line) None bar.Action bar.Detail with Flashing = false }
    else
        failedDetailNote entryId field fieldText line.Title line.Reason

/// Nach einer Änderung: „✓ <ok>“, in der Leiste mit dem Payee.
let private changedNote entryId field (okText: string) (barAction: string) (payee: string option) undo : DetailNote =
    changeNote entryId field FeedbackOk okText undo barAction (notePayee payee)

/// Kategorie geändert (Tabelle der Task, Zeile 2577/2578): „✓ Geändert“ unter „Kategorie“ mit „Rückgängig“; ohne
/// neue Kategorie „✓ Entfernt“. In der Leiste „Kategorie geändert“ bzw. „Kategorie entfernt“ mit dem Payee.
let categoryChangedNote (entryId: Guid) (payee: string option) (removed: bool) (undo: ToastActionKind) : DetailNote =
    if removed then changedNote entryId AtCategory "Entfernt" "Kategorie entfernt" payee (Some undo)
    else changedNote entryId AtCategory "Geändert" "Kategorie geändert" payee (Some undo)

/// Der Satz am Feld nach einem gesetzten Übertrag: „Gegenbuchung angelegt“, oder hat BB ohne YNAB-Ziel eine vorhandene
/// Buchung im Zielkonto verbunden (ledger-g4d0b, `LinkedCounterpartDate`) „Mit Buchung vom <dd.MM.> verbunden“. Rein.
let transferSetNoteText (linkedCounterpartDate: DateTime option) : string =
    match linkedCounterpartDate with
    | Some day -> $"Mit Buchung vom {dayMonthText day} verbunden"
    | None -> "Gegenbuchung angelegt"

/// Übertrag gesetzt (Zeile 2663): „✓ Gegenbuchung angelegt“ (oder „✓ Mit Buchung vom <dd.MM.> verbunden“,
/// `transferSetNoteText`) unter „Kategorie“ mit „Rückgängig“. In der Leiste „Übertrag auf <Konto>“ mit dem Payee.
let transferSetNote
    (entryId: Guid)
    (account: string option)
    (payee: string option)
    (linkedCounterpartDate: DateTime option)
    (undo: ToastActionKind)
    : DetailNote =
    let barAction =
        match account with
        | Some name -> $"Übertrag auf {name}"
        | None -> "Übertrag gesetzt"
    changedNote entryId AtCategory (transferSetNoteText linkedCounterpartDate) barAction payee (Some undo)

/// Aufteilung gespeichert (Zeile 3759/3761): „✓ Aufgeteilt in n Zeilen“ unter den Split-Zeilen, „✓ Aufteilung
/// aufgehoben“ unter „Kategorie“ (dann gibt es keine Split-Zeilen mehr). Immer mit „Rückgängig“ (ledger-p507t).
let splitSavedNote
    (entryId: Guid) (text: string) (unsplit: bool) (payee: string option) (undo: ToastActionKind)
    : DetailNote =
    changedNote entryId (if unsplit then AtCategory else AtSplits) text text payee (Some undo)

/// Betrag geändert: „✓ Geändert“ am Betrag. Aus dem Sheet „Betrag“ mit „Rückgängig“ (`UndoAmount`, ledger-enjex),
/// mit Aufteilung ohne (ADR 0092). In der Leiste „Betrag geändert“ mit dem neuen Betrag.
let amountChangedNote (entryId: Guid) (amountText: string) (undo: ToastActionKind option) : DetailNote =
    changeNote entryId AtAmount FeedbackOk "Geändert" undo "Betrag geändert" (Some amountText)

// ============================================
// Rückfrage an einen Nutzer (ledger-p2hd0)
// ============================================

/// Ein Befehl zur Rückfrage einer Buchung.
type QuestionCommand =
    | AskUser of User
    /// Genau diese Frage zurücknehmen bzw. erledigen: hat inzwischen jemand umgefragt, lehnt der Server ab.
    | WithdrawQuestion of questionId: Guid
    | ResolveQuestion of questionId: Guid

/// Der Zustand der Rückfrage einer Buchung, solange ein Aufruf läuft oder nachdem er scheiterte.
type QuestionRowState =
    | QuestionSending
    | QuestionFailed of CallFailure

let questionNotChangedText = "Frage nicht geändert"
let questionAnswerLostTitle = "Keine Antwort vom Server"
let questionAnswerLostReason = "Ob die Frage gespeichert ist, zeigt der neu gelesene Stand."

/// Was nach einem gescheiterten Befehl zur Rückfrage dasteht: `failedText` mit Grund, ohne Antwort ein eigener Satz.
let questionFailureLine (failedText: string) (failure: CallFailure) : FailureLine =
    match failure with
    | CallRefused reason -> { Tone = FeedbackError; Title = failedText; Reason = reason }
    | CallBroken _ -> { Tone = FeedbackWarning; Title = questionAnswerLostTitle; Reason = questionAnswerLostReason }

/// Welchen Hinweis trägt die Buchung? Nur einen gescheiterten Befehl. Rein, wie `categoryHintFor`.
let questionHintFor (rowState: QuestionRowState option) : FailureLine option =
    match rowState with
    | Some (QuestionFailed failure) -> Some (questionFailureLine questionNotChangedText failure)
    | Some QuestionSending
    | None -> None

/// Wen „fragen“ meint: mit zwei Nutzern den einen anderen, ab drei öffnet der Knopf eine Auswahl.
type AskChoice =
    | AskOne of User
    | AskFromMenu of User list
    /// Die Nutzer sind (noch) nicht geladen, den Grund nennt `nobodyToAskReason`.
    | NobodyToAsk

let askChoiceOf (users: QuestionUsers) : AskChoice =
    match users.Others with
    | [] -> NobodyToAsk
    | [ user ] -> AskOne user
    | several -> AskFromMenu several

let askUserLabel (user: User) : string = $"{user.Name} fragen"

let askLabel (choice: AskChoice) : string =
    match choice with
    | AskOne user -> askUserLabel user
    | AskFromMenu _
    | NobodyToAsk -> "Fragen"

let withdrawQuestionLabel = "Frage zurücknehmen"
let resolveQuestionLabel = "Erledigt"
let questionUsersMissingReason = "Die Nutzer sind noch nicht geladen"
let questionUsersFailedReason = "Die Nutzer konnten nicht geladen werden. Lade BB neu."

/// Warum es niemanden zu fragen gibt: die Nutzer laden noch, oder das Laden scheiterte.
let nobodyToAskReason (users: QuestionUsers) : string =
    match users.Load with
    | UsersFailed -> questionUsersFailedReason
    | UsersPending
    | UsersReady -> questionUsersMissingReason

/// Warum „fragen“ gesperrt ist, oder `None`.
let askBlockedReason (users: QuestionUsers) : string option =
    match askChoiceOf users with
    | NobodyToAsk -> Some (nobodyToAskReason users)
    | AskOne _
    | AskFromMenu _ -> None

/// Was der Knopf in der Knopfzeile tut (Detail, Karte, Taste L).
type QuestionTarget =
    | TargetAsk of AskChoice
    | TargetWithdraw of questionId: Guid

type QuestionAction = {
    Label: string
    Target: QuestionTarget
    /// Der Grund, aus dem die Aktion nicht wirkt.
    DisabledReason: string option
}

/// Der Sperrgrund für die Frage einer Buchung, die nicht mehr zählt (ledger-k2p9w).
let questionRemovedReason (removal: EntryRemovalView) : string =
    removedLockReason removal "die Frage lässt sich nicht ändern"

/// Geht die offene Frage an den Nutzer dieses Geräts?
let asksMe (users: QuestionUsers) (question: OpenQuestionView) : bool = users.Me = Some question.AskedUserId

/// „<Name> fragen“ bzw. „Fragen“, bei einer offenen Frage an jemand anderen „Frage zurücknehmen“. Wer selbst gefragt ist,
/// kann einen anderen fragen, das ersetzt die Frage; „Erledigt“ steht im Block darüber.
let questionActionFor (users: QuestionUsers) (entry: LedgerEntryView) : QuestionAction =
    let label, target =
        match entry.OpenQuestion with
        | Some question when not (asksMe users question) -> withdrawQuestionLabel, TargetWithdraw question.QuestionId
        | _ ->
            let choice = askChoiceOf users
            askLabel choice, TargetAsk choice
    let reason =
        match heldLockReason entry, entry.Removal, target with
        | Some held, _, _ -> Some held
        | None, Some removal, _ -> Some (questionRemovedReason removal)
        | None, None, TargetAsk _ -> askBlockedReason users
        | None, None, TargetWithdraw _ -> None
    { Label = label; Target = target; DisabledReason = reason }

/// Geht der Befehl an dieser Buchung? Dieselben Regeln wie am Server, gegen die Frage, die gerade dasteht.
let questionCommandAllowed (users: QuestionUsers) (entry: LedgerEntryView) (command: QuestionCommand) : bool =
    let countsAndFree = entry.Removal.IsNone && (heldLockReason entry).IsNone
    countsAndFree
    && (match command, entry.OpenQuestion with
        | AskUser user, Some question -> question.AskedUserId <> user.Id && users.Me <> Some user.Id
        | AskUser user, None -> users.Me <> Some user.Id
        | WithdrawQuestion id, Some question -> question.QuestionId = id && not (asksMe users question)
        | ResolveQuestion id, Some question -> question.QuestionId = id && asksMe users question
        | WithdrawQuestion _, None
        | ResolveQuestion _, None -> false)

/// Hat die Buchung schon den Stand, den der Befehl herstellen soll?
let questionReached (entry: LedgerEntryView) (command: QuestionCommand) : bool =
    match command, entry.OpenQuestion with
    | AskUser user, Some question -> question.AskedUserId = user.Id
    | (WithdrawQuestion _ | ResolveQuestion _), None -> true
    | AskUser _, None
    | (WithdrawQuestion _ | ResolveQuestion _), Some _ -> false

/// Warum „Erneut“ nichts mehr tut, wenn an der Buchung weder die alte Frage noch das Ziel steht.
let questionChangedReason = "Die Frage an der Buchung ist inzwischen eine andere."

/// Was hinter dem Namen des Fragenden steht: im Satz (`questionText`) und im Kasten auf der Karte, dort mit hervorgehobenem
/// Namen.
let asksYouText = "fragt dich"

/// Der Satz über der offenen Frage im Detail: „Lena fragt dich“, „Du hast Lena gefragt“, „Max hat Lena gefragt“.
let questionText (users: QuestionUsers) (question: OpenQuestionView) : string =
    if asksMe users question then $"{question.AskedByUserName} {asksYouText}"
    elif users.Me = Some question.AskedByUserId then $"Du hast {question.AskedUserName} gefragt"
    else $"{question.AskedByUserName} hat {question.AskedUserName} gefragt"

/// Die Marke in der Zeile: „an dich“ bzw. „an Lena“.
let questionMarkText (users: QuestionUsers) (question: OpenQuestionView) : string =
    if asksMe users question then "an dich" else $"an {question.AskedUserName}"

/// Die Meldung nach einem Befehl, in Zeile, Toast und Leiste.
let questionDoneText (command: QuestionCommand) : string =
    match command with
    | AskUser user -> $"{user.Name} gefragt"
    | WithdrawQuestion _ -> "Frage zurückgenommen"
    | ResolveQuestion _ -> "Frage erledigt"

/// Die Meldung nach „Rückgängig“.
let questionUndoneText = "Frage zurückgesetzt"

/// Wo im Detail die Bestätigung eines Befehls steht.
let questionNoteField (command: QuestionCommand) : DetailNoteField =
    match command with
    | ResolveQuestion _ -> AtQuestion
    | AskUser _
    | WithdrawQuestion _ -> AtAsk

/// Die Bestätigung im Detail. Nach einer neuen Frage wechselt der Knopf zu „Frage zurücknehmen“ und leuchtet, er ist selbst
/// das Rückgängig, darunter steht nichts. Hat die Frage eine andere ersetzt oder ist sie zu, steht der Satz mit
/// „Rückgängig“ da.
let questionNote (entryId: Guid) (command: QuestionCommand) (undo: QuestionUndo) (payee: string option) : DetailNote =
    let ownUndo =
        match command with
        | AskUser _ -> undo.PreviousQuestionId.IsNone
        | WithdrawQuestion _
        | ResolveQuestion _ -> false
    let text = questionDoneText command
    changeNote
        entryId
        (questionNoteField command)
        FeedbackOk
        (if ownUndo then "" else text)
        (if ownUndo then None else Some (UndoQuestion undo))
        text
        (notePayee payee)

/// Ein gescheiterter Befehl oder ein gescheitertes „Rückgängig“ (`failedText`) im Detail: rot mit Grund, ohne Antwort gelb,
/// denn der Ausgang ist offen.
let questionFailedNote (entryId: Guid) (field: DetailNoteField) (failedText: string) (failure: CallFailure) : DetailNote =
    let line = questionFailureLine failedText failure
    { failedDetailNote entryId field line.Title line.Title line.Reason with Tone = line.Tone }

/// Wo die Auswahl „Fragen“ gerade offen steht (ab drei Nutzern).
type AskMenuPlace =
    | AskMenuInDetail
    | AskMenuOnCard
    | AskMenuInSelection

/// Ein Sammelbefehl zur Rückfrage.
type QuestionBatchCommand =
    | BatchAsk of User
    | BatchWithdraw

// ============================================
// Memo bearbeiten im Detail (ledger-fa1fp, ADR 0062)
// ============================================

/// Der Zustand der Memo-Aktion einer Buchung, solange ein Aufruf läuft oder der Befehl selbst
/// scheiterte.
type MemoRowState =
    /// Der Befehl (Speichern oder Rückgängig) ist unterwegs.
    | MemoSending
    /// Der Befehl selbst scheiterte: abgelehnt (unbekannte Buchung oder eine, die nicht mehr zählt, zu langes Memo) oder
    /// abgebrochen.
    | MemoCommandFailed of FailureLine

/// Das offene Eingabefeld des Memos im Detail: die Buchung und der Text, den Roman gerade tippt.
type MemoEdit = {
    MemoEntryId: Guid
    MemoDraft: string
}

/// Welchen Hinweis trägt die Buchung? Nur ein Befehlsfehler. Rein, wie `categoryHintFor`.
let memoHintFor (rowState: MemoRowState option) : FailureLine option =
    match rowState with
    | Some (MemoCommandFailed line) -> Some (commandHint "Memo nicht geändert" line)
    | _ -> None

/// Das Memo der Buchung als Text im Eingabefeld und in der Zeile: Leerraum zählt als "kein Memo".
let memoTextOf (entry: LedgerEntryView) : string option = memoKey entry.Memo

/// Die Aktion der Memo-Zeile im Detail (Tafeln 5.2 und 7.8): "Memo hinzufügen" ohne Memo,
/// sonst "Bearbeiten". `DisabledReason`: der Grund, aus dem sie nicht wirkt (die Buchung zählt nicht mehr).
type MemoAction = {
    Label: string
    DisabledReason: string option
}

/// Der Sperrgrund für das Memo einer Buchung, die nicht mehr zählt, etwa „Verworfen, das Memo lässt sich nicht ändern“
/// (ledger-k2p9w).
let memoRemovedReason (removal: EntryRemovalView) : string =
    removedLockReason removal "das Memo lässt sich nicht ändern"

let memoActionFor (entry: LedgerEntryView) : MemoAction =
    { Label = (if (memoTextOf entry).IsSome then "Bearbeiten" else "Memo hinzufügen")
      DisabledReason =
        match heldLockReason entry with
        | Some reason -> Some reason
        | None -> entry.Removal |> Option.map memoRemovedReason }

/// Der Entwurf aus der Eingabe des mehrzeiligen Memo-Felds (design-system-x045q): YNAB-Memos sind einzeilig, jeder
/// eingefügte Zeilenumbruch (`\r\n`, `\n`, `\r`) wird zu einem Leerzeichen. Das Feld bricht nur optisch um.
let memoDraftOfInput (input: string) : string =
    input.Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ")

/// Warum das Eingabefeld sich nicht speichern lässt (zu lang), sonst `None`. Dieselbe Regel wie
/// auf dem Server (`Shared.Domain.normalizeMemo`).
let memoDraftProblem (draft: string) : string option =
    match normalizeMemo draft with
    | Error reason -> Some reason
    | Ok _ -> None

/// Ändert der Entwurf das Memo der Buchung? Gleiches Memo (auch mit Leerraum drumherum) ist
/// keine Änderung: Speichern schließt das Feld, ohne den Server zu rufen.
let memoDraftChangesEntry (draft: string) (entry: LedgerEntryView) : bool =
    match normalizeMemo draft with
    | Ok target -> target <> memoTextOf entry
    | Error _ -> false

/// Der Toast nach dem Speichern: gesetzt, geändert oder entfernt.
let memoToastText (previous: string option) (current: string option) : string =
    match previous, current with
    | None, Some _ -> "Memo gesetzt"
    | Some _, None -> "Memo entfernt"
    | _ -> "Memo geändert"

/// Der Toast nach "Rückgängig".
let memoRestoredToastText : string = "Memo zurückgesetzt"

// ============================================
// Buchung auf einem Konto außerhalb des Budgets (ledger-hhgab, ADR 0117)
// ============================================

/// Steht das Konto im Budget? Ein unbekanntes Konto (Kontenliste nicht geladen, Konto fehlt darin) zählt als im
/// Budget: der Server prüft ohnehin und lehnt dort eine Kategorie (`categoryAccountNotBudgetText`, ledger-hhgab) und
/// einen Übertrag über die Budget-Grenze (`transferAccountNotBudgetText`, ledger-zhcmq) ab.
///
/// `accountOnBudget accounts` geht die Kontenliste einmal durch und liefert die Funktion für beliebig viele Konten: über
/// Zeilen (Liste, Auswahl, „Neueste Buchungen“) wird sie einmal vor der Schleife gebildet. Rein.
let accountOnBudget (accounts: RemoteData<LedgerAccountsView>) : Guid -> bool =
    let outside =
        match accounts with
        | Success view -> view.Accounts |> List.filter (fun a -> not a.OnBudget) |> List.map (fun a -> a.Id) |> Set.ofList
        | _ -> Set.empty
    fun accountId -> not (Set.contains accountId outside)

/// Was an der Stelle der Kategorie steht, wenn es keine geben kann: leise in `text-muted` wie „ohne Payee“, nie Gelb.
let outsideBudgetText = "außerhalb des Budgets"

/// Steht an der Stelle der Kategorie „außerhalb des Budgets“? Genau dann, wenn das Konto der Buchung außerhalb steht,
/// auch bei einer alten Kategorie, einer Aufteilung oder einem Übertrag. `isOnBudget` ist `accountOnBudget`. Rein.
let entryOutsideBudget (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : bool =
    not (isOnBudget entry.AccountId)

// ============================================
// Betrag bearbeiten im Detail (ledger-m7mye, ADR 0092)
// ============================================

/// Der Zustand der Betrags-Aktion einer Buchung, solange ein Aufruf läuft oder der Befehl selbst
/// scheiterte.
type AmountRowState =
    | AmountSending
    | AmountCommandFailed of FailureLine

/// Das offene Sheet "Betrag": die Buchung, die Richtung, der Betrag ohne Vorzeichen, wie
/// Roman ihn tippt, und der Feldfehler unter dem Betragsfeld nach einem abgelehnten Speichern
/// (ledger-q42pg). Tippen löscht ihn.
type AmountEdit = {
    AmountEntryId: Guid
    AmountIsOutflow: bool
    AmountDraft: string
    AmountFieldError: string option
}

/// Welchen Hinweis trägt die Buchung? Nur ein Befehlsfehler. Rein, wie `categoryHintFor`.
let amountHintFor (rowState: AmountRowState option) : FailureLine option =
    match rowState with
    | Some (AmountCommandFailed line) -> Some (commandHint "Betrag nicht geändert" line)
    | _ -> None

/// Der Grund am Betrag einer aufgeteilten Buchung auf einem Konto außerhalb des Budgets (ledger-hhgab).
let amountSplitOutsideBudgetText = "Aufgeteilt und außerhalb des Budgets, der Betrag lässt sich nicht ändern"

/// Warum der Betrag kein Knopf ist (ADR 0092 Punkt 3 und 4), oder `None`: der Grund aus dem
/// Lesepfad (gelöscht, abgeglichen, Übertrag, Split mit Übertrags-Zeile), bei
/// einer aufgeteilten Buchung zusätzlich die Sperre ihrer Zeilen
/// (`SplitLockReason`): der Betrag geht dort nur mit einer neuen Aufteilung. Rein, wie `categoryLockFor`.
/// Steht die aufgeteilte Buchung außerhalb des Budgets, gibt es dort keine neue Aufteilung (ledger-hhgab).
let amountLockFor (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string option =
    match entry.AmountLockReason with
    | _ when (heldLockReason entry).IsSome -> heldLockReason entry
    | Some reason -> Some reason
    | None when not (List.isEmpty entry.Splits) && entryOutsideBudget isOnBudget entry -> Some amountSplitOutsideBudgetText
    | None when not (List.isEmpty entry.Splits) -> entry.SplitLockReason
    | None -> None

/// Das Sheet "Betrag" vorbelegt aus der Buchung: Richtung aus dem Vorzeichen, Betrag ohne
/// Vorzeichen und ohne Tausenderpunkt ("42,80").
let amountEditFor (entry: LedgerEntryView) : AmountEdit =
    { AmountEntryId = entry.Id
      AmountIsOutflow = entry.Amount.Amount < 0m
      AmountDraft = formatAmountForInput entry.Amount.Amount
      AmountFieldError = None }

/// Der Feldfehler unter dem Betragsfeld bei leerem Betrag oder 0 (ledger-q42pg).
let amountMissingText = "Betrag fehlt oder ist 0"

/// Die Id des Feldfehlers, auf die das Betragsfeld per `aria-describedby` verweist.
let amountFieldErrorId = "amount-input-error"

/// Das Betragsfeld im Sheet oder Dialog "Betrag".
let amountFieldSelector = "[data-testid='amount-input'] input"

/// Der Hinweis im Sheet bei einer aufgeteilten Buchung (Prototyp).
let amountSplitNote =
    "Die Buchung ist aufgeteilt. Nach dem Speichern passt du die Aufteilung an den neuen Betrag an."

/// Die Zeile unter dem Betragsfeld: der Satz zur Bank-Referenz.
let amountBankReferenceNote = "Bei einer importierten Buchung bleibt die Bank-Referenz erhalten."

/// Die Beschriftung des Betrags-Knopfs im Kopf (Screenreader und Tooltip).
let amountEditLabel = "Betrag bearbeiten"

/// Was "Speichern" im Sheet "Betrag" tut. Rein, damit die Entscheidung ohne Proxy testbar ist.
type AmountSaveStep =
    /// Leer, 0 oder unlesbar: Feldfehler unter dem Feld, das Sheet bleibt offen.
    | AmountSaveRejected
    /// Gleicher Betrag: zurück ins Detail, kein Aufruf.
    | AmountSaveUnchanged
    /// Aufgeteilte Buchung: der Split-Editor öffnet mit dem neuen Betrag (mit Vorzeichen).
    | AmountSaveOpensSplitEditor of Money
    /// Gewöhnliche Buchung: `setEntryAmount` mit dieser Anfrage.
    | AmountSaveSends of AmountChangeRequest

/// Liest den Entwurf (ohne Vorzeichen; ein getipptes Minus zählt nicht) und entscheidet den
/// Schritt nach "Speichern".
let amountSaveStep (edit: AmountEdit) (entry: LedgerEntryView) : AmountSaveStep =
    match parseAmountInput (edit.AmountDraft.Trim().TrimStart('-')) with
    | None -> AmountSaveRejected
    | Some magnitude when magnitude <= 0m -> AmountSaveRejected
    | Some magnitude ->
        let signed = if edit.AmountIsOutflow then -magnitude else magnitude
        if signed = entry.Amount.Amount then AmountSaveUnchanged
        elif not (List.isEmpty entry.Splits) then
            AmountSaveOpensSplitEditor { entry.Amount with Amount = signed }
        else
            AmountSaveSends
                { Amount = Some magnitude
                  Direction = (if edit.AmountIsOutflow then AmountDirectionOutflow else AmountDirectionInflow) }

/// Die Anfrage, die einen Betrag mit Vorzeichen wiederherstellt ("Rückgängig").
let amountRequestOf (amount: decimal) : AmountChangeRequest =
    { Amount = Some (abs amount)
      Direction = (if amount < 0m then AmountDirectionOutflow else AmountDirectionInflow) }

/// Der Toast nach dem Ändern (Prototyp: "Betrag geändert · −45,00 €").
let amountToastText (amount: Money) : string =
    $"Betrag geändert · {Client.DesignSystem.Money.formatAmountText false true amount.Amount amount.Currency}"

/// Der Toast nach "Rückgängig".
let amountRestoredToastText : string = "Betrag zurückgesetzt"

// ============================================
// Payee ändern im Detail (ledger-fxt09)
// ============================================

/// Der Zustand der Payee-Aktion einer Buchung, solange ein Aufruf läuft. Einen Befehlsfehler zeigt
/// das Feld im Detail oder ein Toast, keine Zeile.
type PayeeRowState =
    | PayeeSending

/// Die offene Payee-Auswahl: die Buchung und der Feldfehler unter dem Suchfeld nach einem
/// abgelehnten Payee (leer, zu lang, vom Server abgelehnt) oder einem abgebrochenen Speichern (gelb). Den Suchtext hält
/// die Komponente.
type PayeeEdit = {
    PayeeEntryId: Guid
    PayeeFieldError: Client.DesignSystem.ErrorDisplay.FieldProblem option
}

/// Warum sich der Payee nicht ändern lässt, oder `None` (dieselbe Regel wie der Befehl:
/// zuerst die wartende Buchung, ADR 0093 Punkt 6, dann `Shared.Domain.payeeLockReason`).
let payeeLockFor (entry: LedgerEntryView) : string option =
    match heldLockReason entry with
    | Some reason -> Some reason
    | None -> payeeLockReason entry.Removal entry.IsTransfer

/// Die Beschriftung des Pfeils an der Payee-Zeile (Screenreader und Tooltip).
let payeeEditLabel = "Payee ändern"

/// Der Toast nach dem Ändern (§7.13): "Payee geändert · Rewe".
let payeeToastText (payee: string) : string = $"Payee geändert · {payee}"

/// Der Toast nach "Payee entfernen" (ledger-pkrwd, §7.13).
let payeeRemovedToastText : string = "Payee entfernt"

/// Der Toast nach "Rückgängig".
let payeeRestoredToastText : string = "Payee zurückgesetzt"

// ============================================
// Bestätigung am Feld für Memo, Payee und Rückfrage (ledger-enjex, R3 Platz 1, ADR 0098)
// ============================================

/// Memo gespeichert: unter „Memo“ „✓ Gesetzt“, „✓ Geändert“ oder „✓ Entfernt“ mit „Rückgängig“ (`UndoMemo`).
/// In der Leiste „Memo gesetzt“ usw. mit dem Payee.
let memoChangedNote
    (entryId: Guid) (previous: string option) (current: string option) (payee: string option)
    : DetailNote =
    let okText =
        match previous, current with
        | None, Some _ -> "Gesetzt"
        | Some _, None -> "Entfernt"
        | _ -> "Geändert"
    changedNote entryId AtMemo okText (memoToastText previous current) payee (Some (UndoMemo (entryId, previous)))

/// Payee geändert oder entfernt: unter „Payee“ „✓ Geändert“ bzw. „✓ Entfernt“ mit „Rückgängig“ (`UndoPayee`, auch
/// ohne alten Payee, ledger-pkrwd). In der Leiste „Payee geändert“ mit dem neuen Payee bzw. „Payee entfernt“.
let payeeChangedNote (entryId: Guid) (previous: string option) (current: string option) : DetailNote =
    let okText, barAction = if current.IsSome then "Geändert", "Payee geändert" else "Entfernt", payeeRemovedToastText
    changeNote entryId AtPayee FeedbackOk okText (Some (UndoPayee (entryId, previous))) barAction current

/// Der Pfeil der Payee-Zeile im Detail: dorthin kehrt der Fokus zurück, wenn die Auswahl schließt.
let payeeRowSelector = "[data-testid='detail-payee-arrow']"

/// Was ein Übernehmen in der Payee-Auswahl tut. Rein, damit die Entscheidung ohne Proxy testbar ist.
type PayeeSaveStep =
    /// Leer oder zu lang: Feldfehler unter dem Suchfeld, die Auswahl bleibt offen.
    | PayeeSaveRejected of reason: string
    /// Derselbe Payee (getrimmt, ohne Groß- und Kleinschreibung): zurück ins Detail, kein Aufruf.
    | PayeeSaveUnchanged
    /// `setEntryPayee` mit dem getrimmten Payee, `None` entfernt ihn (ledger-pkrwd).
    | PayeeSaveSends of payee: string option

let payeeSaveStep (target: string option) (entry: LedgerEntryView) : PayeeSaveStep =
    match normalizePayeeTarget target with
    | Error reason -> PayeeSaveRejected reason
    | Ok payee when payeeKey payee = payeeKey entry.Payee -> PayeeSaveUnchanged
    | Ok payee -> PayeeSaveSends payee

/// Wann der Pfeil an der Kategorie wirkt und wann nicht (ADR 0055 Punkt 7).
type CategoryLock =
    | CategoryEditable
    /// Die Buchung zählt nicht mehr, mit dem Grund (ledger-k2p9w).
    | CategoryLockedRemoved of EntryRemovalView
    /// Die Buchung wartet als unsicheres Duplikat (ADR 0093 Punkt 6).
    | CategoryLockedHeld
    /// Split-Buchung: der Pfeil öffnet den Split-Editor (ledger-pafkp).
    | CategoryOpensSplitEditor
    /// Split-Buchung, deren Zeilen sich nicht ändern lassen (abgeglichen): der Pfeil bleibt ohne Wirkung, der Grund steht
    /// im Tooltip.
    | CategoryLockedSplit of reason: string

let categoryLockFor (entry: LedgerEntryView) : CategoryLock =
    if (heldLockReason entry).IsSome then CategoryLockedHeld
    else
        match entry.Removal with
        | Some removal -> CategoryLockedRemoved removal
        | None when not (List.isEmpty entry.Splits) ->
            match entry.SplitLockReason with
            | Some reason -> CategoryLockedSplit reason
            | None -> CategoryOpensSplitEditor
        // Ein Übertrag zwischen Budget-Konten ist änderbar (ledger-qvjvs): ein Konto wechselt das
        // Ziel, eine Kategorie macht ihn wieder zur normalen Buchung.
        | None -> CategoryEditable

/// Der Hinweistext am gesperrten Pfeil; `None`, wenn die Kategorie änderbar ist.
let categoryLockHint (lock: CategoryLock) : string option =
    match lock with
    | CategoryEditable -> None
    | CategoryLockedRemoved removal -> Some (removedLockReason removal "die Kategorie lässt sich nicht ändern")
    | CategoryLockedHeld -> Some possibleDuplicateLockedText
    | CategoryOpensSplitEditor -> None
    | CategoryLockedSplit reason -> Some reason

/// Die Beschriftung des Pfeils an der Kategorie (Tooltip und Screenreader).
let categoryArrowLabel = "Kategorie ändern"

/// Die Karte "Budget nach dem Wechsel" für genau eine Buchung. `Version` unterscheidet die
/// Karten nacheinander, damit ein später eintreffender Ablauf nur seine eigene schließt.
type CategoryChangeCardState = {
    EntryId: Guid
    Lines: CategoryChangeHintRow list
    Version: int
}

/// Wie lange die Karte steht (Millisekunden).
let categoryCardDurationMs = 6000

// ============================================
// Regel aus der Buchung (ledger-hg5m5)
// ============================================

/// Was BB nach einer Kategorie-Änderung zu den Regeln anbietet. Erst fragt der Server nach dem Urteil (`RuleOfferChecking`, zur
/// Buchung, wie sie dabei war). Gibt keine Regel die Kategorie, steht im Detail „Regel für „<Payee>“ anlegen?“
/// (`RuleOfferShown`); weicht nur der Betrag einer Regel ab, im Detail oder auf der Karte „Auf 9,99 € ändern?“
/// (`RuleAmountShown`). Alles gehört zu genau dieser Buchung und Kategorie, und es steht nie beides da.
type RuleOffer =
    | RuleOfferChecking of entryId: Guid * categoryId: YnabCategoryId * subject: RuleSubject
    | RuleOfferShown of entryId: Guid * categoryId: YnabCategoryId
    | RuleAmountShown of EntryRules.RuleAmountOffer

module RuleOffer =
    let entryId (offer: RuleOffer) =
        match offer with
        | RuleOfferChecking (id, _, _) | RuleOfferShown (id, _) -> id
        | RuleAmountShown amount -> amount.EntryId

    let categoryId (offer: RuleOffer) =
        match offer with
        | RuleOfferChecking (_, c, _) | RuleOfferShown (_, c) -> c
        | RuleAmountShown amount -> amount.CategoryId

/// Der Payee einer Buchung für eine Regel, ohne Payee keiner.
let rulePayeeOf (entry: LedgerEntryView) : string option =
    entry.Payee |> Option.map (fun p -> p.Trim()) |> Option.filter (fun p -> p <> "")

/// Die Kategorie einer Buchung für „Dann Kategorie“: nur eine eindeutige, nicht bei Aufteilung oder Übertrag.
let ruleCategoryOf (entry: LedgerEntryView) : YnabCategoryId option =
    if not (List.isEmpty entry.Splits) || entry.IsTransfer then None
    else entry.CategoryId |> Option.map YnabCategoryId

/// Die Zeile zur erwarteten Einnahme im Detail einer Buchung (budgeting-sctz7). `Flashing`: gerade gespeichert.
type ExpectedRow = { Label: string; Flashing: bool }

/// Was die Buchung den Regeln zeigt, mit ihrem getrimmten Payee (`rulePayeeOf`). Auch ohne Payee: eine Regel kann auf das Memo passen.
let entrySubject (entry: LedgerEntryView) : RuleSubject =
    { Payee = rulePayeeOf entry |> Option.defaultValue ""; Memo = entry.Memo |> Option.defaultValue ""; Amount = entry.Amount }

/// Payee und Kategorie, mit denen das Regel-Formular aus dieser Buchung vorbelegt wird. Ohne Payee gibt es keinen
/// Eintrag „Regel anlegen“.
let ruleSeedFor (entry: LedgerEntryView) : (string * YnabCategoryId option) option =
    rulePayeeOf entry |> Option.map (fun payee -> payee, ruleCategoryOf entry)

/// Die Faltung der Suche, dieselbe wie `Core.searchFold` auf dem Server (ADR 0037): `ToLowerInvariant`, das
/// auch Umlaute faltet. Der Server-Baustein liegt in `src/Server` und ist hier nicht erreichbar.
let searchFold (text: string) : string =
    if isNull text then "" else text.ToLowerInvariant()

/// Trifft die freie Suche die Buchung? Dieselbe Regel wie `buildFilterClause` auf dem Server (ledger-d9z3n):
/// Teiltext in Payee, Memo oder Kategoriename, auch im Namen einer Split-Zeile. Ohne Suche passt jede.
let private searchMatches (search: string option) (entry: LedgerEntryView) : bool =
    match search with
    | None -> true
    | Some text ->
        let needle = searchFold text
        let contains (value: string option) =
            value |> Option.exists (fun v -> (searchFold v).Contains needle)
        let splitNames =
            entry.Splits
            |> List.choose (fun s ->
                match s.Target with
                | ToCategory (_, name) -> Some name
                | _ -> None)
        contains entry.Payee
        || contains entry.Memo
        || contains entry.CategoryName
        || splitNames |> List.exists (Some >> contains)

/// Trifft der Betragsfilter die Buchung? Dieselbe Regel wie `amountMatches` auf dem Server (ADR 0095): die
/// Grenzen gelten für die Höhe ohne Vorzeichen, die Richtung trennt Ausgaben (unter 0) und Einnahmen (über 0).
let private amountMatches (filters: Filters) (amount: decimal) : bool =
    let height = abs amount
    let directionMatches =
        match filters.AmountDirection with
        | AllDirections -> true
        | OnlyOutflows -> amount < 0m
        | OnlyInflows -> amount > 0m
    directionMatches
    && (filters.AmountMin |> Option.forall (fun min -> height >= min))
    && (filters.AmountMax |> Option.forall (fun max -> height <= max))

/// Passt die Buchung nach der Änderung noch zu den aktiven Filtern? Suche, Betrag und Richtung und der Chip
/// „An <Name>“ sind Und-Bedingungen. Ohne Kategorie-Filter und ohne Chip "Ohne Kategorie" passt sie bei
/// der Kategorie immer, mit beiden gilt Oder (ADR 0048). "Ohne Kategorie" trifft keinen Übertrag, keinen Split
/// und keine Buchung auf einem Konto außerhalb des Budgets (ledger-k4d2r, wie der Server). `isOnBudget` ist
/// `accountOnBudget`.
let rowMatchesFilters (isOnBudget: Guid -> bool) (filters: Filters) (entry: LedgerEntryView) : bool =
    let hasCategoryFilter = not (Set.isEmpty filters.CategoryIds)
    if filters.QuestionFor.IsSome && (entry.OpenQuestion |> Option.map (fun q -> q.AskedUserId)) <> filters.QuestionFor then
        false
    elif not (searchMatches filters.Search entry) || not (amountMatches filters entry.Amount.Amount) then
        false
    elif not hasCategoryFilter && not filters.WithoutCategory then
        true
    else
        let inCategories =
            hasCategoryFilter
            && (match entry.CategoryId with
                | Some id -> filters.CategoryIds.Contains id
                | None -> false)
        let withoutCategory =
            filters.WithoutCategory
            && not (entryOutsideBudget isOnBudget entry)
            && entry.CategoryId.IsNone
            && not entry.IsTransfer
            && List.isEmpty entry.Splits
        inCategories || withoutCategory

/// Der Toast nach "Rückgängig" eines Übertrags; ohne bekannten Kontonamen nur der Satz.
let transferUndoneToastText (name: string option) : string =
    match name with
    | Some n -> $"Übertrag zurückgesetzt: {n}"
    | None -> "Übertrag zurückgesetzt"

/// Der Toast nach "Rückgängig".
let categoryRestoredToastText (name: string option) : string =
    let label = name |> Option.defaultValue "ohne Kategorie"
    $"Kategorie zurückgesetzt: {label}"

/// Der Vermerk an einer Zeile, die nach einer Änderung nicht mehr zum Filter passt.
let filteredOutNote = "passt nicht mehr zum Filter"

/// Hinweisleiste über der Liste, wenn eine Änderung den Sortierschlüssel verschoben hat.
let orderStaleText = "Reihenfolge oder Treffer haben sich geändert."
let orderStaleActionLabel = "Neu laden"

// ============================================
// Auswahl mit Summe (ledger-r1d2f)
// ============================================

/// Die Auswahl ist eine Menge über den Treffer, keine Liste geladener Ids: `AllExcept`
/// meint den ganzen Treffer außer den genannten Zeilen, auch die noch nicht geladenen.
/// `Picked` kennt nur geladene Zeilen (man kann nur antippen, was man sieht). Abwählen
/// kann man ebenfalls nur geladene Zeilen, deshalb sind auch die Ausnahmen geladen.
type Selection =
    | NoSelection
    | Picked of Set<Guid>
    | AllExcept of Set<Guid>

/// Welche Taste ein Klick auf eine Zeile am PC trägt (ledger-cnaz3, §7.7): Strg oder Cmd nimmt die Zeile in die
/// Auswahl oder heraus, Umschalt wählt den Bereich ab dem Anker. Ein Klick ohne Taste öffnet das Detail.
type RowClickModifier =
    | ToggleRow
    | RangeToRow

/// Die Form des Buchungs-Details (ADR 0053 Punkt 1): ein Seitenpanel rechts neben der
/// Liste, oder ein BottomSheet über ihr (Handy, PC-Kompaktliste, und wo die Restbreite für
/// keine Tabellenstufe neben dem Panel reicht).
type DetailForm =
    | DetailPanel
    | DetailSheet

/// Die Form von „Neue Buchung“ außerhalb des Kassenbuchs (Übersicht, ledger-s1weh): ab 1024 px ein Dialog in
/// der Mitte, darunter das Sheet. Im Kassenbuch gilt `DetailForm` (Panel rechts oder Sheet).
type CaptureShell =
    | CaptureDialog
    | CaptureSheet

/// Wie die Liste bedient wird (ADR 0053 Punkt 6): die Breite wählt nur das Layout, die Gesten
/// folgen dem Eingabegerät. `TableRows` ist die Tabelle (ab `md`), `CompactMouse` die schmale
/// Kompaktliste mit Maus (Kästchen, Markierung, alle Tasten), `CompactTouch` die Kompaktliste
/// mit Finger (langes Drücken, Wisch). Die Ansicht misst und meldet es mit `ListInteractionChanged`.
type ListInteraction =
    | TableRows
    | CompactMouse
    | CompactTouch

// ============================================
// Durchgehen Karte für Karte (ledger-v6s7c, ADR 0086, Styleguide §7.4)
// ============================================

/// Was „Rückgängig“ in der Zeile der letzten Aktion zurücknimmt (ledger-pz5wv): eine Beschreibung, keine Funktion,
/// wie `ToastActionKind`. Der Vorzustand kommt aus der Antwort des Befehls.
type ReviewUndo =
    /// „Passt“: `restoreReviewMark` mit dem Vorzustand, die Karte kommt von rechts zurück.
    | UndoConfirmed of Guid * Shared.Domain.ReviewMarkState
    /// „Später“: kein Aufruf, die Karte kommt von links zurück.
    | UndoSkipped of Guid
    /// „<Name> fragen“, „Erledigt“, „Frage zurücknehmen“: `undoQuestion` mit erwarteter und früherer Frage.
    | UndoQuestionChange of Shared.Domain.QuestionUndo
    /// „Ist doppelt, verwerfen“: `restoreDiscardedDuplicate`.
    | UndoDiscarded of Guid
    /// Payee auf der Karte: der vorige Payee (auch keiner).
    | UndoPayeeChanged of Guid * previous: string option

/// Was „Erneut“ in der Zeile noch einmal schickt: derselbe Befehl für dieselbe Buchung.
type ReviewRetry =
    | RetryConfirm of Guid
    | RetryConfirmNew of Guid
    | RetryDiscard of Guid
    | RetryQuestion of Guid * QuestionCommand
    | RetryPayee of Guid * payee: string option
    | RetryUndo of ReviewUndo
    /// Kategorie auf der Karte (ledger-mf2bg): dieselbe Kategorie noch einmal.
    | RetryCategory of Guid * YnabCategoryId option
    /// Übertrag auf der Karte: dasselbe Konto noch einmal.
    | RetryTransfer of Guid * LedgerAccountId
    /// „Rückgängig“ am Feld der Karte: dieselbe Rücknahme noch einmal (`UndoCategory`, `UndoTransfer`).
    | RetryFieldUndo of ToastActionKind
    /// „Rückgängig“ am Hinweis „Ersetzt die Gegenbuchung vom …“ (ledger-xbgv2): dieselbe Rücknahme noch einmal.
    | RetryRevokeTakeover of Guid
    /// Die Wahl einer Regel, deren Kategorie scheiterte: die ganze Wahl noch einmal, samt Vorrang.
    | RetryRuleChoice of EntryRules.RuleChoice

/// Der Knopf der Zeile.
type ReviewLastAct =
    | LastUndo of ReviewUndo
    | LastRetry of ReviewRetry
    /// „Rückgängig“ einer Bestätigung aus „Details“, die beim Schließen in die Zeile kam (`handOverDetailNote`): dieselbe
    /// Rücknahme wie am Feld (`detailNoteUndoMsg`).
    | LastFieldUndo of ToastActionKind

/// Welche Aktion die Zeile meldet.
type ReviewLastKind =
    | LastConfirmed
    | LastSkipped
    | LastQuestion of QuestionCommand
    | LastDiscarded
    | LastConfirmedNew
    | LastPayeeChanged
    /// Nur als Fehler: „Rückgängig nicht möglich“.
    | LastUndone
    /// Kategorie auf der Karte (ledger-mf2bg): nur als Fehler, die Bestätigung steht am Feld.
    | LastCategoryChanged
    /// Übertrag auf der Karte: nur als Fehler.
    | LastTransferSet
    /// Eine Bestätigung aus „Details“ (Kategorie, Memo, Betrag, Payee, Rückfrage, Aufteilung), die beim Schließen in die Zeile
    /// kam: Aktion und zweiter Teil wie in der Leiste (`detailNoteBar`), immer ein Erfolg (Fehler wandern nicht mit).
    | LastFromDetail of action: string * detail: string
    /// Nur als Fehler: eine Änderung an den Regeln scheiterte, als ihre Karte schon weg war („Vorrang nicht gespeichert“).
    | LastRuleFailed of title: string

/// Wie die Aktion ausging: erledigt, abgelehnt (rot, mit Grund) oder abgebrochen (gelb, der Ausgang ist offen, mit eigenem
/// Satz).
type ReviewLastOutcome =
    | LastDone
    | LastFailed of reason: string
    | LastAnswerLost of title: string * reason: string

/// Die letzte Aktion im Durchgehen (ledger-pz5wv, ADR 0098 Ausnahme Durchgehen): sie steht unter „Passt, weiter“, bis
/// zur nächsten Aktion oder bis man die Seite verlässt. Gleiche Aktionen werden nicht zusammengefasst.
type ReviewLast = {
    EntryId: Guid
    Kind: ReviewLastKind
    /// Der Payee der Buchung (nach „Payee geändert“ der neue), `None` ohne Payee.
    Payee: string option
    Outcome: ReviewLastOutcome
    Act: ReviewLastAct option
}

/// Ein Befehl der Karte, dessen Antwort über einen gemeinsamen Handler kommt (Rückfrage, Payee, Rücknahmen). Nur diese
/// Antworten schreiben die Zeile; dieselbe Antwort aus „Details“ meldet sich dort.
type ReviewAwait =
    | AwaitQuestion of Guid
    | AwaitPayee of Guid * payee: string option
    | AwaitUndo of ReviewUndo

/// Die Bestätigung am Feld „Kategorie“ der Karte (ledger-mf2bg, R3 Punkt 1): „<Name> · <Betrag> verfügbar“,
/// „Kategorie entfernt“, „Gegenbuchung angelegt“ oder „Mit Buchung vom <dd.MM.> verbunden“ (ledger-g4d0b), daneben
/// „Rückgängig“. Sie bleibt, bis die Karte wechselt oder die Kategorie wieder geändert wird.
type ReviewFieldNote = {
    EntryId: Guid
    /// Der Text vor dem Betrag: der Name der Kategorie, „Kategorie entfernt“, „Gegenbuchung angelegt“ oder „Mit Buchung
    /// vom <dd.MM.> verbunden“.
    Text: string
    /// Was die Kategorie danach verfügbar hat, schon formatiert („84,20 €“); `None` ohne bekannten Betrag.
    Available: string option
    /// Die Rücknahme, dieselbe Art wie früher im Toast (`UndoCategory`, `UndoTransfer`).
    Undo: ToastActionKind
    /// Leuchtet das Feld noch (`detailNoteFlashMs`)?
    Flashing: bool
    /// Wann sie kam (Zähler der Sitzung): für Taste Z und das Ende des Leuchtens.
    Stamp: int
}

/// Von welcher Seite eine zurückgeholte Karte hereinkommt (Skizze `enter-back-l`/`enter-back-r`).
type ReviewReturnSide =
    | ReturnFromLeft
    | ReturnFromRight

/// Die Entscheidung auf der Duplikat-Karte, deren Antwort aussteht (ledger-rjzht).
type DuplicateDecision =
    /// „Ist neu“ (`confirmEntryIsNew`).
    | DecisionConfirmNew
    /// „Ist doppelt, verwerfen“ (`discardDuplicateEntry`).
    | DecisionDiscard

/// Welche Schlange die Karte durchgeht (ledger-g6jy5). Karte, Befehle und Zeile der letzten Aktion sind dieselben.
type ReviewKind =
    /// Die zu prüfenden Buchungen, Hauptknopf „Passt, weiter“ (Prüfvermerk).
    | ReviewWalk
    /// Die offenen Fragen an den Nutzer dieses Geräts, Hauptknopf „Erledigt, weiter“ (die Frage, kein Prüfvermerk).
    | QuestionWalk

/// Das laufende Durchgehen. Die gezeigte Karte ist die Buchung in `DetailFor`: so laufen Kategorie,
/// Übertrag, Payee, Memo und Rückfrage über dieselben Befehle wie im Detail.
type ReviewSession = {
    Kind: ReviewKind
    /// Die Schlange beim Öffnen, in fester Folge: „i von n“ springt nicht, auch wenn Buchungen
    /// inzwischen geprüft sind.
    Queue: RemoteData<Guid list>
    /// Der Stand jeder Buchung der Schlange, wie er beim Laden oder zuletzt gelesen wurde.
    Snapshots: Map<Guid, LedgerEntryView>
    /// Die Fragen, die bei „Fragen an dich“ schon als Karte dastanden (`addNewQuestions`).
    SeenQuestions: Set<Guid>
    /// Die Stelle der gezeigten Karte, 0-basiert; die Länge der Schlange heißt Endansicht.
    Index: int
    /// „Passt, weiter“ bzw. „Erledigt, weiter“ läuft für diese Buchung.
    Confirming: Guid option
    /// „Ist neu“ oder „Ist doppelt, verwerfen“ läuft für diese Buchung, mit der Entscheidung: nur deren Knopf
    /// zeigt den Spinner (`duplicateButtons`).
    Deciding: (Guid * DuplicateDecision) option
    /// Die Vorschläge zum Payee der Karte, ohne die aktuelle Kategorie.
    Suggestions: YnabCategoryId list
    /// Das Buchungs-Detail („Details“) steht über der Karte.
    DetailShown: bool
    /// Der Split-Editor dieser Buchung kam über „Aufteilen“ auf der Karte, bei geschlossenem Detail (ledger-k7e3s): jeder
    /// Ausgang des Editors schließt das Detail mit. Endet beim Kartenwechsel und wenn Detail oder Editor schließen.
    SplitFromCard: Guid option
    /// Die aufgelösten Treffer der Duplikat-Karten: die Buchung im Kassenbuch je `MatchEntryId`.
    Matches: Map<Guid, LedgerEntryView>
    /// Die Zeile der letzten Aktion unter „Passt, weiter“; ohne steht der Wisch-Hinweis.
    Last: ReviewLast option
    /// Befehle der Karte, deren Antwort die Zeile schreibt (`ReviewAwait`).
    Awaiting: Set<ReviewAwait>
    /// Die gezeigte Karte kam per „Rückgängig“ zurück, von dieser Seite (nur für die Einblendung).
    ReturnFrom: ReviewReturnSide option
    /// Die Bestätigung am Feld „Kategorie“ der gezeigten Karte (ledger-mf2bg); beim Kartenwechsel leer.
    FieldNote: ReviewFieldNote option
    /// Zähler der Sitzung: jede Zeile der letzten Aktion und jede Bestätigung am Feld bekommt die nächste Nummer.
    Clock: int
    /// Die Nummer der jetzigen Zeile der letzten Aktion (`Last`).
    LastStamp: int
    /// Buchungen der Schlange, auf die Regeln mit verschiedenen Kategorien passen (ADR 0128 Punkt 8), geladen mit der Schlange.
    Conflicts: Map<Guid, EntryRules.QueuedConflict>
    /// Der Vorrang aus Wahlen seit dem Laden der Schlange: auf späteren Karten steht der Gewinner zuerst.
    KnownPrecedences: RulePrecedence list
    /// Der Konflikt der gezeigten Karte, in der Reihenfolge, in der sie aufging.
    CardConflict: EntryRules.CardConflict option
}

/// Ein frisches Durchgehen: die Schlange lädt.
let reviewStarting : ReviewSession =
    { Kind = ReviewWalk
      Queue = Loading
      Snapshots = Map.empty
      SeenQuestions = Set.empty
      Index = 0
      Confirming = None
      Deciding = None
      Suggestions = []
      DetailShown = false
      SplitFromCard = None
      Matches = Map.empty
      Last = None
      Awaiting = Set.empty
      ReturnFrom = None
      FieldNote = None
      Clock = 0
      LastStamp = 0
      Conflicts = Map.empty
      KnownPrecedences = []
      CardConflict = None }

/// Die Seite, auf der die Karte nach „Rückgängig“ wieder hereinkommt: „Passt“ ging nach rechts, alles andere nach links.
let reviewReturnSideOf (undo: ReviewUndo) : ReviewReturnSide =
    match undo with
    | UndoConfirmed _ -> ReturnFromRight
    | UndoSkipped _ | UndoQuestionChange _ | UndoDiscarded _ | UndoPayeeChanged _ -> ReturnFromLeft

/// Das Rückgängig, das die Zeile anbietet (für Taste Z), sonst `None`.
let reviewUndoOffered (review: ReviewSession) : ReviewUndo option =
    match review.Last with
    | Some { Act = Some (LastUndo undo) } -> Some undo
    | _ -> None

/// Was Taste Z zurücknimmt (ledger-mf2bg): die Kategorie am Feld oder die Zeile unter „Passt, weiter“.
type ReviewUndoTarget =
    | UndoAtField of ToastActionKind
    | UndoAtLine of ReviewUndo

/// Die jüngste Aktion mit Rückgängig: die Bestätigung am Feld, wenn sie jünger ist als die Zeile unter dem Knopf (oder
/// die Zeile kein Rückgängig anbietet), sonst die Zeile. Ohne beides `None`. Rein.
let reviewUndoTarget (review: ReviewSession) : ReviewUndoTarget option =
    match review.FieldNote, reviewUndoOffered review with
    | Some note, Some undo -> if note.Stamp > review.LastStamp then Some (UndoAtField note.Undo) else Some (UndoAtLine undo)
    | Some note, None -> Some (UndoAtField note.Undo)
    | None, Some undo -> Some (UndoAtLine undo)
    | None, None -> None

/// Was die Zeile der letzten Aktion zeigt: Ton, Aktion (nie gekürzt), zweiter Teil (Payee oder Grund, gekürzt mit „…“)
/// und die Beschriftung des Knopfs.
type ReviewLastLine = {
    Tone: FeedbackTone
    Action: string
    Detail: string
    Button: string option
}

/// Die Zeile der letzten Aktion (ledger-pz5wv, Tabelle in Abschnitt 1): „✓ Passt · Payee · Rückgängig“, rot
/// „! Nicht geprüft · Grund · Erneut“. Ohne Payee „ohne Payee“. Rein.
let reviewLastLine (last: ReviewLast) : ReviewLastLine =
    let doneText =
        match last.Kind with
        | LastConfirmed -> "Passt"
        | LastSkipped -> "Später"
        | LastQuestion command -> questionDoneText command
        | LastDiscarded -> "Verworfen"
        | LastConfirmedNew -> "Als neu übernommen"
        | LastPayeeChanged -> "Payee geändert"
        | LastUndone -> "Rückgängig"
        | LastCategoryChanged -> "Kategorie geändert"
        | LastTransferSet -> "Übertrag gesetzt"
        | LastFromDetail (action, _) -> action
        | LastRuleFailed title -> title
    let failedText =
        match last.Kind with
        | LastConfirmed -> "Nicht geprüft"
        | LastSkipped -> "Nicht übersprungen"
        | LastQuestion _ -> questionNotChangedText
        | LastDiscarded -> "Nicht verworfen"
        | LastConfirmedNew -> "Nicht übernommen"
        | LastPayeeChanged -> "Payee nicht geändert"
        | LastUndone -> "Rückgängig nicht möglich"
        | LastCategoryChanged -> "Kategorie nicht geändert"
        | LastTransferSet -> "Übertrag nicht gesetzt"
        | LastFromDetail (action, _) -> action
        | LastRuleFailed title -> title
    let button =
        match last.Act with
        | Some (LastUndo _) | Some (LastFieldUndo _) -> Some "Rückgängig"
        | Some (LastRetry _) -> Some "Erneut"
        | None -> None
    match last.Kind, last.Outcome with
    | LastFromDetail (action, detail), _ -> { Tone = FeedbackOk; Action = action; Detail = detail; Button = button }
    | _, LastDone ->
        { Tone = FeedbackOk; Action = doneText; Detail = last.Payee |> Option.defaultValue "ohne Payee"; Button = button }
    | _, LastFailed reason ->
        { Tone = FeedbackError; Action = failedText; Detail = reason; Button = button }
    | _, LastAnswerLost (title, reason) ->
        { Tone = FeedbackWarning; Action = title; Detail = reason; Button = button }

/// Die Zeile der letzten Aktion in der Endansicht „Alles geprüft“: ohne Knopf, weil dort nichts mehr zurückgenommen
/// oder wiederholt wird (Roman am 20.11.), und nur, wenn ihr Ton nicht grün ist, damit ein Fehler nicht verloren geht.
/// Grün oder ohne letzte Aktion `None`. Rein.
let reviewEndLine (review: ReviewSession) : ReviewLastLine option =
    review.Last
    |> Option.map reviewLastLine
    |> Option.filter (fun line -> line.Tone <> FeedbackOk)
    |> Option.map (fun line -> { line with Button = None })

/// Die Art der Karte: die normale oder die Duplikat-Karte einer wartenden Buchung (ADR 0093).
type ReviewCardKind =
    | NormalCard
    | DuplicateCard

let reviewCardKindOf (entry: LedgerEntryView) : ReviewCardKind =
    if entry.PossibleDuplicate.IsSome then DuplicateCard else NormalCard

/// Der Zustand eines Knopfs der Duplikat-Karte.
type DuplicateButtonState =
    | DuplicateButtonFree
    /// Die eigene Entscheidung läuft: `IsBusy`, der Fokus bleibt.
    | DuplicateButtonBusy
    /// Die andere Entscheidung läuft: `IsDisabled` (fremde Sperre, Styleguide §5).
    | DuplicateButtonLocked

/// Die Knöpfe „Ist neu“ und „Ist doppelt, verwerfen“ der Duplikat-Karte.
type DuplicateButtons = { ConfirmNew: DuplicateButtonState; Discard: DuplicateButtonState }

/// Die Knöpfe der Duplikat-Karte für die Buchung `entryId`: den Spinner trägt der Knopf der laufenden Entscheidung, der
/// andere ist gesperrt; läuft für diese Buchung keine, sind beide frei (ledger-rjzht). Rein.
let duplicateButtons (review: ReviewSession) (entryId: Guid) : DuplicateButtons =
    match review.Deciding with
    | Some (id, DecisionConfirmNew) when id = entryId -> { ConfirmNew = DuplicateButtonBusy; Discard = DuplicateButtonLocked }
    | Some (id, DecisionDiscard) when id = entryId -> { ConfirmNew = DuplicateButtonLocked; Discard = DuplicateButtonBusy }
    | _ -> { ConfirmNew = DuplicateButtonFree; Discard = DuplicateButtonFree }

/// Der Grund, aus dem Aufteilen gesperrt ist, im Detail wie auf der Karte: eine wartende Buchung nennt die Sperre
/// „doppelt?“, eine Buchung, die nicht mehr zählt, das Wort ihres Grunds, sonst kommt der Grund aus dem Lesepfad
/// (`SplitLockReason`). `None`: Aufteilen wirkt. Rein.
let splitLockReason (entry: LedgerEntryView) : string option =
    if (heldLockReason entry).IsSome then heldLockReason entry
    else
        match entry.Removal with
        | Some removal -> Some (removedLockReason removal "die Buchung lässt sich nicht aufteilen")
        | None -> entry.SplitLockReason

/// Der Textlink „Aufteilen“ unter dem Feld „Kategorie“ der Karte (ledger-cyd1t).
type ReviewSplitLink =
    /// Auf der Duplikat-Karte und auf einem Konto außerhalb des Budgets gibt es keinen Link.
    | SplitLinkHidden
    | SplitLinkFree
    /// Gedämpft und ohne Wirkung, der Grund steht darunter und als `title`.
    | SplitLinkLocked of reason: string

/// Wie der Link „Aufteilen“ auf der Karte dieser Buchung steht: versteckt auf der Duplikat-Karte und auf einem Konto
/// außerhalb des Budgets (ledger-hhgab), sonst frei oder gesperrt mit genau dem Grund aus dem Detail
/// (`splitLockReason`). Rein.
let reviewSplitLink (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : ReviewSplitLink =
    if reviewCardKindOf entry = DuplicateCard || entryOutsideBudget isOnBudget entry then SplitLinkHidden
    else
        match splitLockReason entry with
        | Some reason -> SplitLinkLocked reason
        | None -> SplitLinkFree

/// Der Satz am Zustand, wenn der Abruf mit der Buchung die Gegenbuchung eines Übertrags ersetzt hat und Rückgängig frei
/// ist (ledger-xbgv2, Wortlaut vom Owner): „Ersetzt die Gegenbuchung vom 09.12.“. Daneben steht „Rückgängig“
/// (`Feedback.stateNote`), auf der Karte unter der Bestätigung am Feld „Kategorie“, im Detail als Zeile unter der
/// Kategorie. Rein.
let counterpartTakeoverHint (entry: LedgerEntryView) : string option =
    entry.ReplacedCounterpartDate
    |> Option.map (fun day -> $"Ersetzt die Gegenbuchung vom {dayMonthText day}")

/// Die Aktion der Rückmeldung nach „Rückgängig“ am Hinweis (ledger-xbgv2): im offenen Detail am Feld „Kategorie“, ohne
/// Detail in der Leiste (am PC der Toast).
let counterpartTakeoverRevokedAction = "Gegenbuchung zurückgeholt"

/// Die zweite Zeile dieser Meldung in der Leiste.
let counterpartTakeoverRevokedDetail = "Buchung wartet als „doppelt?“"

/// Die Meldung nach „Rückgängig“ am Hinweis ohne offenes Detail und außerhalb des Durchgehens (ledger-xbgv2).
let counterpartTakeoverRevokedFeedback : FeedbackNote =
    feedbackNote FeedbackOk counterpartTakeoverRevokedAction (Some counterpartTakeoverRevokedDetail)

/// Die Bestätigung am Feld „Kategorie“ im offenen Detail nach „Rückgängig“ am Hinweis (ledger-xbgv2): ohne eigenes
/// Rückgängig, das Feld leuchtet kurz.
let counterpartTakeoverRevokedNote (entryId: Guid) : DetailNote =
    { EntryId = entryId
      Field = AtCategory
      Tone = FeedbackOk
      Text = counterpartTakeoverRevokedAction
      Undo = None
      BarAction = counterpartTakeoverRevokedAction
      BarDetail = Some counterpartTakeoverRevokedDetail
      Flashing = true
      Version = 0 }

/// Hat die Buchung ein Ziel, ist „Passt“ frei: eine Kategorie, ein Übertrag oder eine Aufteilung
/// (Sinn von „Ohne Kategorie“, ADR 0048). Auf einem Konto außerhalb des Budgets fehlt nichts, „Passt“ ist dort immer
/// frei (ledger-hhgab). Ohne Ziel steht „Erst Kategorie wählen“.
let reviewHasTarget (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : bool =
    entryOutsideBudget isOnBudget entry || entry.CategoryId.IsSome || entry.CategoryName.IsSome || entry.IsTransfer || not (List.isEmpty entry.Splits)

/// Geht die Frage dieser Buchung noch an den Nutzer des Geräts, und zählt die Buchung (nicht gelöscht, nicht wartend)?
/// Danach richtet sich die Schlange „Fragen an dich“ (ledger-g6jy5). Rein.
let entryAsksMe (users: QuestionUsers) (entry: LedgerEntryView) : bool =
    entry.Removal.IsNone && entry.PossibleDuplicate.IsNone && (entry.OpenQuestion |> Option.exists (asksMe users))

/// Muss die Karte beim Erreichen übersprungen werden? Unbekannt, gelöscht oder in dieser Schlange inzwischen erledigt:
/// beim Durchgehen geprüft, bei „Fragen an dich“ ohne offene Frage an den Nutzer.
let reviewSkipsEntry (kind: ReviewKind) (users: QuestionUsers) (entry: LedgerEntryView option) : bool =
    match kind, entry with
    | _, None -> true
    | ReviewWalk, Some e -> not e.NeedsReview || e.Removal.IsSome
    | QuestionWalk, Some e -> not (entryAsksMe users e)

/// Warum „fragen“ auf der Karte „Fragen an dich“ gesperrt ist, wenn sie keine Frage an den Nutzer mehr trägt: sie ist
/// erledigt oder ging an einen anderen. `None`, solange ein Befehl zur Frage läuft (`busy`). Rein.
let questionGoneReason (users: QuestionUsers) (busy: bool) (entry: LedgerEntryView) : string option =
    match entry.OpenQuestion with
    | _ when busy -> None
    | Some question when asksMe users question -> None
    | Some question -> Some $"Frage geht an {question.AskedUserName}"
    | None -> Some "Frage ist erledigt"

/// „<Fragender> fragen“ auf der Karte „Fragen an dich“: die Frage geht an den zurück, der sie gestellt hat, auch bei
/// mehr als zwei Nutzern ohne Auswahl. Rein.
let askBackCommand (question: OpenQuestionView) : QuestionCommand =
    AskUser { Id = question.AskedByUserId; Name = question.AskedByUserName }

/// Die Beschriftung dazu: „Roman fragen“.
let askBackLabel (question: OpenQuestionView) : string =
    askUserLabel { Id = question.AskedByUserId; Name = question.AskedByUserName }

/// Ab wie viel Pixeln Wischen eine Entscheidung ist (Prototyp `touchend`).
let reviewSwipeThresholdPx = 90.0

type ReviewSwipe =
    | SwipeConfirm
    | SwipeSkip
    | SwipeNothing

/// Die Entscheidung am Ende eines Wischs auf der Karte: mehr als 90 px nach rechts „Passt“, mehr als
/// 90 px nach links „Später“, dazwischen nichts. Nur ein waagrechter Wisch zählt (`abs dx > abs dy`):
/// eine schräge Scrollbewegung mit 90 px seitlich setzt keinen Prüfvermerk. Rein.
let reviewSwipeOf (dx: float) (dy: float) : ReviewSwipe =
    if abs dx <= abs dy then SwipeNothing
    elif dx > reviewSwipeThresholdPx then SwipeConfirm
    elif dx < -reviewSwipeThresholdPx then SwipeSkip
    else SwipeNothing

/// Bis wohin die Karte ohne Ziel nach rechts dem Finger 1:1 folgt; danach geht sie zäh mit (Skizze ledger-vf5h6 `eff`).
let reviewSwipeStiffFromPx = 72.0

/// Wie weit die Karte beim Wischen steht, aus dem Weg des Fingers: 1:1, ohne Ziel nach rechts ab 72 px zäh
/// (72 + Rest × 0,12), damit sie nie bis zur Grenze kommt. Rein.
let reviewSwipeOffset (hasTarget: bool) (dx: float) : float =
    if hasTarget || dx <= reviewSwipeStiffFromPx then dx
    else reviewSwipeStiffFromPx + (dx - reviewSwipeStiffFromPx) * 0.12

/// Ist die Fläche unter der Karte eingerastet? Genau dann, wenn `reviewSwipeOf` beim Loslassen eine Entscheidung
/// träfe, nach rechts nur mit Ziel (ohne Ziel rastet nichts ein). Rein.
let reviewSwipeArmed (hasTarget: bool) (dx: float) (dy: float) : bool =
    match reviewSwipeOf dx dy with
    | SwipeConfirm -> hasTarget
    | SwipeSkip -> true
    | SwipeNothing -> false

/// Was die Fläche unter der Karte bei diesem Weg zeigt: rechts mit Ziel Haken über „Passt“, rechts ohne Ziel nur
/// das gelbe „!“, links Uhr über „Später“; eingerastet nach `reviewSwipeArmed`. Ohne Weg nichts. Rein.
let reviewSwipeSurface (hasTarget: bool) (dx: float) (dy: float) : Client.DesignSystem.ReviewCard.SwipeSurface =
    let armed = reviewSwipeArmed hasTarget dx dy
    if dx > 0.0 then
        if hasTarget then Client.DesignSystem.ReviewCard.SurfaceConfirm armed
        else Client.DesignSystem.ReviewCard.SurfaceNoTarget
    elif dx < 0.0 then Client.DesignSystem.ReviewCard.SurfaceSkip armed
    else Client.DesignSystem.ReviewCard.SurfaceRest

/// Was eine Taste im Durchgehen auslöst (PC, Styleguide §7.8 Punkt 6).
type ReviewKeyAction =
    | KeyConfirm
    | KeySkip
    | KeyOpenCategory
    /// A: öffnet das Detail mit offenem Split-Editor, wie der Link „Aufteilen“ (ledger-cyd1t).
    | KeyOpenSplit
    | KeyAsk
    | KeyLeave
    /// Z: nimmt die letzte Aktion der Zeile zurück (ledger-pz5wv).
    | KeyUndo

/// Die Tastenbelegung des Durchgehens: Enter passt (nur mit Ziel, nicht auf der Duplikat-Karte),
/// S später, K öffnet die Kategorieauswahl, A öffnet das Detail mit dem Split-Editor (ledger-cyd1t) und L fragt
/// (ab drei Nutzern mit Auswahl) bzw. nimmt die Frage zurück (alle drei nicht auf der Duplikat-Karte), Esc führt zurück, Z nimmt die letzte Aktion zurück, wenn die Zeile ein
/// Rückgängig anbietet (`undoOffered`). Ohne Karte (Endansicht) nur Esc: dort gibt es kein Rückgängig mehr
/// (Romans Prüfung am 20.11.). Rein.
let reviewKeyAction (card: (ReviewCardKind * bool) option) (undoOffered: bool) (key: string) : ReviewKeyAction option =
    match key, card with
    | "Escape", _ -> Some KeyLeave
    | _, None -> None
    | ("z" | "Z"), _ -> if undoOffered then Some KeyUndo else None
    | "Enter", Some (NormalCard, true) -> Some KeyConfirm
    | ("s" | "S"), Some _ -> Some KeySkip
    | ("k" | "K"), Some (NormalCard, _) -> Some KeyOpenCategory
    | ("a" | "A"), Some (NormalCard, _) -> Some KeyOpenSplit
    | ("l" | "L"), Some (NormalCard, _) -> Some KeyAsk
    | _ -> None

/// Die Bestätigung am Feld nach einer Kategorie auf der Karte (ledger-mf2bg): Name und was die Kategorie danach
/// verfügbar hat („Bahn“, „84,20 €“), ohne bekannten Betrag nur der Name, ohne Kategorie „Kategorie entfernt“. Rein.
let reviewCategoryNoteText (name: string option) (available: Money option) : string * string option =
    match name, available with
    | Some n, Some a -> n, Some (Client.DesignSystem.Money.formatAmountText false true a.Amount a.Currency)
    | Some n, None -> n, None
    | None, _ -> "Kategorie entfernt", None

/// Der Toast nach dem Memo auf der Karte.
let reviewMemoToastText (current: string option) : string =
    match current with
    | Some _ -> "Memo gespeichert"
    | None -> "Memo entfernt"

/// Der Toast nach „Ist neu“ außerhalb des Durchgehens (banking-import-m7b3z).
let reviewConfirmedNewText = "Als neu übernommen"
/// Der Toast nach „Verwerfen“ außerhalb des Durchgehens.
let reviewDiscardedInBbText = "Verworfen"
let reviewRestoredText = "Steht wieder zur Entscheidung"

/// Die Endansicht von „Fragen an dich“ (ledger-g6jy5): Titel, Zeile darunter und ob alles beantwortet ist (grün). Mit
/// „Später“ gelassene Fragen nennt sie, sonst sähe es aus, als wäre nichts mehr offen. Ohne Frage und ohne die Liste der
/// Nutzer bleibt offen, ob BB den Richtigen gefragt hat: dann steht der Grund da, ohne Grün. Rein.
let questionEndText (load: UsersLoad) (count: int) (stillOpen: int) : string * string * bool =
    let walked = if count = 1 then "1 Frage durchgegangen." else $"{count} Fragen durchgegangen."
    if stillOpen > 0 then
        (if stillOpen = 1 then "Noch 1 Frage offen" else $"Noch {stillOpen} Fragen offen"), $"{walked} Offene stehen weiter in „Zu tun“.", false
    elif count = 0 && load = UsersFailed then "Keine Frage gefunden", questionUsersFailedReason, false
    elif count = 0 then "Keine Frage offen", "Neue Fragen an dich erscheinen in „Zu tun“.", true
    else "Keine Frage mehr offen", walked, true

/// Die Zeile der Endansicht: wie viele Buchungen die Schlange hatte (Einzahl „1 Buchung“).
let reviewDoneText (count: int) : string =
    let tail = "Neue erscheinen nach dem nächsten Import."
    if count = 0 then tail
    elif count = 1 then $"1 Buchung durchgegangen. {tail}"
    else $"{count} Buchungen durchgegangen. {tail}"

/// „i von n“ im Kopf; in der Endansicht steht nichts.
let reviewProgressText (index: int) (count: int) : string option =
    if index < count then Some $"{index + 1} von {count}" else None

/// Die Füllung des Fortschrittsbalkens in Prozent: (i−1)/n, voll in der Endansicht.
let reviewProgressPercent (index: int) (count: int) : float =
    if count <= 0 || index >= count then 100.0 else float index / float count * 100.0

/// Der laufende Sammellauf der Auswahl (ledger-sjbvc), je Sammelaktion ein Fall. Ihr Rückgängig
/// läuft im Fall der Aktion. Es läuft höchstens einer: alle Sammelaktionen und ihr Rückgängig
/// sind gesperrt, solange einer läuft.
type BatchRun =
    | ReviewMarkBatchRun
    | CategoryBatchRun
    | QuestionBatchRun

/// Was an der Liste gerade lädt: „Weitere laden“ oder das Nachladen im Hintergrund (ledger-ct3cx). Beides
/// läuft nie zugleich, ein Zustand statt zweier Felder kennt nur die gültigen Kombinationen (ledger-pz028).
type ListActivity =
    /// Nichts läuft und nichts wartet.
    | ListIdle
    /// „Weitere laden“ läuft: die bisherige Liste bleibt stehen, nur ein Skeleton steht am Ende (AC5).
    | LoadingMorePage
    /// Das Nachladen kam, während „Weitere laden“ lief: es wartet auf dessen Antwort und holt danach
    /// den ganzen Ausschnitt samt der neuen Seite.
    | LoadingMoreThenRefresh
    /// Das Nachladen im Hintergrund läuft. `basis` sind die Zeilen beim Start: ändert ein Einzelbefehl (Kategorie,
    /// Prüfvermerk, Memo, Rückfrage, Betrag, Payee, Split, Übertrag) bis zur Antwort eine Zeile, ist die
    /// Antwort älter als die Liste und wird verworfen. Solange ruht „Weitere laden“: eine angehängte
    /// Seite aus dem alten Ausschnitt passte nicht zur neuen Liste.
    | Refreshing of basis: LedgerEntryView list

/// Der Abruf der Kategorien (ledger-pfhdq, Vorbild `ListActivity`).
type CategoriesFetch =
    /// Kein Abruf läuft.
    | CategoriesIdle
    /// Ein Abruf läuft, gestartet mit dieser `CategoriesGeneration`. Ein neuer Start ersetzt ihn.
    | CategoriesFetching of generation: int

/// Wie weit die Zeile am Platz einer gelöschten Buchung ist (ledger-k68sd, Regel R3). `DeletedRowShown`: gelöscht,
/// mit „Rückgängig“. `DeletedRowRestoring`: das Wiederherstellen läuft. `DeletedRowRestoreFailed`: abgelehnt (rot) oder
/// unklar (gelb), „Rückgängig“ bleibt zum erneuten Versuch.
type DeletedRowPhase =
    | DeletedRowShown
    | DeletedRowRestoring
    | DeletedRowRestoreFailed of FailureLine

/// Die Zeile am Platz einer in BB gelöschten Buchung, bis zur nächsten Aktion (ledger-k68sd). `Entry` ist der Stand
/// vor dem Löschen; die Zeile steht vor `Before` (der Buchung, die in der Liste danach kam) oder, fehlt sie, an
/// `Index`. So bleibt der Platz, auch wenn das Nachladen die Buchung aus der Liste nimmt.
type DeletedEntryRow = {
    Entry: LedgerEntryView
    Index: int
    Before: Guid option
    Phase: DeletedRowPhase
}

/// Wo „Papier einordnen“ im Dialog steht: noch nicht geschickt, unterwegs (mit der Nummer der Anfrage aus
/// `ClassifyRequests` und der Wahl, deren Knopf den Lauf zeigt) oder vom Server abgelehnt (mit allen Meldungen).
type ClassifySend =
    | ClassifyIdle
    | ClassifySending of request: int * SecurityClassificationChoice
    | ClassifyRejected of string list

/// Der Dialog „Neues Papier im Depot“ (ledger-qj7tk, „Papier einordnen“ aus ledger-zjh7n): das Depot und die ISIN der
/// Position mit Marke „neu“, der Name des neuen Kontos (vorbelegt mit dem Namen des Papiers) und der Stand von
/// „Papier einordnen“.
type ClassifyDraft = {
    DepotId: Guid
    Isin: string
    AccountName: string
    Send: ClassifySend
}

/// Das Detail, auf das die Frage „Angefangene Buchung verwerfen?“ wartet (ledger-p2pgd).
type CaptureQuestion =
    /// Klick oder Enter auf eine Zeile der Liste.
    | DetailFromList of LedgerEntryView
    /// Sprung über `#/ledger/entry/<id>`. `PendingRouteEntry` hält die Route, solange die Frage offen ist.
    | DetailFromRoute of LedgerEntryView

/// Die gelbe Meldung zu einem unklaren Stand (ledger-y73w7).
type UnclearFeedback = {
    /// Die Buchung, `None` nach einer Sammelaktion (`BatchUnclearSince`, ledger-v8ejy).
    EntryId: Guid option
    Note: FeedbackNote
    /// Was nach dem Neulesen an ihrer Stelle steht, `None`: nichts.
    Instead: FeedbackNote option
}

type Model = {
    /// Die Konten samt Vorauswahl des Servers.
    Accounts: RemoteData<LedgerAccountsView>

    /// Zählt die Starts von `LoadAccounts` und `RefreshAccounts`, gemeinsam (ledger-dgf6p). `AccountsLoaded` und
    /// `AccountsRefreshed` tragen die Nummer ihres Starts; eine Antwort auf einen älteren Start fällt weg, Erfolg wie
    /// Fehler. Sonst setzte ein spät scheiterndes `LoadAccounts` die Konten nach einem gelungenen Neuladen auf Fehler.
    AccountsGeneration: int

    /// Die Kontostaende aller Konten in einem Aufruf (ledger-b1xwe AC2). Unabhaengig
    /// von `Entries`: sie kommen nie aus der geladenen Liste.
    Balances: RemoteData<LedgerAccountBalanceView list>

    /// Zählt die Starts von `LoadBalances` (ledger-pfhdq). `BalancesLoaded` trägt die Nummer seines
    /// Starts; eine Antwort auf einen älteren Start fällt weg, Erfolg wie Fehler.
    BalancesGeneration: int

    /// Der Bankvergleich je Konto mit Bankstand (`getBankComparison`, ledger-j7ke3): lädt per `LoadBankComparison`, das
    /// jedes `LoadBalances` mitschickt und der Root mit der Übersicht und nach jedem beendeten Abruf auch außerhalb des
    /// Kassenbuchs (die Seitenleiste zeigt „weicht ab“ auf jeder Seite). Ein geladener Stand bleibt beim Nachladen stehen; ein Fehler
    /// macht die Anzeige still leer (`Failure`), das Kassenbuch arbeitet weiter.
    BankComparison: RemoteData<BankComparisonView list>

    /// Zählt die Starts von `LoadBankComparison`; eine Antwort auf einen älteren Start fällt weg.
    BankComparisonGeneration: int

    /// Die Monatssummen des gewählten Kontos im laufenden Berliner Kalendermonat (`getLedgerMonthFlow`, ledger-rd7gb):
    /// die Kacheln „Eingänge im …“ und „Ausgaben im …“ der Übersicht im Panel. Lädt mit `LoadBalances` und beim
    /// Kontowechsel; ein geladener Stand bleibt bis zur Antwort stehen.
    MonthFlow: RemoteData<LedgerMonthFlow>

    /// Zählt die Starts von `LoadMonthFlow`; eine Antwort auf einen älteren Start fällt weg.
    MonthFlowGeneration: int

    /// Die letzten Abrufläufe (`getSyncHistory`, ledger-rd7gb): daraus „Abruf“ je Bank in der Übersicht und
    /// „Abgerufen …“ im Kopf am Handy. Lädt mit `LoadBalances`; ein Fehler macht beides still leer.
    SyncHistory: RemoteData<SyncSession list>

    /// Zählt die Starts von `LoadSyncHistory`; eine Antwort auf einen älteren Start fällt weg.
    SyncHistoryGeneration: int

    /// Das Nachladen der Kontostände ist gescheitert, während Stände standen (ledger-pfhdq). Die Beträge
    /// bleiben, darüber steht „Kontostände konnten nicht aktualisiert werden“. Die nächste erfolgreiche
    /// Antwort löscht den Grund, ein neuer Start nicht (sonst blinkt der Hinweis bei „Erneut laden“).
    BalancesRefreshError: string option

    /// Der gerade aktive Filter. `None`, solange nichts geladen ist oder das
    /// Kassenbuch leer ist (kein Konto zum Filtern).
    SelectedFilter: AccountFilter option

    /// Die je Gerät gemerkte Sicht (ledger-ybmqc), beim `init` aus dem Gerätespeicher
    /// gelesen. Sie gilt nur für die Vorauswahl beim Öffnen des Kassenbuchs.
    RememberedFilter: AccountFilter option
    /// Die Buchung der Route `#/ledger/entry/<id>`, die gerade nachgeladen wird
    /// (budgeting-m1bce). Eine Antwort zählt nur, solange sie hier steht.
    PendingRouteEntry: Guid option

    /// Ist der Konto-Wechsler (BottomSheet am Handy) offen? (ledger-ybmqc)
    AccountSheetOpen: bool

    /// Die bereits geladenen Buchungen des aktiven Filters, neueste zuerst, ueber
    /// alle bisher geladenen Seiten hinweg zusammengefuehrt. In YNAB geloeschte
    /// Buchungen sind enthalten und werden gekennzeichnet, nie herausgefiltert.
    Entries: RemoteData<LedgerEntryView list>

    /// Der Seitenzeiger der naechsten zu ladenden Seite (0-basiert).
    NextPage: int

    /// Zahl der Zeilen, die lokal aus den geladenen Seiten entfernt wurden, seit die Liste
    /// zuletzt neu angestoßen wurde (ledger-be1yh). Geht als `LocallyRemoved` in die
    /// Nachladeanfrage, damit der Server keine Buchung an der Seitengrenze überspringt.
    LocallyRemoved: int

    /// Die Gesamtzahl der Treffer des aktiven Filters, wie die zuletzt geladene Seite
    /// sie gemeldet hat.
    TotalCount: int

    /// Die Summe über den gesamten Treffer (nicht die geladene Seite), wie die
    /// zuletzt geladene Seite sie gemeldet hat (ledger-j8xq4, Summenzeile).
    TotalAmount: Money

    /// Gibt es noch weitere Seiten zu laden? Reine Ableitung aus geladener Anzahl
    /// gegen `TotalCount`, nach jeder Seite neu gesetzt.
    HasMoreEntries: bool

    /// Zeigt die Liste Buchungen mit, die nicht mehr zählen (gelöscht, verworfen, zusammengelegt; ledger-p3n8k)? Standardmäßig
    /// `false`: die Liste blendet sie aus, ihre Summe entspricht dann dem
    /// Kontostand. Geht in die nächste `getLedgerEntriesPage`-Abfrage ein.
    IncludeDeleted: bool

    /// Die Zahl der Buchungen im aktiven Filter, die nicht mehr zählen, wie die zuletzt
    /// geladene Seite sie gemeldet hat (unabhängig von `IncludeDeleted`, AC2).
    DeletedCount: int

    /// Die gewählte Sortierung der Liste (ledger-bn913, ADR 0051). Standard
    /// `LedgerSort.defaultSort`. Lebt nur im Client-Zustand, übersteht Konto- und
    /// Filterwechsel und wird nicht gespeichert; „Filter löschen“ und die Sprünge mit eigenem
    /// Filter (`presetWith`) setzen sie zurück. Gesendet und gezeigt wird `effectiveSort`,
    /// nicht dieses Feld unmittelbar.
    Sort: LedgerSort

    /// Ist das Sortier-Sheet am Handy offen (ledger-skpcx)? Es hat keinen Popover-Platz in
    /// `OpenPopover`, weil dieses nur Filter-Chips kennt.
    SortSheetOpen: bool

    /// Zeigt die Liste nur zu prüfende Buchungen (ADR 0032)? Standardmäßig `false`.
    /// Geht in die nächste `getLedgerEntriesPage`-Abfrage ein, wie `IncludeDeleted`.
    OnlyNeedsReview: bool

    /// Die Zahl der zu prüfenden Buchungen im aktiven Filter, wie die zuletzt
    /// geladene Seite sie gemeldet hat (unabhängig von `OnlyNeedsReview`).
    NeedsReviewCount: int

    /// Die Buchung, deren Detail gerade offen steht (Panel am PC, Sheet am Handy und in der
    /// Kompaktliste, ledger-q1hw2, ADR 0053). Eine Momentaufnahme: die Ansicht liest den
    /// aktuellen Stand aus der Liste, wenn die Buchung dort steht (`detailEntryOf`).
    DetailFor: LedgerEntryView option

    /// In welcher Form das Detail aufgeht. Die Ansicht misst die Tabellenbreite und meldet
    /// die Form mit `DetailFormChanged`; sie hängt nur von der Breite ohne Panel ab und
    /// kippt deshalb nicht hin und her, wenn das Panel selbst Platz nimmt.
    DetailForm: DetailForm

    /// Das offene Memo-Eingabefeld im Detail (ledger-fa1fp, ADR 0062): höchstens eines, es
    /// gehört zur Buchung im offenen Detail und schließt mit ihm.
    MemoEdit: MemoEdit option

    /// Der Zustand der Memo-Aktion je Buchung (ledger-fa1fp): unterwegs oder Befehl gescheitert.
    MemoRows: Map<Guid, MemoRowState>

    /// Das offene Sheet "Betrag" (ledger-m7mye, ADR 0092): höchstens eines, für die Buchung im
    /// offenen Detail.
    AmountEdit: AmountEdit option

    /// Der Zustand der Betrags-Aktion je Buchung (ledger-m7mye): unterwegs oder Befehl gescheitert.
    AmountRows: Map<Guid, AmountRowState>

    /// Die offene Payee-Auswahl (ledger-fxt09): höchstens eine, für die Buchung im offenen Detail.
    PayeeEdit: PayeeEdit option

    /// Der Zustand der Payee-Aktion je Buchung (ledger-fxt09): unterwegs oder Befehl gescheitert.
    PayeeRows: Map<Guid, PayeeRowState>

    /// Die Payees der Konten aus `PayeeChoicesScope` für die Payee-Auswahl, häufigste zuerst
    /// (`getLedgerPayeeSuggestions` ohne Filter). Lädt beim ersten Öffnen, nach jeder Änderung und in einer Sicht mit
    /// anderem Umfang neu.
    PayeeChoices: RemoteData<LedgerPayeeSuggestion list>

    /// Die Lade-Nummer der Payee-Auswahl: jede Änderung eines Payees zählt sie weiter, eine ältere
    /// Ladeantwort gilt dann nicht mehr.
    PayeeChoicesGeneration: int

    /// Der Umfang, für den `PayeeChoices` geladen ist oder lädt (ledger-k4d2r).
    PayeeChoicesScope: LedgerAccountScope

    /// Wie die Liste bei der gemessenen Breite und dem Eingabegerät bedient wird (ledger-m6zpd).
    /// Die Ansicht meldet es mit `ListInteractionChanged`; der Fußzeilen-Hinweis liest nur dieses Feld.
    ListInteraction: ListInteraction

    /// Steht die zweite Zeile der Tastenleiste offen („Alle Kürzel“, ledger-dxxj7)? Gilt nur für die Sitzung:
    /// nach dem Neuladen ist sie zu, gespeichert wird nichts.
    KeyHintsExpanded: bool

    /// Die Historie der offenen Buchung.
    History: RemoteData<LedgerHistoryLine list>

    /// Die Lade-Nummer der Historie: jedes gestartete Laden zählt sie weiter, nur die Antwort des
    /// zuletzt gestarteten gilt (ledger-nc708, Vorbild `HistoryGeneration` im Budget).
    HistoryGeneration: int
    /// Die Buchung, deren Historie im Detail aufgeklappt ist (ledger-zfj78). Zu beim Öffnen des Details: ein Wechsel
    /// auf eine andere Buchung zeigt sie zu, `closeDetail` und `showDetail` setzen `None`.
    HistoryOpenFor: Guid option

    /// Der Scrollstand der Buchungen beim Wechsel zur Unterseite „Regeln“ oder zum Tab „Positionen“
    /// (categorization-n3sxw). Die Buchungen bauen sich beim Zurückwechseln neu auf und setzen ihn wieder. Verlässt
    /// Roman die Regeln zu einem anderen Ziel, wird er verworfen.
    BookingsScroll: float option

    // ============================================
    // Filterleiste und Summenzeile (ledger-j8xq4)
    // ============================================

    /// Alle YNAB-Kategorien für die Kategorienauswahl. Geladen einmal über den
    /// bestehenden `getCategories`-Weg (kein neuer Spiegel-Lauf, kein neuer
    /// Endpunkt, AC „Available je Kategorie"): der Aufruf braucht das konfigurierte
    /// YNAB-Budget, deshalb steckt er im Haupt-`State.fs` (wie `Rules`s
    /// `LoadCategories`), nicht hinter dem Fable.Remoting-Proxy dieses Moduls.
    Categories: RemoteData<YnabCategory list>

    /// Zeitpunkt der letzten Antwort mit der Liste (Seite 0 oder das Nachladen im Hintergrund). Danach entscheidet der
    /// Vordergrund, ob das Kassenbuch nachlädt (`foregroundReloadDue`, ledger-etfe2).
    EntriesLoadedAt: DateTime option

    /// Zeitpunkt des letzten erfolgreichen `getCategories`-Abrufs (ledger-kwwxz,
    /// ADR 0055 Punkt 8). `None`, solange noch nie einer gelang. Ein Fehler beim
    /// Nachladen lässt ihn und `Categories` stehen.
    CategoriesLoadedAt: DateTime option

    /// Der laufende Abruf der Kategorien samt Nummer seines Starts. Während er läuft, bleibt der
    /// alte Stand sichtbar (`Categories` bleibt `Success`), und `shouldReloadCategories` startet
    /// keinen zweiten (ledger-pfhdq).
    CategoriesFetch: CategoriesFetch

    /// Steigt bei jedem Start eines Kategorien-Abrufs und bei jeder lokalen Fortschreibung von
    /// Available (`shiftAvailable`, ledger-pfhdq). `CategoriesLoaded` trägt die Nummer seines Starts;
    /// eine Antwort mit anderer Nummer setzt weder `Categories` noch `CategoriesLoadedAt`.
    CategoriesGeneration: int

    /// `LoadCategories` kam, als die Settings noch nicht da waren (`NotAsked`,
    /// `Loading` oder `Failure`, ledger-k9tq7). `Categories` steht dann auf `Loading`;
    /// `SettingsLoaded (Ok …)` startet den Abruf, `SettingsLoaded (Error …)` macht
    /// `Categories` zu `Failure`.
    CategoriesAwaitSettings: bool

    /// Der committete Zustand aller fünf Such-Filter.
    Filters: Filters

    /// Welcher Filter-Chip gerade sein Popover/Sheet offen hat, `None` sonst. Nur
    /// einer zugleich (Handoff: "ein Muster für Kategorie, Zeitraum und Payee").
    OpenPopover: ChipId option

    /// Der Entwurf der Kategorien-Mehrfachauswahl, solange die Kategorienauswahl
    /// offen ist (Click-Commit, ADR 0005/Styleguide 7.1): erst „Übernehmen"
    /// schreibt ihn nach `Filters.CategoryIds`; „Esc"/Klick daneben/„Schließen"
    /// verwirft ihn kommentarlos, `Filters` bleibt unverändert.
    CategoryDraft: Guid Set
    CategorySearch: string
    /// Zuletzt im Kategorie-Filter angewendete Kategorien, neueste zuerst (je Gerät gemerkt).
    RecentCategories: Guid list

    /// Der Entwurf des Zeitraum-Filters, solange die Zeitraum-Auswahl offen ist.
    DateDraft: DateRangeFilter
    /// Ist die Eingabe in Von/Bis ungültig (z. B. "31.02.2026")? Solange eine Grenze
    /// ungültig ist, bleibt "Übernehmen" gesperrt.
    DateDraftFromInvalid: bool
    DateDraftToInvalid: bool

    /// Der Text im Suchfeld (ledger-d9z3n); ein neuer Tastendruck erhöht `SearchVersion`
    /// und verwirft eine noch laufende, ältere Verzögerung (Debounce-Muster wie
    /// `SyncFlow.State`s `PendingPayeeVersions`, hier ohne Map: es gibt nur ein
    /// Suchfeld je Seite). Erst nach der Verzögerung gilt er als `Filters.Search`.
    SearchDraft: string
    SearchVersion: int

    /// Ist das Filter-Sheet unter 1024 px offen (ledger-d9z3n)? Ist dazu die Kategorie- oder Zeitraum-Auswahl
    /// (`OpenPopover`) oder die Sortierung (`SortSheetOpen`) offen, steht sie im Sheet an Stelle der Filter
    /// (ledger-npqcb, `filterSheetView`).
    FilterSheetOpen: bool

    /// Der Entwurf des Betrags-Suchfelds (Von/Bis), mit derselben
    /// Debounce-Versionierung wie `SearchDraft`.
    AmountMinDraft: string
    AmountMaxDraft: string
    AmountVersion: int

    /// Der Zustand der Prüfvermerk-Schaltfläche je Buchung (ledger-r777c): läuft ein
    /// Aufruf oder scheiterte der Befehl. Zeilen ohne Eintrag sind im Ruhezustand.
    ReviewMarkRows: Map<Guid, ReviewMarkRowState>

    /// Buchungen, die eine Wisch-Geste aus der Liste genommen hat (Chip "Zu prüfen"),
    /// samt ihrem Platz in der Liste (ledger-th36h). "Rückgängig" setzt sie dorthin
    /// zurück. `resetEntries` leert die Karte, eine neu geladene Liste kennt sie nicht mehr.
    SwipedAway: Map<Guid, LedgerEntryView * int>

    /// Die laufende Auswahl (ledger-r1d2f). Konto-, Filter- oder Chipwechsel leert sie,
    /// denn sie bezieht sich auf einen Treffer.
    Selection: Selection

    /// Der zuletzt geladene Stand jeder Buchung unter `Picked` (ledger-fp4wn). Rutscht eine gewählte Buchung beim
    /// Nachladen aus dem geladenen Fenster, zählen Leiste, Summenzeile und Panel sie mit diesem Stand weiter.
    /// `rememberPickedRows` pflegt die Karte, `update` ruft sie, wenn sich Auswahl oder Zeilen geändert haben; ohne
    /// `Picked` ist sie leer.
    PickedRows: Map<Guid, LedgerEntryView>

    /// Der Anker der Shift-Klick-Spanne am PC: die zuletzt einfach angeklickte Zeile.
    SelectionAnchor: Guid option

    /// Ist der Auswahl-Modus am Handy an (Kästchen sichtbar, Leiste statt Tab-Bar)?
    /// Er beginnt mit langem Drücken und endet nur mit "Auswahl aufheben": auch mit
    /// leerer Auswahl bleibt er an.
    SelectionMode: bool

    /// Steht der Kategorie-Picker der Auswahl offen (ledger-w29y6)? Eigenes Feld, damit
    /// `CategoryPickerFor` dem Detail bleibt. Die Auswahl bleibt während der Wahl bestehen.
    BatchCategoryPickerOpen: bool

    /// Welcher Sammel-Aufruf der Auswahl gerade läuft ("Geprüft", "Kategorie setzen", „<Name>
    /// fragen“ bzw. „Frage zurücknehmen“, oder ihr Rückgängig). Solange einer läuft, sind
    /// alle Sammelaktionen der Leiste gesperrt, ein zweiter Klick löst keinen zweiten Aufruf aus
    /// (ledger-sjbvc).
    BatchRunning: BatchRun option

    /// Die Fokuszeile der Tastaturnavigation am PC (ledger-rjb8w, `keyboardCursor` aus
    /// Handoff Ablauf 7). `None`, bis die erste Taste sie setzt. Sie überlebt das
    /// Neuladen der Liste; fällt die Zeile danach aus der Liste, springt der Fokus auf die
    /// erste Zeile.
    FocusedRow: Guid option

    // ============================================
    // Kategorie ändern im Detail (ledger-sfab0)
    // ============================================

    /// Die Buchung, für die der Kategorie-Picker offen steht (immer die des Details).
    CategoryPickerFor: Guid option

    // ============================================
    // Split-Editor im Detail (ledger-pafkp, ADR 0058)
    // ============================================

    /// Der offene Split-Editor (immer für die Buchung im Detail), samt Entwurf. `None`, wenn zu.
    SplitEditor: Components.Ledger.SplitEditor.SplitEditorState option

    /// Das Quick-Add-Konto aus den Einstellungen (ADR 0004), Ziel des Übertrags bei "Barabhebung" im
    /// Split-Editor (ledger-s8t3s). Der Root füllt es aus seinen Settings (ledger-pz028); `Success None`, wenn
    /// keins eingestellt ist.
    QuickAddAccount: RemoteData<YnabAccountId option>

    /// Die Sicht „Übertragsziele“ (`getTransferTargets`, ledger-pjqs6) mit der Kassenbuch-Konto-Id: Übertrag-Ziel im
    /// Detail, in „Neue Buchung“ und je Zeile im Split-Editor, dazu die gespiegelten Konten der Konto-Auswahl von
    /// „Neue Buchung“ (ledger-fb961; die BB-eigenen kommen dort aus der Kontenliste, ledger-zhcmq).
    TransferTargets: RemoteData<TransferTargetView list>
    /// Nummer des jüngsten Ladens der Übertragsziele; nur dessen Antwort zählt (ledger-k479r).
    TransferTargetsGeneration: int

    /// Das offene Formular "Neue Buchung" (ledger-at63w), `None` wenn zu. Am PC im Panel, am Handy
    /// als Sheet (dieselbe Form wie das Detail, `DetailForm`). Höchstens eines von Detail und Formular.
    Capture: Capture.CaptureState option

    /// Die offene Frage „Angefangene Buchung verwerfen?“ (ledger-p2pgd) mit dem Detail, das nach „Verwerfen“ öffnet;
    /// `None` ohne Frage. Nur bei angefangener „Neue Buchung“ (`Capture.inputStarted`).
    CaptureQuestion: CaptureQuestion option

    /// Buchungen, deren "Rückgängig" nach dem Anlegen gerade läuft: ein zweiter Tipp schickt nichts.
    DiscardingCaptured: Set<Guid>

    /// Buchungen, deren "Buchung löschen" gerade läuft (ledger-z6sya): ein zweiter Tipp schickt nichts.
    DeletingEntries: Set<Guid>

    /// Buchungen, deren "Rückgängig" nach dem Löschen gerade läuft: ein zweiter Tipp schickt nichts.
    RestoringEntries: Set<Guid>

    /// Die Zeile am Platz der zuletzt gelöschten Buchung (ledger-k68sd), `None` ohne. Endet mit der nächsten Aktion
    /// (`State.endsDeletedRow`), einem Neuaufbau der Liste und beim Verlassen der Seite.
    DeletedRow: DeletedEntryRow option

    /// Warum „Buchung löschen“ scheiterte, unter dem Knopf im offenen Detail dieser Buchung (ledger-k68sd): abgelehnt rot,
    /// abgebrochen gelb.
    DeleteFailure: (Guid * FailureLine) option

    /// Die Vorschläge zum Payee für den offenen Picker (höchstens drei, häufigste zuerst).
    /// Leer, bis die Antwort da ist, bei einem Fehler und ohne Payee.
    CategorySuggestions: YnabCategoryId list

    /// Der Zustand der Kategorie je Buchung (Aufruf läuft, Befehl scheiterte).
    CategoryRows: Map<Guid, CategoryRowState>

    // ============================================
    // Rückfrage an einen Nutzer (ledger-p2hd0)
    // ============================================

    /// Der Nutzer dieses Geräts und die anderen. Der Haupt-State hält sie auf dem Stand von `Settings.Users`.
    Users: QuestionUsers

    /// Die Payees der erwarteten Einnahmen (budgeting-sctz7). Der Haupt-State hält sie auf dem Stand von
    /// `Settings.ExpectedIncomes`.
    ExpectedPayees: ExpectedPayees option

    /// Der Zustand der Rückfrage je Buchung (Aufruf läuft, Befehl scheiterte).
    QuestionRows: Map<Guid, QuestionRowState>

    /// Wo die Auswahl „Fragen“ offen steht (ab drei Nutzern).
    AskMenu: AskMenuPlace option

    /// Die Zahl der offenen Fragen je gefragtem Nutzer im aktiven Konto-Filter, wie die zuletzt geladene Seite sie
    /// gemeldet hat (unabhängig vom Chip).
    QuestionCounts: Map<Guid, int>
    /// Die Zahl der Buchungen ohne Kategorie im Konto (`LedgerEntryPage.WithoutCategoryCount`),
    /// hinter dem Schalter „Ohne Kategorie“ im Filter-Sheet (ledger-d9z3n).
    WithoutCategoryCount: int

    /// Die Karte "Budget nach dem Wechsel", solange sie steht.
    CategoryCard: CategoryChangeCardState option
    CategoryCardVersion: int

    /// Das Angebot zu den Regeln nach einer Kategorie-Änderung (ledger-hg5m5, categorization-gkrpn).
    RuleOffer: RuleOffer option

    /// Die Wahl einer Regel je Buchung. Am Modell und nicht in `ReviewSession`: verlässt Roman die Seite zwischen Kategorie und
    /// Vorrang, geht der zweite Schritt trotzdem hinaus.
    RuleChoices: Map<Guid, EntryRules.RuleChoice>

    /// Die eine Bestätigung am Feld im offenen Detail (ledger-p5y9s, R3 Platz 1).
    DetailNote: DetailNote option

    /// Zählt die Bestätigungen am Feld; jede neue bekommt die nächste Nummer (Ende des Leuchtens).
    DetailNoteVersion: int

    /// Zeilen, die nach einer Änderung nicht mehr zum aktiven Filter passen. Sie bleiben
    /// ausgegraut stehen (ADR 0055, Nachtrag). Neuladen, Filter- und Sortierwechsel leeren die Menge.
    FilteredOut: Set<Guid>

    /// Hat eine Änderung den Schlüssel der aktiven Sortierung verschoben (Kategorie, Betrag oder Payee,
    /// ledger-mmh7k)? Dann ruht das Nachladen, bis "Neu laden" die Liste ab Seite 1 neu aufsetzt.
    OrderStale: bool

    /// Zählt jeden Neuaufbau der Buchungsliste (infrastructure-r3tw7). Listenabfragen tragen
    /// die Generation ihres Starts mit. Eine Antwort einer älteren Generation gehört zu einem
    /// Filter oder einer Sortierung, die nicht mehr gilt, und wird verworfen.
    EntriesGeneration: int

    /// Zählt jedes Nachladen im Hintergrund (ledger-ct3cx): nach einem Spiegel-Lauf, einem Abruf
    /// oder „Rückgängig“ auf ein Verwerfen holt die Liste denselben Ausschnitt neu, statt neu
    /// aufzubauen. Die Antwort trägt diese Zahl und die `EntriesGeneration` ihres Starts; ein
    /// späteres Nachladen oder ein Neuaufbau macht sie ungültig. Eine eigene Zahl, weil ein
    /// Hochzählen der Generation laufende Summen- und Payee-Abfragen verwerfen würde.
    RefreshGeneration: int

    /// Wie viele Befehle bisher abgebrochen sind (`CallBroken`, ledger-y73w7). Jedes Lesen einer Buchung und der Liste
    /// merkt sich die Zahl seines Starts: nur ein nach dem Abbruch gestartetes Lesen nimmt den gelben Hinweis weg.
    BrokenCalls: int
    /// Der letzte Abbruch je Buchung (`BrokenCalls` danach), bis ein später gestartetes Lesen sie bringt.
    UnclearSince: Map<Guid, int>
    /// Dasselbe für die letzte Sammelaktion, bis ein später gestartetes Lesen die ganze geladene Liste bringt (ledger-v8ejy).
    BatchUnclearSince: int option
    /// `BrokenCalls` beim Start des laufenden Lesens der Liste (Seite oder Nachladen; es gilt immer nur das jüngste).
    ListReadSeen: int
    /// Die gelbe Meldung am einen Meldungsplatz zu einem unklaren Stand. Sie geht, sobald er gelesen ist
    /// (`WithdrawFeedback`).
    UnclearFeedback: UnclearFeedback option

    /// Zählt jede Summenabfrage (`RunRefreshTotals`) und jede lokale Fortschreibung von Trefferzahl oder Summe
    /// (ledger-mmh7k). Die Antwort einer Summenabfrage trägt die Zahl ihres Starts; nur die Antwort der zuletzt
    /// gestarteten gilt, und nur, wenn seitdem keine Einzeländerung Trefferzahl oder Summe fortgeschrieben hat
    /// (Muster `CategoriesGeneration`).
    TotalsGeneration: int

    /// Läuft eine Summenabfrage, deren Antwort noch aussteht? Gesetzt beim Start (`startTotalsRefresh`), gelöscht mit
    /// der angenommenen Antwort, mit dem Scheitern der zuletzt gestarteten, mit der Antwort des Nachladens (sie bringt
    /// Trefferzahl und Summe mit) und mit einer neu aufgesetzten Liste. Macht
    /// eine lokale Fortschreibung die offene Abfrage alt, startet der Client sie neu: sie fehlt gerade für Anteile,
    /// die lokal nicht bekannt sind (nicht geladene Gegenbuchung, nie geladene Zeilen unter `AllExcept`).
    TotalsPending: bool

    /// Was an der Liste lädt: „Weitere laden“ oder das Nachladen im Hintergrund (ledger-ct3cx, ledger-pz028).
    /// Anders als `Entries = Loading` (Erstladen) bleibt die bisherige Liste dabei stehen.
    ListActivity: ListActivity

    /// Das laufende Durchgehen (ledger-v6s7c), `None` außerhalb der Seite.
    Review: ReviewSession option

    /// Zählt jedes Öffnen des Durchgehens. Die Abfrage der Schlange trägt die Generation ihres Starts
    /// mit; die späte Antwort eines früheren Öffnens setzt die laufende Sitzung nicht auf Karte 1 zurück.
    /// Am Modell und nicht in `ReviewSession`, weil das Verlassen die Sitzung verwirft.
    ReviewGeneration: int

    /// Buchungen, deren „Rückgängig“ nach dem Verwerfen gerade läuft: ein zweiter Tipp schickt nichts.
    RestoringDuplicates: Set<Guid>

    /// Die Depot-Ansicht je Wertpapierkonto (`getDepotAccountView`, ledger-qj7tk): Tab „Positionen“, Bewertungslücke im
    /// Kopf, Übersicht im Panel und die Hinweise „neues Papier“ und „nicht zugeordnet“ in Seitenleiste, Kontowahl und
    /// Übersicht. Lädt mit dem Bankvergleich und nach jedem Laden der Konten, für jedes Wertpapierkonto; ein Fehler bleibt
    /// still am Konto stehen.
    DepotViews: Map<Guid, RemoteData<DepotAccountView>>

    /// Zählt die Starts von `LoadDepotViews`; eine Antwort auf einen älteren Start fällt weg.
    DepotViewsGeneration: int

    /// Steht bei einem Wertpapierkonto der Tab „Positionen“ offen (statt „Buchungen“)? Ein Kontowechsel schließt ihn.
    PositionsShown: bool

    /// Die ISIN der Position, deren Detail offen steht (Panel ab 1024 px, darunter Sheet), `None` ohne.
    SelectedPosition: string option

    /// Die ISIN der Position, die ↑↓ am PC markiert hat (§7.8), `None` ohne. Ohne Markierung gehen die Pfeile von der
    /// offenen Position aus (`positionCursor`).
    FocusedPosition: string option

    /// Der offene Dialog „Neues Papier im Depot“ (ab 1024 px Dialog, darunter Sheet), `None` wenn zu.
    Classify: ClassifyDraft option

    /// Zählt die Anfragen von „Papier einordnen“. Die Antwort trägt die Nummer ihrer Anfrage und wirkt nur auf den
    /// Dialog, der sie geschickt hat; zu einem geschlossenen oder anderen Dialog wird eine Ablehnung zur Meldung.
    ClassifyRequests: int
}

/// Ist Von oder Bis des Zeitraum-Entwurfs ungültig eingegeben? Dann ist "Übernehmen"
/// gesperrt, und `ApplyDateFilter` ändert den Filter nicht.
let dateDraftHasError (model: Model) : bool =
    model.DateDraftFromInvalid || model.DateDraftToInvalid

/// Steht das Detail als Seitenpanel offen? Nur dann folgt es der Markierung und bleiben die
/// Listentasten an (ledger-q1hw2); ein offenes Sheet verdeckt die Liste und sperrt sie.
let detailPanelOpen (model: Model) : bool =
    model.DetailFor.IsSome && model.DetailForm = DetailPanel

/// Die Schlange des Durchgehens, sobald sie geladen ist.
let reviewQueueOf (model: Model) : Guid list option =
    match model.Review with
    | Some { Queue = Success ids } -> Some ids
    | _ -> None

/// Die gezeigte Karte des Durchgehens (ledger-v6s7c): die Buchung in `DetailFor` an der Stelle
/// `Index` der Schlange. `None` außerhalb des Durchgehens, beim Laden und in der Endansicht.
let reviewCardOf (model: Model) : LedgerEntryView option =
    match model.Review, reviewQueueOf model with
    | Some review, Some ids when review.Index < List.length ids ->
        model.DetailFor |> Option.filter (fun d -> d.Id = ids.[review.Index])
    | _ -> None

/// Ist das Durchgehen „Fragen an dich“ (ledger-g6jy5)?
let isQuestionWalk (model: Model) : bool = model.Review |> Option.exists (fun r -> r.Kind = QuestionWalk)

/// Steht das Detail als Panel neben der Karte im Durchgehen (ledger-nhaa2)? Dann ist deren „Passt, weiter“ bzw. „Erledigt,
/// weiter“ der einzige gefüllte Knopf. Am Handy verdeckt das Sheet die Karte.
let detailBesideReviewCard (model: Model) : bool = model.Review.IsSome && model.DetailForm = DetailPanel

/// Dasselbe nur für die Karte „Fragen an dich“ (ledger-xh9mz): dort trägt die Karte „Erledigt“, im Detail fehlt der Knopf.
let detailBesideQuestionCard (model: Model) : bool = isQuestionWalk model && detailBesideReviewCard model

/// Ist der Hauptknopf der Karte frei? „Erledigt“ braucht keine Kategorie, „Passt“ schon (`reviewHasTarget`), außer die Karte
/// ist schon geprüft und stand nur wegen einer offenen Eingabe noch da: dann geht es nur weiter (ledger-qbt3r). Rein.
let reviewCanFinish (model: Model) (entry: LedgerEntryView) : bool =
    isQuestionWalk model || not entry.NeedsReview || reviewHasTarget (accountOnBudget model.Accounts) entry

/// Wie viele Fragen der Schlange noch offen sind, nach dem letzten bekannten Stand jeder Buchung, für die Endansicht.
/// `None`, solange zu einer Buchung der Schlange ein Befehl läuft: dann ist es noch nicht entschieden. Nach einem
/// gescheiterten Befehl zählt die Frage als offen, bis die Buchung neu gelesen ist (`settleQuestionWalk`). Rein.
let questionsStillOpen (model: Model) : int option =
    match model.Review, reviewQueueOf model with
    | Some review, Some ids ->
        let rowOf id = model.QuestionRows |> Map.tryFind id
        if ids |> List.exists (fun id -> rowOf id = Some QuestionSending) then None
        else
            ids
            |> List.filter (fun id ->
                (rowOf id).IsSome || review.Snapshots |> Map.tryFind id |> Option.exists (entryAsksMe model.Users))
            |> List.length
            |> Some
    | _ -> Some 0

/// Ist diese Buchung die gezeigte Karte des Durchgehens?
let isReviewCard (model: Model) (entryId: Guid) : bool =
    reviewCardOf model |> Option.exists (fun e -> e.Id = entryId)

/// Ist an der Buchung eine Eingabe offen: Memo, Betrag, Payee oder der Split-Editor, auch ohne Änderung? Ein Karten- oder
/// Seitenwechsel schlösse sie samt Entwurf (ledger-qbt3r). Rein.
let entryInputOpen (model: Model) : bool =
    model.MemoEdit.IsSome || model.AmountEdit.IsSome || model.PayeeEdit.IsSome || model.SplitEditor.IsSome

/// Der Grund an jedem Knopf, den eine offene Eingabe sperrt: Kartenwechsel im Durchgehen (ledger-cyd1t, ledger-qbt3r) und
/// die übrigen Eingaben an der Buchung (ledger-t5qsd). Höchstens eine ist offen. Rein.
let inputHeldTitle (model: Model) : string option =
    if model.SplitEditor.IsSome then Some "Erst die Aufteilung speichern oder abbrechen"
    elif model.MemoEdit.IsSome then Some "Erst das Memo speichern oder abbrechen"
    elif model.AmountEdit.IsSome then Some "Erst den Betrag speichern oder abbrechen"
    elif model.PayeeEdit.IsSome then Some "Erst den Payee speichern oder abbrechen"
    else None

/// Schließt Memo, Betrag und Payee ohne Speichern. Ist die Buchung seit dem Abbruch gelesen, blieb ihr gelber Hinweis nur
/// für die offene Eingabe stehen und geht mit ihr (ledger-y73w7). Rein.
let closeFieldEdits (model: Model) : Model =
    let withoutSettled (entryId: Guid option) (isUnclear: 'row -> bool) (rows: Map<Guid, 'row>) =
        match entryId with
        | Some id when not (model.UnclearSince.ContainsKey id) && rows |> Map.tryFind id |> Option.exists isUnclear -> rows |> Map.remove id
        | _ -> rows
    { model with
        MemoEdit = None
        AmountEdit = None
        PayeeEdit = None
        MemoRows =
            model.MemoRows
            |> withoutSettled
                (model.MemoEdit |> Option.map (fun e -> e.MemoEntryId))
                (function MemoCommandFailed line -> FailureLine.isUnclear line | _ -> false)
        AmountRows =
            model.AmountRows
            |> withoutSettled
                (model.AmountEdit |> Option.map (fun e -> e.AmountEntryId))
                (function AmountCommandFailed line -> FailureLine.isUnclear line | _ -> false) }

/// Verwirft jede offene Eingabe an der Buchung („Ansehen“ an der Meldung „Seite nicht gewechselt“). Rein.
let dropEntryInput (model: Model) : Model = { closeFieldEdits model with SplitEditor = None }

/// Läuft ein Aufruf der Gruppe Kategorie zur Buchung: Kategorie, Übertrag, Aufteilung oder die Wahl einer Regel samt ihrem
/// Vorrang? Rein.
let categoryBusy (model: Model) (entryId: Guid) : bool =
    (model.CategoryRows |> Map.tryFind entryId) = Some CategorySending
    || (model.RuleChoices |> Map.tryFind entryId |> Option.exists EntryRules.choiceRuns)

/// Hält etwas die Karte dieser Buchung fest, sodass „Später“ und „Passt“ nichts tun? Eine offene Eingabe (am PC im Panel
/// daneben, ledger-qbt3r) oder ein laufender Aufruf der Gruppe Kategorie zur Buchung: ein Kartenwechsel verwürfe den Entwurf
/// bzw. die Antwort im Detail (ledger-cyd1t). Rein.
let reviewCardHeld (model: Model) (entryId: Guid) : bool =
    entryInputOpen model || categoryBusy model entryId

/// Hält etwas „<Name> fragen“ an dieser Karte fest? Beim Durchgehen nur eine offene Eingabe, und „Frage zurücknehmen“ bleibt
/// frei, weil die Karte dabei stehen bleibt; bei „Fragen an dich“ alles, was die Karte festhält. Rein.
let reviewAskHeld (model: Model) (entry: LedgerEntryView) : bool =
    if isQuestionWalk model then reviewCardHeld model entry.Id
    else
        match (questionActionFor model.Users entry).Target with
        | TargetAsk _ -> entryInputOpen model
        | TargetWithdraw _ -> false

/// Steht „Rückgängig“ am Hinweis „Ersetzt die Gegenbuchung vom …“ laufend da (ledger-xbgv2)? Solange ein Aufruf der
/// Gruppe Kategorie zur Buchung läuft, auch die Rücknahme selbst, schickt ein Tipp nichts. Rein.
let counterpartTakeoverRunning (model: Model) (entryId: Guid) : bool = categoryBusy model entryId

/// Was die Fläche unter der Karte auf der Bühne zeigt: wie `reviewSwipeSurface`, aber bei festgehaltener Karte
/// (`reviewCardHeld`) rastet sie nie ein. Sonst flöge die Karte hinaus und käme ohne Wirkung zurück (ledger-cyd1t). Rein.
let reviewStageSurface (model: Model) (entry: LedgerEntryView) : float -> float -> Client.DesignSystem.ReviewCard.SwipeSurface =
    let held = reviewCardHeld model entry.Id
    let hasTarget = reviewCanFinish model entry
    fun dx dy ->
        match reviewSwipeSurface hasTarget dx dy with
        | Client.DesignSystem.ReviewCard.SurfaceConfirm _ when held -> Client.DesignSystem.ReviewCard.SurfaceConfirm false
        | Client.DesignSystem.ReviewCard.SurfaceSkip _ when held -> Client.DesignSystem.ReviewCard.SurfaceSkip false
        | surface -> surface

/// Wohin die Route `#/ledger/entry/<id>` verlassen wurde (budgeting-m1bce).
type RouteLeftFor =
    /// Die Liste bleibt sichtbar und mit ihr der Konto-Filter.
    | LedgerList
    /// Das Kassenbuch ist verlassen: der Filter des Sprungs war nur ein Abstecher.
    | OtherPage

/// Der Konto-Filter, unter dem die Buchung einer Route steht: „Alle im Budget“ bleibt, wenn ihr Konto im Budget steht,
/// und ihr eigenes Konto bleibt, sonst ihr Konto. Eine Buchung außerhalb stünde in „Alle im Budget“ nicht in der Liste
/// (ledger-k4d2r). `isOnBudget` ist `accountOnBudget`.
let filterForEntry (isOnBudget: Guid -> bool) (current: AccountFilter option) (entry: LedgerEntryView) : AccountFilter =
    match current with
    | Some AllAccounts when not (entryOutsideBudget isOnBudget entry) -> AllAccounts
    | _ -> OneAccount entry.AccountId

/// Der aktuelle Stand der Buchung im Detail: die Zeile aus der geladenen Liste, wenn sie
/// dort steht (der Prüfvermerk ist dort aktuell), sonst die Momentaufnahme vom
/// Öffnen. Nach einem Sortierwechsel kann die Buchung auf den geladenen Seiten fehlen; das
/// Detail zeigt sie dann weiter.
let detailEntryOf (model: Model) : LedgerEntryView option =
    model.DetailFor
    |> Option.map (fun snapshot ->
        match model.Entries with
        | Success entries -> entries |> List.tryFind (fun e -> e.Id = snapshot.Id) |> Option.defaultValue snapshot
        | _ -> snapshot)

/// Steht das Buchungs-Detail dieser Buchung offen? Im Durchgehen nur, wenn „Details“ über der Karte stehen.
let detailShows (model: Model) (entryId: Guid) : bool =
    model.DetailFor |> Option.exists (fun d -> d.Id = entryId)
    && (match model.Review with
        | Some review -> review.DetailShown
        | None -> true)

/// Wo Payee und Memo im Durchgehen öffnen (ledger-hme9k): mit offenen „Details“ im Detail (Inhalt des Sheets, am PC ein
/// Dialog), sonst als eigene Ebene über der Karte. Nie beides übereinander. Das Memo öffnet beim Prüfen seit ledger-wg42w
/// nur in „Details“ (auf der Karte steht es zum Lesen), bei „Fragen an dich“ ist es ein Feld der Karte (ledger-g6jy5).
[<RequireQualifiedAccess>]
type ReviewEditorPlace =
    | OverCard
    | InDetail

let reviewEditorPlace (review: ReviewSession) : ReviewEditorPlace =
    if review.DetailShown then ReviewEditorPlace.InDetail else ReviewEditorPlace.OverCard

/// Steht das Detail-Sheet im Durchgehen am Handy offen (ledger-hme9k Punkt 5)? Nur mit Karte und offenen „Details“.
/// Das Sheet selbst steht immer im DOM und fährt über `IsOpen` ein und aus; vorher hing es erst mit „Details“ ein und
/// beim Schließen aus, deshalb fuhr es weder ein noch aus.
let reviewDetailSheetOpen (card: LedgerEntryView option) (review: ReviewSession) : bool =
    card.IsSome && review.DetailShown

/// Ist die Buchung dort zu sehen, wo ein Angebot zu den Regeln stehen kann: im offenen Detail oder auf der Karte im Durchgehen? Rein.
let showsRuleOffers (model: Model) (entryId: Guid) : bool = detailShows model entryId || isReviewCard model entryId

/// Darf das Angebot stehen bleiben (ledger-hg5m5, categorization-gkrpn)? Nur solange seine Buchung zu sehen ist und genau die
/// angebotene Kategorie hat (kein Rückgängig, keine Aufteilung, kein Übertrag dazwischen). „Regel anlegen?“ braucht das offene
/// Detail und einen Payee; die Frage an den Server und der neue Preis gelten nur, solange die Buchung für die Regeln dieselbe
/// ist (Payee, Memo, Betrag).
let ruleOfferStays (model: Model) (offer: RuleOffer) : bool =
    let entryId = RuleOffer.entryId offer
    match detailEntryOf model with
    | Some entry when entry.Id = entryId && showsRuleOffers model entryId && ruleCategoryOf entry = Some (RuleOffer.categoryId offer) ->
        match offer with
        | RuleOfferChecking (_, _, subject) -> subject = entrySubject entry
        | RuleOfferShown _ -> detailShows model entryId && (rulePayeeOf entry).IsSome
        | RuleAmountShown amount -> amount.Subject = entrySubject entry
    | _ -> false

/// Der neue Preis an dieser Buchung, im Detail wie auf der Karte. Rein.
let ruleAmountFor (model: Model) (entry: LedgerEntryView) : EntryRules.RuleAmountOffer option =
    match model.RuleOffer with
    | Some (RuleAmountShown amount as offer) when amount.EntryId = entry.Id && ruleOfferStays model offer -> Some amount
    | _ -> None

/// Läuft an dieser Buchung „Ändern“ oder „Rückgängig“ am Betrag der Regel? Rein.
let ruleAmountRunsFor (model: Model) (entryId: Guid) : bool =
    match model.RuleOffer with
    | Some (RuleAmountShown amount) -> amount.EntryId = entryId && EntryRules.ruleAmountRuns amount
    | _ -> false

/// Ist das Ändern am Betrag der Regel die jüngste Aktion der Karte? Dann nimmt Z sie zurück. Rein.
let ruleAmountUndoIsLatest (model: Model) : bool =
    match model.Review, model.RuleOffer with
    | Some review, Some (RuleAmountShown { Step = EntryRules.RuleAmountChanged stamp }) -> not review.DetailShown && stamp > review.LastStamp
    | _ -> false

/// Die Regeln, unter denen Roman auf dieser Karte wählt (ADR 0128 Punkt 2). Nur beim Durchgehen und nur, solange die Buchung
/// eine Kategorie braucht und dieselbe ist wie beim Laden. Rein.
let cardConflictFor (model: Model) (entry: LedgerEntryView) : EntryRules.CardConflict option =
    match model.Review with
    | Some { Kind = ReviewWalk; CardConflict = Some conflict } when
        conflict.EntryId = entry.Id
        && conflict.Subject = entrySubject entry
        && categoryLockFor entry = CategoryEditable
        && not (reviewHasTarget (accountOnBudget model.Accounts) entry) ->
        Some conflict
    | _ -> None

/// Das Angebot im Detail dieser Buchung: der Payee für „Regel für „<Payee>“ anlegen?“. Nur wenn der Server gesagt
/// hat, dass keine Regel die Kategorie schon gibt.
let ruleOfferFor (model: Model) (entry: LedgerEntryView) : string option =
    match model.RuleOffer with
    | Some (RuleOfferShown (entryId, _) as offer) when entryId = entry.Id && ruleOfferStays model offer -> rulePayeeOf entry
    | _ -> None

/// Was auf der Karte unter dem Feld „Kategorie“ steht, immer nur eins.
type CardUnderField =
    | RuleQuestion of EntryRules.CardConflict
    | RuleChoiceNote of EntryRules.RuleChoiceLine
    | CategoryNote of ReviewFieldNote
    | NothingUnderField

/// Was die Regeln auf der Karte zeigen (categorization-gkrpn).
type CardRules = {
    /// Im Feld, solange die Kategorie fehlt.
    MissingText: string
    UnderField: CardUnderField
    /// Die Knöpfe der Frage nehmen gerade nichts an.
    Locked: bool
    /// Der neue Preis einer Regel. Mit offenen „Details“ steht er dort.
    NewPrice: EntryRules.RuleAmountOffer option
}

/// Passen mehrere Regeln, steht die Frage da, nach der Wahl an derselben Stelle, wer gewinnt, sonst die Bestätigung am Feld. Rein.
let cardRulesFor (model: Model) (entry: LedgerEntryView) : CardRules =
    let conflict = cardConflictFor model entry
    let choiceLine = model.RuleChoices |> Map.tryFind entry.Id |> Option.bind EntryRules.ruleChoiceLine
    let fieldNote = model.Review |> Option.bind (fun r -> r.FieldNote) |> Option.filter (fun n -> n.EntryId = entry.Id)
    { MissingText = conflict |> Option.map (fun c -> EntryRules.conflictFieldText c.Rules) |> Option.defaultValue "Kategorie wählen"
      UnderField =
        match conflict, choiceLine, fieldNote with
        | Some asked, None, _ -> RuleQuestion asked
        | _, Some line, _ -> RuleChoiceNote line
        | None, None, Some note -> CategoryNote note
        | None, None, None -> NothingUnderField
      Locked = categoryBusy model entry.Id
      NewPrice = if model.Review |> Option.exists (fun r -> r.DetailShown) then None else ruleAmountFor model entry }

/// Der Satz des Angebots.
let ruleOfferText (payee: string) : string = $"Regel für „{payee}“ anlegen?"


// ============================================
// Rechnen mit der Auswahl (ledger-r1d2f), rein
// ============================================

/// Gilt die Zeile als gewählt? Unter `AllExcept` auch eine eben nachgeladene.
let isSelected (selection: Selection) (id: Guid) : bool =
    match selection with
    | NoSelection -> false
    | Picked ids -> ids.Contains id
    | AllExcept excluded -> not (excluded.Contains id)

/// Anzahl und Summe der Auswahl.
type SelectionTotals = {
    Count: int
    Amount: Money
}

/// Unter `Picked` die gewählten Buchungen, die nicht geladen sind, mit ihrem gemerkten Stand aus `PickedRows`
/// (ledger-fp4wn). Eine geladene Zeile hat Vorrang vor dem gemerkten Stand, keine Buchung kommt doppelt. Unter
/// `AllExcept` und ohne Auswahl leer.
let pickedRowsOutsideWindow (model: Model) : LedgerEntryView list =
    match model.Selection with
    | Picked ids ->
        let loadedIds = model.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id) |> Set.ofList
        Set.difference ids loadedIds |> Set.toList |> List.choose (fun id -> Map.tryFind id model.PickedRows)
    | NoSelection
    | AllExcept _ -> []

/// Anzahl und Summe der Auswahl, ohne neuen Server-Aufruf. `Picked`: jede gewählte Id, auch eine,
/// die das Nachladen aus dem geladenen Fenster geschoben hat (ledger-fp4wn); ihr Betrag kommt aus der
/// geladenen Zeile, sonst aus `PickedRows`. So zählt die Leiste, was „Geprüft“ und „Kategorie setzen“
/// schicken. `AllExcept`: `TotalCount` und `TotalAmount` des Treffers minus die
/// Ausnahmen. Buchungen, die nicht mehr zählen, gehen in keinem Fall in die Summe, dieselbe
/// Regel wie bei `TotalAmount` (siehe `applyReviewMarkResult`). Summenzeile und Leiste
/// lesen nur diese Funktion.
let selectionTotals (model: Model) : SelectionTotals =
    let entries = model.Entries |> RemoteData.withDefault []
    let currency = model.TotalAmount.Currency
    let sumOf (rows: LedgerEntryView list) =
        rows |> List.filter (fun e -> e.Removal.IsNone) |> List.sumBy (fun e -> e.Amount.Amount)
    match model.Selection with
    | NoSelection -> { Count = 0; Amount = { Amount = 0m; Currency = currency } }
    | Picked ids ->
        let loaded = entries |> List.filter (fun e -> ids.Contains e.Id)
        let remembered = pickedRowsOutsideWindow model
        { Count = Set.count ids; Amount = { Amount = sumOf loaded + sumOf remembered; Currency = currency } }
    | AllExcept excluded ->
        // Eine ausgegraute Ausnahme ist schon aus `TotalCount` und `TotalAmount` heraus (`applyFilterEffect`).
        let rows = entries |> List.filter (fun e -> excluded.Contains e.Id && not (model.FilteredOut.Contains e.Id))
        { Count = max 0 (model.TotalCount - List.length rows)
          Amount = { model.TotalAmount with Amount = model.TotalAmount.Amount - sumOf rows } }

/// Läuft eine nicht leere Auswahl? Nur dann zeigt die Summenzeile die Auswahl, und am PC
/// erscheint die Leiste.
let hasSelection (model: Model) : bool =
    match model.Selection with
    | NoSelection -> false
    | Picked ids -> not ids.IsEmpty
    | AllExcept _ -> (selectionTotals model).Count > 0

/// Pflegt `PickedRows` (ledger-fp4wn): unter `Picked` der Stand jeder gewählten geladenen Zeile, für eine nicht
/// geladene bleibt der zuletzt gemerkte. Abgewählte fallen heraus, ohne `Picked` ist die Karte leer (Auswahl
/// aufheben, Filterwechsel, Ende einer Sammelaktion). `update` ruft sie nach einer Nachricht, die Auswahl oder
/// geladene Zeilen geändert hat. Rein.
let rememberPickedRows (model: Model) : Model =
    match model.Selection with
    | Picked ids ->
        let kept = model.PickedRows |> Map.filter (fun id _ -> ids.Contains id)
        let rows =
            model.Entries
            |> RemoteData.withDefault []
            |> List.fold (fun acc e -> if ids.Contains e.Id then Map.add e.Id e acc else acc) kept
        { model with PickedRows = rows }
    | NoSelection
    | AllExcept _ -> if Map.isEmpty model.PickedRows then model else { model with PickedRows = Map.empty }

/// Die gewählten geladenen Buchungen in Listenreihenfolge (ledger-cnaz3): Grundlage der Zusammenfassung im Panel.
/// Unter `AllExcept` sind es nur die geladenen; ob weitere fehlen, sagt `selectionTotals` gegen diese Liste. Unter
/// `Picked` kommen nicht geladene über `pickedRowsOutsideWindow` dazu.
let selectedEntries (model: Model) : LedgerEntryView list =
    let selection = model.Selection
    model.Entries |> RemoteData.withDefault [] |> List.filter (fun e -> isSelected selection e.Id && not (model.FilteredOut.Contains e.Id))

/// Die eine gewählte Buchung, wenn genau eine geladene gewählt ist (ledger-cnaz3): dann zeigt das Panel am PC ihr
/// Detail. Unter `AllExcept` nur, wenn der Treffer nach den Ausnahmen genau eine Buchung meint und sie geladen ist;
/// dieselbe Zahl, nach der die Leiste `SingleSelectionBar` zeigt.
let singleSelectedEntry (model: Model) : LedgerEntryView option =
    match model.Selection with
    | Picked ids when Set.count ids = 1 ->
        let id = Set.minElement ids
        model.Entries |> RemoteData.withDefault [] |> List.tryFind (fun e -> e.Id = id)
    | AllExcept _ when (selectionTotals model).Count = 1 ->
        match selectedEntries model with
        | [ entry ] -> Some entry
        | _ -> None
    | _ -> None

/// Die Zeilen, die man wählen kann (ledger-cnaz3): geladen und nicht ausgegraut. Nur sie tragen ein Häkchen, deshalb
/// nimmt kein Klick, kein Bereich und keine Taste eine andere in `Picked`.
let selectableEntries (model: Model) : LedgerEntryView list =
    model.Entries |> RemoteData.withDefault [] |> List.filter (fun e -> not (model.FilteredOut.Contains e.Id))

/// Kann die Zeile gewählt werden (steht sie in `selectableEntries`)? Wächter jeder Nachricht, die eine Id in die
/// Auswahl nimmt: eine nur über die Route geöffnete Buchung (Fokuszeile ohne Listenzeile) oder eine ausgegraute
/// trägt kein Häkchen.
let isSelectableEntry (model: Model) (id: Guid) : bool =
    selectableEntries model |> List.exists (fun e -> e.Id = id)

/// Das Suchfeld des Kassenbuchs (ledger-d9z3n): Test-Kennung des Rahmens und das Feld darin, Ziel der Taste „/“.
let ledgerSearchTestId = "ledger-search"
let ledgerSearchInputSelector = "[data-testid='ledger-search'] input"

/// Die Auswahl, wie die Zeilen sie zeigen: eine Zeile, die nicht mehr zum Filter passt
/// (ausgegraut), ist nie gewählt, auch nicht über "alle auswählen" (ledger-sfab0).
let selectionForRows (model: Model) : Selection =
    if Set.isEmpty model.FilteredOut then
        model.Selection
    else
        match model.Selection with
        | NoSelection -> NoSelection
        | Picked ids ->
            let ids' = Set.difference ids model.FilteredOut
            if Set.isEmpty ids' then NoSelection else Picked ids'
        | AllExcept excluded -> AllExcept (Set.union excluded model.FilteredOut)

/// Zustand des Kopfzeilen-Kästchens am PC, abgeleitet aus der Anzahl der Auswahl gegen
/// `TotalCount`: leer, Akzent-Strich (Teilauswahl) oder Haken (ganzer Treffer).
type HeaderCheckState =
    | HeaderEmpty
    | HeaderPartial
    | HeaderChecked

let headerCheckState (model: Model) : HeaderCheckState =
    let count = (selectionTotals model).Count
    if count <= 0 then HeaderEmpty
    elif model.TotalCount > 0 && count >= model.TotalCount then HeaderChecked
    else HeaderPartial

/// Der Auswahl-Text der Summenzeile: "Auswahl: 12 von 34 Buchungen".
let selectionSummaryText (count: int) (totalCount: int) : string =
    let noun = if totalCount = 1 then "Buchung" else "Buchungen"
    $"Auswahl: {Client.DesignSystem.Money.formatCount count} von {Client.DesignSystem.Money.formatCount totalCount} {noun}"

/// "12 ausgewählt" in der Auswahl-Leiste.
let selectionBarCountText (count: int) : string =
    $"{Client.DesignSystem.Money.formatCount count} ausgewählt"

let selectionClearLabel = "Auswahl aufheben"

/// Der Tastenhinweis neben "Auswahl aufheben" in der PC-Leiste (ledger-w4vte).
let selectionClearKeyHint = "Esc aufheben"
let selectionAllLabel = "Alle"

/// Die primäre Aktion der Auswahl-Leiste (ledger-nhwrt): setzt "Geprüft" für die Auswahl.
let selectionReviewedLabel = "Geprüft"

/// Die Art des Toasts nach "Geprüft" für die Auswahl: Warnung, sobald etwas nicht
/// geklappt hat (gelöscht oder unbekannt, vielleicht doppelt), Info ohne Änderung, sonst Erfolg.
let reviewBatchToastType (outcome: Shared.Domain.ReviewMarkBatchOutcome) : ToastType =
    if outcome.FailedCount > 0 || outcome.HeldCount > 0 then ToastWarning
    elif List.isEmpty outcome.Changed then ToastInfo
    else ToastSuccess

/// Die Meldung nach "Geprüft" für die Auswahl (Handoff 1.12, ledger-gwr9j): oben "n geprüft", darunter bei Bedarf
/// die Zahlen ohne Änderung, gelöscht oder unbekannt und vielleicht doppelt; "Rückgängig", wenn sich
/// etwas geändert hat. Der Ton kommt aus `reviewBatchToastType`.
let reviewBatchFeedback (outcome: Shared.Domain.ReviewMarkBatchOutcome) : FeedbackNote =
    let changed = List.length outcome.Changed
    let notes =
        [ if outcome.UnchangedCount > 0 then $"{outcome.UnchangedCount} ohne Änderung"
          if outcome.FailedCount > 0 then $"{outcome.FailedCount} gelöscht oder unbekannt"
          if outcome.HeldCount > 0 then $"{outcome.HeldCount} vielleicht doppelt" ]
    { Tone = feedbackToneOf (reviewBatchToastType outcome)
      Action = (if changed = 0 then "Keine geprüft" else $"{Client.DesignSystem.Money.formatCount changed} geprüft")
      Detail = (if List.isEmpty notes then None else Some (String.concat ", " notes))
      Act =
        if changed = 0 then None
        else Some { Label = undoToastLabel; Kind = UndoReviewMarkBatch outcome.Changed } }

// ============================================
// "Kategorie setzen" für die ganze Auswahl (ledger-w29y6)
// ============================================

/// Die zweite Sammelaktion der Auswahl-Leiste (sekundär): öffnet den Kategorie-Picker.
let selectionCategoryLabel = "Kategorie setzen"

/// Die Unterzeile des Pickers am Handy: "12 Buchungen · -340,20 €", analog zu
/// "Payee · Betrag" im Einzelweg.
let selectionPickerSubtitle (count: int) (amount: Shared.Domain.Money) : string =
    let noun = if count = 1 then "Buchung" else "Buchungen"
    let sum = Client.DesignSystem.Money.formatAmountText false true amount.Amount amount.Currency
    $"{Client.DesignSystem.Money.formatCount count} {noun} · {sum}"

/// Wie viele Buchungen der Sammel-Befehl übersprungen hat: Ziel gleich Ist und die nicht
/// änderbaren zusammen.
let categoryBatchSkippedCount (outcome: Shared.Domain.CategoryBatchOutcome) : int =
    outcome.UnchangedCount + List.length outcome.Skipped

/// Die Gründe der übersprungenen Buchungen für den Toast, ohne Wiederholung und in fester
/// Reihenfolge: "Split, Übertrag, außerhalb des Budgets, gelöscht". Eine Buchung, die nicht mehr zählt, nennt das Wort ihres Grunds
/// (ledger-k2p9w), jedes Wort einmal. Ziel gleich Ist heißt "schon dort".
let categoryBatchSkipReasons (outcome: Shared.Domain.CategoryBatchOutcome) : string list =
    let has reason = List.contains reason outcome.Skipped
    [ if has Shared.Domain.SkipSplit then "Split"
      if has Shared.Domain.SkipTransfer then "Übertrag"
      if has Shared.Domain.SkipOutsideBudget then outsideBudgetText
      yield!
          Shared.Domain.allRemovalViews
          |> List.filter (fun removal -> has (Shared.Domain.SkipRemoved removal))
          |> List.map removalWord
      if has Shared.Domain.SkipNotFound then "nicht gefunden"
      if has Shared.Domain.SkipPossibleDuplicate then "vielleicht doppelt"
      if outcome.UnchangedCount > 0 then "schon dort" ]

/// Die Art des Toasts: Info ohne Änderung, sonst Erfolg.
let categoryBatchToastType (outcome: Shared.Domain.CategoryBatchOutcome) : ToastType =
    if List.isEmpty outcome.Changed then ToastInfo
    else ToastSuccess

/// Die Meldung nach "Kategorie setzen" für die Auswahl (ledger-gwr9j): oben "n Buchungen nach <Kategorie> verschoben"
/// (bei `None`: "Kategorie bei n Buchungen entfernt"), darunter bei Bedarf "m übersprungen (Split, Übertrag, gelöscht)";
/// "Rückgängig", wenn sich etwas geändert hat.
let categoryBatchFeedback (targetName: string option) (outcome: Shared.Domain.CategoryBatchOutcome) : FeedbackNote =
    let changed = List.length outcome.Changed
    let countText = Client.DesignSystem.Money.formatCount changed
    let head =
        match changed, targetName with
        | 0, _ -> "Keine Buchung geändert"
        | 1, Some name -> $"1 Buchung nach {name} verschoben"
        | _, Some name -> $"{countText} Buchungen nach {name} verschoben"
        | 1, None -> "Kategorie bei 1 Buchung entfernt"
        | _, None -> $"Kategorie bei {countText} Buchungen entfernt"
    let skipped = categoryBatchSkippedCount outcome
    let reasonText = String.concat ", " (categoryBatchSkipReasons outcome)
    { Tone = feedbackToneOf (categoryBatchToastType outcome)
      Action = head
      Detail =
        (if skipped = 0 then None
         else Some $"{Client.DesignSystem.Money.formatCount skipped} übersprungen ({reasonText})")
      Act = (if changed = 0 then None else Some { Label = undoToastLabel; Kind = UndoCategoryBatch outcome.Changed }) }

/// Die Gruppen der Rücknahme: die geänderten Buchungen nach ihrer vorherigen Kategorie
/// gruppiert (`None`: ohne Kategorie), in der Reihenfolge des ersten Auftretens. Je Gruppe
/// geht ein Sammel-Befehl hinaus, also ein PATCH.
let categoryBatchUndoGroups (changes: Shared.Domain.CategoryBatchChange list) : (CategoryChoice option * Guid list) list =
    changes
    |> List.map (fun c -> c.Previous, c.EntryId)
    |> List.fold
        (fun (order: CategoryChoice option list, groups: Map<CategoryChoice option, Guid list>) (previous, id) ->
            let order' = if List.contains previous order then order else order @ [ previous ]
            order', groups |> Map.add previous ((groups |> Map.tryFind previous |> Option.defaultValue []) @ [ id ]))
        ([], Map.empty)
    |> fun (order, groups) -> order |> List.map (fun key -> key, groups.[key])

// ============================================
// Rückfrage für die ganze Auswahl (ledger-p2hd0)
// ============================================

/// Beschriftung einer Sammelaktion mit der Zahl der gewählten Buchungen: „Lena fragen (3)“.
let withSelectionCount (label: string) (count: int) : string =
    $"{label} ({Client.DesignSystem.Money.formatCount count})"

/// Der Grund am gesperrten „Kategorie setzen“ einer Auswahl, die nur Buchungen außerhalb des Budgets meint.
let selectionOutsideBudgetReason = "Außerhalb des Budgets gibt es keine Kategorien"

/// Warum „Kategorie setzen“ für die Auswahl gesperrt ist, oder `None` (ledger-hhgab): nur, wenn sicher jede gewählte
/// Buchung außerhalb des Budgets steht. Sicher ist es bei einer Liste, die nur ein solches Konto zeigt, und sonst, wenn
/// jede gewählte Buchung bekannt ist (geladen oder gemerkt). Fehlt eine, unter `AllExcept` etwa eine nicht geladene
/// Seite, bleibt die Aktion frei, und der Server überspringt die Buchungen außerhalb (`SkipOutsideBudget`). Rein.
let selectionCategoryDisabledReason (model: Model) : string option =
    let isOnBudget = accountOnBudget model.Accounts
    let onlyOutside =
        match model.SelectedFilter with
        | Some (OneAccount id) when not (isOnBudget id) -> true
        | _ ->
            let known = selectedEntries model @ pickedRowsOutsideWindow model
            List.length known = (selectionTotals model).Count && known |> List.forall (entryOutsideBudget isOnBudget)
    if hasSelection model && onlyOutside then Some selectionOutsideBudgetReason else None

/// Die Art des Toasts: Warnung, sobald etwas nicht geklappt hat (gelöscht oder unbekannt, vielleicht doppelt),
/// Info ohne Änderung, sonst Erfolg.
let questionBatchToastType (outcome: Shared.Domain.QuestionBatchOutcome) : ToastType =
    if outcome.FailedCount > 0 || outcome.HeldCount > 0 then ToastWarning
    elif List.isEmpty outcome.Changed then ToastInfo
    else ToastSuccess

/// Wie viele Buchungen ein Sammelbefehl nicht geändert hat, je Grund.
let private questionBatchCounts (outcome: Shared.Domain.QuestionBatchOutcome) (failedText: string) : string option =
    [ if outcome.UnchangedCount > 0 then $"{Client.DesignSystem.Money.formatCount outcome.UnchangedCount} ohne Änderung"
      if outcome.FailedCount > 0 then $"{Client.DesignSystem.Money.formatCount outcome.FailedCount} {failedText}"
      if outcome.HeldCount > 0 then $"{Client.DesignSystem.Money.formatCount outcome.HeldCount} vielleicht doppelt" ]
    |> function
        | [] -> None
        | counts -> Some (String.concat ", " counts)

/// Die Meldung nach „<Name> fragen“ bzw. „Frage zurücknehmen“ für die Auswahl: oben „Lena zu n Buchungen gefragt“ bzw.
/// „Frage bei n Buchungen zurückgenommen“, darunter bei Bedarf die Zahlen ohne Änderung, gelöscht oder unbekannt und
/// vielleicht doppelt; „Rückgängig“, wenn sich etwas geändert hat.
let questionBatchFeedback (command: QuestionBatchCommand) (outcome: Shared.Domain.QuestionBatchOutcome) : FeedbackNote =
    let changed = List.length outcome.Changed
    let bookings = if changed = 1 then "1 Buchung" else $"{Client.DesignSystem.Money.formatCount changed} Buchungen"
    let head =
        match command, changed with
        | BatchAsk user, 0 -> $"{user.Name} zu keiner Buchung gefragt"
        | BatchAsk user, _ -> $"{user.Name} zu {bookings} gefragt"
        | BatchWithdraw, 0 -> "Keine Frage zurückgenommen"
        | BatchWithdraw, _ -> $"Frage bei {bookings} zurückgenommen"
    { Tone = feedbackToneOf (questionBatchToastType outcome)
      Action = head
      Detail = questionBatchCounts outcome "gelöscht oder unbekannt"
      Act =
        (if changed = 0 then None
         else Some { Label = undoToastLabel; Kind = UndoQuestionBatch (outcome.Changed |> List.map (fun c -> c.Undo)) }) }

/// Die Meldung nach dem gemeinsamen „Rückgängig“: „✓ Zurückgesetzt“ mit der Zahl. Hat inzwischen jemand umgefragt, bleibt
/// die neue Frage, und die Meldung nennt die Zahl gelb.
let questionBatchUndoneFeedback (outcome: Shared.Domain.QuestionBatchOutcome) : FeedbackNote =
    let changed = List.length outcome.Changed
    let noun = if changed = 1 then "Buchung" else "Buchungen"
    let restored = $"Frage bei {Client.DesignSystem.Money.formatCount changed} {noun}"
    { Tone = feedbackToneOf (questionBatchToastType outcome)
      Action = (if changed = 0 then "Nicht zurückgesetzt" else "Zurückgesetzt")
      Detail =
        (match changed, questionBatchCounts outcome "inzwischen geändert" with
         | 0, counts -> counts
         | _, None -> Some restored
         | _, Some counts -> Some $"{restored}, {counts}")
      Act = None }

/// Ein Sammelbefehl zur Rückfrage oder sein „Rückgängig“ (`failedText`) scheiterte: rot mit Grund, ohne Antwort gelb.
let questionBatchFailedFeedback (failedText: string) (failure: CallFailure) : FeedbackNote =
    match failure with
    | CallRefused reason -> failedFeedback failedText reason
    | CallBroken _ -> feedbackNote FeedbackWarning questionAnswerLostTitle (Some "Die Liste wird neu gelesen.")

/// Die Meldung nach dem gemeinsamen "Rückgängig" einer Sammelaktion (ledger-gwr9j): „✓ Zurückgesetzt“, darunter
/// was („Kategorie“) bei wie vielen Buchungen.
let batchRestoredFeedback (what: string) (count: int) : FeedbackNote =
    let noun = if count = 1 then "Buchung" else "Buchungen"
    feedbackNote FeedbackOk "Zurückgesetzt" (Some $"{what} bei {Client.DesignSystem.Money.formatCount count} {noun}")

/// Ist ein Filter aktiv, der die Kategorie betrifft (Kategorie-Chips oder "Ohne Kategorie")?
let categoryFilterActive (filters: Filters) : bool =
    not (Set.isEmpty filters.CategoryIds) || filters.WithoutCategory

/// Ist "Alle" in der Handy-Leiste aktiv? Nur beim ganzen Treffer ohne Ausnahme.
let isAllSelected (selection: Selection) : bool =
    match selection with
    | AllExcept excluded -> Set.isEmpty excluded
    | _ -> false

/// Wählt eine Zeile aus bzw. ab. Eine leere `Picked`-Menge wird zu `NoSelection`.
let toggleSelected (id: Guid) (selection: Selection) : Selection =
    match selection with
    | NoSelection -> Picked (Set.singleton id)
    | Picked ids ->
        let ids' = if ids.Contains id then Set.remove id ids else Set.add id ids
        if Set.isEmpty ids' then NoSelection else Picked ids'
    | AllExcept excluded ->
        AllExcept (if excluded.Contains id then Set.remove id excluded else Set.add id excluded)

/// Wählt die Zeilen der Spanne dazu; unter `AllExcept` nimmt es sie aus den Ausnahmen.
let addToSelection (ids: Guid list) (selection: Selection) : Selection =
    match selection with
    | NoSelection -> Picked (Set.ofList ids)
    | Picked current -> Picked (Set.union current (Set.ofList ids))
    | AllExcept excluded -> AllExcept (Set.difference excluded (Set.ofList ids))

/// Die geladenen Zeilen zwischen zwei Ids, beide eingeschlossen, in Listenreihenfolge.
/// Kennt die Liste eine der beiden nicht mehr, ist die Spanne leer.
let rangeBetween (entries: LedgerEntryView list) (fromId: Guid) (toId: Guid) : Guid list =
    match entries |> List.tryFindIndex (fun e -> e.Id = fromId), entries |> List.tryFindIndex (fun e -> e.Id = toId) with
    | Some a, Some b ->
        let lo, hi = min a b, max a b
        entries |> List.skip lo |> List.take (hi - lo + 1) |> List.map (fun e -> e.Id)
    | _ -> []

/// Eine Zeile verlässt die Liste (Prüfvermerk bei aktivem Chip): sie fällt aus `Picked`
/// bzw. aus den Ausnahmen. `TotalCount` und `TotalAmount` führt der Aufrufer nach, so
/// bleiben Anzahl und Summe der Auswahl stimmig.
let removeFromSelection (id: Guid) (selection: Selection) : Selection =
    match selection with
    | NoSelection -> NoSelection
    | Picked ids ->
        let ids' = Set.remove id ids
        if Set.isEmpty ids' then NoSelection else Picked ids'
    | AllExcept excluded -> AllExcept (Set.remove id excluded)

// ============================================
// Tastaturfokus (ledger-rjb8w), rein
// ============================================

/// Der Index der Zeile hinter dem Fokus; ohne Fokus oder mit einem Fokus außerhalb der
/// Liste ↓ die erste und ↑ die letzte (§7.8 Punkt 1, design-system-gcpws). `None` nur bei leerer Liste.
let private clampedFocusIndex (entries: LedgerEntryView list) (focus: Guid option) (delta: int) : int option =
    match entries with
    | [] -> None
    | _ ->
        match focus |> Option.bind (fun id -> entries |> List.tryFindIndex (fun e -> e.Id = id)) with
        | Some index -> Some (max 0 (min (List.length entries - 1) (index + delta)))
        | None -> Some (if delta < 0 then List.length entries - 1 else 0)

/// Wohin der Fokus nach einer Pfeiltaste wandert. Am Listenende und am Listenanfang
/// bleibt er stehen.
let movedFocus (entries: LedgerEntryView list) (focus: Guid option) (delta: int) : Guid option =
    clampedFocusIndex entries focus delta |> Option.map (fun i -> (List.item i entries).Id)

/// Wohin die Markierung mit Umschalt+↑↓ wandert (ledger-cnaz3): zur nächsten wählbaren Zeile in Richtung `delta`,
/// gezählt ab der Stelle der Markierung in der vollen Liste. So springt sie von einer ausgegrauten Zeile nicht an den
/// Anfang. Ohne wählbare Zeile in dieser Richtung bleibt eine wählbare Markierung stehen, eine ausgegraute ergibt
/// `None`. Ohne Markierung in der Liste wie `movedFocus` über die wählbaren Zeilen.
let movedSelectableFocus
    (entries: LedgerEntryView list)
    (isSelectable: LedgerEntryView -> bool)
    (focus: Guid option)
    (delta: int)
    : Guid option =
    match focus |> Option.bind (fun id -> entries |> List.tryFindIndex (fun e -> e.Id = id)) with
    | None -> movedFocus (entries |> List.filter isSelectable) focus delta
    | Some index ->
        let current = List.item index entries
        let inDirection =
            if delta > 0 then entries |> List.skip (index + 1)
            elif delta < 0 then entries |> List.take index |> List.rev
            else []
        let ahead = inDirection |> List.filter isSelectable
        match ahead with
        | [] -> if isSelectable current then Some current.Id else None
        | _ -> Some (List.item (min (abs delta) (List.length ahead) - 1) ahead).Id

/// Der Fokus nach dem Nachladen: liegt er noch in der Liste, bleibt er; sonst springt er auf
/// die erste Zeile. Ohne Fokus bleibt es dabei (die Liste zeigt ihn erst nach der ersten Taste).
let reconcileFocus (entries: LedgerEntryView list) (focus: Guid option) : Guid option =
    match focus with
    | None -> None
    | Some id when entries |> List.exists (fun e -> e.Id = id) -> focus
    | Some _ -> entries |> List.tryHead |> Option.map (fun e -> e.Id)

/// Der Fokus, nachdem die Zeile `removedId` die Liste verlassen hat: die Zeile, die an ihre
/// Stelle nachrückt, am Listenende die neue letzte. Liegt der Fokus woanders, bleibt er.
let focusAfterRemoval (before: LedgerEntryView list) (removedId: Guid) (focus: Guid option) : Guid option =
    if focus <> Some removedId then
        focus
    else
        let after = before |> List.filter (fun e -> e.Id <> removedId)
        match before |> List.tryFindIndex (fun e -> e.Id = removedId) with
        | Some index when not (List.isEmpty after) -> Some (List.item (min index (List.length after - 1)) after).Id
        | _ -> None

/// Die Zeile nach `id` (das Ziel des Sprungs nach G); am Listenende die Zeile selbst.
let nextFocusAfter (entries: LedgerEntryView list) (id: Guid) : Guid =
    match entries |> List.tryFindIndex (fun e -> e.Id = id) with
    | Some index when index + 1 < List.length entries -> (List.item (index + 1) entries).Id
    | _ -> id

/// Fängt ein Eingabeelement die Taste ab? In Suchfeldern, Filtern und Auswahllisten tippt
/// G einen Buchstaben, die Pfeiltasten gehören dem Feld.
let isTypingTarget (tagName: string) (isContentEditable: bool) : bool =
    isContentEditable
    || (match (if isNull tagName then "" else tagName).ToUpperInvariant() with
        | "INPUT" | "TEXTAREA" | "SELECT" -> true
        | _ -> false)

/// Aktiviert Enter dieses Element selbst (Knopf, Link, Aufklappzeile)? Dann gehört die Taste
/// ihm und öffnet kein Detail.
let isActivatable (tagName: string) : bool =
    match (if isNull tagName then "" else tagName).ToUpperInvariant() with
    | "BUTTON" | "A" | "SUMMARY" -> true
    | _ -> false

/// Die Nachrichten der Seite.
///
/// Jeder Ausloeser, der den Fable.Remoting-Proxy anfasst, ist absichtlich in zwei
/// Nachrichten geteilt: eine **reine**, die nur den Zustand setzt, und eine
/// **unreine**, die den Aufruf absetzt. Damit ist der interessante Uebergang
/// testbar, ohne den Proxy anzufassen, der unter .NET nicht existiert.
type Msg =
    // Konten
    | LoadAccounts
    /// Antwort auf `LoadAccounts` mit der `AccountsGeneration` ihres Starts (ledger-dgf6p).
    | AccountsLoaded of generation: int * Result<LedgerAccountsView, string>
    /// Konten nach einem Spiegel-Lauf neu laden (ledger-ct3cx). Anders als `LoadAccounts`
    /// (Seitenaufruf) baut die Antwort die Liste nur neu auf, wenn sich der aufgelöste
    /// Konto-Filter ändert oder noch keine Liste geladen ist; sonst lädt sie im Hintergrund nach.
    | RefreshAccounts
    /// Antwort auf `RefreshAccounts` mit der `AccountsGeneration` ihres Starts (ledger-dgf6p).
    | AccountsRefreshed of generation: int * Result<LedgerAccountsView, string>

    // Kontostaende
    | LoadBalances
    /// Antwort auf `LoadBalances` mit der `BalancesGeneration` ihres Starts (ledger-pfhdq).
    | BalancesLoaded of int * Result<LedgerAccountBalanceView list, string>
    /// Lädt den Bankvergleich aller Konten (ledger-j7ke3).
    | LoadBankComparison
    /// Antwort auf `LoadBankComparison` mit der `BankComparisonGeneration` ihres Starts.
    | BankComparisonLoaded of int * Result<BankComparisonView list, string>
    /// Die Depot-Ansichten aller Wertpapierkonten neu laden (ledger-qj7tk).
    | LoadDepotViews
    /// Antwort auf `LoadDepotViews` mit der `DepotViewsGeneration` ihres Starts: je Konto die Sicht oder der Grund.
    | DepotViewsLoaded of int * (Guid * Result<DepotAccountView, string>) list
    /// Tab „Positionen“ eines Wertpapierkontos gewählt.
    | ShowPositions
    /// Tab „Buchungen“ gewählt (schließt „Positionen“).
    | ShowBookingsList
    /// Ein Klick auf eine Position: ohne Marke „neu“ öffnet ihr Detail, mit Marke „neu“ „Neues Papier im Depot“.
    | PositionClicked of DepotPositionView
    /// ↑↓ am PC haben diese Position (ISIN) markiert; ein offenes Detail folgt.
    | PositionMarkedByKey of isin: string
    /// Das Detail einer Position schließen („‹ Übersicht“, Schließen, Sheet zu, Esc).
    | ClosePosition
    /// „Neues Papier im Depot“ schließen, ohne zu entscheiden.
    | CloseClassify
    /// Der Name des neuen Kontos im Dialog.
    | ClassifyAccountNameEdited of string
    /// „Vermögen“ (`ClassifyAsWealth`) oder „Neues Budget-Konto“ (`ClassifyIntoNewAccount`) im Dialog.
    | ClassifySecurity of SecurityClassificationChoice
    /// Antwort auf „Papier einordnen“ mit der Nummer ihrer Anfrage (`ClassifyRequests`).
    | SecurityClassified of request: int * Result<SecurityClassifiedView, string list>
    /// „Zur Buchung ›“ am Hinweis „Kauf oder Verkauf nicht zugeordnet“: die Buchung des Kauf-Kandidaten öffnen.
    | JumpToPurchaseCandidate of DepotPurchaseCandidateView
    /// Lädt die Monatssummen des gewählten Kontos (ledger-rd7gb) im Monat des Berliner Kalendertags `today`. Ohne
    /// gewähltes Konto geschieht nichts. Den Tag reicht der Aufrufer (`loadMonthFlowCmd`, View), `update` liest keine Uhr.
    | LoadMonthFlow of today: DateTime
    /// Antwort auf `LoadMonthFlow` mit der `MonthFlowGeneration` ihres Starts.
    | MonthFlowLoaded of int * Result<LedgerMonthFlow, string>
    /// Lädt die letzten Abrufläufe (ledger-rd7gb).
    | LoadSyncHistory
    /// Antwort auf `LoadSyncHistory` mit der `SyncHistoryGeneration` ihres Starts.
    | SyncHistoryLoaded of int * Result<SyncSession list, string>

    // Konto-Filter
    | SelectFilter of AccountFilter
    /// Konto aus der Seitenleiste oder der Übersicht, bevor das Kassenbuch betreten wird (design-system-k6kfw):
    /// setzt und merkt den Filter, ohne zu laden. Das Betreten lädt Konten und danach die Buchungen.
    | PresetFilter of AccountFilter
    /// Ein Eintrag aus „Zu tun“ der Übersicht (ledger-s1weh), bevor das Kassenbuch betreten wird: „Alle im Budget“ mit
    /// genau diesem Filter, die übrigen Filter leer. Lädt nicht, wie `PresetFilter`.
    | PresetQuickFilter of QuickFilterPreset
    /// „Im Kassenbuch zeigen“ im Report „Einnahmen und Ausgaben“ (budgeting-rp097), bevor das Kassenbuch betreten wird:
    /// „Alle im Budget“ mit genau diesen Filtern (Kategorie oder Chip „Ohne Kategorie“, Zeitraum, Suche), Chips und übrige
    /// Filter zurückgesetzt. Lädt nicht, wie `PresetFilter`.
    | PresetFilters of Filters
    /// Konto-Wechsler am Handy (ledger-ybmqc): Titel antippen öffnet, Schließen oder Wahl schließt.
    | OpenAccountSheet
    | CloseAccountSheet
    /// Klick auf einen sortierbaren Spaltenkopf (ledger-bn913): dasselbe Feld dreht die
    /// Richtung, ein anderes setzt Feld und Startrichtung. Lädt ab Seite 0 neu.
    | SetSort of LedgerSortField
    /// Tipp auf eine Zeile im Sortier-Sheet am Handy (ledger-skpcx): setzt Feld und
    /// Richtung genau so, ohne Umschalten, schließt das Sheet und lädt ab Seite 0 neu.
    | SetSortExactly of LedgerSort
    | OpenSortSheet
    | CloseSortSheet

    // Buchungen, seitenweise
    | LoadEntries
    | RunLoadEntriesPage of page: int
    | EntriesPageLoaded of generation: int * page: int * Result<LedgerEntryPage, string>
    /// Der Beobachter am Listenende ist sichtbar geworden: naechste Seite nachladen,
    /// wenn gerade keine laeuft und es noch etwas zu holen gibt.
    | LoadMoreEntries
    /// Nachladen im Hintergrund (ledger-ct3cx): dieselbe Filterung und Sortierung ab Zeile 0,
    /// so viele Zeilen wie geladen sind. Auswahl, Seiten und Scrollstand bleiben. Ohne geladene
    /// Liste baut es neu auf. Rein; die Abfrage steckt hinter `RunRefreshEntries`.
    | RefreshEntries
    | RunRefreshEntries
    | EntriesRefreshed of generation: int * refresh: int * Result<LedgerEntryPage, string>
    /// Der Schalter "gelöschte Buchungen zeigen" wurde betätigt (ledger-p3n8k):
    /// kippt `IncludeDeleted` und lädt die Liste ab Seite 0 neu.
    | ToggleIncludeDeleted
    /// Der Chip "Zu prüfen (n)" wurde angetippt (ADR 0032): kippt `OnlyNeedsReview`
    /// und lädt die Liste ab Seite 0 neu. Derselbe rein/unrein-Schnitt wie
    /// `ToggleIncludeDeleted` (ADR 0020): der Proxy-Aufruf steckt hinter
    /// `RunLoadEntriesPage`, nicht in diesem Zweig.
    | ToggleOnlyNeedsReview
    /// Der Chip "Ohne Kategorie" wurde angetippt (ADR 0048): kippt
    /// `Filters.WithoutCategory` und lädt ab Seite 0 neu, wie `ToggleOnlyNeedsReview`.
    | ToggleWithoutCategory
    /// „Zu prüfen“ in „Braucht dich“ der Übersicht (ledger-rd7gb): setzt den Chip „Zu prüfen“; ist er an, bleibt er an.
    | ShowOnlyNeedsReview
    /// „Ohne Kategorie“ in „Braucht dich“ der Übersicht (ledger-rd7gb): setzt den Chip „Ohne Kategorie“; ist er an,
    /// bleibt er an.
    | ShowWithoutCategory

    // Detail einer Buchung (ledger-q1hw2, ADR 0053)
    /// Klick auf eine Zeile oder Tipp am Handy: markiert die Zeile (`FocusedRow`), öffnet das
    /// Detail für genau sie und lädt ihre Historie. Im Auswahl-Modus am Handy öffnet nichts.
    | OpenDetail of LedgerEntryView
    /// Mausklick auf eine Zeile der Liste mit den gedrückten Tasten, wie ihn die Ansicht meldet. Was er tut (Detail
    /// öffnen, Schließschritt, Strg- oder Umschalt-Auswahl), entscheidet `update` mit `rowClickFor` aus dem aktuellen
    /// Modell (ledger-dxxj7).
    | EntryRowClicked of LedgerEntryView * Client.DesignSystem.Table.RowClickKeys
    | CloseDetail
    /// Die Ansicht meldet, in welcher Form das Detail bei der gemessenen Breite aufgeht.
    | DetailFormChanged of DetailForm

    // ============================================
    // Memo bearbeiten im Detail (ledger-fa1fp, ADR 0062)
    // ============================================
    // Dieselbe Teilung wie bei der Kategorie (ADR 0020): `Start...` ist rein, `Run...` ruft den Proxy.

    /// "Bearbeiten" bzw. "Memo hinzufügen": öffnet das Eingabefeld mit dem heutigen Memo.
    | StartMemoEdit of Guid
    /// Der Text im Eingabefeld hat sich geändert.
    | MemoEditChanged of string
    /// "Abbrechen" (oder Esc): schließt das Feld ohne Änderung.
    | CancelMemoEdit
    /// "Speichern": ein zu langer Text und ein unveränderter Text rufen den Server nicht.
    | StartSaveMemo of Guid
    | RunSetMemo of Guid * string
    | MemoSet of Guid * Result<MemoOutcome, CallFailure>
    /// "Rückgängig" im Toast: stellt das Memo vor dem Speichern wieder her.
    | StartUndoMemo of Guid * string option
    | RunUndoMemo of Guid * string option
    | MemoRestored of Guid * Result<MemoOutcome, CallFailure>

    // ============================================
    // Betrag bearbeiten im Detail (ledger-m7mye, ADR 0092)
    // ============================================

    /// Der Betrag im Kopf: öffnet das Sheet "Betrag", vorbelegt aus der Buchung.
    | OpenAmountEdit of Guid
    /// "Ausgabe" (true) oder "Einnahme" (false).
    | AmountDirectionChanged of bool
    | AmountDraftChanged of string
    | CancelAmountEdit
    | StartSaveAmount of Guid
    /// Nach einem abgelehnten Speichern: Fokus ins Betragsfeld, auch nach einem Tipp auf "Ausgabe" oder
    /// "Einnahme", und der Feldfehler rollt ins Bild (ledger-q42pg).
    | RevealAmountFieldError
    | RunSetAmount of Guid * AmountChangeRequest
    | AmountSet of Guid * Result<AmountOutcome, CallFailure>
    /// "Rückgängig" im Toast: der Betrag vor dem Speichern (mit Vorzeichen).
    | StartUndoAmount of Guid * decimal
    | RunUndoAmount of Guid * decimal
    | AmountRestored of Guid * Result<AmountOutcome, CallFailure>

    // ============================================
    // Payee ändern im Detail (ledger-fxt09)
    // ============================================

    /// Ein Tipp auf die Payee-Zeile: öffnet die Payee-Auswahl.
    | OpenPayeeEdit of Guid
    | RunLoadPayeeChoices
    | PayeeChoicesLoaded of generation: int * Result<LedgerPayeeSuggestion list, string>
    /// Schließen der Auswahl (Esc, Schließen-Knopf): zurück ins Detail, ohne Änderung.
    | CancelPayeeEdit
    /// Der Fokus kehrt auf die Payee-Zeile im Detail zurück (nach dem Schließen der Auswahl).
    | RestorePayeeRowFocus
    /// Getippt im Suchfeld: nimmt einen Feldfehler zurück.
    | PayeeSearchEdited
    /// Ein Vorschlag, "„…“ übernehmen" oder "Payee entfernen" (`None`, ledger-pkrwd): übernimmt
    /// sofort (§7.1).
    | StartSavePayee of Guid * string option
    | RunSetPayee of Guid * string option
    | PayeeSet of Guid * Result<PayeeOutcome, CallFailure>
    /// "Rückgängig" im Toast: derselbe Befehl mit dem alten Payee.
    | StartUndoPayee of Guid * string option
    | RunUndoPayee of Guid * string option
    | PayeeRestored of Guid * Result<PayeeOutcome, CallFailure>
    /// Speichern im Split-Editor nach dem Sheet "Betrag": Betrag und Zeilen zusammen.
    | RunSaveSplitsWithAmount of Guid * TransactionSplit list * Money
    | SplitsWithAmountSaved of Guid * TransactionSplit list * Money * Result<CategoryChangeOutcome, CallFailure>
    /// Die Ansicht meldet, wie die Liste bei Breite und Eingabegerät bedient wird (ledger-m6zpd).
    | ListInteractionChanged of ListInteraction
    /// Klick auf „Alle Kürzel“ in der Tastenleiste: klappt die zweite Zeile auf oder zu (ledger-dxxj7).
    | KeyHintsToggleClicked
    | LoadHistory of Guid
    /// Die Historie der Buchung `Guid` mit der Lade-Nummer beim Start (`historyAnswer`). Kommt sie nach
    /// einem Wechsel der Buchung oder nach einem neueren Laden an, gilt sie nicht mehr.
    | HistoryLoaded of Guid * int * Result<LedgerHistoryLine list, string>
    /// „Historie (n)“ im Detail auf- oder zuklappen (ledger-zfj78).
    | ToggleHistory

    // Weg zu „Regeln“ oder „Positionen“ und zurück (categorization-n3sxw)
    /// „Regeln“ oder „Positionen“ wurde aus den Buchungen heraus gewählt: merkt deren Scrollstand.
    | BookingsScrollRemembered of float
    /// Der gemerkte Scrollstand ist gesetzt oder hinfällig (Regeln zu einem anderen Ziel verlassen).
    | BookingsScrollDropped

    // ============================================
    // Filterleiste und Summenzeile (ledger-j8xq4)
    // ============================================

    /// Die YNAB-Kategorien für die Kategorienauswahl laden (unrein: der Aufruf
    /// braucht das konfigurierte Budget und steckt deshalb im Haupt-`State.fs`,
    /// analog zu `Rules`s `LoadCategories`).
    | LoadCategories
    /// Antwort eines Abrufs mit der `CategoriesGeneration` seines Starts (ledger-pfhdq).
    | CategoriesLoaded of int * Result<YnabCategory list, string>
    /// Lädt die Kategorien nur, wenn der Stand älter als zwei Minuten ist
    /// (`shouldReloadCategories`). Auslöser: Öffnen des Pickers (ledger-kwwxz,
    /// verdrahtet in `ledger-sfab0`).
    | EnsureCategoriesFresh

    /// Ein Filter-Chip öffnet sein Popover/Sheet; setzt den passenden Entwurf aus
    /// dem committeten Zustand vor.
    | OpenFilterPopover of ChipId
    /// Esc, Klick daneben oder „Schließen": verwirft den Entwurf, `Filters` bleibt
    /// unverändert.
    | CloseFilterPopover

    /// Filter-Knopf am Payee im Detail (ADR 0053): setzt die Suche auf den Payee
    /// (ledger-d9z3n, sofort, ohne Verzögerung); das Detail bleibt offen.
    | FilterByRowPayee of string
    /// Filter-Knopf an der Kategorie im Detail: die Kategorienauswahl besteht danach aus
    /// genau dieser Kategorie, "Ohne Kategorie" ist aus; das Detail bleibt offen.
    | FilterByRowCategory of Guid

    | SetCategorySearch of string
    | ToggleCategoryDraft of Guid
    | ResetCategoryDraft
    | ApplyCategoryFilter
    | RemoveCategoryFilter

    | SetDateQuick of DateQuick
    | SetDateDraftFrom of Client.DesignSystem.DateField.DateEntry
    | SetDateDraftTo of Client.DesignSystem.DateField.DateEntry
    | ResetDateDraft
    | ApplyDateFilter
    | RemoveDateFilter

    /// Tippen im Suchfeld (ledger-d9z3n): der Text steht sofort im Feld, die Suche gilt nach der
    /// Verzögerung (`CommitSearch` mit der Version des Tastendrucks).
    | SetSearchDraft of string
    | CommitSearch of string * int

    /// Der Knopf „Filter“ unter 1024 px öffnet das Filter-Sheet (ledger-d9z3n).
    | OpenFilterSheet
    /// „n zeigen“, Esc, „×“ oder Tipp daneben: das Sheet schließt samt einer offenen Auswahl darin, die Filter bleiben
    /// stehen; ein Entwurf der Auswahl wird verworfen (ledger-npqcb).
    | CloseFilterSheet
    /// „Zurück“ in einer Auswahl im Filter-Sheet (ledger-npqcb): zeigt wieder die Filter, ohne etwas zu ändern.
    | BackToFilterSheet

    | SetAmountMinDraft of string
    | SetAmountMaxDraft of string
    | CommitAmountFilter of decimal option * decimal option * int
    | RemoveAmountFilter
    /// Umschalter „Alle | Ausgaben | Einnahmen“ (ADR 0095); `AllDirections` nimmt die Richtung zurück.
    | SetAmountDirection of AmountDirection
    /// „×“ am PC-Chip „Betrag“: nimmt Betrag und Richtung zurück, beide stehen in seinem Popover.
    | RemoveAmountAndDirection

    /// „Filter löschen“ am Chip und im Filter-Sheet (ledger-d9z3n): setzt alle Filter zurück, auch
    /// „Zu prüfen“, „An dich“, „An <Name>“, „Ohne Kategorie“, Sortierung, „Gelöschte zeigen“ und die Suche, und
    /// lädt ab Seite 0 neu. Das Konto bleibt.
    | ClearAllFilters

    // ============================================
    // Prüfvermerk setzen (ledger-r777c, ADR 0050)
    // ============================================
    // Dieselbe Teilung wie bei den Filtern (ADR 0020): `Start...` ist rein und setzt
    // den Zeilenzustand, `Run...` ruft den Proxy auf.

    /// Klick auf "Geprüft" oder "Ungeprüft": Zeile auf "sendet", dann `RunSetReviewMark`.
    | StartSetReviewMark of Guid * ReviewMarkTarget
    | RunSetReviewMark of Guid * ReviewMarkTarget
    | ReviewMarkSet of Guid * ReviewMarkTarget * Result<ReviewMarkOutcome, CallFailure>

    // ============================================
    // Wisch nach rechts: geprüft, mit Rückgängig (ledger-th36h)
    // ============================================

    /// Wisch nach rechts an einer Karte (Handy). Wirkt nur auf eine zu prüfende Zeile.
    | StartSwipeReviewed of Guid
    | RunSwipeReviewed of Guid
    /// Antwort auf die Geste; der Payee ist festgehalten, bevor die Zeile die Liste
    /// verlässt (zweite Zeile der Meldung).
    | SwipeReviewedDone of Guid * payee: string option * Result<ReviewMarkOutcome, CallFailure>
    /// Klick auf "Rückgängig" im Toast: stellt den Vorzustand aus der Antwort wieder her.
    | StartUndoReviewMark of Guid * ReviewMarkState
    | RunUndoReviewMark of Guid * ReviewMarkState
    | ReviewMarkRestored of Guid * ReviewMarkState * Result<ReviewMarkOutcome, CallFailure>

    // ============================================
    // Kategorie ändern im Detail (ledger-sfab0, ADR 0055)
    // ============================================
    // Dieselbe Teilung wie beim Prüfvermerk (ADR 0020): `Start...` ist rein, `Run...` ruft
    // den Proxy auf.

    /// Pfeil an der Kategorie im Detail: öffnet den Picker, wenn die Buchung änderbar ist.
    | OpenCategoryPicker of Guid
    | CloseCategoryPicker
    /// Lädt die Vorschläge zum Payee (ein Aufruf je Öffnung).
    | RunLoadCategorySuggestions of Guid * payee: string * current: YnabCategoryId option
    | CategorySuggestionsLoaded of Guid * Result<YnabCategoryId list, string>
    /// Klick im Picker.
    | StartSetEntryCategory of Guid * YnabCategoryId option
    | RunSetEntryCategory of Guid * YnabCategoryId option
    | EntryCategorySet of Guid * YnabCategoryId option * Result<CategoryChangeOutcome, CallFailure>
    /// "Rückgängig" im Toast: der alte Stand geht über denselben Schreibweg zurück.
    | StartUndoCategory of Guid * CategoryChoice option
    | RunUndoCategory of Guid * CategoryChoice option
    | EntryCategoryRestored of Guid * CategoryChoice option * Result<CategoryChangeOutcome, CallFailure>
    /// Ein Konto im Picker des Details (ledger-qvjvs): die Buchung wird ein Übertrag auf dieses
    /// Konto. `undo` heißt: der Aufruf ist die Rücknahme aus dem Toast, ohne neues "Rückgängig".
    | StartSetEntryTransfer of Guid * LedgerAccountId * undo: bool
    | RunSetEntryTransfer of Guid * LedgerAccountId * undo: bool
    | EntryTransferSet of Guid * LedgerAccountId * undo: bool * Result<CategoryChangeOutcome, CallFailure>

    // ============================================
    // Split-Editor im Detail (ledger-pafkp, ADR 0058)
    // ============================================
    // Dieselbe Teilung wie bei der Kategorie (ADR 0020): `Start...` ist rein, `Run...` ruft den Proxy.

    /// "Aufteilen", "Ändern" oder der Pfeil an der Kategorie einer Split-Buchung: öffnet den
    /// Editor, wenn die Sperren es erlauben.
    | OpenSplitEditor of Guid
    /// "Abbrechen", Esc oder Schließen des Details: verwirft den Entwurf.
    | CloseSplitEditor
    | RunLoadTransferTargets
    // ============================================
    // Neue Buchung (ledger-at63w)
    // ============================================
    /// "+ Buchung": öffnet das Formular und lädt die Vorbelegung. Ein Konto im Filter des Kassenbuchs ist vorbelegt.
    | OpenCapture
    /// "+ Buchung" auf der Übersicht (ledger-ea70s): wie `OpenCapture`, aber ohne Kontofilter, das Quick-Add-Konto
    /// ist vorbelegt.
    | OpenCaptureUnfiltered
    | CloseCapture
    /// „Weiter eingeben“, Esc oder Klick neben die Frage „Angefangene Buchung verwerfen?“ (ledger-p2pgd): nur die Frage
    /// schließt, das Formular bleibt, das gewünschte Detail öffnet nicht.
    | KeepCaptureInput
    /// „Verwerfen“ in dieser Frage: das Formular schließt, das gewünschte Detail öffnet.
    | DiscardCaptureInput
    /// Der Fokus geht nach „Weiter eingeben“ zurück ins Betragsfeld des Formulars.
    | FocusCaptureAmount
    /// Die Id der Buchung für das gerade geöffnete Formular (ledger-h5d5q), aus einem Effekt beim Öffnen.
    | CaptureIdDrawn of Guid
    | RunLoadCaptureDefaults
    /// "Erneut versuchen" nach einer gescheiterten Vorbelegung.
    | RetryCaptureDefaults
    | CaptureDefaultsLoaded of Result<LedgerBookingDefaults, string>
    | SetCaptureDirection of isOutflow: bool
    | SetCaptureAmount of string
    | SetCapturePayee of string
    /// Das Payee-Feld verliert den Fokus: die Kategorie zum Payee wird geholt.
    | CommitCapturePayee
    | RunLoadCapturePayeeCategory of payee: string
    | CapturePayeeCategoryLoaded of payee: string * Result<YnabCategoryId option, string>
    /// Jede Eingabe im Datumsfeld, auch leer oder ungültig (ledger-h5d5q), sowie „Heute“ und „Gestern“.
    | SetCaptureDate of Client.DesignSystem.DateField.DateEntry
    | SetCaptureMemo of string
    | ApplyCaptureTemplate of LedgerBookingTemplate
    | OpenCapturePicker of Capture.CapturePicker
    | CloseCapturePicker
    | ChooseCaptureAccount of Guid
    | ChooseCaptureTarget of LedgerBookingTarget option
    /// "Buchung anlegen": prüft im Client und startet den Aufruf, gesperrt solange er läuft.
    | SubmitCapture
    /// Abgelehntes "Buchung anlegen" wegen des Betrags: Fokus ins Betragsfeld, Meldung ins Bild (ledger-vf6z5).
    | RevealCaptureAmountError
    /// Abgelehntes "Buchung anlegen" nur wegen des Datums: Fokus ins Datumsfeld, Hinweis ins Bild (ledger-h5d5q).
    | RevealCaptureDateError
    | RunSubmitCapture of LedgerBookingRequest
    | CaptureSubmitted of Result<LedgerBookingCreated, CallFailure>
    /// "Rückgängig" an der Rückmeldung nach dem Anlegen.
    | StartDiscardCaptured of Guid
    | RunDiscardCaptured of Guid
    | CapturedDiscarded of Guid * Result<unit, CallFailure>
    /// "Buchung löschen" im Detail (ledger-z6sya, ADR 0092).
    | StartDeleteEntry of Guid
    | RunDeleteEntry of Guid
    | EntryDeleteFinished of Guid * Result<unit, CallFailure>
    /// "Rückgängig" an der Rückmeldung nach dem Löschen.
    | StartRestoreDeletedEntry of Guid
    | RunRestoreDeletedEntry of Guid
    | EntryRestoreFinished of Guid * Result<unit, CallFailure>
    /// Das Kassenbuch ist verlassen (andere Seite als Liste, Buchung und Regeln): die Zeile am Platz endet (ledger-k68sd).
    | LedgerLeft
    | TransferTargetsLoaded of generation: int * Result<TransferTargetView list, string>
    | AddSplitLine
    | RemoveSplitLine of int
    | SetSplitLineAmount of int * string
    | SetSplitLineMemo of int * string
    /// Knopf "Rest" an der Zeile.
    | FillSplitLineRest of int
    /// Knopf "Barabhebung": belegt die erste Zeile ohne Ziel mit dem Übertrag aufs Bar-Konto
    /// oder hängt eine an. Das Ziel löst die Ansicht aus Quick-Add-Konto und Konto-Liste auf.
    | StartSplitCashback of SplitTarget option
    /// Das Quick-Add-Konto aus den Settings des Root übernehmen (der Root fängt die Nachricht ab).
    | LoadQuickAddAccount
    | OpenSplitTargetPicker of int
    | CloseSplitPicker
    /// Wahl im Kategorie-Picker einer Zeile; `None` ist "Ohne Kategorie".
    | SelectSplitCategory of int * YnabCategoryId option
    | SelectSplitAccount of int * LedgerAccountId
    /// "Speichern" im Editor.
    | StartSaveSplits
    | RunSaveSplits of Guid * TransactionSplit list
    | SplitsSaved of Guid * TransactionSplit list * Result<CategoryChangeOutcome, CallFailure>
    /// "Rückgängig" im Toast: stellt über denselben Schreibweg die Zeilen vor dem Speichern her.
    | StartUndoSplit of Guid * TransactionSplit list
    | RunUndoSplit of Guid * TransactionSplit list
    | SplitsRestored of Guid * TransactionSplit list * Result<CategoryChangeOutcome, CallFailure>
    /// Holt eine Buchung neu, wenn der Server mehr geändert hat, als der Client selbst einträgt (Übertrag, andere
    /// Seite, „Ist neu“).
    | RunRefreshEntry of Guid
    /// `basis` ist die Zeile beim Start der Abfrage. Hat sie sich seitdem geändert, ist die
    /// Antwort veraltet. `seen` ist `BrokenCalls` beim Start: nur ein nach dem Abbruch begonnenes Lesen klärt ihn
    /// (ledger-y73w7).
    | EntryRefreshed of Guid * seen: int * basis: LedgerEntryView option * Result<LedgerEntryView option, string>
    /// Liest die Buchung nach einem gescheiterten Befehl zur Rückfrage neu, erst nach der Antwort die Zähler (ledger-p2hd0).
    | RunRereadQuestion of Guid
    | QuestionReread of Guid * seen: int * basis: LedgerEntryView option * Result<LedgerEntryView option, string>
    /// Die Route `#/ledger/entry/<id>` wurde betreten: Buchung holen, auch wenn sie nicht in der
    /// geladenen Liste steht (budgeting-m1bce).
    | OpenRouteEntry of Guid
    | RouteEntryLoaded of Guid * Result<LedgerEntryView option, string>
    /// Die Route wurde verlassen: die Buchung bleibt beim nächsten Besuch nicht offen.
    | LeaveRouteEntry of RouteLeftFor

    // ============================================
    // Rückfrage an einen Nutzer (ledger-p2hd0)
    // ============================================
    // Dieselbe Teilung wie bei der Kategorie (ADR 0020): `Start...` ist rein, `Run...` ruft den Proxy.

    /// Der Chip „An dich“ bzw. „An <Name>“ wurde angetippt: setzt den Filter auf diesen Nutzer oder nimmt ihn weg und lädt
    /// ab Seite 0 neu.
    | ToggleQuestionFilter of UserId
    /// „Fragen“ ab drei Nutzern: öffnet oder schließt die Auswahl an dieser Stelle.
    | ToggleAskMenu of AskMenuPlace
    | CloseAskMenu
    /// Fragen, „Erledigt“ oder „Frage zurücknehmen“ an einer Buchung.
    | StartQuestion of Guid * QuestionCommand
    | RunQuestion of Guid * QuestionCommand
    | QuestionAnswered of Guid * QuestionCommand * Result<QuestionOutcome, CallFailure>
    /// „Rückgängig“: die frühere Frage gilt wieder.
    | StartUndoQuestion of QuestionUndo
    | RunUndoQuestion of QuestionUndo
    | QuestionUndone of QuestionUndo * Result<QuestionOutcome, CallFailure>
    /// Fragen bzw. „Frage zurücknehmen“ für die Auswahl: sperrt die Sammelaktionen und stößt den Aufruf an.
    | StartQuestionBatch of QuestionBatchCommand
    | RunQuestionBatch of ReviewMarkBatchSelection * QuestionBatchCommand
    | QuestionBatchDone of QuestionBatchCommand * Result<QuestionBatchOutcome, CallFailure>
    /// Das gemeinsame „Rückgängig“ der Auswahl.
    | StartUndoQuestionBatch of QuestionUndo list
    | RunUndoQuestionBatch of QuestionUndo list
    | QuestionBatchUndone of Result<QuestionBatchOutcome, CallFailure>
    /// Die Karte "Budget nach dem Wechsel" läuft ab (nur die mit dieser Version).
    | CategoryCardExpired of version: int
    /// Das Leuchten des Felds der Bestätigung mit dieser Nummer ist vorbei (ledger-p5y9s).
    | DetailNoteFlashEnded of version: int

    // Regel aus der Buchung (ledger-hg5m5)
    /// „Regel anlegen“ im Detail, auf der Karte beim Durchgehen oder „Anlegen“ im Angebot.
    | RuleFromEntryRequested of Guid
    /// „Jeden Monat erwarten“ an einer Buchung (budgeting-sctz7).
    | ExpectFromEntryRequested of Guid
    /// Fragt den Server, ob die Regeln der Buchung schon diese Kategorie geben (`ruleVerdictFor`).
    | RunCheckRuleOffer of Guid * entry: RuleSubject * YnabCategoryId
    | RuleOfferChecked of Guid * entry: RuleSubject * YnabCategoryId * Result<RuleVerdict, string>
    /// Das × am Angebot.
    | RuleOfferDismissed
    /// „Ändern“ am neuen Preis, auch „Erneut“ (categorization-gkrpn).
    | StartRuleAmountChange
    /// „Rückgängig“ danach.
    | StartUndoRuleAmount
    /// Setzt den Betrag der Regel, hin wie zurück.
    | RunSetRuleAmount of Guid * RuleId * EntryRules.RuleAmountMove
    | RuleAmountSet of Guid * RuleId * EntryRules.RuleAmountMove * Result<unit, EntryRules.RuleAmountError>

    // Wahl der Regel bei einem Konflikt (ADR 0128, categorization-gkrpn)
    /// Eine Regel auf der Karte ist getippt: erst die Kategorie, dann der Vorrang.
    | StartRuleChoice of EntryRules.RuleChoice
    /// „Erneut“, wenn nur der Vorrang fehlt.
    | RetryRulePrecedence of Guid
    /// „Rückgängig“ an der Wahl: erst der Vorrang, dann die Kategorie.
    | StartUndoRuleChoice of Guid
    /// `before`: was vor dem ersten Versuch galt, falls schon bekannt.
    | RunSetRulePrecedence of Guid * winner: RuleId * losers: RuleId list * before: RulePrecedence list option
    | RulePrecedenceSet of Guid * before: RulePrecedence list option * Result<unit, CallFailure>
    | RunUndoRulePrecedence of Guid * PrecedenceUndo
    | RulePrecedenceUndone of Guid * Result<unit, CallFailure>
    /// Trefferzahl und Summe neu holen, solange die Reihenfolge veraltet ist.
    | RunRefreshTotals
    | TotalsRefreshed of generation: int * totals: int * Result<LedgerEntryPage, string>

    // ============================================
    // Auswahl mit Summe (ledger-r1d2f)
    // ============================================

    /// Langes Drücken auf eine Zeile (Handy): startet den Modus mit genau dieser Zeile.
    | StartSelectionMode of Guid
    /// Tipp auf Zeile oder Kästchen im Modus (Handy): wählt aus bzw. ab.
    | ToggleRowSelected of Guid
    /// Klick auf das Kästchen einer Zeile (PC). Mit Shift wählt er die Spanne zwischen
    /// Anker und Zeile, ohne Shift wählt er die Zeile aus bzw. ab und setzt den Anker.
    | ClickRowCheckbox of Guid * shift: bool
    /// "Alle" in der Handy-Leiste: der ganze Treffer, nochmal leert die Auswahl.
    | ToggleSelectAll
    /// Kopfzeilen-Kästchen (PC): leer oder Strich wählt den ganzen Treffer, Haken leert.
    | ToggleHeaderCheckbox
    /// "Auswahl aufheben": leert die Auswahl und beendet den Modus.
    | ClearSelection
    /// Klick auf eine Zeile mit Strg/Cmd (`ToggleRow`) oder Umschalt (`RangeToRow`) am PC (ledger-cnaz3, §7.7):
    /// Strg/Cmd nimmt die Zeile in die Auswahl oder heraus, Umschalt wählt den Bereich ab dem Anker.
    | ClickRowWithModifier of Guid * RowClickModifier
    /// Umschalt+↑↓ (ledger-cnaz3): die Markierung rückt eine Zeile weiter, beide Zeilen kommen in die Auswahl.
    | ExtendSelection of delta: int

    // ============================================
    // "Geprüft" für die ganze Auswahl (ledger-nhwrt)
    // ============================================

    /// "Geprüft" in der Auswahl-Leiste: sperrt die Aktion und stößt den Stapel-Aufruf an.
    | StartReviewMarkBatch
    /// Der Stapel-Aufruf mit der Auswahl (Ids oder Treffer-Anfrage plus Ausnahmen).
    | RunReviewMarkBatch of ReviewMarkBatchSelection
    | ReviewMarkBatchDone of Result<ReviewMarkBatchOutcome, CallFailure>
    /// Klick auf "Rückgängig" im Toast: stellt die Vorzustände des Stapels wieder her.
    | StartUndoReviewMarkBatch of ReviewMarkBatchChange list
    | RunUndoReviewMarkBatch of ReviewMarkBatchChange list
    /// Antwort, mit den Vorzuständen, auf die die Zeilen zurückgehen.
    | ReviewMarkBatchRestored of ReviewMarkBatchChange list * Result<ReviewMarkBatchOutcome, CallFailure>

    // ============================================
    // Tastaturfokus und Taste G (ledger-rjb8w, PC)
    // ============================================

    /// Pfeil auf/ab oder K/J: bewegt die Fokuszeile um `delta` Zeilen (+1 ab, -1 auf).
    | MoveFocus of delta: int
    /// Taste G (Geprüft) oder Umschalt+G (Ungeprüft) auf der Fokuszeile.
    | ReviewKeyPressed of ReviewMarkTarget
    /// Enter auf der markierten Zeile (ledger-q1hw2): öffnet das Detail.
    | OpenFocusedDetail
    /// Leertaste auf der markierten Zeile (ledger-w4vte): nimmt sie in die Auswahl oder
    /// heraus, wie ein Klick auf ihr Kästchen.
    | ToggleFocusedSelected
    /// Taste L (ledger-cnaz3, ledger-p2hd0): „<Name> fragen“ für die Auswahl oder, ohne Auswahl, für die markierte Zeile;
    /// ab drei Nutzern öffnet sie die Auswahl „Fragen“.
    | AskKeyPressed
    /// Taste „/“ (ledger-cnaz3): der Fokus springt in die Suche.
    | FocusSearch

    // ============================================
    // "Kategorie setzen" für die ganze Auswahl (ledger-w29y6)
    // ============================================

    /// "Kategorie setzen" in der Leiste: öffnet den Picker (nur mit nicht leerer Auswahl),
    /// ein zweiter Klick schließt ihn.
    | ToggleBatchCategoryPicker
    | CloseBatchCategoryPicker
    /// Wahl im Picker (`None`: ohne Kategorie): sperrt die Aktionen und stößt den Aufruf an.
    | StartCategoryBatch of YnabCategoryId option
    /// Der Sammel-Aufruf mit der Auswahl und der Ziel-Kategorie.
    | RunCategoryBatch of ReviewMarkBatchSelection * YnabCategoryId option
    | CategoryBatchDone of YnabCategoryId option * Result<CategoryBatchOutcome, CallFailure>
    /// Klick auf "Rückgängig" im Toast: ein Sammel-Befehl je Gruppe gleicher vorheriger Kategorie.
    | StartUndoCategoryBatch of CategoryBatchChange list
    | RunUndoCategoryBatch of (CategoryChoice option * Guid list) list
    /// Die Antworten der Gruppen der Rücknahme, je mit der Kategorie, auf die sie zurückstellte.
    | CategoryBatchRestored of (CategoryChoice option * Result<CategoryBatchOutcome, CallFailure>) list

    /// Esc (ledger-q1hw2, Kette ledger-w4vte): schließt genau eine Stufe, erst das offene
    /// Popover, dann das Detail, dann die Auswahl.
    | EscapePressed
    /// Esc mit dem Fokus in einem Feld: wie `EscapePressed`, nur verlässt es in „Neue Buchung“ erst das Feld
    /// (Roman, 2026-11-15, `captureEscapeFor`).
    | EscapePressedInField
    /// Verlässt das Feld mit dem Fokus (Esc im Feld von „Neue Buchung“). Nur dieser Schritt berührt das DOM.
    | BlurFocusedField

    // ============================================
    // Durchgehen (ledger-v6s7c)
    // ============================================

    /// Die Seite „Durchgehen“ öffnet: die Schlange lädt neu.
    | ReviewOpened
    /// Die Seite „Fragen an dich“ öffnet (ledger-g6jy5): dasselbe Durchgehen mit den offenen Fragen an den Nutzer.
    | QuestionsOpened
    /// Die Seite wird verlassen: Karte, Picker und Detail schließen.
    | ReviewLeft
    /// Lädt die Schlange; die Zahl ist die Generation des Öffnens (`ReviewGeneration`).
    | RunLoadReviewQueue of generation: int
    /// Die Schlange mit den Konflikten der Regeln; lassen sich nur die nicht lesen, sind es keine.
    | ReviewQueueLoaded of generation: int * EntryRuleConflict list * Result<LedgerEntryView list, string>
    /// Tipp auf eine Nachricht, während „Fragen an dich“ schon offen ist (ledger-fkbqw): neue Fragen kommen hinten dazu.
    | NewQuestionsNeeded
    | NewQuestionsLoaded of generation: int * basis: Map<Guid, Guid option> * Result<LedgerEntryView list, string>
    /// Die gezeigte Karte wird neu gelesen; eine inzwischen geprüfte oder gelöschte übersprungen.
    | RunReviewRefresh of Guid
    | ReviewEntryRefreshed of Guid * seen: int * basis: LedgerEntryView option * Result<LedgerEntryView option, string>
    | RunReviewSuggestions of Guid * string
    | ReviewSuggestionsLoaded of Guid * payee: string * Result<YnabCategoryId list, string>
    /// Die schon vorhandene Buchung zur Duplikat-Karte wird gelesen.
    | RunReviewMatch of Guid
    | ReviewMatchLoaded of Guid * Result<LedgerEntryView option, string>
    /// „Passt, weiter“: der Prüfvermerk, danach die nächste Karte.
    | ReviewConfirm
    | RunReviewConfirm of Guid
    | ReviewConfirmed of Guid * Result<ReviewMarkOutcome, CallFailure>
    /// „Später“: weiter, die Buchung bleibt ungeprüft.
    | ReviewSkip
    /// Der Knopf „<Name> fragen“ bzw. „Fragen“ (öffnet die Auswahl) oder „Frage zurücknehmen“ auf der Karte.
    | ReviewAsk
    /// Fragen (weiter), „Erledigt“ und „Frage zurücknehmen“ (die Karte bleibt).
    | ReviewQuestion of QuestionCommand
    /// K: die Kategorieauswahl der Karte.
    | ReviewOpenCategory
    /// Ein Vorschlag unter dem Feld.
    | ReviewPickSuggestion of YnabCategoryId
    /// „Ist neu“ auf der Duplikat-Karte.
    | ReviewConfirmNew
    | RunReviewConfirmNew of Guid
    | ReviewConfirmedNew of Guid * Result<unit, CallFailure>
    /// „Ist doppelt, verwerfen“ auf der Duplikat-Karte.
    | ReviewDiscard
    | RunReviewDiscard of Guid
    | ReviewDiscarded of Guid * Result<unit, CallFailure>
    /// „Rückgängig“ nach dem Verwerfen: die Buchung wartet wieder, ihre Karte steht wieder da.
    | StartRestoreDiscardedDuplicate of Guid
    | RunRestoreDiscardedDuplicate of Guid
    | DiscardedDuplicateRestored of Guid * Result<unit, CallFailure>
    /// „Rückgängig“ am Hinweis auf Karte oder Detail (ledger-xbgv2): der Import ersetzt die Gegenbuchung nicht mehr und
    /// wartet als „doppelt?“.
    | StartRevokeCounterpartTakeover of Guid
    | RunRevokeCounterpartTakeover of Guid
    | CounterpartTakeoverRevoked of Guid * Result<unit, CallFailure>
    /// „Details“: das Buchungs-Detail über der Karte.
    | ReviewShowDetails
    /// Link „Aufteilen“ unter dem Feld „Kategorie“, das Feld „Aufgeteilt“ oder Taste A (ledger-cyd1t): das Detail der
    /// Karte mit offenem Split-Editor, in einem Schritt.
    | ReviewOpenSplit
    /// Ende eines Wischs auf der Karte, mit dem Weg in Pixeln (waagrecht, senkrecht).
    | ReviewSwiped of dx: float * dy: float
    /// Eine Taste am PC (ohne Fokus in einem Feld).
    | ReviewKey of ReviewKeyAction
    /// „Rückgängig“ in der Zeile der letzten Aktion oder Taste Z.
    | ReviewUndoLast
    /// „Erneut“ in der Zeile der letzten Aktion.
    | ReviewRetryLast
    /// „Rückgängig“ an der Bestätigung unter dem Feld „Kategorie“ der Karte (ledger-mf2bg).
    | ReviewUndoField
    /// Das Leuchten des Felds „Kategorie“ der Karte endet, nur für die Bestätigung mit dieser Nummer.
    | ReviewFieldFlashEnded of stamp: int

/// Was Esc bei offenem Formular „Neue Buchung“ tut, im Dialog wie im Panel: erst die offene Auswahl darin schließen,
/// dann das Formular wie „Abbrechen“. Das Popover der Kategorie behandelt Esc selbst und hält das Ereignis an. Während
/// „Buchung anlegen“ läuft, bleibt das Formular offen (`CloseCapture` prüft `Saving`).
let captureEscapeMsg (capture: Capture.CaptureState) : Msg =
    if capture.Picker.IsSome then CloseCapturePicker else CloseCapture

/// Was Esc in „Neue Buchung“ tut, je nachdem, ob der Fokus in einem Feld steht.
type CaptureEscape =
    /// Nur das Feld verlassen, das Formular bleibt offen.
    | LeaveField
    /// Eine Stufe schließen (`captureEscapeMsg`).
    | CaptureStep of Msg

/// Esc aus einem Feld verwirft den Entwurf nicht: es verlässt erst das Feld, erst das nächste Esc schließt
/// „Neue Buchung“ (Roman, 2026-11-15, nach dem Review zu design-system-gcpws). Eine offene Auswahl im Formular schließt
/// Esc wie bisher auch aus ihrem Suchfeld.
let captureEscapeFor (fromField: bool) (capture: Capture.CaptureState) : CaptureEscape =
    if fromField && capture.Picker.IsNone then LeaveField else CaptureStep (captureEscapeMsg capture)

/// Was die Kassenbuch-Liste kann (§7.8): Mehrfachauswahl, keine Tabs im Panel, eine Suche, in die nicht getippt
/// wird, weil G, L, J und K belegt sind; gesucht wird mit „/“ (F9, design-system-gcpws).
let ledgerListTraits : ListKeys.Traits =
    { MultiSelect = true; Tabs = false; Search = true; TypeToSearch = false }

/// Die eigenen Tasten der Kassenbuch-Liste vor der gemeinsamen Regel (F9): J/K bewegen den Fokus, G setzt
/// „Geprüft“, Umschalt+G „Ungeprüft“, L fragt den anderen Nutzer, Enter öffnet das Detail der markierten Zeile (ledger-q1hw2), die
/// Leertaste wählt sie (ledger-w4vte). Nur ohne Feldfokus; Enter und Leertaste auf einem Knopf oder Link bleiben
/// dessen eigene Aktivierung, sonst löste ein fokussierter Knopf zweimal aus (ADR 0053).
let private ledgerOwnKey (tagName: string) (key: string) : Msg option =
    match key with
    | "j" | "J" -> Some (MoveFocus 1)
    | "k" | "K" -> Some (MoveFocus -1)
    | "g" -> Some (ReviewKeyPressed Reviewed)
    | "G" -> Some (ReviewKeyPressed Unreviewed)
    | "l" | "L" -> Some AskKeyPressed
    | "Enter" when not (isActivatable tagName) -> Some OpenFocusedDetail
    | " " when not (isActivatable tagName) -> Some ToggleFocusedSelected
    | _ -> None

/// Die Tastenbelegung der Kassenbuch-Liste (PC): erst die eigenen Tasten (`ledgerOwnKey`), dann die gemeinsame Regel
/// aller Listen mit Panel (`ListKeys.actionFor`, design-system-gcpws): ↑↓ bewegen den Fokus (ohne Fokus ab der ersten
/// bzw. letzten Zeile, das entscheidet `MoveFocus`), Umschalt+↑↓ erweitert die Auswahl, „/“ springt in die Suche,
/// aus der Suche (`inSearch`) wirken die Pfeile auf die Liste (ADR 0087 Punkt 18), Esc schließt eine Stufe, auch aus
/// einem Feld. Welche Stufe, entscheidet die Kette in `EscapePressed` (Popover, Picker, Bearbeitung, neue Buchung,
/// Detail, Auswahl); für die Regel gelten Panel und Auswahl deshalb als offen. Mit Strg, Meta oder Alt löst nichts aus.
let keyCommandFor
    (tagName: string)
    (isContentEditable: bool)
    (inSearch: bool)
    (ctrlOrMeta: bool)
    (alt: bool)
    (shift: bool)
    (key: string)
    : Msg option =
    let command = ctrlOrMeta || alt
    let focus =
        if inSearch then ListKeys.InSearch
        elif isTypingTarget tagName isContentEditable then ListKeys.InTextField
        else ListKeys.Elsewhere
    let own =
        if command || focus <> ListKeys.Elsewhere then None else ledgerOwnKey tagName key
    match own with
    | Some msg -> Some msg
    | None ->
        let action =
            ListKeys.actionFor
                ledgerListTraits
                { Key = key
                  Focus = focus
                  Command = command
                  Shift = shift
                  Handled = false
                  LayerOpen = false
                  RowSelected = true
                  PanelOpen = true
                  SelectionActive = true }
        match action with
        | ListKeys.FirstRow
        | ListKeys.StepRow ListKeys.Forward -> Some (MoveFocus 1)
        | ListKeys.LastRow
        | ListKeys.StepRow ListKeys.Backward -> Some (MoveFocus -1)
        | ListKeys.ExtendSelection ListKeys.Forward -> Some (ExtendSelection 1)
        | ListKeys.ExtendSelection ListKeys.Backward -> Some (ExtendSelection -1)
        | ListKeys.FocusSearch -> Some FocusSearch
        | ListKeys.ClosePanel
        | ListKeys.ClearSelection -> Some (if focus = ListKeys.InTextField then EscapePressedInField else EscapePressed)
        | ListKeys.StepTab _
        | ListKeys.TypeIntoSearch
        | ListKeys.Leave -> None

/// Wohin eine Taste am PC auf Kassenbuch und Durchgehen geht (ledger-hg5m5).
type PageKeyTarget<'action> =
    /// Die Seite darunter behandelt die Taste.
    | PageAction of 'action
    /// Esc über dem offenen Formular aus der Buchung: eine Stufe zurück zur Buchung.
    | EntryFormBack

/// Ein offenes Formular aus einer Buchung liegt über Liste und Karte und bekommt die Tasten zuerst (§7.8
/// Punkt 6): ↑↓, J/K, G, Enter und Leertaste wirken nicht auf die verdeckte Seite, Esc führt genau eine Stufe zurück
/// zur Buchung. Ohne Formular gilt `pageAction`, die Taste der Seite. Rein.
let routePageKey (entryFormOpen: bool) (modifier: bool) (key: string) (pageAction: 'action option) : PageKeyTarget<'action> option =
    if not entryFormOpen then pageAction |> Option.map PageAction
    elif key = "Escape" && not modifier then Some EntryFormBack
    else None

/// Die Tasten der Kassenbuch-Liste mit Blick auf ein offenes Formular aus der Buchung (`keyCommandFor`, `routePageKey`).
let ledgerKeyFor
    (entryFormOpen: bool)
    (tagName: string)
    (isContentEditable: bool)
    (inSearch: bool)
    (ctrlOrMeta: bool)
    (alt: bool)
    (shift: bool)
    (key: string)
    : PageKeyTarget<Msg> option =
    routePageKey entryFormOpen (ctrlOrMeta || alt) key (keyCommandFor tagName isContentEditable inSearch ctrlOrMeta alt shift key)

/// Was die Seite nach oben meldet.
/// Scheiterte mit dieser Nachricht die laufende Abfrage der Route `#/ledger/entry/<id>`?
let routeEntryLoadFailed (pendingRoute: Guid option) (msg: Msg) : bool =
    match msg with
    | RouteEntryLoaded (entryId, Ok None)
    | RouteEntryLoaded (entryId, Error _) -> pendingRoute = Some entryId
    | _ -> false

type ExternalMsg =
    | NoOp
    | ShowToast of string * ToastType
    /// Ein Toast mit Schaltfläche (ledger-th36h: "Rückgängig").
    | ShowToastWithAction of string * ToastType * ToastAction
    /// Eine Meldung mit getrennter Aktion und Detail für den einen Meldungsplatz (ledger-gwr9j, ADR 0098).
    | PostFeedback of FeedbackNote
    /// Nimmt genau diese Meldung wieder weg, wenn sie noch dasteht, oder ersetzt sie durch `instead`: der unklare Stand ist
    /// neu gelesen (ledger-y73w7).
    | WithdrawFeedback of FeedbackNote * instead: FeedbackNote option
    /// Das Durchgehen ist zu Ende oder wird verlassen: zurück zur Übersicht (ledger-v6s7c).
    | LeaveReview
    /// Das Regel-Formular für diese Buchung öffnen, vorbelegt mit Payee und Kategorie (ledger-hg5m5). Memo und Betrag
    /// braucht die Zeile „Greift auf diese Buchung“ (categorization-enp54).
    | OpenRuleForEntry of entryId: Guid * entry: RuleSubject * categoryId: YnabCategoryId option
    /// Das Formular „Jeden Monat erwarten“ für diese Buchung öffnen, vorbelegt aus ihr (budgeting-sctz7).
    | OpenExpectedIncomeForEntry of LedgerEntryView
    /// Eine Buchung im Kassenbuch öffnen (Route der Buchung): „Zur Buchung ›“ am Hinweis „Kauf oder Verkauf nicht
    /// zugeordnet“ (ledger-qj7tk). Die Route wählt das Konto der Buchung und öffnet ihr Detail.
    | OpenEntry of entryId: Guid

// ============================================
// Meldungen der Liste (ledger-gwr9j, ADR 0098)
// ============================================

/// Die nächste Seite kam nicht: rot mit Grund und „Erneut“ (lädt sie noch einmal).
let loadMoreFailedFeedback (reason: string) : FeedbackNote =
    { failedFeedback "Nicht nachgeladen" reason with Act = Some { Label = retryLabel; Kind = RetryLoadMoreEntries } }

/// Das Nachladen im Hintergrund scheiterte, die Liste steht: gelb mit Grund und „Erneut“.
let refreshFailedFeedback (reason: string) : FeedbackNote =
    { feedbackNote FeedbackWarning "Liste nicht aktualisiert" (Some reason) with
        Act = Some { Label = retryLabel; Kind = RetryRefreshEntries } }

/// Die Meldung nach "Buchung anlegen" (ledger-gwr9j, Skizze 27): „✓ Angelegt“ mit „Rückgängig“.
let createdFeedback
    (created: LedgerBookingCreated)
    (payee: string option)
    (amount: decimal option)
    (inShownAccount: bool)
    : FeedbackNote =
    { Tone = FeedbackOk
      Action = "Angelegt"
      Detail = Some (Capture.createdDetail payee created.AccountName amount inShownAccount)
      Act = Some { Label = undoToastLabel; Kind = UndoCapturedBooking created.EntryId } }

// ============================================
// Available je Kategorie frisch halten (ledger-kwwxz, ADR 0055 Punkt 8)
// ============================================

/// Reine Nachlade-Entscheidung. Nie bei laufendem Abruf; sonst bei fehlendem Stand oder
/// einem Stand älter als zwei Minuten.
let shouldReloadCategories
    (categories: RemoteData<YnabCategory list>)
    (fetch: CategoriesFetch)
    (loadedAt: DateTime option)
    (now: DateTime)
    : bool =
    let fetching =
        match fetch with
        | CategoriesFetching _ -> true
        | CategoriesIdle -> false
    if fetching || RemoteData.isLoading categories then false
    else
        match loadedAt with
        | None -> true
        | Some at -> now - at > dataFreshness

/// Nachlade-Entscheidung über dem Kassenbuch-Modell.
let categoriesReloadDue (model: Model) (now: DateTime) : bool =
    shouldReloadCategories model.Categories model.CategoriesFetch model.CategoriesLoadedAt now

let private sameMonth (a: DateTime) (b: DateTime) = a.Year = b.Year && a.Month = b.Month

/// Schreibt Available nach einer Kategorieänderung lokal fort. Gilt nur für Buchungen im
/// Kalendermonat von `today` (YNABs `balance` ist der laufende Monat). Die alte Kategorie
/// verliert den Betrag der Buchung (Ausgabe −50 erhöht um 50), die neue bekommt ihn
/// (Ausgabe −50 senkt um 50). Kategorien ohne Available und "ohne Kategorie" (`None`)
/// bleiben unberührt. Der nächste Abruf überschreibt.
let shiftAvailable
    (entryDate: DateTime, amount: decimal, oldCategoryId: YnabCategoryId option, newCategoryId: YnabCategoryId option, today: DateTime)
    (categories: YnabCategory list)
    : YnabCategory list =
    if not (sameMonth entryDate today) then categories
    else
        categories
        |> List.map (fun c ->
            let delta =
                (if oldCategoryId = Some c.Id then -amount else 0m)
                + (if newCategoryId = Some c.Id then amount else 0m)
            match c.Available with
            | Some a when delta <> 0m -> { c with Available = Some { a with Amount = a.Amount + delta } }
            | _ -> c)

/// Zeilen der Karte: zuerst die alte, dann die neue Kategorie. Mit Zahlen nur für
/// Buchungen im laufenden Monat und Kategorien mit Available; sonst nur das Label.
/// "Ohne Kategorie" und unbekannte Ids ergeben keine Zeile.
let categoryChangeHint
    (entryDate: DateTime, amount: decimal, oldCategoryId: YnabCategoryId option, newCategoryId: YnabCategoryId option, today: DateTime)
    (categories: YnabCategory list)
    : CategoryChangeHintRow list =
    let shifted = shiftAvailable (entryDate, amount, oldCategoryId, newCategoryId, today) categories
    let text (m: Money) = Client.DesignSystem.Money.formatAmountText false true m.Amount m.Currency
    let row (id: YnabCategoryId option) =
        id
        |> Option.bind (fun i -> categories |> List.tryFind (fun c -> c.Id = i))
        |> Option.map (fun before ->
            let label = $"{before.GroupName}: {before.Name}"
            if sameMonth entryDate today then
                // `shiftAvailable` arbeitet per `List.map`, die Kategorie fehlt dort nie; sonst gilt der alte Stand.
                let after = shifted |> List.tryFind (fun c -> c.Id = before.Id) |> Option.defaultValue before
                { Label = label; OldText = before.Available |> Option.map text; NewText = after.Available |> Option.map text }
            else
                { Label = label; OldText = None; NewText = None })
    [ row oldCategoryId; row newCategoryId ] |> List.choose id

/// Fußzeile des Pickers: "Stand gerade eben", "Stand vor 3 Min" bis eine Stunde,
/// danach die Uhrzeit ("Stand 10:42").
let availableAgeLabel (loadedAt: DateTime) (now: DateTime) : string =
    let age = now - loadedAt
    let two (n: int) = (string n).PadLeft(2, '0')
    if age < TimeSpan.FromMinutes 1.0 then "Stand gerade eben"
    elif age < TimeSpan.FromHours 1.0 then $"Stand vor {int age.TotalMinutes} Min"
    else $"Stand {two loadedAt.Hour}:{two loadedAt.Minute}"

/// Der Name des Übertrags-Ziels für Detail und Toast (ledger-qvjvs): aus der Sicht „Übertragsziele“, sonst aus den
/// Kassenbuch-Konten (dort auch ein geschlossenes Ziel). `None`, wenn keine Liste das Konto kennt.
let transferAccountName (model: Model) (accountId: LedgerAccountId) : string option =
    let fromTargets =
        match model.TransferTargets with
        | Success targets -> targets |> List.tryFind (fun t -> t.AccountId = accountId) |> Option.map (fun t -> t.Name)
        | _ -> None
    let fromLedger () =
        let (LedgerAccountId id) = accountId
        match model.Accounts with
        | Success view -> view.Accounts |> List.tryFind (fun a -> a.Id = id) |> Option.map (fun a -> a.Name)
        | _ -> None
    fromTargets |> Option.orElseWith fromLedger

/// Die Kategorie-Zeile eines Übertrags im Detail: "Übertrag → <Konto>", ohne bekannten Namen
/// nur "Übertrag" (ledger-qvjvs, Prototyp Version 17).
let transferCategoryLabel (model: Model) (entry: LedgerEntryView) : string option =
    if entry.CategoryId.IsSome || not (List.isEmpty entry.Splits) || not entry.IsTransfer then
        None
    else
        match entry.TransferAccountId |> Option.bind (transferAccountName model) with
        | Some name -> Some $"Übertrag → {name}"
        | None -> Some "Übertrag"

/// Das Quick-Add-Konto, wenn es bekannt ist. Solange es lädt oder gescheitert ist, hat die Übertrag-Zeile der
/// Barabhebung kein Ziel und bleibt wählbar (ledger-pz028).
let quickAddAccountOf (model: Model) : YnabAccountId option =
    match model.QuickAddAccount with
    | Success account -> account
    | NotAsked | Loading | Failure _ -> None

/// Läuft ein Nachladen im Hintergrund (ledger-ct3cx)? Solange ruht „Weitere laden“.
let refreshRunning (model: Model) : bool =
    match model.ListActivity with
    | Refreshing _ -> true
    | ListIdle | LoadingMorePage | LoadingMoreThenRefresh -> false

/// Läuft „Weitere laden“ (auch mit wartendem Nachladen)? Solange steht das Skeleton am Ende der Liste.
let nextPageLoading (model: Model) : bool =
    match model.ListActivity with
    | LoadingMorePage | LoadingMoreThenRefresh -> true
    | ListIdle | Refreshing _ -> false

// ============================================
// Bestätigung am Feld: wohin und was beim Schließen (ledger-p5y9s, ADR 0098)
// ============================================

/// Wohin die Rückmeldung einer Aktion im Detail geht (Kategorie, Übertrag, Aufteilung, Memo, Betrag, Payee, Rückfrage).
type DetailNoteRoute =
    /// Das Detail dieser Buchung steht offen (Sheet oder Panel, im Durchgehen mit „Details“): unter dem Feld.
    | NoteAtField
    /// Die Karte des Durchgehens ohne „Details“: wie bisher (ledger-pz5wv regelt sie).
    | NoteOnReviewCard
    /// Das Detail ist zu, als die Antwort kam: in die Leiste, am PC in den Toast.
    | NoteInBar

/// Wohin die Rückmeldung zu dieser Buchung jetzt geht. Rein.
let detailNoteRoute (model: Model) (entryId: Guid) : DetailNoteRoute =
    if detailShows model entryId then NoteAtField
    elif isReviewCard model entryId then NoteOnReviewCard
    else NoteInBar

/// Die Bestätigung als Meldung der Leiste (am PC der Toast): Aktion, Payee oder Grund, „Rückgängig“ wie am Feld.
let detailNoteBar (note: DetailNote) : FeedbackNote =
    { Tone = note.Tone
      Action = note.BarAction
      Detail = note.BarDetail
      Act = note.Undo |> Option.map (fun kind -> { Label = undoToastLabel; Kind = kind }) }

/// Die Bestätigung aus „Details“ als Zeile unter „Passt, weiter“ (ledger-pz5wv Abschnitt 5): Text wie in der Leiste,
/// „Rückgängig“ wie am Feld. Rein.
let withDetailNoteLine (note: DetailNote) (review: ReviewSession) : ReviewSession =
    let line =
        { EntryId = note.EntryId
          Kind = LastFromDetail (note.BarAction, note.BarDetail |> Option.defaultValue "")
          Payee = None
          Outcome = LastDone
          Act = note.Undo |> Option.map LastFieldUndo }
    let stamp = review.Clock + 1
    { review with Last = Some line; Clock = stamp; LastStamp = stamp }

/// Detail schließt mit offener Bestätigung (Entscheidung Roman 2026-11-19): steht ihre Buchung nicht mehr im Detail,
/// endet sie. Trägt sie „Rückgängig“, wandert sie in die Leiste (am PC in den Toast), außer der Schritt meldet selbst
/// etwas (eine neue Aktion ersetzt sie). Im Durchgehen gibt es keinen Toast (ledger-pz5wv Abschnitt 5): dort wandert sie
/// in die Zeile unter „Passt, weiter“, mit „Rückgängig“ wie am Feld. Ohne „Rückgängig“ (Fehler) endet sie
/// still. Rein.
let handOverDetailNote (model: Model, external: ExternalMsg) : Model * ExternalMsg =
    match model.DetailNote with
    | Some note when not (detailShows model note.EntryId) ->
        let cleared = { model with DetailNote = None }
        match external, note.Undo, cleared.Review with
        | NoOp, Some _, Some review -> { cleared with Review = Some (withDetailNoteLine note review) }, NoOp
        | NoOp, Some _, None -> cleared, PostFeedback (detailNoteBar note)
        | _ -> cleared, external
    | _ -> model, external

/// Die Bestätigung unter diesem Feld der Buchung, falls eine steht.
let detailNoteAt (model: Model) (entryId: Guid) (field: DetailNoteField) : DetailNote option =
    model.DetailNote |> Option.filter (fun note -> note.EntryId = entryId && note.Field = field)

/// Die Nachricht hinter „Rückgängig“ am Feld: dieselbe wie früher im Toast (`State.toastActionMsg`).
let detailNoteUndoMsg (kind: ToastActionKind) : Msg option =
    match kind with
    | UndoCategory (entryId, previous) -> Some (StartUndoCategory (entryId, previous))
    | UndoTransfer (entryId, account) -> Some (StartSetEntryTransfer (entryId, account, true))
    | UndoSplit (entryId, restore) -> Some (StartUndoSplit (entryId, restore))
    | UndoMemo (entryId, previous) -> Some (StartUndoMemo (entryId, previous))
    | UndoAmount (entryId, previous) -> Some (StartUndoAmount (entryId, previous))
    | UndoPayee (entryId, previous) -> Some (StartUndoPayee (entryId, previous))
    | UndoQuestion undo -> Some (StartUndoQuestion undo)
    | _ -> None
