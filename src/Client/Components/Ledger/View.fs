/// Die Kassenbuch-Seite (ledger-q5w9c, seitenweise Liste und Kontostaende-Leiste
/// ledger-b1xwe): Kontostaende oben, darunter die Buchungsliste eines Kontos oder
/// aller Konten, mit Herkunfts-Badge und Historie je Buchung.
///
/// Ausschliesslich Design-System-Komponenten und Tokens (Styleguide-Gate
/// `design-system-001`); keine Inline-Farben, kein selbstgebautes Overlay — die
/// Historie liegt im `BottomSheet` des DS, das die Visual-Viewport- und
/// Click-Commit-Mechanik aus ADR 0005 bereits mitbringt.
module Components.Ledger.View

open System
open Fable.Core
open Feliz
open Shared.Domain
open Types
open Components.Ledger.Types
open Client.DesignSystem

/// Der Split-Editor: Bausteine im Design-System, Rechnung und Entwurf im Kassenbuch. Die Namen
/// sind getrennt, weil beide Module `SplitEditor` heißen.
module SplitUi = Client.DesignSystem.SplitEditor
module SplitLogic = Components.Ledger.SplitEditor

// ============================================
// Formatierung
// ============================================

/// Die Datumsformate hier sind feste numerische Format-Strings ("dd.MM.yyyy",
/// "HH:mm"): Punkt und Doppelpunkt kommen aus dem Format, nicht aus der Kultur.
/// Deshalb genügt die invariante Kultur, im Browser (Fable) wie unter `dotnet test`,
/// das wie der Server-Container ohne Kulturdaten läuft (`InvariantGlobalization` in
/// Tests.fsproj, dort gibt es "de-DE" nicht). Bewusst *keine* gemeinsame
/// Modul-Konstante: ein Top-Level-`let`-Wert würde beim ersten Zugriff das gesamte
/// Modul initialisieren (F# "startup code"), inklusive der `Badge.view`-Werte weiter
/// unten in dieser Datei; unter `dotnet test` (kein Fable/Feliz-Laufzeitkontext)
/// reißt das eine bestehende `Client.DesignSystem.Badge`-Feliz-Prop in eine
/// `InvalidCastException`. Der Name bleibt, weil das Ergebnis deutsch geschrieben ist.
let private germanCulture () = System.Globalization.CultureInfo.InvariantCulture

/// Volles Datum, fuer die Historie/das Detail (AC3: "das volle Datum bleibt im
/// Detail sichtbar").
let private formatDateFull (d: DateTime) = d.ToString("dd.MM.yyyy", germanCulture ())

let private formatDateTime (d: DateTime) = d.ToLocalTime().ToString("dd.MM.yyyy HH:mm", germanCulture ())

/// Das Datum einer Buchung in der Liste (AC3): `Heute`, `Gestern`, sonst `08.09.`
/// ohne Jahr. Pure Funktion mit explizitem `today`, damit sie ohne Systemzeit-Mocking
/// testbar ist (`LedgerViewTests`); `formatDate` bindet sie an `DateTime.Today` fuer
/// die eigentliche Seite.
let formatEntryDate (today: DateTime) (d: DateTime) : string =
    match (d.Date - today.Date).Days with
    | 0 -> "Heute"
    | -1 -> "Gestern"
    | _ -> dayMonthText d

let private formatDate (d: DateTime) = formatEntryDate DateTime.Today d

/// Tagesgruppen gibt es nur bei Sortierung nach Datum, in beiden Richtungen (ledger-bn913).
/// Jede andere Sortierung macht die Liste flach.
let usesDayGroups (sort: LedgerSort) : bool = sort.Field = SortByDate

/// Die Sortierrichtung des Kopfs `field` für die Tabelle: nur der aktive Kopf trägt eine.
let headerSortDirection (sort: LedgerSort) (field: LedgerSortField) : Table.SortDirection =
    if sort.Field <> field then Table.Unsorted
    else
        match sort.Direction with
        | SortAsc -> Table.Ascending
        | SortDesc -> Table.Descending

// ============================================
// Reine Bausteine (unit-testbar ohne DOM, siehe LedgerViewTests)
// ============================================

/// Ein kurzes Kuerzel aus dem Kontonamen fuer die Gesamtsicht (AC4): das erste Wort,
/// bis zu vier Zeichen, gross geschrieben. Es gibt kein eigenes Kuerzel-Feld im
/// Modell — dieses Kuerzel ist eine Anzeige-Ableitung der Seite, kein Fachbegriff.
let accountAbbreviation (name: string) : string =
    let trimmed = name.Trim()
    if trimmed = "" then
        "?"
    else
        let firstWord =
            trimmed.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries)
            |> Array.tryHead
            |> Option.defaultValue trimmed
        firstWord.ToUpperInvariant().Substring(0, min 4 firstWord.Length)

/// Der Kalendertag einer Buchung als Schlüssel der Tagesgruppe: Jahr, Monat, Tag ohne
/// Uhrzeit und ohne Kind. Die Spalte `date` mischt Kinds (Spiegel `Utc`, Comdirect und
/// Quick-Add ohne Kind). Im Browser macht `DateTime.Parse` aus einem Wert mit `Z` Kind Local
/// (in Berlin 01:00), ein Wert ohne Suffix bleibt auf 00:00; Fable vergleicht die Wanduhrzeit,
/// derselbe Tag ergibt so zwei ungleiche Werte. `Year`/`Month`/`Day` lesen bei jedem Kind den
/// angezeigten Tag (ledger-pnjz3).
let entryDay (d: DateTime) : DateTime = DateTime(d.Year, d.Month, d.Day)

/// Die Tagesgruppen der Liste bei Sortierung nach Datum, für Handy-Liste und PC-Tabelle
/// (AC6, ledger-pnjz3): jeder Kalendertag genau einmal, die Tage in der Richtung der
/// Sortierung, die Zeilen eines Tages in Listenreihenfolge. Jede Gruppe hat mindestens eine
/// Zeile. Trug ein Tag zwei Gruppen, standen früher zwei Tagesköpfe mit demselben React-Key
/// (Romans Blick 2026-11-14); heute führt sonst ein Tag zweimal Datum und Tageslinie.
let groupByDate (direction: LedgerSortDirection) (entries: LedgerEntryView list) : (DateTime * LedgerEntryView list) list =
    let groups = entries |> List.groupBy (fun e -> entryDay e.Date)
    match direction with
    | SortDesc -> groups |> List.sortByDescending fst
    | SortAsc -> groups |> List.sortBy fst

/// Die Tagesgruppen bei Sortierung nach Datum in der Richtung der Sortierung, sonst `None` für
/// die flache Liste. Handy-Liste und PC-Tabelle gehen beide über diese Funktion, damit die
/// Richtung an einer Stelle steht.
let dayGroups (sort: LedgerSort) (entries: LedgerEntryView list) : (DateTime * LedgerEntryView list) list option =
    if usesDayGroups sort then Some (groupByDate sort.Direction entries) else None

/// Die Zeilen der Handy-Liste: bei Sortierung nach Datum Tag für Tag (`dayGroups`), sonst wie
/// geliefert. Die Liste bleibt flach, ohne Köpfe und ohne Linien (ledger-t7k2w).
let dayOrdered (sort: LedgerSort) (entries: LedgerEntryView list) : LedgerEntryView list =
    match dayGroups sort entries with
    | Some groups -> groups |> List.collect snd
    | None -> entries

/// Was eine Zeile der PC-Tabelle von ihrem Tag zeigt (ADR 0049 Punkt 8, ledger-t7k2w):
/// `ShowsDate`, ob die Spalte Datum das Datum trägt; `DayLine`, ob über der Zeile die
/// 1-px-Linie steht, die einen Tag vom vorigen trennt.
type DayRowMark = { ShowsDate: bool; DayLine: bool }

/// Die Zeilen der PC-Tabelle mit ihrer Tagesmarke. Bei Sortierung nach Datum steht das Datum
/// nur in der ersten Zeile eines Tages, und jede erste Zeile außer der obersten trägt die
/// Tageslinie. Bei jeder anderen Sortierung trägt jede Zeile ihr Datum, Linien gibt es keine.
/// Eine gelöschte Buchung am Platz (`withDeletedPlaced`) zählt wie jede Zeile zu ihrem Tag.
let tableDayRows (sort: LedgerSort) (entries: LedgerEntryView list) : (LedgerEntryView * DayRowMark) list =
    match dayGroups sort entries with
    | Some groups ->
        groups
        |> List.mapi (fun dayIndex (_, group) ->
            group |> List.mapi (fun rowIndex entry -> entry, { ShowsDate = (rowIndex = 0); DayLine = (rowIndex = 0 && dayIndex > 0) }))
        |> List.concat
    | None -> entries |> List.map (fun entry -> entry, { ShowsDate = true; DayLine = false })


/// Der Text des Chips "Zu prüfen (n)" (ADR 0032). Reine Funktion, unit-testbar ohne
/// Fable/Badge-Kontext.
let needsReviewChipLabel (count: int) : string = $"Zu prüfen ({count})"

/// Was eine Karte der Kontostände-Leiste an der Stelle des Betrags zeigt (ledger-vq2g8):
/// den geladenen Stand, einen Platzhalter, solange die Stände laden, oder einen Strich,
/// wenn der Abruf scheiterte. Ein erfundener Nullwert war vorher von einem echten Stand
/// nicht zu unterscheiden.
type CardBalance =
    | BalanceShown of Money
    | BalancePending
    | BalanceUnavailable

/// Eine Karte der Kontostände-Leiste: ein Filter (Konto oder „Alle im Budget“), ihr
/// Anzeigename und ihr Stand.
type AccountCard = {
    Filter: AccountFilter
    Label: string
    Balance: CardBalance
}

/// Der Name der Gesamtsicht (ledger-qj7tk, Entscheidung Roman 2026-12-19): „Alle im Budget“, ihr Stand ist die Summe
/// der Konten im Budget.
let allInBudgetLabel = "Alle im Budget"

/// Die Summe der Stände von `accounts` als Kartenstand: geladen, ausstehend oder nicht lesbar.
let private cardsTotal (balances: RemoteData<LedgerAccountBalanceView list>) (accounts: LedgerAccountView list) : CardBalance =
    match balances with
    | Success loaded ->
        let ids = accounts |> List.map (fun a -> a.Id) |> Set.ofList
        BalanceShown (sumMoney "EUR" (loaded |> List.filter (fun b -> ids.Contains b.AccountId) |> List.map (fun b -> b.Balance)))
    | Failure _ -> BalanceUnavailable
    | NotAsked | Loading -> BalancePending

/// Baut die Karten der Kontostände-Leiste (AC3 ledger-b1xwe): „Alle im Budget“ steht immer
/// zuerst und trägt die Summe der Konten im Budget (ledger-qj7tk), danach jedes Konto mit seinem eigenen Stand.
/// Die Karten stehen in jedem Ladezustand, weil sie auch der Kontofilter sind. Nur eine
/// erfolgreiche Antwort liefert Beträge; ein Konto ohne Eintrag darin hat keine Buchungen
/// und damit den Stand Null (ledger-vq2g8).
let buildAccountCards (accounts: LedgerAccountView list) (balances: RemoteData<LedgerAccountBalanceView list>) : AccountCard list =
    let balanceOf =
        match balances with
        | Success loaded ->
            fun (accountId: Guid) ->
                loaded
                |> List.tryFind (fun b -> b.AccountId = accountId)
                |> Option.map (fun b -> b.Balance)
                |> Option.defaultValue { Amount = 0m; Currency = "EUR" }
                |> BalanceShown
        | Failure _ -> fun _ -> BalanceUnavailable
        | NotAsked | Loading -> fun _ -> BalancePending

    let accountCards =
        accounts
        |> List.map (fun a -> { Filter = OneAccount a.Id; Label = a.Name; Balance = balanceOf a.Id })

    let total = cardsTotal balances (accounts |> List.filter (fun a -> a.OnBudget))
    { Filter = AllAccounts; Label = allInBudgetLabel; Balance = total } :: accountCards

/// Die Karten in zwei Gruppen (ledger-qj7tk, Seitenleiste, Kontowahl am Handy und Übersicht): „Budget“ mit „Alle im Budget“ und
/// den Konten im Budget, „Vermögen“ mit den Konten außerhalb des Budgets und ihrer Summe.
type AccountGroups = {
    Budget: AccountCard list
    Wealth: AccountCard list
    WealthTotal: CardBalance
}

let buildAccountGroups (accounts: LedgerAccountView list) (balances: RemoteData<LedgerAccountBalanceView list>) : AccountGroups =
    let cards = buildAccountCards accounts balances
    let outside = accounts |> List.filter (fun a -> not a.OnBudget)
    let outsideIds = outside |> List.map (fun a -> OneAccount a.Id) |> Set.ofList
    { Budget = cards |> List.filter (fun c -> not (outsideIds.Contains c.Filter))
      Wealth = cards |> List.filter (fun c -> outsideIds.Contains c.Filter)
      WealthTotal = cardsTotal balances outside }

/// Die Zeile über der Kontostände-Leiste, wenn der Abruf scheiterte (ledger-vq2g8,
/// Entscheidung Roman 2026-11-07, Variante A): Text, Beschriftung des Knopfs und die
/// Nachricht, die er schickt.
type BalancesNotice = {
    Text: string
    RetryLabel: string
    Retry: Msg
}

let balancesFailedText = "Kontostände konnten nicht geladen werden"

/// Das Nachladen scheiterte, die alten Beträge stehen weiter (ledger-pfhdq, Entscheidung Roman 2026-11-19, Variante A).
let balancesRefreshFailedText = "Kontostände konnten nicht aktualisiert werden"

/// `refreshError` ist `BalancesRefreshError` des Modells: gesetzt, wenn das Nachladen bei stehenden Ständen scheiterte.
let balancesNotice
    (balances: RemoteData<LedgerAccountBalanceView list>)
    (refreshError: string option)
    : BalancesNotice option =
    match balances, refreshError with
    | Failure _, _ -> Some { Text = balancesFailedText; RetryLabel = "Erneut laden"; Retry = LoadBalances }
    | Success _, Some _ -> Some { Text = balancesRefreshFailedText; RetryLabel = "Erneut laden"; Retry = LoadBalances }
    | _ -> None

// ============================================
// Bausteine
// ============================================

/// Kennzeichen einer Buchung, die nicht mehr zählt: das Wort ihres Grunds in der neutralen Marke (ledger-k2p9w,
/// Styleguide: Rot nur für Fehler). Sie bleibt stehen, zählt aber nicht mehr zum Kontostand (ADR 0013).
let private removedBadge (removal: EntryRemovalView) =
    Badge.neutralSmall (removalWord removal)

/// Das Zustands-Kennzeichen einer Zeile (Handy-Zeile, Payee-Zelle der Tabelle) in der Rangfolge: weggenommen
/// (gelöscht, verworfen, zusammengelegt, mit dem Grund) vor gehaltenem möglichem Duplikat („doppelt?“) vor den übrigen
/// Zuständen (Zu prüfen, Rückfrage, Flag). Das Kennzeichen „nicht in YNAB“ gibt es seit ledger-cmd1j nicht mehr (ADR 0119).
type RowStatusMark =
    | RowRemoved of EntryRemovalView
    | RowPossibleDuplicate
    | RowOtherStates

let rowStatusMark (entry: LedgerEntryView) : RowStatusMark =
    match entry.Removal with
    | Some removal -> RowRemoved removal
    | None when entry.PossibleDuplicate.IsSome -> RowPossibleDuplicate
    | None -> RowOtherStates

/// Die Kennzeichen hinter dem Namen in der Payee-Zelle der PC-Tabelle (ledger-cnaz3, Prototyp Version 17
/// `ledgerDesk`), vorher in der Spalte Status: die Rückfrage, das Flag „Markiert“, dann der Zustand in der
/// Rangfolge von `rowStatusMark`: „doppelt?“ in Gelb oder das gedämpfte Gelöscht-Zeichen. „zu
/// prüfen“ ist kein Wort mehr, nur die gelbe Kante der Zeile.
type PayeeMark =
    | PayeeQuestion of OpenQuestionView
    | PayeeFlag of LedgerFlag
    | PayeePossibleDuplicate
    | PayeeRemoved of EntryRemovalView

let payeeMarks (entry: LedgerEntryView) : PayeeMark list =
    [ match entry.OpenQuestion with
      | Some question -> PayeeQuestion question
      | None -> ()
      if entry.Flag <> NoFlag then PayeeFlag entry.Flag
      match rowStatusMark entry with
      | RowPossibleDuplicate -> PayeePossibleDuplicate
      | RowRemoved removal -> PayeeRemoved removal
      | RowOtherStates -> () ]

/// Trägt die volle Bedeutung eines reinen Symbol-Kennzeichens der Payee-Zelle nach (`payeeMarkView`), als
/// Hover-Hinweis (`title`) und für assistive Technologie (`aria-label`, ledger-qns4j).
let private withAccessibleName (fullMeaning: string) (badge: ReactElement) : ReactElement =
    Html.span [
        prop.title fullMeaning
        prop.custom ("aria-label", fullMeaning)
        prop.children [ badge ]
    ]

/// Das Gelöscht-Zeichen in der Payee-Zelle der PC-Tabelle: ein gedämpftes Symbol statt des Texts aus `removedBadge`,
/// damit der Payee-Name Platz behält; `withAccessibleName` trägt das Wort des Grunds nach (ledger-k2p9w). Die
/// Handy-Zeile behält den Text.
let removedStatusIcon (removal: EntryRemovalView) =
    withAccessibleName (removalWord removal) (
        Badge.view {
            Badge.defaultProps with
                Text = ""
                Icon = Some (Icons.trash Icons.XS Icons.Muted)
                Variant = Badge.Neutral
                Size = Badge.Small
        })

/// Die offene Rückfrage in einer Zeile des Kassenbuchs, am Handy und am PC gleich: Flag-Symbol mit „an Lena“ bzw. „an
/// dich“, der volle Name für Hover und Vorleser (ledger-p2hd0).
let private questionRowMark (users: QuestionUsers) (question: OpenQuestionView) : ReactElement =
    let text = questionMarkText users question
    withAccessibleName $"Frage {text}" (Badge.questionMark text)

/// Das Kennzeichen *Markiert* (ADR 0032) in der Handy-Zeile (`entryRow`), neutral mit Namen. `NoFlag` zeigt nichts.
let private flagBadge (flag: LedgerFlag) : ReactElement =
    match flagLabel flag with
    | None -> Html.none
    | Some label -> Badge.view { Badge.defaultProps with Text = label; Variant = Badge.Neutral; Size = Badge.Small }

/// *Markiert* in der Payee-Zelle der PC-Tabelle (Prototyp Version 17 `ledgerDesk`): ein neutrales Symbol mit Namen für
/// Hover und Vorleser.
let private flagStatusBadge (flag: LedgerFlag) : ReactElement =
    match flag with
    | NoFlag -> Html.none
    | Marked ->
        withAccessibleName "Markiert" (
            Badge.view {
                Badge.defaultProps with
                    Text = ""
                    Icon = Some (Icons.flag Icons.XS Icons.Muted)
                    Variant = Badge.Neutral
                    Size = Badge.Small
            })

/// Der Betrag einer Zeile über den Baustein einer Buchung (ADR 0049 Nachtrag 2026-12-14, ledger-gssdy): ein Eingang
/// grün mit „+“, eine Ausgabe neutral, ohne Glow. Gedämpft und durchgestrichen, wenn die Buchung nicht mehr zählt
/// (AC3, ledger-p3n8k).
let private entryMoney (entry: LedgerEntryView) =
    if entry.Removal.IsSome then
        Money.transactionDeleted entry.Amount.Amount entry.Amount.Currency
    else
        Money.entryAmount entry.Amount.Amount entry.Amount.Currency

/// Die Kategorie-Beschriftung einer Buchung, als Blattname (AC1/AC2,
/// ledger-w9skm): der Kategoriename, bei einer aufgeteilten Buchung ohne eigene
/// Kategorie die Anzahl der Split-Zeilen, sonst der Platzhaltertext für eine
/// fehlende Kategorie (siehe Rückfallzeile unten). Reine Funktion, von der
/// Handy-Zeile (`entryRow`) benutzt (siehe `LedgerViewTests`; der Platzhaltertext
/// steht bewusst nur an dieser einen Stelle im Modul, ledger-n3pqw).
///
/// Die PC-Tabelle (`entryTableRow`) benutzt stattdessen `categoryLabelQualified`
/// unten: seit ADR 0039 zwei benannte Funktionen über derselben Quelle statt
/// eines zweiten Zweigs in den Views, weil der Entwurf für beide Ansichten
/// unterschiedliche Formen verlangt (Blattname am Handy, volle Qualifizierung am
/// PC).
///
/// Auf einem Konto außerhalb des Budgets steht statt allem „außerhalb des Budgets“ (`entryOutsideBudget`,
/// ledger-hhgab), auch bei einer alten Kategorie; `isOnBudget` ist `accountOnBudget`.
let categoryLabel (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string =
    match entry.CategoryName with
    | _ when entryOutsideBudget isOnBudget entry -> outsideBudgetText
    | Some name -> name
    | None when not (List.isEmpty entry.Splits) -> $"{List.length entry.Splits} Split-Zeilen"
    | None when entry.IsTransfer -> "Übertrag"
    | None -> "ohne Kategorie"

/// Ob eine Buchung wirklich "ohne Kategorie" ist, also ein offener Fall (ADR 0048):
/// weder Kategorie noch Split noch Übertrag. Nur dann färbt die Liste die Kategorie
/// Gelb (ADR 0087 Punkt 3); ein Übertrag trägt ein Ziel und bleibt neutral. Auf einem Konto außerhalb des Budgets nie:
/// dort gibt es keine Kategorie (ADR 0117, ledger-hhgab).
let isWithoutCategory (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : bool =
    not (entryOutsideBudget isOnBudget entry)
    && entry.CategoryName.IsNone && List.isEmpty entry.Splits && not entry.IsTransfer

/// Die gemeinsame ": "-Zusammensetzung (ADR 0045 Punkt 4): "Gruppe: Blatt" bei bekannter,
/// nicht leerer Gruppe, sonst unverändert der Blattname. Ein leerer Blattname (nach
/// `Trim()`) wird nie qualifiziert, es gibt kein "Gruppe: " ohne Blatt, kein führendes
/// ": " und keinen erfundenen Gruppennamen. Kopf-Kategorie (`categoryLabelQualified`)
/// und Split-Zeilen im Detail (`splitTargetLabel`) benutzen dieselbe Funktion.
let qualify (groupName: string option) (leafName: string) : string =
    match groupName with
    | Some group when not (String.IsNullOrWhiteSpace group) && not (String.IsNullOrWhiteSpace leafName) ->
        $"{group.Trim()}: {leafName}"
    | _ -> leafName

/// Die Kategorie-Beschriftung voll qualifiziert ("Gruppe: Name", Handoff 1.9 Zeile
/// 260), für die PC-Tabelle (ADR 0039, ledger-h6ptn). `CategoryGroupName` kommt
/// aus dem Lesepfad (`ledger_categories`, `ledger-p3wnq`), nicht aus dem
/// Ereignis-Log: fehlt sie (Kategorie nie gespiegelt) oder ist sie nach `Trim()`
/// leer, fällt diese Funktion auf `categoryLabel` zurück, nie ein führendes
/// ": " und nie ein erfundener Gruppenname. Fehlt jede eigene Kategorie (Split
/// oder Platzhaltertext), liefert `categoryLabel` unverändert dasselbe Ergebnis,
/// weil es dann nichts zu qualifizieren gibt.
let categoryLabelQualified (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string =
    match entry.CategoryName with
    | Some name when not (entryOutsideBudget isOnBudget entry) -> qualify entry.CategoryGroupName name
    | _ -> categoryLabel isOnBudget entry

/// Die zwei Formen einer Listenzeile: die Zeile der PC-Tabelle und die Zeile am Handy.
type ListRowForm =
    | TableRow
    | PhoneRow

/// Die Kategorie in der Liste (ADR 0039): die PC-Tabelle qualifiziert ("Gruppe: Name"), die Handy-Zeile
/// zeigt den Blattnamen. infrastructure-t5m2b: aus beiden Views gezogen, damit die Wahl unter .NET prüfbar ist.
let listCategoryLabel (form: ListRowForm) (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string =
    match form with
    | TableRow -> categoryLabelQualified isOnBudget entry
    | PhoneRow -> categoryLabel isOnBudget entry

/// Der Payee-Text einer Buchung: der Payee, sonst der Platzhaltertext für eine
/// fehlende Angabe (siehe Rückfallzeile unten). Reine Funktion, analog zu
/// `categoryLabel` geteilt zwischen Handy-Zeile (`entryRow`) und PC-Tabelle
/// (`entryTableRow`), damit beide Ansichten denselben Platzhaltertext zeigen
/// (ledger-n3pqw, Lücke 9 aus dem QA-Review: vorher stand dieser Platzhalter an
/// zwei Stellen im File, je einmal pro Ansicht).
/// Steht statt eines Payees der Platzhalter (ledger-pkrwd)? Dann in `text-muted`, in Liste, Tabelle, Detail
/// und Karte. Leer oder nur Leerzeichen zählt als kein Payee.
let payeeMissing (entry: LedgerEntryView) : bool =
    entry.Payee |> Option.forall String.IsNullOrWhiteSpace

let payeeLabel (entry: LedgerEntryView) : string =
    match entry.Payee with
    | Some payee when not (String.IsNullOrWhiteSpace payee) -> payee
    | _ -> "ohne Payee"

/// Die Beschriftung des Menüeintrags "Nach <Payee> filtern" (ledger-rfq5p). `None`, wenn
/// es nichts zu filtern gibt: Buchung ohne Payee (leer oder nur Leerzeichen).
let payeeMenuLabel (entry: LedgerEntryView) : string option =
    entry.Payee
    |> Option.filter (String.IsNullOrWhiteSpace >> not)
    |> Option.map (fun payee -> $"Nach {payee.Trim()} filtern")

/// Die Beschriftung des Menüeintrags "Nach <Kategorie> filtern" (ledger-rfq5p). `Some`
/// nur bei gesetzter `CategoryId` und leerer Split-Liste: ein Split zeigt keine einzelne
/// Kategorie (auch ein ausgeblendeter Split mit einer Kategorie, ADR 0038), ein Übertrag
/// ohne Kategorie hat nichts zu filtern, ebenso eine Buchung auf einem Konto außerhalb des Budgets (ledger-hhgab). Der
/// Text gleicht der PC-Zelle.
let categoryMenuLabel (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string option =
    match entry.CategoryId, entry.Splits with
    | _ when entryOutsideBudget isOnBudget entry -> None
    | Some _, [] -> Some $"Nach {categoryLabelQualified isOnBudget entry} filtern"
    | _ -> None

/// Die Klassen der Kategorie in einer Listenzeile (ADR 0049 Punkt 4): die
/// sekundäre Rolle (12px, `text-secondary`), nicht mehr violett. Nur "ohne
/// Kategorie" ist Gelb, weil es ein offener Fall ist (ADR 0087 Punkt 3). „außerhalb des Budgets“ steht in
/// `text-muted` wie der Platzhalter „ohne Payee“ (ledger-hhgab). Geteilt zwischen Handy-Zeile und PC-Tabelle.
let categoryClassName (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string =
    if entryOutsideBudget isOnBudget entry then
        Tokens.ListRoles.muted
    elif isWithoutCategory isOnBudget entry then
        $"{Tokens.FontSizes.xs} {Tokens.Colors.attention}"
    else
        Tokens.ListRoles.secondary

/// Klassen der Handy-Listenzeile (AC3, ledger-w9skm): flache Zeile mit einer
/// Unterkante als Trenner statt einer Karte mit Rahmen und Eckenradius. Der
/// Innenabstand kommt aus der Listenrolle (`mobileRowPadding`, ADR 0049). Als
/// eigener Wert ausgelagert, weil `dotnet test` (kein Fable/React-Laufzeitkontext)
/// das gerenderte `Html.button` selbst nicht prüfen kann; der Klassen-String ist
/// aber reiner Text und wird von `entryRow` unverändert als `prop.className` gesetzt.
let entryRowClassName : string =
    $"w-full text-left {Tokens.ListRoles.mobileRowPadding} transition-colors touch-manipulation " +
    // `hover:bg-surface-hover` steht bewusst als Literal: Tailwind scannt den
    // Quelltext nach ganzen Klassennamen, eine zusammengesetzte Variante
    // (`hover:` + Token) fiele beim Scan durch und würde nie erzeugt.
    $"{Tokens.Backgrounds.dark} hover:bg-surface-hover " +
    $"border-b {Tokens.Borders.subtle}"

/// Dieselbe Zeile mit der Statuskante für "zu prüfen" (ADR 0049 Punkt 7): die Kante
/// ist ein inset-Schatten, die Zellinhalte verrutschen nicht.
let entryRowReviewClassName : string =
    $"{entryRowClassName} {Tokens.ListRoles.statusEdge}"

/// Die Handy-Zeile im Auswahl-Modus, wenn sie gewählt ist (ledger-r1d2f): derselbe Zuschnitt,
/// aber mit blassem Akzent als Grund statt der Kartenfarbe. Der Karten-Grund liegt im Rahmen
/// der Zeile, der Akzent darüber bleibt durchscheinend.
let entryRowSelectedClassName : string =
    $"w-full text-left {Tokens.ListRoles.mobileRowPadding} transition-colors touch-manipulation " +
    $"{Tokens.ListRoles.selectedFill} border-b {Tokens.Borders.subtle}"

/// Die Kante links einer Zeile in der Kompaktliste mit Maus und in der Tabelle: der Anker der
/// Spanne trägt die Akzent-Kante, eine Buchung "zu prüfen" die gelbe Statuskante. Beide Kanten
/// sind ein Schatten; trifft beides zu, steht ein Schatten mit beiden Kanten da (Gelb außen,
/// Akzent innen), sonst überschriebe der eine den anderen (§2 „Ruhige Listen“, ledger-ef068).
let rowEdgeClassName (isAnchor: bool) (needsReview: bool) : string option =
    match isAnchor, needsReview with
    | true, true -> Some Tokens.ListRoles.statusEdgeWithAnchor
    | true, false -> Some Tokens.ListRoles.selectedEdge
    | false, true -> Some Tokens.ListRoles.statusEdge
    | false, false -> None

/// Der Zustand einer Kompaktzeile mit Maus (ledger-m6zpd): gewählt, Anker der Spanne, von der
/// Tastatur markiert.
type MouseRowInfo = { Selected: bool; IsAnchor: bool; IsFocused: bool }

/// Klassen des Containers einer Kompaktzeile mit Maus. Er trägt Grund, Unterkante und die
/// Kanten, damit Kästchen, Zeile und Schaltfläche gemeinsam hervorgehoben sind: gewählt
/// blasser Akzent, markiert die Fokus-Darstellung der Tabellenzeile (`Table.focusedRowClass`),
/// sonst der Kartengrund mit Hover. Die Kante kommt aus `rowEdgeClassName` wie in der Tabelle:
/// Anker und "zu prüfen" zugleich tragen beide Kanten.
let mouseRowContainerClassName (info: MouseRowInfo) (needsReview: bool) : string =
    [ "group flex items-stretch transition-colors"
      $"border-b {Tokens.Borders.subtle}"
      if info.Selected then Tokens.ListRoles.selectedFill
      elif info.IsFocused then Table.focusedRowClass
      else $"{Tokens.Backgrounds.dark} hover:bg-surface-hover"
      yield! Option.toList (rowEdgeClassName info.IsAnchor needsReview) ]
    |> String.concat " "

/// Ein Kennzeichen in Zeile 2 der Handy-Zeile, das nicht schrumpfen darf.
let private keepWidth (child: ReactElement) =
    Html.span [ prop.className "shrink-0"; prop.children [ child ] ]

/// Hält die Kategorie in Zeile 2 der Handy-Zeile ihre Untergrenze von 72 px (ledger-gssdy)? Nur, wenn außer „zu prüfen“
/// kein Kennzeichen in der Zeile steht. Mit Rückfrage, Flag oder Zustandswort reicht der Platz bei 320 px nicht für alles;
/// dann darf die Kategorie wie bisher weiter schrumpfen, damit Kennzeichen und „zu prüfen“ im Bild bleiben
/// (ledger-d9z3n).
let phoneCategoryKeepsFloor (entry: LedgerEntryView) : bool =
    entry.OpenQuestion.IsNone && entry.Flag = NoFlag && rowStatusMark entry = RowOtherStates

/// Die Kategorie in Zeile 2 der Handy-Zeile (ledger-gssdy): Vorrang vor dem Memo, kürzt erst bei 62 % der Zeile, nie
/// unter 72 px (Klassen in `Tokens.ListRoles`). Der Platzhalter hält nur die Untergrenze und ist für Screenreader
/// verborgen. Ohne Untergrenze (`phoneCategoryKeepsFloor`) ein gekürzter Text mit derselben Obergrenze.
let private phoneCategory (isOnBudget: Guid -> bool) (entry: LedgerEntryView) =
    let label = listCategoryLabel PhoneRow isOnBudget entry
    if phoneCategoryKeepsFloor entry then
        Html.span [
            prop.className $"{categoryClassName isOnBudget entry} {Tokens.ListRoles.mobileCategory}"
            prop.children [
                Html.span [ prop.className Tokens.ListRoles.mobileCategoryText; prop.title label; prop.text label ]
                Html.span [ prop.className Tokens.ListRoles.mobileCategoryFloor; prop.ariaHidden true; prop.text label ]
            ]
        ]
    else
        Truncate.text $"{categoryClassName isOnBudget entry} {Tokens.ListRoles.mobileCategoryYielding}" label

/// Der Hinweis an der Zeile, wenn der Befehl zum Prüfvermerk selbst scheiterte (ADR 0050): das Wort rot nach einer
/// Ablehnung, gelb bei unklarem Ausgang (ledger-y73w7), der Grund gedämpft und umbrechend. Er fällt auf, ohne die ruhige
/// Liste (ADR 0049) zu stören.
let private reviewMarkHintView (hint: FailureLine) : ReactElement =
    let color = if FailureLine.isUnclear hint then Tokens.Colors.attention else Tokens.Colors.error
    Html.div [
        prop.role "status"
        prop.custom ("data-testid", "review-mark-hint")
        prop.className "flex items-baseline gap-2 min-w-0"
        prop.children [
            Html.span [
                prop.className $"{Tokens.FontSizes.xs} {color} font-medium shrink-0"
                prop.text hint.Title
            ]
            Html.span [
                prop.className $"min-w-0 break-words {Tokens.ListRoles.muted}"
                prop.text (ErrorDisplay.sentenceStart hint.Reason)
            ]
        ]
    ]

/// Die Wörter in Zeile 2 der Handy-Zeile (ledger-d9z3n, Prototyp `txRow`): „doppelt?“ und „zu prüfen“ unter dem
/// Betrag in Gelb (ADR 0087).
let rowPossibleDuplicateText = "doppelt?"
let rowNeedsReviewText = "zu prüfen"

/// Ein Zustandswort in Zeile 2 der Handy-Zeile, klein, in Gelb für „braucht dich“ (ADR 0087 Punkte 3 und 4).
let private rowAttentionWord (text: string) : ReactElement =
    Html.span [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.attention} whitespace-nowrap"; prop.text text ]

/// Eine Zeile der Buchungsliste am Handy, zweizeilig (ADR 0049 Punkt 6): Zeile 1
/// Payee und Betrag, Zeile 2 Kategorie und Memo mit den Kennzeichen. Beide Zeilen
/// haben eine feste Höhe (`h-5`), damit der Abstand zwischen ihnen in jeder Zeile
/// gleich ist, auch wenn Zeile 2 ein Kennzeichen trägt. `accountAbbreviationOf` ist
/// nur in der Gesamtsicht gesetzt (AC4): das Konto steht dann als Kürzel-Badge in
/// Zeile 2. Die Herkunft steht nicht mehr in der Zeile, nur noch in der Historie.
let private entryRow
    (onClick: Browser.Types.MouseEvent -> unit)
    (selected: bool option)
    (mouse: MouseRowInfo option)
    (users: QuestionUsers)
    (isOnBudget: Guid -> bool)
    (accountNameOf: (Guid -> string) option)
    (entry: LedgerEntryView)
    =
    // `mouse`: die Zeile der Kompaktliste mit Maus (ledger-m6zpd). Sie ist kein Knopf, sondern
    // ein `div` mit Klick wie die `tr` der Tabelle: ein Knopf behielte nach dem Klick den
    // DOM-Fokus, und Enter und Leertaste wären dann seine eigene Aktivierung (`isActivatable`)
    // statt der Tasten der markierten Zeile. Grund und Kanten trägt der Container.
    // `selected`: `None` im Normalbetrieb, `Some` im Auswahl-Modus (die Zeile schaltet dann
    // die Auswahl, ledger-r1d2f). Eine gewählte Zeile tauscht den Grund gegen blasser Akzent.
    let rowClass =
        match selected, entry.NeedsReview with
        | Some true, true -> $"{entryRowSelectedClassName} {Tokens.ListRoles.statusEdge}"
        | Some true, false -> entryRowSelectedClassName
        | _, true -> entryRowReviewClassName
        | _, false -> entryRowClassName

    let element : IReactProperty list -> ReactElement =
        if mouse.IsSome then (fun props -> Html.div props) else (fun props -> Html.button props)
    element [
        // `min-w-0 flex-1`: die Zeile teilt sich den Platz mit der Schaltfläche daneben
        // (`entryRowWithReviewMark`) und darf dafür schrumpfen.
        match mouse with
        | Some _ ->
            prop.className $"w-full text-left {Tokens.ListRoles.mobileRowPadding} cursor-pointer min-w-0 flex-1"
        | None -> prop.className $"{rowClass} min-w-0 flex-1"
        prop.onClick onClick
        match selected with
        | Some isOn ->
            prop.role "checkbox"
            prop.custom ("aria-checked", (if isOn then "true" else "false"))
        | None -> ()
        prop.children [
            Html.div [
                prop.className Tokens.ListRoles.mobileLine1
                prop.children [
                    Truncate.text
                        (if payeeMissing entry then Tokens.ListRoles.primaryMissing else Tokens.ListRoles.primary)
                        (payeeLabel entry)
                    Html.span [ prop.className "shrink-0"; prop.children [ entryMoney entry ] ]
                ]
            ]
            Html.div [
                prop.className Tokens.ListRoles.mobileLine2
                prop.children [
                    // Das Datum vorn in Zeile 2, bei jeder Sortierung: die Handy-Liste ist flach (ledger-t7k2w).
                    Html.span [ prop.className $"{Tokens.ListRoles.muted} shrink-0"; prop.text (formatEntryDate DateTime.Today entry.Date) ]
                    // Das Konto als gedämpfter Text, nur in „Alle im Budget“ (ledger-d9z3n, Prototyp `txRow`).
                    match accountNameOf with
                    // Das Konto schrumpft als letztes, wenn die Zeile sonst überliefe (320 px, langer Kontoname,
                    // ledger-gssdy). Das gilt auch neben einer Kategorie ohne Untergrenze: mit Rückfrage oder
                    // Zustandswort schnitt ein festes Konto bei 320 px „zu prüfen“ ab (Review-Lauf über ledger-gssdy).
                    | Some nameOf ->
                        Truncate.text
                            $"{Tokens.ListRoles.muted} {Tokens.ListRoles.mobileAccountLastResort} max-w-1/3"
                            (nameOf entry.AccountId)
                    | None -> ()
                    // Die Kategorie hat Vorrang vor dem Memo: Breite ihres Namens, höchstens 62 % der Zeile, nie unter
                    // 72 px (ledger-gssdy, Skizze „Kassenbuch am Handy“). „zu prüfen“ bleibt auch bei 320 px im Bild.
                    phoneCategory isOnBudget entry
                    match entry.OpenQuestion with
                    | Some question -> keepWidth (questionRowMark users question)
                    | None -> ()
                    if entry.Flag <> NoFlag then keepWidth (flagBadge entry.Flag)
                    // Das Memo startet mit Breite 0 und nimmt nur den Rest (ledger-gssdy).
                    match entry.Memo |> Option.filter (String.IsNullOrWhiteSpace >> not) with
                    | Some memo ->
                        Truncate.text $"{Tokens.ListRoles.muted} {Tokens.ListRoles.mobileMemo}" memo
                    | None -> ()
                    match rowStatusMark entry with
                    | RowRemoved removal -> keepWidth (removedBadge removal)
                    | RowPossibleDuplicate -> keepWidth (rowAttentionWord rowPossibleDuplicateText)
                    | RowOtherStates -> ()
                    // „zu prüfen“ steht unter dem Betrag, zur gelben Kante (Prototyp `txRow`).
                    if entry.NeedsReview then
                        Html.span [
                            prop.custom ("data-testid", "row-needs-review")
                            prop.className $"ml-auto shrink-0 pl-2 {Tokens.ListRoles.missing}"
                            prop.text rowNeedsReviewText
                        ]
                ]
            ]
        ]
    ]

let private entryRowWithReviewMark
    (dispatch: Msg -> unit)
    (users: QuestionUsers)
    (isOnBudget: Guid -> bool)
    (accountNameOf: (Guid -> string) option)
    (rowState: ReviewMarkRowState option)
    (selected: bool option)
    (mouse: MouseRowInfo option)
    (entry: LedgerEntryView)
    =
    // Außen ein Container: die Zeile ist ein `button` (öffnet das Detail), das Kästchen der Maus-Zeile liegt
    // daneben und nicht darin (ein Button im Button ist ungültig). Der Hinweis "Prüfvermerk nicht gesetzt"
    // steht darunter. Eine Prüf-Schaltfläche hat keine Zeile mehr (ledger-d9z3n unter 1024 px, ledger-cnaz3
    // ab 1024 px): geprüft wird per Wisch, mit G, im Detail oder in der Auswahl.
    Html.div [
        prop.key (string entry.Id)
        prop.children [
            Html.div [
                match mouse with
                | Some info ->
                    prop.className ("group " + mouseRowContainerClassName info entry.NeedsReview)
                    if info.IsFocused then
                        prop.custom ("aria-selected", "true")
                        prop.custom ("data-keyboard-focus", "true")
                | None -> prop.className $"flex items-stretch {Tokens.Backgrounds.dark}"
                prop.children [
                    // Mit Maus steht links immer das Kästchen (ohne Hover sichtbar), wie in der
                    // Tabelle: Klick wählt, mit Umschalt die Spanne; es entsteht kein Auswahl-Modus.
                    match mouse with
                    | Some info ->
                        Html.div [
                            prop.className "shrink-0 flex items-center pl-5 pr-3"
                            prop.children [
                                MultiSelect.boxButton
                                    (if info.Selected then MultiSelect.Checked else MultiSelect.Unchecked)
                                    $"{payeeLabel entry} auswählen"
                                    (fun shift -> dispatch (ClickRowCheckbox (entry.Id, shift)))
                            ]
                        ]
                    | None -> ()
                    // Im Auswahl-Modus steht links das Kästchen und die Zeile schaltet die
                    // Auswahl statt das Detail zu öffnen (ledger-r1d2f).
                    match selected with
                    | Some isOn ->
                        // Das Kästchen ist rein dargestellt (`aria-hidden`); der Container um es
                        // trägt den Tipp, mindestens 44 px breit, und schaltet wie die Zeile
                        // daneben (ledger-w4vte).
                        Html.div [
                            prop.onClick (fun _ -> dispatch (ToggleRowSelected entry.Id))
                            prop.className (
                                "shrink-0 flex items-center min-w-11 pl-4 pr-3 border-b " +
                                $"{Tokens.Borders.subtle} " +
                                (if isOn then Tokens.ListRoles.selectedFill else Tokens.Backgrounds.dark)
                            )
                            prop.children [ MultiSelect.box (if isOn then MultiSelect.Checked else MultiSelect.Unchecked) true ]
                        ]
                    | None -> ()
                    entryRow
                        (fun e ->
                            match selected, mouse with
                            | Some _, _ -> dispatch (ToggleRowSelected entry.Id)
                            // Mit Maus wie die Tabellenzeile: Strg/Cmd und Umschalt wählen (§7.7, ledger-cnaz3).
                            | None, Some _ ->
                                dispatch (EntryRowClicked (entry, { CtrlOrMeta = e.ctrlKey || e.metaKey; Shift = e.shiftKey }))
                            | None, None -> dispatch (OpenDetail entry))
                        selected
                        mouse
                        users
                        isOnBudget
                        accountNameOf
                        entry
                ]
            ]
            match reviewMarkHintFor rowState with
            | Some hint ->
                Html.div [
                    prop.className $"px-4 py-1.5 {Tokens.Backgrounds.dark} border-b {Tokens.Borders.subtle}"
                    prop.children [ reviewMarkHintView hint ]
                ]
            | None -> ()
        ]
    ]

/// Eine Zelle der PC-Tabelle, deren Text auf eine Zeile gekürzt wird (Payee,
/// Kategorie, Memo): die Tabelle hat feste Spaltenbreiten (`FixedLayout`), ohne
/// Kürzung würde langer Text umbrechen und die Zeile höher machen als jede andere. `title` trägt den ganzen Text.
let private truncatedRoleCell (role: Table.CellRole) (title: string) (children: ReactElement list) =
    Table.roleCell role [ Html.div (Truncate.props "" title @ [ prop.children children ]) ]

/// Dieselbe Zelle mit reinem Text, `title` und Text sind derselbe Wert.
let private truncatedTextRoleCell (role: Table.CellRole) (text: string) =
    Table.roleCell role [ Html.div (Truncate.textProps "" text) ]

/// Die Kategorie-Zelle der PC-Tabelle (ADR 0049 Punkt 4): sekundäre Rolle, nur "ohne
/// Kategorie" in Gelb. Der `span` mit eigener Farbklasse gewinnt gegenüber der
/// Zellfarbe, unabhängig von der Reihenfolge im kompilierten CSS (ADR 0031). Reiner Text:
/// die Zellen sind keine eigenen Klickziele, ein Klick ist ein Zeilenklick (ADR 0053
/// Punkt 3); das Filtern liegt als Knopf im Detail.
let private categoryCell (isOnBudget: Guid -> bool) (entry: LedgerEntryView) =
    let label = listCategoryLabel TableRow isOnBudget entry
    truncatedRoleCell Table.Secondary label [ Html.span [ prop.className (categoryClassName isOnBudget entry); prop.text label ] ]

/// Der Betrag als eigene Zelle: rechtsbündig über `Table.amountCell`, im Ton der Buchung aus `Money.entryAmount`
/// (Eingang grün mit „+“, ADR 0049 Nachtrag 2026-12-14); gedämpft und durchgestrichen für eine Buchung, die nicht
/// mehr zählt.
let private tdMoney (entry: LedgerEntryView) =
    if entry.Removal.IsSome then
        Table.cell { Table.defaultCellProps with Align = Some "right" } [ entryMoney entry ]
    else
        Table.amountCell entry.Amount.Amount entry.Amount.Currency

/// Klassen einer PC-Zeile mit Auswahl: gewählt trägt blasser Akzent als Grund, der Anker der
/// Spanne zusätzlich die Akzent-Kante links, eine Buchung "zu prüfen" die gelbe Statuskante, beides
/// über `rowEdgeClassName`.
let selectableRowClassName (selected: bool) (isAnchor: bool) (needsReview: bool) : string =
    [ Tokens.ListRoles.rowHeight
      if selected then Tokens.ListRoles.selectedFill
      yield! Option.toList (rowEdgeClassName isAnchor needsReview) ]
    |> String.concat " "

/// Die Kästchen-Zelle einer PC-Zeile: ein Klick schaltet die Auswahl (mit Shift die
/// Spanne), er öffnet nicht die Historie. Der Abstand links in Pixeln wie im Kopf (`Table.calmHeaderContentCell`).
let private selectBoxCell (dispatch: Msg -> unit) (selected: bool) (entry: LedgerEntryView) : ReactElement =
    Html.td [
        prop.className "pl-[20px] pr-0 py-0"
        prop.children [
            MultiSelect.boxButton
                (if selected then MultiSelect.Checked else MultiSelect.Unchecked)
                $"{payeeLabel entry} auswählen"
                (fun shift -> dispatch (ClickRowCheckbox (entry.Id, shift)))
        ]
    ]

/// Die Kopfzelle der Kästchen-Spalte: das Kopfzeilen-Kästchen über den ganzen Treffer.
let private selectHeaderCell (dispatch: Msg -> unit) (state: HeaderCheckState) : ReactElement =
    Table.calmHeaderContentCell [
        MultiSelect.boxButton
            (match state with
             | HeaderEmpty -> MultiSelect.Unchecked
             | HeaderPartial -> MultiSelect.Partial
             | HeaderChecked -> MultiSelect.Checked)
            "Alle Buchungen des Treffers auswählen"
            (fun _ -> dispatch ToggleHeaderCheckbox)
    ]

/// Breite einer Tabellenspalte: feste Pixel oder "Rest" (die letzte flexible Spalte).
type ColumnWidth =
    | FixedPx of int
    | Rest

/// Die Spalten der PC-Tabelle in ihrer Reihenfolge (K13).
type LedgerColumn =
    | SelectColumn
    | DateColumn
    | AccountColumn
    | PayeeColumn
    | CategoryColumn
    | MemoColumn
    | AmountColumn

/// Kopf einer Spalte der PC-Tabelle: Text, Ausrichtung und das Sortierfeld, wenn der Kopf
/// sortiert. Memo sortiert nicht; das Auswahl-Kästchen hat einen eigenen Kopf. Die Spalte Status
/// entfällt seit ledger-cnaz3: ihre Kennzeichen stehen in der Payee-Zelle.
type TableHeader =
    { HeaderText: string
      HeaderAlign: string option
      HeaderSortField: LedgerSortField option }

let tableHeaderFor (column: LedgerColumn) : TableHeader option =
    let header label align field = Some { HeaderText = label; HeaderAlign = align; HeaderSortField = field }
    match column with
    | SelectColumn -> None
    | DateColumn -> header "Datum" None (Some SortByDate)
    | AccountColumn -> header "Konto" None (Some SortByAccount)
    | PayeeColumn -> header "Payee" None (Some SortByPayee)
    | CategoryColumn -> header "Kategorie" None (Some SortByCategory)
    | MemoColumn -> header "Memo" None None
    | AmountColumn -> header "Betrag" (Some "right") (Some SortByAmount)

/// Was die PC-Ansicht bei einer Tabellenbreite zeigt: die Tabelle mit den sichtbaren
/// Spalten samt Breiten, oder die kompakte Liste (dieselbe wie am Handy).
type TableLayout =
    | CompactList
    | Columns of (LedgerColumn * ColumnWidth) list

/// Kürzel des Kontos vor dem Payee: nur in der Gesamtsicht und nur, wenn die Konto-Spalte fehlt.
let payeeAccountAbbreviation (isAllAccounts: bool) (columns: LedgerColumn list) (abbreviation: string) : string option =
    if isAllAccounts && not (List.contains AccountColumn columns) then Some abbreviation else None

/// Ein Kennzeichen der Payee-Zelle (`payeeMarks`).
let private payeeMarkView (users: QuestionUsers) (mark: PayeeMark) : ReactElement =
    match mark with
    | PayeeQuestion question -> questionRowMark users question
    | PayeeFlag flag -> flagStatusBadge flag
    | PayeePossibleDuplicate -> rowAttentionWord rowPossibleDuplicateText
    | PayeeRemoved removal -> removedStatusIcon removal

/// Die Payee-Zelle der PC-Tabelle. Ist die Konto-Spalte ausgeblendet (schmales Fenster
/// in der Gesamtsicht), steht das Kontokürzel klein vor dem Payee in derselben Zelle,
/// als eigenes Element neben dem Payee-Text (ledger-qh9qx). Reiner Text, kein eigenes
/// Klickziel (ADR 0053 Punkt 3).
let private payeeCell (users: QuestionUsers) (accountAbbreviation: string option) (entry: LedgerEntryView) =
    let abbreviation =
        match accountAbbreviation with
        | Some abbreviation ->
            Html.span [ prop.className $"{Tokens.ListRoles.muted} mr-1.5 shrink-0"; prop.text abbreviation ]
        | None -> Html.none
    let payee = payeeLabel entry
    // Hinter dem Namen die Kennzeichen (ledger-cnaz3); der Name kürzt sich, die Kennzeichen behalten ihre Breite.
    Table.roleCell Table.Payee [
        Html.div [
            prop.className "flex min-w-0 items-center gap-2"
            prop.children [
                abbreviation
                Truncate.text (if payeeMissing entry then $"min-w-0 {Tokens.Colors.textMuted}" else "min-w-0") payee
                // Die gelbe Kante sagt „zu prüfen“ nur dem Auge (§2 Ruhige Listen).
                if entry.NeedsReview then Html.span [ prop.className "sr-only"; prop.text "zu prüfen" ]
                for mark in payeeMarks entry do
                    keepWidth (payeeMarkView users mark)
            ]
        ]
    ]

let private entryTableRow
    (dispatch: Msg -> unit)
    (columns: LedgerColumn list)
    (isAllAccounts: bool)
    (accountAbbreviationOf: Guid -> string)
    (users: QuestionUsers)
    (isOnBudget: Guid -> bool)
    (accountNameOf: Guid -> string)
    (selected: bool)
    (isAnchor: bool)
    (isFocused: bool)
    (isFilteredOut: bool)
    (mark: DayRowMark)
    (entry: LedgerEntryView)
    =
    // "Zu prüfen" ist die Statuskante (ADR 0049 Punkt 7), sichtbar ohne Wort, für Screenreader mit `sr-only`. Die Kante
    // setzt `selectableRowClassName` zusammen mit dem Anker, nicht `StatusEdge`: zwei Schatten überschrieben sich.
    // `Table.trClickable` kennt weder Kante noch Zeilenhöhe, deshalb direkt `Table.row`. Eine Prüf-Schaltfläche hat
    // die Zeile nicht mehr, auch nicht bei Hover oder Fokus (Roman, 2026-11-14).
    Table.row
        { Table.defaultRowProps with
            OnClickWithKeys = Some (fun keys -> dispatch (EntryRowClicked (entry, keys)))
            IsFocused = isFocused
            // Ausgegraut in `text-muted` bei voller Deckkraft (`.filtered-out-text`, ledger-dn4vy).
            ClassName =
                Some (
                    "group " + selectableRowClassName selected isAnchor entry.NeedsReview
                    + (if isFilteredOut then " filtered-out-text" else "")
                    + (if mark.DayLine then " " + Tokens.ListRoles.dayLine else "")
                ) }
        [
            selectBoxCell dispatch selected entry
            Table.roleCell Table.DateCell [ if mark.ShowsDate then Html.text (formatDate entry.Date) ]
            if List.contains AccountColumn columns then
                truncatedTextRoleCell Table.Muted (accountNameOf entry.AccountId)
            payeeCell users (payeeAccountAbbreviation isAllAccounts columns (accountAbbreviationOf entry.AccountId)) entry
            categoryCell isOnBudget entry
            if List.contains MemoColumn columns then
                truncatedTextRoleCell Table.Muted (entry.Memo |> Option.defaultValue "")
            tdMoney entry
        ]

/// Die Zeile unter einer Buchung mit dem Hinweis "Prüfvermerk nicht gesetzt" (PC): eine
/// Zeile über die ganze Tabellenbreite, nur wenn ein Hinweis ansteht.
let private entryHintRow
    (columnCount: int)
    (rowState: ReviewMarkRowState option)
    (entry: LedgerEntryView)
    : ReactElement option =
    reviewMarkHintFor rowState
    |> Option.map (fun hint ->
        Html.tr [
            prop.key ("hint-" + string entry.Id)
            prop.children [
                Html.td [
                    prop.colSpan columnCount
                    prop.className $"{Tokens.ListRoles.cellPaddingX} pb-2 pt-0"
                    prop.children [ reviewMarkHintView hint ]
                ]
            ]
        ])

/// Die Zeile unter einer ausgegrauten Buchung (PC): der Vermerk, dass sie nicht mehr zum
/// Filter passt.
let private filteredOutNoteRow (columnCount: int) (entry: LedgerEntryView) : ReactElement =
    Html.tr [
        prop.key ("filtered-" + string entry.Id)
        prop.custom ("data-testid", "filtered-out-note")
        prop.children [
            Html.td [
                prop.colSpan columnCount
                prop.className $"{Tokens.ListRoles.cellPaddingX} pb-2 pt-0 {Tokens.ListRoles.muted}"
                prop.text filteredOutNote
            ]
        ]
    ]

/// Was an der Stelle des Betrags steht (ledger-vq2g8): der Stand, ein Platzhalter beim Laden
/// oder ein Strich nach einem Fehler.
let private cardBalanceElement (isActive: bool) (balance: CardBalance) : ReactElement =
    match balance with
    | BalanceShown money -> Money.accountBalanceFor isActive money.Amount money.Currency
    | BalancePending -> Loading.amountSkeleton ()
    | BalanceUnavailable -> Money.balanceUnavailable ()

/// „Erneut laden“ bei gescheiterten Kontoständen, über der Liste auf allen Breiten (ledger-d9z3n). Der Aufrufer legt
/// den Rahmen fest.
let private balancesNoticeView
    (dispatch: Msg -> unit)
    (balances: RemoteData<LedgerAccountBalanceView list>)
    (refreshError: string option)
    =
    balancesNotice balances refreshError
    |> Option.map (fun n -> ErrorDisplay.cardCompactWith n.RetryLabel n.Text (Some (fun () -> dispatch n.Retry)))

/// Ein Zeitpunkt kurz in Ortszeit (Berlin auf Romans Geräten, die Tests laufen mit `TZ=Europe/Berlin`): „heute 21:30“,
/// „gestern 21:30“, sonst „03.10. 21:30“. Der Formatierer für „Abgerufen …“ und den Bankvergleich (ledger-j7ke3).
let dayTimeText (today: DateTime) (at: DateTime) : string =
    let local = at.ToLocalTime()
    let day =
        match (local.Date - today.Date).Days with
        | 0 -> "heute"
        | -1 -> "gestern"
        | _ -> dayMonthText local
    let time = local.ToString("HH:mm", germanCulture ())
    $"{day} {time}"

// ============================================
// Detail einer Buchung (ledger-q1hw2, ADR 0053)
// ============================================
// Ein Detail je Buchung: Seitenpanel rechts am PC, BottomSheet (ADR 0005) am Handy, in der
// Kompaktliste und wo neben dem Panel keine Tabellenstufe mehr passt. Der Inhalt ist für
// beide Formen derselbe (`detailContent`); die Bausteine stehen in `Client.DesignSystem.Detail`.

/// Die Anzeige-Reihenfolge der Historie (ledger-h9tq2, Entscheidung Roman
/// 2026-09-18): die neueste Zeile steht oben. `getEntryHistory` liefert aufsteigend
/// (älteste zuerst, ADR 0013), die Drehung sitzt bewusst nur hier in der Anzeige,
/// nicht in der Abfrage oder im Lesepfad. Die laufende Nummer je Zeile bleibt die
/// aus dem Ereignis-Log und zählt dadurch in der Liste von oben nach unten abwärts.
let historyLinesForDisplay (lines: LedgerHistoryLine list) : LedgerHistoryLine list = List.rev lines

/// Das Kürzel der Herkunft in einer Zeile der Historie (§7.11, ledger-zfj78): wer den Eintrag schrieb, neutral und
/// kurz. In BB entschieden und über Quick Add erfasst trägt den Namen des Nutzers („Lena“, infrastructure-hndrc);
/// der Order-ID-Abgleich steht als ABGLEICH, die Bewertungsbuchung aus dem Depotabruf als BEWERTUNG (ledger-nwd34).
let historyWhoTag (userName: string option) (origin: LedgerOrigin) : string =
    match origin with
    | DecidedInBb
    | AddedViaQuickAdd -> decidedInBbLabel userName
    | AddedByBob -> "BOB"
    | MirroredFromYnab -> "YNAB"
    | DecidedByRule -> "REGEL"
    | ImportedFromComdirect
    | ImportedFromIng -> "IMPORT"
    | MatchedByOrderId -> "ABGLEICH"
    | ValuedFromDepot -> "BEWERTUNG"

/// „von Lena erfasst“ (ledger-nhaa2): von einem Nutzer in BB oder über Quick Add erfasst, mit bekanntem Namen. Sonst `None`.
let private recordedByText (userName: string option) (origin: LedgerOrigin) : string option =
    match origin with
    | DecidedInBb
    | AddedViaQuickAdd -> userName |> Option.map (fun name -> $"von {name} erfasst")
    | _ -> None

/// Die Herkunft einer Buchung oben auf der Karte im Durchgehen: „von Lena erfasst“, sonst das Wort aus `originLabel`.
let entryOriginText (userName: string option) (origin: LedgerOrigin) : string =
    recordedByText userName origin |> Option.defaultValue (originLabel userName origin)

/// Die Herkunft unten im Detail: „von Lena erfasst“, sonst „Herkunft: <Wort>“.
let detailOriginText (userName: string option) (origin: LedgerOrigin) : string =
    recordedByText userName origin |> Option.defaultValue $"Herkunft: {originLabel userName origin}"

/// Der Zeitpunkt einer Zeile der Historie als `TT.MM. HH:MM` in Ortszeit (§7.11).
let historyWhenText (occurredAt: DateTime) : string =
    occurredAt.ToLocalTime().ToString("dd.MM. HH:mm", germanCulture ())

/// Der Betrag rechts in einer Zeile der Historie (§7.11): der Betrag des Eintrags mit Vorzeichen und Währung wie die
/// Split-Zeilen, ohne Betrag leer (`LedgerHistoryLine.Amount`, ledger-zfj78).
let historyAmountText (line: LedgerHistoryLine) : string option =
    line.Amount |> Option.map (fun m -> Money.formatAmountText false true m.Amount m.Currency)

/// Die Einträge der Historie nach §7.11, neueste oben, mit dem Betrag des Eintrags rechts, falls er einen trägt.
let historyItems (lines: LedgerHistoryLine list) : HistoryList.Item list =
    lines
    |> historyLinesForDisplay
    |> List.map (fun line ->
        { Key = string line.Sequence
          When = historyWhenText line.OccurredAt
          Who = historyWhoTag line.UserName line.Origin
          Text = line.Description
          Amount = historyAmountText line })

/// Die Beschriftung der aufklappbaren Zeile: „Historie (n)“, solange die Zahl noch nicht feststeht nur „Historie“.
let historyToggleLabel (history: RemoteData<LedgerHistoryLine list>) : string =
    match history with
    | Success lines -> $"Historie ({List.length lines})"
    | _ -> "Historie"

/// Ist die Historie dieser Buchung im Detail aufgeklappt? Beim Öffnen des Details ist sie zu (ledger-zfj78).
let historyOpen (model: Model) (entry: LedgerEntryView) : bool =
    model.HistoryOpenFor = Some entry.Id

/// Die Beschriftung des Filter-Knopfs am Payee (ADR 0053): der volle Name, keine Kürzung.
/// `None` unter denselben Bedingungen wie `payeeMenuLabel`: kein Payee zum Filtern.
let payeeFilterLabel (entry: LedgerEntryView) : string option =
    payeeMenuLabel entry
    |> Option.bind (fun _ -> entry.Payee)
    |> Option.map (fun payee -> $"Nur Buchungen von {payee.Trim()} zeigen")

/// Die Beschriftung des Filter-Knopfs an der Kategorie: `None` bei Split und bei einer
/// Buchung ohne Kategorie (`categoryMenuLabel`, auch Übertrag ohne Kategorie, Konto außerhalb des Budgets).
let categoryFilterLabel (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string option =
    categoryMenuLabel isOnBudget entry
    |> Option.map (fun _ -> $"Nur Buchungen in {categoryLabelQualified isOnBudget entry} zeigen")

/// Die Hinweisleiste des Details, höchstens eine, in dieser Rangfolge: weggenommen (gelöscht, verworfen, zusammengelegt),
/// wartend, dann ein gescheiterter Befehl (Prüfvermerk, Kategorie, Rückfrage, Memo, Betrag). Seit ledger-cmd1j ohne „Noch
/// nicht in YNAB“ und ohne „Erneut senden“ (ADR 0119).
type DetailNotice =
    /// Neutral, ohne Aktion (ledger-k2p9w): das Wort des Grunds im Badge, der Satz trägt den Zeitpunkt aus der
    /// Historie, wenn sie da ist.
    | RemovedNotice of removal: EntryRemovalView * reason: string
    /// Gelb, ohne Aktion: die Buchung wartet als unsicheres Duplikat (ADR 0093 Punkt 3).
    | PossibleDuplicateNotice
    /// Ohne Aktion, wie die vier darunter: ein gescheiterter Befehl, abgelehnt rot, unklar gelb (ledger-y73w7). Hier der zum
    /// Prüfvermerk.
    | ReviewMarkNotice of FailureLine
    | CategoryNotice of FailureLine
    | QuestionNotice of FailureLine
    | MemoNotice of FailureLine
    | AmountNotice of FailureLine

/// Die gelbe Leiste einer wartenden Buchung (Abweichung (e) zum Prototyp Version 17). Das unsichere Duplikat heißt
/// überall „Vielleicht doppelt“, in der Zeile kurz „doppelt?“ (Entscheidung Roman, 2026-12-12, banking-import-zm271).
let possibleDuplicateNoticeBadge = "Vielleicht doppelt"
/// Der Satz der gelben Leiste (banking-import-m7b3z).
let possibleDuplicateNoticeReason = "Wartet auf deine Entscheidung."
/// Die gelbe Zeile der Duplikat-Karte im Durchgehen.
let reviewDuplicateMetaText = "Vielleicht doppelt"

/// Der Zeitpunkt, an dem die Buchung weggenommen wurde: der jüngste Historie-Eintrag mit `Removes`
/// (ledger-k2p9w); ohne geladene Historie `None`.
let removedAtOf (history: RemoteData<LedgerHistoryLine list>) : DateTime option =
    match history with
    | Success lines ->
        lines |> List.filter (fun l -> l.Removes) |> List.tryLast |> Option.map (fun l -> l.OccurredAt)
    | _ -> None

/// Der Satz der Leiste einer Buchung, die nicht mehr zählt: das Wort des Grunds und der Zeitpunkt aus der Historie
/// (`removedAtOf`); ohne geladene Historie steht der Satz ohne Zeit da.
let removedNoticeReason (removal: EntryRemovalView) (history: RemoteData<LedgerHistoryLine list>) : string =
    match removedAtOf history with
    | Some at -> $"{removalWordAtStart removal} am {formatDateTime at}. Zählt nicht zum Kontostand."
    | None -> $"{removalWordAtStart removal}. Zählt nicht zum Kontostand."

let detailNoticeFor
    (rowState: ReviewMarkRowState option)
    (history: RemoteData<LedgerHistoryLine list>)
    (entry: LedgerEntryView)
    : DetailNotice option =
    match entry.Removal with
    | Some removal -> Some (RemovedNotice (removal, removedNoticeReason removal history))
    | None when entry.PossibleDuplicate.IsSome -> Some PossibleDuplicateNotice
    | None -> reviewMarkHintFor rowState |> Option.map ReviewMarkNotice

/// Wie `detailNoticeFor`, mit der Kategorie: gelöscht, wartend und der Prüfvermerk haben Vorrang, danach der
/// gescheiterte Befehl zur Kategorie (höchstens eine Leiste).
let detailNoticeWithCategory
    (rowState: ReviewMarkRowState option)
    (categoryRow: CategoryRowState option)
    (history: RemoteData<LedgerHistoryLine list>)
    (entry: LedgerEntryView)
    : DetailNotice option =
    match detailNoticeFor rowState history entry with
    | Some notice -> Some notice
    | None -> categoryHintFor categoryRow |> Option.map CategoryNotice

/// Wie `detailNoticeWithCategory`, mit der Rückfrage: alle bisherigen Hinweise haben Vorrang, danach
/// der gescheiterte Befehl zur Rückfrage (höchstens eine Leiste).
let detailNoticeWithQuestion
    (rowState: ReviewMarkRowState option)
    (categoryRow: CategoryRowState option)
    (questionRow: QuestionRowState option)
    (history: RemoteData<LedgerHistoryLine list>)
    (entry: LedgerEntryView)
    : DetailNotice option =
    match detailNoticeWithCategory rowState categoryRow history entry with
    | Some notice -> Some notice
    | None -> questionHintFor questionRow |> Option.map QuestionNotice

/// Wie `detailNoticeWithQuestion`, mit dem Memo: alle bisherigen Hinweise haben Vorrang, danach
/// der gescheiterte Befehl zum Memo (höchstens eine Leiste, ADR 0062).
let detailNoticeWithMemo
    (rowState: ReviewMarkRowState option)
    (categoryRow: CategoryRowState option)
    (questionRow: QuestionRowState option)
    (memoRow: MemoRowState option)
    (history: RemoteData<LedgerHistoryLine list>)
    (entry: LedgerEntryView)
    : DetailNotice option =
    match detailNoticeWithQuestion rowState categoryRow questionRow history entry with
    | Some notice -> Some notice
    | None -> memoHintFor memoRow |> Option.map MemoNotice

/// Wie `detailNoticeWithMemo`, mit dem Betrag: alle bisherigen Hinweise haben Vorrang, danach
/// der gescheiterte Befehl zum Betrag (höchstens eine Leiste, ADR 0092).
let detailNoticeWithAmount
    (rowState: ReviewMarkRowState option)
    (categoryRow: CategoryRowState option)
    (questionRow: QuestionRowState option)
    (memoRow: MemoRowState option)
    (amountRow: AmountRowState option)
    (history: RemoteData<LedgerHistoryLine list>)
    (entry: LedgerEntryView)
    : DetailNotice option =
    match detailNoticeWithMemo rowState categoryRow questionRow memoRow history entry with
    | Some notice -> Some notice
    | None -> amountHintFor amountRow |> Option.map AmountNotice

/// Die Hinweisleiste dieser Buchung (höchstens eine). Steht Memo oder Betrag dieser Buchung offen, nennt der Editor seinen
/// Fehler selbst, die Leiste zeigt ihn nicht ein zweites Mal. Rein.
let detailNoticeOf (model: Model) (entry: LedgerEntryView) : DetailNotice option =
    let editsMemo = model.MemoEdit |> Option.exists (fun e -> e.MemoEntryId = entry.Id)
    let editsAmount = model.AmountEdit |> Option.exists (fun e -> e.AmountEntryId = entry.Id)
    detailNoticeWithAmount
        (model.ReviewMarkRows |> Map.tryFind entry.Id)
        (model.CategoryRows |> Map.tryFind entry.Id)
        (model.QuestionRows |> Map.tryFind entry.Id)
        (if editsMemo then None else model.MemoRows |> Map.tryFind entry.Id)
        (if editsAmount then None else model.AmountRows |> Map.tryFind entry.Id)
        model.History
        entry

/// Die Nachricht des Prüf-Knopfs im Detail: an setzt `Reviewed`, aus `Unreviewed`, über denselben
/// Weg wie die Schaltfläche an der Zeile (`StartSetReviewMark`).
let reviewedSwitchMsg (entryId: Guid) (on: bool) : Msg =
    StartSetReviewMark (entryId, (if on then Reviewed else Unreviewed))

/// Der Prüf-Knopf im Detail (ledger-zfj78, Prototyp Version 17): ersetzt den Schalter „Geprüft“.
type DetailReviewButton = {
    Label: string
    /// Hauptaktion (gefüllt im Akzent), sonst Rahmenknopf.
    Primary: bool
    /// Was ein Tipp setzt: dieselbe Nachricht wie zuvor der Schalter (`reviewedSwitchMsg`).
    Msg: Msg
}

/// Text, Art und Wirkung des Prüf-Knopfs je Stand: ungeprüft „Geprüft“ als Hauptaktion, geprüft „Als ungeprüft
/// markieren“ als Rahmenknopf. Auch „Geprüft“ ist ein Rahmenknopf, solange „Erledigt“ die Hauptaktion ist (ledger-xh9mz):
/// bei einer offenen Frage an den Nutzer dieses Geräts, und neben jeder Karte im Durchgehen (ledger-nhaa2).
let detailReviewButtonFor (model: Model) (entry: LedgerEntryView) : DetailReviewButton =
    if entry.NeedsReview then
        let otherIsPrimary = detailBesideReviewCard model || (entry.OpenQuestion |> Option.exists (asksMe model.Users))
        { Label = "Geprüft"; Primary = not otherIsPrimary; Msg = reviewedSwitchMsg entry.Id true }
    else
        { Label = "Als ungeprüft markieren"; Primary = false; Msg = reviewedSwitchMsg entry.Id false }

/// Ton, Badge und Satz der Hinweisleiste: eine Ablehnung rot, ein unklarer Ausgang und „Vielleicht doppelt“ gelb, eine
/// weggenommene Buchung grau. Rein.
let detailNoticeProps (notice: DetailNotice) : Detail.NoticeProps =
    match notice with
    | RemovedNotice (removal, reason) ->
        { Tone = Detail.NoticeNeutral; Badge = removalWordAtStart removal; Reason = reason; Action = None }
    | PossibleDuplicateNotice ->
        { Tone = Detail.NoticeYellow; Badge = possibleDuplicateNoticeBadge; Reason = possibleDuplicateNoticeReason; Action = None }
    | ReviewMarkNotice hint
    | CategoryNotice hint
    | QuestionNotice hint
    | MemoNotice hint
    | AmountNotice hint ->
        { Tone = (if FailureLine.isUnclear hint then Detail.NoticeYellow else Detail.NoticeRed)
          Badge = hint.Title
          Reason = ErrorDisplay.sentenceStart hint.Reason
          Action = None }

/// Die Beschriftung einer Split-Zeile: Kategorie, Übertrag oder offen.
///
/// Eine `ToCategory`-Zeile erscheint voll qualifiziert ("Gruppe: Name", ADR 0045), wenn
/// `groupNames` (`LedgerEntryView.SplitCategoryGroupNames`) ihre Kategorie-Id kennt.
let splitTargetLabel (groupNames: Map<Guid, string>) (split: TransactionSplit) : string =
    match split.Target with
    | ToCategory (YnabCategoryId id, name) -> qualify (Map.tryFind id groupNames) name
    | ToTransfer (_, accountName) -> $"Übertrag: {accountName}"
    | Uncategorized -> "kein Ziel"

/// Die Zeilen der Split-Feldzeile: Ziel und Betrag.
let splitLineTexts (entry: LedgerEntryView) : (string * string) list =
    entry.Splits
    |> List.map (fun split ->
        splitTargetLabel entry.SplitCategoryGroupNames split, Money.formatAmountText false true split.Amount.Amount split.Amount.Currency)

/// Die Karte der Split-Zeilen im Detail; leer heißt keine Karte. Auf einem Konto außerhalb des Budgets keine, auch bei
/// einer alten Aufteilung: die Zeilen nennen Kategorien, die dort nicht gelten (ledger-hhgab). Rein.
let detailSplitLines (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : (string * string) list =
    if entryOutsideBudget isOnBudget entry then [] else splitLineTexts entry

let private accountNameOf (model: Model) (entry: LedgerEntryView) : string =
    match model.Accounts with
    | Success view ->
        view.Accounts
        |> List.tryFind (fun a -> a.Id = entry.AccountId)
        |> Option.map (fun a -> a.Name)
        |> Option.defaultValue "Konto"
    | _ -> "Konto"

/// Der Wochentag kurz wie im Prototyp (`toLocaleDateString('de-DE', {weekday:'short'})`): „Mo.“ bis „So.“.
let private weekdayShort (date: DateTime) : string =
    match date.DayOfWeek with
    | DayOfWeek.Monday -> "Mo."
    | DayOfWeek.Tuesday -> "Di."
    | DayOfWeek.Wednesday -> "Mi."
    | DayOfWeek.Thursday -> "Do."
    | DayOfWeek.Friday -> "Fr."
    | DayOfWeek.Saturday -> "Sa."
    | _ -> "So."

/// Der Tag im Kopf des Details nach `dLabel` (Prototyp Version 17, Abweichung (c), ledger-zfj78): „Heute“, „Gestern“,
/// sonst Wochentag kurz und `TT.MM.`, etwa „Fr., 06.11.“; aus einem anderen Jahr als `today` mit Jahr, „Fr., 06.11.2025“.
/// `today` ist der Kalendertag in Europe/Berlin (`Client.BerlinDate.today`).
let detailDayText (today: DateTime) (date: DateTime) : string =
    match (date.Date - today.Date).Days with
    | 0 -> "Heute"
    | -1 -> "Gestern"
    | _ ->
        let dayMonth = dayMonthText date
        let year = if date.Year = today.Year then "" else string date.Year
        weekdayShort date + ", " + dayMonth + year

/// Die Zeile unter dem Payee im Kopf: „<Tag> · <Konto>“ (ledger-zfj78).
let detailSubtitleFor (today: DateTime) (accountName: string) (entry: LedgerEntryView) : string =
    $"{detailDayText today entry.Date} · {accountName}"

/// Der Inhalt unter „Historie (n)“: Laden, Fehler mit „Erneut versuchen“, Leerzustand oder die Zeilen nach §7.11.
let private historyView (dispatch: Msg -> unit) (entry: LedgerEntryView) (history: RemoteData<LedgerHistoryLine list>) =
    match history with
    | NotAsked -> Html.none
    | Loading -> Loading.centered "Historie wird geladen…"
    | Failure message ->
        ErrorDisplay.cardCompact
            $"Historie konnte nicht geladen werden: {message}"
            (Some (fun () -> dispatch (LoadHistory entry.Id)))
    | Success [] -> HistoryList.empty "Noch keine Einträge"
    | Success lines -> HistoryList.list "detail-history-list" (historyItems lines)

/// Eine Buchung, die nicht mehr zählt (gelöscht, verworfen, zusammengelegt), ist im Detail ein Lesezustand (ledger-q1hw2): gedämpfter
/// Betrag und Text, kein Prüf-Knopf; „alle zeigen“ bleibt.
let detailReadOnly (entry: LedgerEntryView) : bool = entry.Removal.IsSome

/// Zeigt das Detail den Prüf-Knopf? Nicht bei einer Buchung, die nicht mehr zählt (sie nimmt keinen
/// Prüfvermerk an) und nicht bei einer wartenden (ADR 0093 Punkt 6).
let detailReviewSwitchVisible (entry: LedgerEntryView) : bool =
    not (detailReadOnly entry) && (heldLockReason entry).IsNone

/// Bietet das Detail "Buchung löschen" an (ledger-z6sya, ADR 0092 Punkt 1)? Nicht bei abgeglichenen und schon
/// gelöschten Buchungen (ADR 0091 Punkt 3) und nicht bei einer wartenden (ADR 0093 Punkt 6).
let detailDeleteVisible (entry: LedgerEntryView) : bool =
    entry.Removal.IsNone && not entry.Reconciled && (heldLockReason entry).IsNone

/// Warum „Buchung löschen“ für diese Buchung scheiterte, oder `None` (ledger-k68sd).
let deleteFailureFor (model: Model) (entry: LedgerEntryView) : FailureLine option =
    model.DeleteFailure |> Option.filter (fun (id, _) -> id = entry.Id) |> Option.map snd

/// Ein gescheitertes Speichern als Zeile über dem Fuß eines Sheets (`Feedback.sheetLine`), nach einer Ablehnung mit
/// `refused` vorne. Rein.
let failureSheetLine (refused: string) (line: FailureLine) : Feedback.Message =
    let note = FailureLine.note line
    if FailureLine.isUnclear line then { Tone = Feedback.Tone.Warning; Action = note.Action; Detail = note.Detail; Act = None }
    else { Tone = Feedback.Tone.Error; Action = refused; Detail = note.Detail; Act = None }

/// Der Titel einer Ablehnung von „Buchung anlegen“ im Sheet; steht die Buchung schon da, ist er ein eigener Satz. Rein.
let captureRefusedTitle (line: FailureLine) : string =
    if line.Title = bookingAlreadyRecordedTitle then line.Title + "." else line.Title

/// Eine Ablehnung von „Buchung anlegen“ in Panel und Dialog: nur der Grund, bei einer schon vorhandenen Buchung der ganze
/// Satz. Rein.
let captureRefusedText (line: FailureLine) : string =
    if line.Title = bookingAlreadyRecordedTitle then bookingAlreadyRecordedText else line.Reason

/// Der Grund am gesperrten Payee: die eigene Sperre, sonst die offene Eingabe (ledger-t5qsd). Rein.
let payeeLockHint (model: Model) (entry: LedgerEntryView) : string option =
    payeeLockFor entry |> Option.orElse (inputHeldTitle model)

/// Der Grund an der Payee-Zeile und am Payee der Karte bei offener Eingabe. `None` bei einer eigenen Sperre: die nennt nur
/// der Pfeil (`payeeLockHint`). Rein.
let payeeHeldTitle (model: Model) (entry: LedgerEntryView) : string option =
    if (payeeLockFor entry).IsSome then None else inputHeldTitle model

/// Der Grund an „Aufteilen“ bzw. „Ändern“, in derselben Reihenfolge wie `payeeLockHint`. Rein.
let splitActionLockHint (model: Model) (entry: LedgerEntryView) : string option =
    splitLockReason entry |> Option.orElse (inputHeldTitle model)

/// Der Grund an der Memo-Aktion, in derselben Reihenfolge wie `payeeLockHint`. Rein.
let memoLockHint (model: Model) (entry: LedgerEntryView) : string option =
    (memoActionFor entry).DisabledReason |> Option.orElse (inputHeldTitle model)

/// Der Grund an der Kategorie-Zeile einer aufgeteilten Buchung bei offener Eingabe: sie öffnet den Split-Editor. Die
/// Auswahl einer nicht aufgeteilten Buchung bleibt frei (ledger-t5qsd). Rein.
let categoryHeldTitle (model: Model) (entry: LedgerEntryView) : string option =
    match categoryLockFor entry with
    | CategoryOpensSplitEditor when not (entryOutsideBudget (accountOnBudget model.Accounts) entry) -> inputHeldTitle model
    | _ -> None

/// Die Nachricht eines Tipps auf die Payee-Zeile: öffnet die Payee-Auswahl, wenn der Payee sich
/// ändern lässt und gerade kein Aufruf läuft, sonst nichts (ledger-fxt09).
let payeeEditMsg (model: Model) (entry: LedgerEntryView) : Msg option =
    if Components.Ledger.State.payeeEditOpenable model entry then Some (OpenPayeeEdit entry.Id) else None

/// Die Nachricht des Betrags-Knopfs im Kopf, oder `None`, wenn er nichts öffnen darf
/// (`State.amountEditOpenable`, ledger-m7mye, ADR 0092).
let amountEditMsg (model: Model) (entry: LedgerEntryView) : Msg option =
    if Components.Ledger.State.amountEditOpenable model entry then Some (OpenAmountEdit entry.Id)
    else None

/// Der Kopf des Details im Panel: Payee als Titel (oder „ohne Payee“ gedämpft), darunter „<Tag> · <Konto>“,
/// rechts Schließen (ledger-zfj78). Im Sheet stellt `BottomSheet.view` Titel und Unterzeile.
/// Die Beschriftung des Rückwegs oben im Detail-Panel der Buchungen (ledger-dxxj7): „‹ Übersicht“ führt zur
/// Übersicht im Panel (ledger-rd7gb).
let detailBackLabel = "Übersicht"

let private detailTitleHead (today: DateTime) (model: Model) (entry: LedgerEntryView) (onClose: (unit -> unit) option) =
    Detail.titleHead (payeeLabel entry) (payeeMissing entry) (detailSubtitleFor today (accountNameOf model entry) entry) onClose

/// Der Ton einer Rückmeldung im Design-System.
let private noteTone (tone: FeedbackTone) : Feedback.Tone =
    match tone with
    | FeedbackOk -> Feedback.Tone.Ok
    | FeedbackWarning -> Feedback.Tone.Warning
    | FeedbackError -> Feedback.Tone.Error
    | FeedbackInfo -> Feedback.Tone.Info

/// Das Feld als Wert von `data-note-field` an der Bestätigung.
let private noteFieldName (field: DetailNoteField) : string =
    match field with
    | AtCategory -> "category"
    | AtSplits -> "splits"
    | AtAmount -> "amount"
    | AtMemo -> "memo"
    | AtPayee -> "payee"
    | AtAsk -> "ask"
    | AtQuestion -> "question"

/// Die Klassen einer Zeile unter einem Feld des Details: Einzug wie die Felder, Linie unten.
let private detailUnderFieldRow = $"px-4 detail-inset py-1.5 border-b {Tokens.Borders.subtle}"

/// Die Bestätigung unter einem Feld des Details (ledger-p5y9s, R3 Platz 1): „✓ Geändert · Rückgängig“, rot
/// bei einem Fehler. „Rückgängig“ schickt dieselbe Nachricht wie früher der Toast.
/// Text und „Rückgängig“ der Bestätigung (`Feedback.fieldNoteWith`), mit `data-testid="detail-note"` und dem Feld.
/// `asRow`: als eigene Zeile unter einem Feld (mit Einzug und Linie), sonst in der Knopfzeile unter dem Knopf.
let private detailNoteLine (dispatch: Msg -> unit) (asRow: bool) (note: DetailNote) : ReactElement =
    let act =
        note.Undo
        |> Option.bind detailNoteUndoMsg
        |> Option.map (fun msg -> ({ Label = undoToastLabel; OnClick = fun () -> dispatch msg } : Feedback.Act))
    Html.div [
        prop.custom ("data-testid", "detail-note")
        prop.custom ("data-note-field", noteFieldName note.Field)
        if asRow then prop.className detailUnderFieldRow
        prop.children [ Feedback.fieldNoteWith (noteTone note.Tone) note.Text act ]
    ]

let private detailNoteView (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) (field: DetailNoteField) : ReactElement =
    match detailNoteAt model entry.Id field with
    | Some note when note.Text <> "" ->
        detailNoteLine dispatch true note
    | _ -> Html.none

/// Leuchtet das Feld der Bestätigung gerade (`Feedback.flash`)?
let private noteFlashing (model: Model) (entry: LedgerEntryView) (field: DetailNoteField) : bool =
    detailNoteAt model entry.Id field |> Option.exists (fun note -> note.Flashing)

/// Die Betragszeile: der Betrag als Knopf, der das Sheet "Betrag" öffnet; gesperrt steht er ohne Pfeil, mit dem
/// Grund darunter (ADR 0092). Rechts der Prüfstand, nicht bei einer Buchung, die nicht mehr zählt: sie ist ein
/// Lesezustand ohne Prüf-Knopf, ein „zu prüfen“ daneben verspräche eine Aktion, die es nicht gibt.
let private detailAmountRow (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) =
    let amountElement =
        match amountLockFor (accountOnBudget model.Accounts) entry with
        | Some reason -> Detail.amountLocked entry.Amount.Amount entry.Amount.Currency (detailReadOnly entry) reason
        | None ->
            Detail.amountButton
                entry.Amount.Amount
                entry.Amount.Currency
                amountEditLabel
                (inputHeldTitle model)
                (amountEditMsg model entry |> Option.map (fun msg -> fun () -> dispatch msg))
    React.Fragment [
        Html.div [
            prop.className ("rounded-md" + (if noteFlashing model entry AtAmount then " " + Feedback.flash else ""))
            prop.children [
                Detail.amountRow amountElement (if detailReadOnly entry then Html.none else Detail.reviewStatus entry.NeedsReview)
            ]
        ]
        detailNoteView dispatch model entry AtAmount
    ]

/// Der Kopf über dem Split-Editor: der Gesamtbetrag des Editors ohne Knopf. Kommt der Editor aus
/// dem Sheet "Betrag", steht dort schon der neue Betrag (ledger-m7mye).
let private splitEditorHead
    (today: DateTime)
    (model: Model)
    (entry: LedgerEntryView)
    (editor: SplitLogic.SplitEditorState)
    (onClose: (unit -> unit) option)
    =
    Detail.head
        (Detail.amount editor.Total.Amount editor.Total.Currency (detailReadOnly entry))
        (detailSubtitleFor today (accountNameOf model entry) entry)
        onClose

/// Wo der Kategorie-Picker aufgeht: am PC als Popover im Panel, am Handy und in der
/// Kompaktliste als Inhalt des Detail-Sheets, der das Detail ersetzt (ledger-ea70s, §7.15).
type CategoryPickerPlacement =
    | PickerPopover
    | PickerSheet

let categoryPickerPlacement (form: DetailForm) : CategoryPickerPlacement =
    match form with
    | DetailPanel -> PickerPopover
    | DetailSheet -> PickerSheet

/// Die Fußzeile des Pickers: "Stand vor 3 Min", fehlt, solange kein Abruf gelang.
let categoryStandLabel (model: Model) (now: DateTime) : string option =
    model.CategoriesLoadedAt |> Option.map (fun at -> availableAgeLabel at now)

/// Ladezustand des Pickers aus dem Abruf der Kategorien (ledger-dmw83): ohne Liste lädt er
/// (auch vor dem ersten Abruf), nach einem Fehler bietet er "Erneut versuchen" mit dem
/// allgemeinen Satz. Eine Lücke in den Settings gibt es nicht mehr: die Kategorien kommen aus
/// BBs Kategorienliste (ynab-sync-t62zr).
let categoryLoadState (categories: RemoteData<YnabCategory list>) : CategoryPicker.PickerLoadState =
    match categories with
    | NotAsked | Loading -> CategoryPicker.PickerLoading
    | Failure _ -> CategoryPicker.PickerFailed None
    | Success _ -> CategoryPicker.PickerReady

/// Die Zeilen der Karte "Budget nach dem Wechsel" für diese Buchung; leer, wenn die Karte
/// nicht steht oder zu einer anderen Buchung gehört.
let categoryCardLinesFor (model: Model) (entry: LedgerEntryView) : CategoryPicker.CategoryChangeCard.ChangeLine list =
    match model.CategoryCard with
    | Some card when card.EntryId = entry.Id ->
        card.Lines |> List.map (fun r -> { Label = r.Label; OldText = r.OldText; NewText = r.NewText })
    | _ -> []

/// Die Nachricht des Klicks auf den Pfeil oder die Kategorie-Zeile: öffnet den Picker, ein
/// zweiter Klick schließt ihn. Gesperrte Buchungen tun nichts, ebenso eine auf einem Konto außerhalb des Budgets: das
/// Feld ist dort nur Text (ledger-hhgab).
let categoryArrowMsg (model: Model) (entry: LedgerEntryView) : Msg option =
    match categoryLockFor entry with
    | _ when entryOutsideBudget (accountOnBudget model.Accounts) entry -> None
    | CategoryEditable ->
        if model.CategoryPickerFor = Some entry.Id then Some CloseCategoryPicker
        else Some (OpenCategoryPicker entry.Id)
    // Bei einer Split-Buchung öffnet der Pfeil den Split-Editor (ledger-pafkp), nicht neben einer offenen Eingabe.
    | CategoryOpensSplitEditor when entryInputOpen model -> None
    | CategoryOpensSplitEditor -> Some (OpenSplitEditor entry.Id)
    | _ -> None

/// Die Kategorie im Kopf des Details (Tafel 4.9, ledger-fa1fp): am PC voll qualifiziert
/// ("Gruppe: Name", ADR 0039), im Sheet am Handy kurz (der Blattname). Split-Zeilen im Detail
/// bleiben voll qualifiziert (`splitTargetLabel`, ADR 0045): dort wäre die Kurzform mehrdeutig,
/// weil zwei Zeilen denselben Blattnamen in verschiedenen Gruppen tragen können. Auf einem Konto außerhalb des Budgets
/// „außerhalb des Budgets“ (ledger-hhgab).
let detailCategoryLabel (form: DetailForm) (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string =
    if entryOutsideBudget isOnBudget entry then outsideBudgetText else
    // Eine aufgeteilte Buchung heißt im Detail „Aufgeteilt“, ihre Zeilen stehen in der Karte darunter
    // (Prototyp Version 17, ledger-zfj78).
    if entry.CategoryName.IsNone && not (List.isEmpty entry.Splits) then "Aufgeteilt" else
    match form with
    | DetailPanel -> categoryLabelQualified isOnBudget entry
    | DetailSheet -> categoryLabel isOnBudget entry

/// Der Text im Feld „Kategorie“ des Details: „Übertrag → <Konto>“ bei einem Übertrag, sonst `detailCategoryLabel`; auf
/// einem Konto außerhalb des Budgets auch bei einem Übertrag „außerhalb des Budgets“ (ledger-hhgab). Rein.
let detailCategoryText (model: Model) (entry: LedgerEntryView) : string =
    let isOnBudget = accountOnBudget model.Accounts
    match transferCategoryLabel model entry with
    | Some transfer when not (entryOutsideBudget isOnBudget entry) -> transfer
    | _ -> detailCategoryLabel model.DetailForm isOnBudget entry

/// Die Farbe des Werts im Feld „Kategorie“ des Details: gedämpft bei einer Buchung, die nicht mehr zählt, und bei
/// „außerhalb des Budgets“, Gelb nur bei „ohne Kategorie“ (ADR 0087 Punkt 3). Rein.
let detailCategoryColor (model: Model) (entry: LedgerEntryView) : string =
    let isOnBudget = accountOnBudget model.Accounts
    if detailReadOnly entry || entryOutsideBudget isOnBudget entry then Tokens.Colors.textMuted
    elif isWithoutCategory isOnBudget entry then Tokens.Colors.attention
    else Tokens.Colors.textPrimary

/// Die Nachricht einer Wahl im Picker des Details (ledger-qvjvs): ein Konto macht die Buchung
/// zum Übertrag (`setEntryTransfer`), eine Kategorie geht weiter über `setEntryCategory`.
let detailPickerMsg (entryId: Guid) (choice: CategoryPicker.PickerChoice) : Msg option =
    match choice with
    | CategoryPicker.ChoseAccount account -> Some (StartSetEntryTransfer (entryId, account, false))
    | CategoryPicker.ChoseCategory id -> Some (StartSetEntryCategory (entryId, id))
    | CategoryPicker.ChoseToBeBudgeted -> None

/// Die wählbaren Übertrag-Ziele aus der Sicht „Übertragsziele“ (ledger-fb961), ohne das eigene Konto. Solange die
/// Sicht nicht geladen ist, ist die Liste leer; den Grund dafür zeigt `transferTargetsLoadState`.
let transferTargetsExcluding (own: LedgerAccountId option) (model: Model) : TransferTargetView list =
    match model.TransferTargets with
    | Success targets -> targets |> List.filter (fun t -> Some t.AccountId <> own)
    | _ -> []

/// Bietet die Buchung „Übertrag auf Konto“ an? Nur, wenn ihr Konto im Budget steht: der Server lehnt jeden Übertrag
/// über die Budget-Grenze ab (`transferAccountNotBudgetText`, ledger-zhcmq). Eine Bewertungsbuchung nie: der Server
/// lehnt jeden Übertrag an ihr ab (`valuationTransferReason`, ledger-nwd34).
let entryOffersTransfer (model: Model) (entry: LedgerEntryView) : bool =
    entry.Origin <> ValuedFromDepot && accountOnBudget model.Accounts entry.AccountId

/// Die Übertrag-Ziele einer Buchung (Detail, Split-Editor, „Barabhebung“): ohne das Konto, auf dem sie steht; auf einem
/// Konto außerhalb des Budgets keine.
let transferTargetsFor (model: Model) (entry: LedgerEntryView) : TransferTargetView list =
    if entryOffersTransfer model entry then transferTargetsExcluding (Some (LedgerAccountId entry.AccountId)) model
    else []

/// Ein Übertrag-Ziel als Konto-Zeile im Picker: die Zeile trägt die Kassenbuch-Konto-Id (`AccountId`, ledger-pjqs6).
let pickerAccountOfTarget (target: TransferTargetView) : CategoryPicker.PickerAccount =
    { Id = target.AccountId; Name = target.Name }

/// Der Ladezustand der Übertragsziele für den Konten-Abschnitt eines Pickers (ledger-vq2g8): Fehler oder Laden.
let transferTargetsLoadState (targets: RemoteData<TransferTargetView list>) : CategoryPicker.PickerLoadState =
    match targets with
    | Success _ -> CategoryPicker.PickerReady
    | Failure _ -> CategoryPicker.PickerFailed None
    | NotAsked | Loading -> CategoryPicker.PickerLoading

/// Der Ladezustand des Konten-Abschnitts im Picker einer Buchung: ohne Übertrag (Konto außerhalb des Budgets) fehlt der
/// Abschnitt ganz, also auch sein Lade- oder Fehlerhinweis.
let transferTargetsLoadFor (model: Model) (entry: LedgerEntryView) : CategoryPicker.PickerLoadState =
    if entryOffersTransfer model entry then transferTargetsLoadState model.TransferTargets else CategoryPicker.PickerReady

/// Was alle Picker im Kassenbuch teilen (Detail, Split, Auswahl-Leiste, Neue Buchung): die Kategorien
/// ohne interne, "Ohne Kategorie", Stand, Laden und "Erneut versuchen"; ohne Konten, ohne Auswahl.
/// Jeder Ort setzt mit `with`, was er anders braucht.
let private basePickerProps (dispatch: Msg -> unit) (model: Model) : CategoryPicker.CategoryPickerProps =
    { Categories = model.Categories |> RemoteData.toOption |> Option.defaultValue [] |> withoutInternalCategories
      Current = None
      Suggested = []
      Recent = recentPickerIds model.RecentCategories
      Accounts = []
      CurrentAccount = None
      AccountsLoad = CategoryPicker.PickerReady
      OfferWithout = true
      ToBeBudgeted = None
      StandLabel = categoryStandLabel model DateTime.Now
      LoadState = categoryLoadState model.Categories
      OnRetry = fun () -> dispatch LoadCategories
      OnSelect = ignore
      OnClose = ignore }

/// Die Props des Pickers im Detail: Kategorien und, wie im Split, die Konten des Budgets im
/// Abschnitt "Übertrag auf Konto" (ledger-qvjvs). Bei einem Übertrag ist sein Ziel angehakt.
let detailPickerProps (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) : CategoryPicker.CategoryPickerProps =
    { basePickerProps dispatch model with
        Current = entry.CategoryId |> Option.map YnabCategoryId
        Suggested = model.CategorySuggestions
        Accounts = transferTargetsFor model entry |> List.map pickerAccountOfTarget
        CurrentAccount = entry.TransferAccountId
        AccountsLoad = transferTargetsLoadFor model entry
        OnSelect = fun choice -> detailPickerMsg entry.Id choice |> Option.iter dispatch
        OnClose = fun () -> dispatch CloseCategoryPicker }

/// Die Kategorie-Zeile mit Pfeil, Picker (Popover oder Sheet) und, nach einer Änderung,
/// der Karte "Budget nach dem Wechsel" darunter. Auf einem Konto außerhalb des Budgets nur der Text, ohne Klick, Pfeil
/// und Picker; ein Platzhalter hält die Breite des Pfeils (ledger-hhgab).
let private categoryField (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) : ReactElement =
    let isOnBudget = accountOnBudget model.Accounts
    let outside = entryOutsideBudget isOnBudget entry
    let pickerOpen = model.CategoryPickerFor = Some entry.Id
    let heldBy = categoryHeldTitle model entry
    let arrowHint = categoryLockHint (categoryLockFor entry) |> Option.orElse heldBy
    let arrowMsg = categoryArrowMsg model entry
    let onArrow = fun () -> arrowMsg |> Option.iter dispatch
    let pickerProps = detailPickerProps dispatch model entry
    React.Fragment [
        Html.div [
            // Das Popover hängt unter dieser Zeile (`position: relative`, wie bei den Chips). Nach einer Änderung
            // leuchtet die Zeile kurz (ledger-p5y9s).
            prop.className ("relative" + (if noteFlashing model entry AtCategory then " " + Feedback.flash else ""))
            prop.children [
                Detail.fieldRowHeld
                    heldBy
                    (if arrowMsg.IsSome then Some onArrow else None)
                    "detail-category"
                    "Kategorie"
                    (Detail.valueText
                        (if heldBy.IsSome then Tokens.Colors.textMuted else detailCategoryColor model entry)
                        (detailCategoryText model entry))
                    (Some (
                        React.Fragment [
                            // „alle zeigen“ setzt wie zuvor der Trichter den Kategorie-Filter (ADR 0053, ledger-zfj78).
                            match categoryFilterLabel isOnBudget entry, entry.CategoryId with
                            | Some label, Some categoryId ->
                                Detail.showAllLink label (fun () -> dispatch (FilterByRowCategory categoryId))
                            | _ -> ()
                            if outside then Detail.pickerArrowSpacer ()
                            else Detail.pickerArrow categoryArrowLabel pickerOpen arrowHint onArrow
                        ]
                    ))
                match categoryPickerPlacement model.DetailForm with
                | PickerPopover when outside -> ()
                | PickerPopover -> CategoryPicker.popoverInPanel pickerOpen pickerProps
                // Im Sheet ersetzt die Auswahl den Inhalt (`detailSheetView`, §7.15).
                | PickerSheet -> ()
            ]
        ]
        detailNoteView dispatch model entry AtCategory
        // ledger-xbgv2: derselbe Zustand wie auf der Karte, als Zeile unter der Bestätigung am Feld.
        match counterpartTakeoverHint entry with
        | Some text ->
            Html.div [
                prop.className detailUnderFieldRow
                prop.children [
                    Feedback.stateNote
                        "detail-takeover"
                        text
                        { Label = undoToastLabel; OnClick = fun () -> dispatch (StartRevokeCounterpartTakeover entry.Id) }
                        (counterpartTakeoverRunning model entry.Id)
                ]
            ]
        | None -> ()
        match categoryCardLinesFor model entry with
        | [] -> ()
        | lines ->
            Html.div [
                prop.custom ("data-testid", "category-change-card")
                prop.className $"px-4 detail-inset detail-line py-3 border-b {Tokens.Borders.subtle}"
                prop.children [ CategoryPicker.CategoryChangeCard.view lines ]
            ]
    ]

/// Die Nachricht des festen Knopfs im Feld Split ("Aufteilen" bzw. "Ändern"): öffnet den Editor,
/// wenn die Sperren der Buchung es erlauben, sonst nichts (ledger-pafkp). Auf einem Konto außerhalb des Budgets fehlt
/// der Knopf (ledger-hhgab).
let splitActionMsg (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : Msg option =
    if entryOutsideBudget isOnBudget entry || (splitLockReason entry).IsSome then None else Some (OpenSplitEditor entry.Id)

/// Läuft gerade ein Aufruf zur Rückfrage dieser Buchung?
let private questionBusy (model: Model) (entryId: Guid) : bool =
    (model.QuestionRows |> Map.tryFind entryId) = Some QuestionSending

/// Die Nachricht des Knopfs „<Name> fragen“, „Fragen“ bzw. „Frage zurücknehmen“ in der Knopfzeile: `None`, wenn er
/// gesperrt ist oder gerade ein Aufruf läuft (ledger-p2hd0).
let askActionMsg (model: Model) (entry: LedgerEntryView) : Msg option =
    let action = questionActionFor model.Users entry
    if action.DisabledReason.IsSome || questionBusy model entry.Id then None
    else
        match action.Target with
        | TargetAsk (AskOne user) -> Some (StartQuestion (entry.Id, AskUser user))
        | TargetAsk (AskFromMenu _) -> Some (ToggleAskMenu AskMenuInDetail)
        | TargetAsk NobodyToAsk -> None
        | TargetWithdraw questionId -> Some (StartQuestion (entry.Id, WithdrawQuestion questionId))

/// Trägt „fragen“ hier eine Auswahl (ab drei Nutzern), und steht sie an dieser Stelle offen? `None` ohne Auswahl.
let askMenuOpenAt (model: Model) (place: AskMenuPlace) (target: QuestionTarget) : bool option =
    match target with
    | TargetAsk (AskFromMenu _) -> Some (model.AskMenu = Some place)
    | _ -> None

/// Die offene Auswahl „Fragen“ an dieser Stelle, je Nutzer ein Eintrag; `pick` schickt die Wahl.
let private askMenuView (dispatch: Msg -> unit) (model: Model) (framed: bool) (place: AskMenuPlace) (pick: User -> Msg) : ReactElement option =
    match askChoiceOf model.Users with
    | AskFromMenu users when model.AskMenu = Some place ->
        let items : Detail.AskMenuItem list =
            users
            |> List.map (fun user ->
                let (UserId id) = user.Id
                { Key = string id; Label = askUserLabel user; OnClick = fun () -> dispatch (pick user) })
        Some (Detail.AskMenu framed true items (fun () -> dispatch CloseAskMenu))
    | _ -> None

/// Die Nachricht von „Erledigt“ an der Frage oben im Detail. `None`: der Knopf fehlt, weil die Frage nicht an den Nutzer
/// dieses Geräts geht oder „Erledigt, weiter“ auf der Karte daneben steht (ledger-xh9mz).
let detailResolveMsg (model: Model) (entry: LedgerEntryView) : Msg option =
    match entry.OpenQuestion with
    | Some question when asksMe model.Users question && not (detailBesideQuestionCard model) ->
        Some (StartQuestion (entry.Id, ResolveQuestion question.QuestionId))
    | _ -> None

/// Ist „Erledigt“ an der Frage gefüllt? Neben der Karte im Durchgehen ein Rahmenknopf (ledger-nhaa2).
let detailResolvePrimary (model: Model) : bool = not (detailBesideReviewCard model)

/// Die offene Frage oben im Detail (ledger-p2hd0): „Lena fragt dich“ mit „Erledigt“ (`detailResolveMsg`), sonst eine Zeile
/// „Du hast Lena gefragt“. Nach „Erledigt“ steht an diesem Platz die Bestätigung mit „Rückgängig“.
let private questionBlock (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) : ReactElement =
    React.Fragment [
        match entry.OpenQuestion with
        | Some question ->
            let text = questionText model.Users question
            let time = dayTimeText DateTime.Today question.AskedAt
            if asksMe model.Users question then
                let resolve : Feedback.Act option =
                    detailResolveMsg model entry |> Option.map (fun msg -> { Label = resolveQuestionLabel; OnClick = fun () -> dispatch msg })
                Detail.question text time resolve (detailResolvePrimary model) (questionBusy model entry.Id)
            else
                Detail.questionAsked text time
        | None -> ()
        match detailNoteAt model entry.Id AtQuestion with
        | Some note when note.Text <> "" ->
            Html.div [
                prop.className "px-4 detail-inset py-1.5"
                prop.children [ detailNoteLine dispatch false note ]
            ]
        | _ -> ()
    ]

/// Die Knopfzeile unter den Feldern (Prototyp Version 17 `.btnrow`, ledger-zfj78): „Aufteilen“ (bei einer
/// aufgeteilten Buchung „Ändern“) öffnet den Split-Editor und ersetzt das Feld Split; „<Name> fragen“ mit Flagge (ab drei
/// Nutzern „Fragen“ mit Auswahl darunter) bzw. „Frage zurücknehmen“. Gesperrte Knöpfe nennen ihren Grund darunter, eine
/// offene Eingabe daneben nur im `title` (ledger-t5qsd). Auf einem Konto außerhalb des Budgets steht nur „fragen“ da, über
/// die ganze Breite (ledger-hhgab).
let private detailActionRow
    (dispatch: Msg -> unit)
    (model: Model)
    (entry: LedgerEntryView)
    : ReactElement =
    let isOnBudget = accountOnBudget model.Accounts
    let offersSplit = not (entryOutsideBudget isOnBudget entry)
    let splitLock = if offersSplit then splitLockReason entry else None
    let ask = questionActionFor model.Users entry
    Detail.actionRowWith
        (askMenuView dispatch model true AskMenuInDetail (fun user -> StartQuestion (entry.Id, AskUser user)))
        [ if offersSplit then
              Detail.rowAction
                  "detail-split-action"
                  (SplitLogic.splitActionLabel entry)
                  None
                  (splitActionLockHint model entry)
                  false
                  (fun () -> splitActionMsg isOnBudget entry |> Option.iter dispatch)
          // Nach „fragen“ wechselt der Knopf die Beschriftung und leuchtet kurz (ledger-enjex): er ist selbst die
          // Bestätigung und das Rückgängig. Die Hülle trägt das Leuchten, der Knopf bleibt derselbe (Fokus).
          Html.div [
              prop.custom ("data-testid", "detail-ask-wrap")
              prop.className ("flex rounded-lg" + (if noteFlashing model entry AtAsk then " " + Feedback.flash else ""))
              prop.children [
                  Detail.rowActionWith
                      (askMenuOpenAt model AskMenuInDetail ask.Target)
                      "detail-ask"
                      ask.Label
                      (Some (Icons.flag Icons.SM Icons.Question))
                      ask.DisabledReason
                      (questionBusy model entry.Id)
                      (fun () -> askActionMsg model entry |> Option.iter dispatch)
              ]
          ] ]
        [ match splitLock with
          | Some text -> "detail-split-lock-hint", text
          | None -> ()
          match ask.DisabledReason with
          | Some reason -> "detail-ask-lock-hint", reason
          | None -> () ]
        // Unter dem Knopf nur, wenn er nicht selbst das Rückgängig ist (`questionNote`), oder bei einem Fehler.
        [ match detailNoteAt model entry.Id AtAsk with
          | Some note when note.Text <> "" -> detailNoteLine dispatch false note
          | _ -> () ]

/// Die Nachricht der Memo-Aktion ("Memo hinzufügen" bzw. "Bearbeiten"): `None`, wenn sie
/// gesperrt ist, eine Eingabe offen ist oder gerade ein Aufruf läuft (ledger-fa1fp, ADR 0062).
let memoActionMsg (model: Model) (entry: LedgerEntryView) : Msg option =
    if (memoLockHint model entry).IsSome || (model.MemoRows |> Map.tryFind entry.Id) = Some MemoSending then None
    else Some (StartMemoEdit entry.Id)

/// Der Text der Memo-Aktion ohne Memo (Prototyp Version 17, Skizze ledger-vf5h6): „hinzufügen ›“.
let memoEmptyText = "hinzufügen"

/// Das Eingabefeld des Memos, wenn es für diese Buchung offen ist.
let memoEditFor (model: Model) (entry: LedgerEntryView) : MemoEdit option =
    model.MemoEdit |> Option.filter (fun edit -> edit.MemoEntryId = entry.Id)

/// Das Eingabefeld des Memos für diese Buchung (mehrzeilig, design-system-x045q): am PC im Panel an der Stelle des
/// Blocks, am Handy als Inhalt des Detail-Sheets (`DetailBottomSheet`).
let private memoEditorFor
    (dispatch: Msg -> unit)
    (memoRow: MemoRowState option)
    (entry: LedgerEntryView)
    (edit: MemoEdit)
    : ReactElement =
    let problem =
        match memoDraftProblem edit.MemoDraft, memoRow with
        | Some problem, _ -> Some (ErrorDisplay.FieldProblem.Refused problem)
        | None, Some (MemoCommandFailed line) -> Some (failureAtField (fun l -> ErrorDisplay.sentenceStart l.Reason) line)
        | None, _ -> None
    let busy = (memoRow = Some MemoSending)
    Detail.memoEditor
        { Value = edit.MemoDraft
          OnChange = fun text -> dispatch (MemoEditChanged text)
          OnSave = fun () -> dispatch (StartSaveMemo entry.Id)
          OnCancel = fun () -> dispatch CancelMemoEdit
          Busy = busy
          Problem = problem
          MaxLength = ynabMemoMaxLength
          SaveDisabled = busy || (memoDraftProblem edit.MemoDraft).IsSome }

/// Das Memo im Detail als Block (Skizze ledger-vf5h6 Bild 11, design-system-x045q): „Memo“ links oben, rechts
/// „Bearbeiten ›“ bzw. „hinzufügen ›“, darunter der ganze Text über die volle Breite; ohne Memo nur die Kopfzeile.
/// Ist das Feld offen, steht an dieser Stelle das Eingabefeld (am PC im Panel). Ist die Aktion gesperrt (in YNAB
/// gelöscht), nennt ein Text unter dem Memo den Grund.
let private memoField
    (dispatch: Msg -> unit)
    (model: Model)
    (memoRow: MemoRowState option)
    (entry: LedgerEntryView)
    (textColor: string)
    : ReactElement =
    match memoEditFor model entry with
    | Some edit -> memoEditorFor dispatch memoRow entry edit
    | None ->
        let action = memoActionFor entry
        let openMsg = memoActionMsg model entry
        let memo = memoTextOf entry
        // Die ganze Fläche und die Aktion öffnen das Eingabefeld. Die Aktion trägt den Namen („Memo hinzufügen“
        // bzw. „Bearbeiten“), sichtbar „hinzufügen ›“ bzw. „Bearbeiten ›“; gesperrt oder während eines Aufrufs
        // wirkt sie nicht.
        Detail.fieldBlock
            (openMsg |> Option.map (fun msg -> fun () -> dispatch msg))
            "detail-memo"
            "Memo"
            (Detail.fieldBlockAction
                "detail-memo-action"
                (if memo.IsSome then "Bearbeiten" else memoEmptyText)
                action.Label
                (if openMsg.IsSome then None else Some (memoLockHint model entry |> Option.defaultValue action.Label))
                (fun () -> openMsg |> Option.iter dispatch))
            [ match memo with
              | Some text -> Detail.blockText textColor text
              | None -> ()
              match action.DisabledReason with
              | Some reason -> Detail.blockLockHint "detail-memo-lock-hint" reason
              | None -> () ]

/// Die externen Links des Buchungs-Details als (Beschriftung, Adresse) (ledger-rjhwp). Leer
/// für eine Buchung ohne Treffer; ein fehlendes Feld (`null`) gilt defensiv als leer. Client und
/// Server werden zusammen ausgeliefert, das Feld kommt nur vom Server zum Client.
let detailExternalLinks (entry: LedgerEntryView) : (string * string) list =
    if isNull (box entry.ExternalLinks) then []
    else entry.ExternalLinks |> List.map (fun link -> link.Label, link.Url)

/// Die Link-Zeilen von Karte und Detail als (Titel, Nummer, Adresse): eine Amazon-Bestellung heißt „Bestellung bei
/// Amazon“ mit der Nummer darunter, die übrigen Links tragen ihre Beschriftung (Abweichung (d)).
let reviewLinks (entry: LedgerEntryView) : (string * string option * string) list =
    let prefix = "Bestellung "
    detailExternalLinks entry
    |> List.map (fun (label, url) ->
        if label.StartsWith prefix then "Bestellung bei Amazon", Some (label.Substring prefix.Length), url
        else label, None, url)

/// Die Link-Zeilen unter dem Payee (ledger-zfj78): „Bestellung bei …“ mit der Nummer darunter und „öffnen“. Sheet
/// und Seitenpanel teilen sich `detailContent`, damit auch diese Zeilen in beiden dieselben sind.
let externalLinksField (entry: LedgerEntryView) : ReactElement list =
    reviewLinks entry |> List.map (fun (title, detail, url) -> Detail.externalLinkRow title detail url)

// ============================================
// Regel aus der Buchung (ledger-hg5m5)
// ============================================

/// Das offene Formular aus der gezeigten Buchung (Regel oder erwartete Einnahme), `true` am Handy (Sheet), `false` am PC
/// (Panel, Dialog).
type EntryFormSlot = bool -> EntryForm option

let ruleFromEntryLabel = "Regel anlegen"

/// Der feste Eintrag „Regel anlegen“ unter den Feldern des Details; ohne Payee und außerhalb des Budgets keiner.
let private ruleFromEntryRow (dispatch: Msg -> unit) (entry: LedgerEntryView) : ReactElement =
    let openForm = fun () -> dispatch (RuleFromEntryRequested entry.Id)
    Detail.fieldRowWith
        (Some openForm)
        "detail-rule"
        ruleFromEntryLabel
        Html.none
        (Some (Detail.forwardArrow "detail-rule-arrow" ruleFromEntryLabel None openForm))

let private dismissOfferLabel = "Angebot ausblenden"

/// Das Angebot unter der Kategorie nach einer Änderung: „Regel für „<Payee>“ anlegen?“ mit „Anlegen“ und ×.
let private ruleOfferRow (dispatch: Msg -> unit) (entry: LedgerEntryView) (payee: string) : ReactElement =
    Detail.offerRow
        "rule-offer"
        { Tone = Feedback.Tone.Info
          Text = ruleOfferText payee
          Accept = Some { Label = "Anlegen"; OnClick = fun () -> dispatch (RuleFromEntryRequested entry.Id) }
          Running = false
          DismissLabel = dismissOfferLabel
          OnDismiss = fun () -> dispatch RuleOfferDismissed }

/// Die Hüllen für den neuen Preis im Detail oder auf der Karte und wohin der Fokus geht, wenn eine Stufe der nächsten weicht.
type private RuleAmountShell = {
    TestId: string
    FocusHeir: string
    Offer: string -> Feedback.Offer -> ReactElement
    Note: string -> string -> string -> Feedback.Act -> bool -> ReactElement
}

/// „Auf 9,99 € ändern?“ und was daraus wurde (categorization-gkrpn): Angebot, Ergebnis mit „Rückgängig“ oder Fehler, alles an
/// derselben Stelle.
let private ruleAmountBlock (dispatch: Msg -> unit) (shell: RuleAmountShell) (amount: EntryRules.RuleAmountOffer) : ReactElement =
    let offer tone text accept running : ReactElement =
        shell.Offer
            shell.TestId
            { Tone = tone
              Text = text
              Accept = accept
              Running = running
              DismissLabel = dismissOfferLabel
              OnDismiss = fun () -> dispatch RuleOfferDismissed }
    // Ohne „Erneut“ verschwindet der Knopf mit dem Fokus: ein eigener Key, damit `KeepFocus` ihn weitergibt.
    let failed (failure: EntryRules.RuleAmountFailure) (again: Msg) =
        (if failure.CanRetry then shell.TestId else $"{shell.TestId}-held"),
        shell.TestId,
        offer (noteTone failure.Tone) failure.Text (if failure.CanRetry then Some { Label = "Erneut"; OnClick = fun () -> dispatch again } else None) false
    let changed running =
        shell.Note
            $"{shell.TestId}-done"
            $"{shell.TestId}-undo"
            (EntryRules.ruleAmountDoneText amount)
            { Label = undoToastLabel; OnClick = fun () -> dispatch StartUndoRuleAmount }
            running
    let key, testId, block =
        match amount.Step with
        | EntryRules.AmountOffered
        | EntryRules.ChangingAmount ->
            shell.TestId,
            shell.TestId,
            offer
                Feedback.Tone.Info
                (EntryRules.ruleAmountAskText amount)
                (Some { Label = "Ändern"; OnClick = fun () -> dispatch StartRuleAmountChange })
                (EntryRules.ruleAmountRuns amount)
        | EntryRules.AmountChangeFailed failure -> failed failure StartRuleAmountChange
        | EntryRules.AmountUndoFailed failure -> failed failure StartUndoRuleAmount
        | EntryRules.RuleAmountChanged _
        | EntryRules.UndoingAmount -> $"{shell.TestId}-done", $"{shell.TestId}-done", changed (EntryRules.ruleAmountRuns amount)
    React.KeyedFragment (key, [ Feedback.KeepFocus $"[data-testid='{testId}']" shell.FocusHeir; block ])

let private ruleAmountInDetail : RuleAmountShell =
    { TestId = "detail-rule-amount"
      FocusHeir = "[data-testid='detail-category-arrow']"
      Offer = Detail.offerRow
      Note =
        fun testId undoId text act running ->
            Html.div [
                prop.className detailUnderFieldRow
                prop.children [ Feedback.outcomeNote Feedback.Tone.Info testId undoId text act running ]
            ] }

/// Das Feld „Kategorie“ auf der Karte genau dieser Buchung: geht die Karte weiter, bekommt die nächste keinen Fokus, Enter heißt
/// dort „Passt“. `ids`: „review“ oder „questions“, wie an den übrigen Teilen der Karte.
let private cardFieldOf (ids: string) (entryId: Guid) : string = $"[data-entry='{entryId}'] [data-testid='{ids}-category']"

let private ruleAmountOnCard (ids: string) (entryId: Guid) : RuleAmountShell =
    { TestId = "review-rule-amount"
      FocusHeir = cardFieldOf ids entryId
      Offer = ReviewCard.offerRow
      Note = Feedback.outcomeNote Feedback.Tone.Info }

/// Der Kopf des Formulars im Panel, der Weg zurück zur Buchung und der Titel (§7.15).
let private entryFormHead (form: EntryForm) : ReactElement =
    match form.Head with
    | BackAndTitle ->
        Html.div [
            prop.className $"flex items-center gap-2 px-4 py-2 border-b {Tokens.Borders.subtle}"
            prop.children [
                PageHeader.backButtonFor (Some "Zurück zur Buchung") form.OnBack
                Html.h2 [ prop.className $"min-w-0 truncate {Tokens.FontSizes.lg} font-semibold {Tokens.Colors.textPrimary}"; prop.text form.Title ]
            ]
        ]
    | LikeDetail subtitle ->
        React.Fragment [
            Detail.backRow "Buchung" "Formular schließen" form.OnBack
            Detail.titleHead form.Title false subtitle None
        ]

/// Die Unterzeile des Formulars im Kopf eines Sheets.
let private entryFormSubtitle (head: EntryFormHead) : string option =
    match head with
    | BackAndTitle -> None
    | LikeDetail subtitle -> Some subtitle

// ============================================
// Erwartete Einnahme aus der Buchung (budgeting-sctz7)
// ============================================

/// Die Zeile „Jeden Monat erwarten“ unter „Regel anlegen“ (`Components.Ledger.State.expectedRowFor`).
let private expectFromEntryRow (dispatch: Msg -> unit) (entry: LedgerEntryView) (row: ExpectedRow) : ReactElement =
    let openForm = fun () -> dispatch (ExpectFromEntryRequested entry.Id)
    Html.div [
        prop.className (if row.Flashing then Feedback.flash else "")
        prop.children [
            Detail.fieldRowWith
                (Some openForm)
                "detail-expected"
                row.Label
                Html.none
                (Some (Detail.forwardArrow "detail-expected-arrow" row.Label None openForm))
        ]
    ]

/// Alles unter dem Kopf, in der Ordnung des Prototyps Version 17 (ledger-zfj78): Betrag mit Prüfstand,
/// Hinweisleiste, offene Frage, Prüf-Knopf, die Zeilen Kategorie (mit Split-Karte und Regel-Angebot), Memo, Payee, Bestell-Link
/// und „Regel anlegen“, die Knopfzeile Aufteilen und Fragen, die aufklappbare Historie, die Herkunft und „Buchung
/// löschen“. Panel und Sheet teilen ihn; den Kopf mit dem Payee stellt die Hülle.
let private detailContent (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) : ReactElement list =
    let rowState = model.ReviewMarkRows |> Map.tryFind entry.Id
    let memoRow = model.MemoRows |> Map.tryFind entry.Id
    let muted = detailReadOnly entry
    let textColor = if muted then Tokens.Colors.textMuted else Tokens.Colors.textPrimary
    let payeeOpenMsg = payeeEditMsg model entry
    let payeeHeldBy = payeeHeldTitle model entry

    [ detailAmountRow dispatch model entry

      match detailNoticeOf model entry with
      | Some notice -> Detail.notice (detailNoticeProps notice)
      | None -> ()

      questionBlock dispatch model entry

      // Eine Buchung, die nicht mehr zählt, oder eine wartende nimmt keinen Prüfvermerk an: kein Knopf. Der Knopf schickt
      // dieselbe Nachricht wie zuvor der Schalter; Rückmeldung und Rückgängig bleiben (ledger-zfj78).
      if detailReviewSwitchVisible entry then
          let button = detailReviewButtonFor model entry
          Detail.reviewButton button.Label button.Primary (rowState = Some ReviewMarkSending) (fun () -> dispatch button.Msg)

      Html.div [
          prop.className $"mt-1 border-t {Tokens.Borders.subtle}"
          prop.children [
              // Kategorie: voll qualifiziert am PC (ADR 0039), „alle zeigen“ setzt den Kategorie-Filter, der Pfeil
              // öffnet den Picker (ledger-sfab0). Filtern und Ändern sind getrennte Ziele (ADR 0053).
              categoryField dispatch model entry

              match detailSplitLines (accountOnBudget model.Accounts) entry with
              | [] -> ()
              | lines ->
                  Html.div [
                      prop.className (if noteFlashing model entry AtSplits then Feedback.flash else "")
                      prop.children [ Detail.splitCard lines ]
                  ]

              detailNoteView dispatch model entry AtSplits

              // Höchstens eins der beiden Angebote (`RuleOffer`).
              match ruleAmountFor model entry, ruleOfferFor model entry with
              | Some amount, _ -> ruleAmountBlock dispatch ruleAmountInDetail amount
              | None, Some payee -> ruleOfferRow dispatch entry payee
              | None, None -> Html.none

              // Memo und Payee leuchten nach einer Änderung, darunter steht die Bestätigung (ledger-enjex).
              Html.div [
                  prop.className (if noteFlashing model entry AtMemo then Feedback.flash else "")
                  prop.children [ memoField dispatch model memoRow entry textColor ]
              ]

              detailNoteView dispatch model entry AtMemo

              // Payee: Name, „alle zeigen“ (setzt die Suche, ledger-d9z3n) und der Pfeil zur Payee-Auswahl
              // (ledger-fxt09). Ein Tipp auf die Zeile öffnet ebenfalls die Auswahl.
              Html.div [
                  prop.className (if noteFlashing model entry AtPayee then Feedback.flash else "")
                  prop.children [
                      Detail.fieldRowHeld
                          payeeHeldBy
                          (payeeOpenMsg |> Option.map (fun msg -> fun () -> dispatch msg))
                          "detail-payee"
                          "Payee"
                          (Detail.valueText
                              (if muted || payeeMissing entry || payeeHeldBy.IsSome then Tokens.Colors.textMuted else Tokens.Colors.textPrimary)
                              (payeeLabel entry))
                          (Some (
                              React.Fragment [
                                  match payeeFilterLabel entry, entry.Payee with
                                  | Some label, Some payee -> Detail.showAllLink label (fun () -> dispatch (FilterByRowPayee payee))
                                  | _ -> ()
                                  Detail.forwardArrow
                                      "detail-payee-arrow"
                                      payeeEditLabel
                                      (if payeeOpenMsg.IsSome then None else Some (payeeLockHint model entry |> Option.defaultValue payeeEditLabel))
                                      (fun () -> payeeOpenMsg |> Option.iter dispatch)
                              ]
                          ))
                  ]
              ]

              detailNoteView dispatch model entry AtPayee

              yield! externalLinksField entry

              if (Components.Ledger.State.ruleSeedIn model entry).IsSome then ruleFromEntryRow dispatch entry

              match Components.Ledger.State.expectedRowFor model entry with
              | Some row -> expectFromEntryRow dispatch entry row
              | None -> ()
          ]
      ]

      detailActionRow dispatch model entry

      Detail.historySection
          (historyToggleLabel model.History)
          (historyOpen model entry)
          (fun () -> dispatch ToggleHistory)
          (historyView dispatch entry model.History)

      Detail.originLine (detailOriginText entry.UserName entry.Origin)

      // Ganz unten wie im Prototyp (Version 17): "Buchung löschen" in Rot ohne Fläche, klein, volle Breite.
      if detailDeleteVisible entry then
          Detail.block "detail-delete" [] [
              Button.view {
                  Button.defaultProps with
                      Text = "Buchung löschen"
                      Variant = Button.DangerOutline
                      Size = Button.Small
                      IsBusy = model.DeletingEntries.Contains entry.Id
                      ClassName = Some "w-full"
                      OnClick = fun () -> dispatch (StartDeleteEntry entry.Id)
              }
              // Scheitert das Löschen, steht der Grund unter dem Knopf, das Detail bleibt offen (ledger-k68sd).
              match deleteFailureFor model entry with
              | Some line ->
                  Html.div [
                      prop.custom ("data-testid", "detail-delete-error")
                      prop.children [ ErrorDisplay.fieldProblem (failureAtField FailureLine.sentence line) ]
                  ]
              | None -> ()
          ] ]

/// Das Detail als Seitenpanel (PC). Gerendert in der Spalte der Liste (`FilterBarColumn`).
// ============================================
// Split-Editor (ledger-pafkp, ADR 0058, Handoff Ablauf 4)
// ============================================

/// Das gescheiterte Speichern der Aufteilung als Zeile über "Speichern".
let private splitSaveMessage (editor: SplitLogic.SplitEditorState) : Feedback.Message option =
    editor.SaveError |> Option.map (fun line -> failureSheetLine line.Title line)

let private isSavingSplit (model: Model) (editor: SplitLogic.SplitEditorState) : bool =
    (model.CategoryRows |> Map.tryFind editor.EntryId) = Some CategorySending

/// Gesamtbetrag und Rest über den Zeilen. Beträge ohne Vorzeichen, wie die Eingabe; der Rest ist
/// offen (gelb), zu viel verteilt (rot) oder ausgeglichen (neutral), ledger-ng110.
let splitSummaryProps (editor: SplitLogic.SplitEditorState) : SplitUi.SummaryProps =
    let rest = SplitLogic.remainder editor
    let text (value: decimal) = Money.formatAmountText false true value editor.Total.Currency
    { TotalText = text (abs editor.Total.Amount)
      RestText = text rest
      Rest =
        if rest > 0m then SplitUi.RestOpen
        elif rest < 0m then SplitUi.RestOver
        else SplitUi.RestBalanced }

let private lineCategoryId (line: SplitLogic.SplitDraftLine) : YnabCategoryId option =
    match line.Target with
    | Some (ToCategory (id, _)) -> Some id
    | _ -> None

let private lineAccountId (line: SplitLogic.SplitDraftLine) : LedgerAccountId option =
    match line.Target with
    | Some (ToTransfer (id, _)) -> Some id
    | _ -> None

/// Die Nachricht einer Wahl im Picker einer Split-Zeile (ledger-pjqs6): ein Konto wird zum Übertrag auf das
/// Kassenbuch-Konto, eine Kategorie zur Kategorie der Zeile. "Zu verteilen" gibt es hier nicht.
let splitPickerMsg (index: int) (choice: CategoryPicker.PickerChoice) : Msg option =
    match choice with
    | CategoryPicker.ChoseCategory id -> Some (SelectSplitCategory (index, id))
    | CategoryPicker.ChoseAccount id -> Some (SelectSplitAccount (index, id))
    | CategoryPicker.ChoseToBeBudgeted -> None

/// Der Picker einer Zeile: dieselben Props wie im Kategorie-Feld, ohne Vorschläge zum Payee, dazu
/// die wählbaren Übertrag-Konten.
let splitTargetPickerProps
    (dispatch: Msg -> unit)
    (model: Model)
    (entry: LedgerEntryView)
    (index: int)
    (line: SplitLogic.SplitDraftLine)
    : CategoryPicker.CategoryPickerProps =
    { basePickerProps dispatch model with
        Current = lineCategoryId line
        Recent = []
        Accounts = transferTargetsFor model entry |> List.map pickerAccountOfTarget
        CurrentAccount = lineAccountId line
        AccountsLoad = transferTargetsLoadFor model entry
        OnSelect = fun choice -> splitPickerMsg index choice |> Option.iter dispatch
        OnClose = fun () -> dispatch CloseSplitPicker }

/// Der Inhalt des Editors, für Panel und Sheet derselbe: Summe, Zeilen, "Zeile hinzufügen". Der
/// Ziel-Picker je Zeile (Kategorie oder Konto) ist am PC ein Popover unter der Zeile, am Handy ersetzt er
/// den Inhalt des Sheets (`detailSheetView`, §7.15).
let private splitEditorBody
    (dispatch: Msg -> unit)
    (model: Model)
    (entry: LedgerEntryView)
    (editor: SplitLogic.SplitEditorState)
    : ReactElement list =
    let saving = isSavingSplit model editor
    let placement = categoryPickerPlacement model.DetailForm
    let lineCount = List.length editor.Lines
    [ yield SplitUi.summary (splitSummaryProps editor)
      for index, line in List.indexed editor.Lines do
          yield
              Html.div [
                  prop.key (string index)
                  prop.className "relative"
                  prop.children [
                      SplitUi.line
                          { Index = index
                            TargetLabel = SplitLogic.targetLabel line
                            TargetChosen = line.Target.IsSome
                            AmountText = line.AmountText
                            AmountError =
                                if SplitLogic.lineAmountInvalid line.AmountText then Some Capture.amountInvalidText else None
                            Memo = line.Memo
                            Locked = saving
                            CanRemove = lineCount > 1
                            OnPickTarget = fun () -> dispatch (OpenSplitTargetPicker index)
                            OnAmount = fun text -> dispatch (SetSplitLineAmount (index, text))
                            OnMemo = fun text -> dispatch (SetSplitLineMemo (index, text))
                            OnRest = fun () -> dispatch (FillSplitLineRest index)
                            OnRemove = fun () -> dispatch (RemoveSplitLine index) }
                      match placement with
                      | PickerPopover ->
                          CategoryPicker.popoverInPanel
                              (editor.Picker = SplitLogic.SplitTargetPickerFor index)
                              (splitTargetPickerProps dispatch model entry index line)
                      | PickerSheet -> ()
                  ]
              ]
      yield
          SplitUi.lineActions
              (SplitLogic.canAddLine editor && not saving)
              (fun () -> dispatch AddSplitLine)
              (not saving)
              (fun () ->
                  dispatch (
                      StartSplitCashback (SplitLogic.cashbackTarget (quickAddAccountOf model) (transferTargetsFor model entry))
                  )) ]

/// Der Editor im offenen Detail dieser Buchung, sonst `None`.
let splitEditorFor (model: Model) (entry: LedgerEntryView) : SplitLogic.SplitEditorState option =
    model.SplitEditor |> Option.filter (fun e -> e.EntryId = entry.Id)

/// Das Detail als Seitenpanel (PC). Gerendert in der Spalte der Liste (`FilterBarColumn`). Mit
/// offenem Editor ersetzt er die Felder; Kopf und Hülle bleiben, die Fußleiste trägt "Abbrechen"
/// und "Speichern".
// ============================================
// Payee-Auswahl (ledger-fxt09)
// ============================================

/// Die offene Payee-Auswahl, wenn sie zu dieser Buchung gehört.
let payeeEditOf (model: Model) (entry: LedgerEntryView) : PayeeEdit option =
    model.PayeeEdit |> Option.filter (fun edit -> edit.PayeeEntryId = entry.Id)

/// Die Eigenschaften der Payee-Auswahl für eine Buchung: Payee, Vorschläge des Kassenbuchs und
/// die Rückrufe. `focusSearch`: am PC der Fokus in der Suche, am Handy nicht (§7.9).
let payeePickerProps (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) (edit: PayeeEdit) (focusSearch: bool) : PayeePicker.PayeePickerProps =
    { Current = entry.Payee
      Suggestions =
        model.PayeeChoices |> RemoteData.toOption |> Option.defaultValue [] |> List.map (fun s -> s.Payee, s.Count)
      Loading = (match model.PayeeChoices with Loading -> true | _ -> false)
      LoadError = (match model.PayeeChoices with Failure message -> Some message | _ -> None)
      FieldError = edit.PayeeFieldError
      FocusSearch = focusSearch
      Busy = (model.PayeeRows |> Map.tryFind entry.Id) = Some PayeeSending
      OnPick = fun payee -> dispatch (StartSavePayee (entry.Id, payee))
      OnSearchChanged = fun () -> dispatch PayeeSearchEdited
      OnClose = fun () -> dispatch CancelPayeeEdit }

/// Am PC öffnet die Payee-Auswahl als Dialog über der Liste (§7.6, Auswahl), das Panel bleibt stehen.
let private payeeDialog (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) : ReactElement =
    match payeeEditOf model entry with
    | None -> Html.none
    | Some edit ->
        Modal.view
            { Modal.defaultProps with
                IsOpen = true
                OnClose = fun () -> dispatch CancelPayeeEdit
                Size = Modal.Large
                Title = Some "Payee"
                Subtitle = Some (payeeLabel entry) }
            [ Modal.body [ PayeePicker.view (payeePickerProps dispatch model entry edit (Viewport.isFinePointer ())) ] ]

// ============================================
// Sheet "Betrag" (ledger-m7mye, ADR 0092, Prototyp Version 17)
// ============================================

/// Das offene Sheet "Betrag", wenn es zu dieser Buchung gehört.
let amountEditOf (model: Model) (entry: LedgerEntryView) : AmountEdit option =
    model.AmountEdit |> Option.filter (fun edit -> edit.AmountEntryId = entry.Id)

/// Ausgabe oder Einnahme über einem Betragsfeld ohne Vorzeichen (Sheet "Betrag", "Neue Buchung"). Beide
/// Segmente halten den Fokus im Feld (`KeepsFocus`, design-system-ak97z), am Handy bleibt die Tastatur offen.
let private directionSegments (testId: string) (isOutflow: bool) (onChange: bool -> unit) : ReactElement =
    Segmented.view
        testId
        "Ausgabe oder Einnahme"
        [ { Segmented.segment "Ausgabe" isOutflow (fun () -> onChange true) with KeepsFocus = true }
          { Segmented.segment "Einnahme" (not isOutflow) (fun () -> onChange false) with KeepsFocus = true } ]

/// Der Inhalt des Sheets "Betrag": Ausgabe oder Einnahme, das Betragsfeld ohne Vorzeichen
/// (Zifferntastatur `decimal`, rechtsbündig, Mono, groß), bei einer aufgeteilten Buchung der
/// Hinweis, darunter der Satz zur Bank-Referenz. Handy (Sheet) und PC (Dialog) teilen ihn. Ein abgelehntes
/// Speichern zeigt den Feldfehler direkt unter dem Feld (`ErrorDisplay.inline'`, Styleguide §5,
/// ledger-q42pg), das Feld verweist per `aria-describedby` darauf, bekommt den Fokus und der Fehler
/// rollt ins Bild (`RevealAmountFieldError`).
let private amountFormBody (dispatch: Msg -> unit) (entry: LedgerEntryView) (edit: AmountEdit) : ReactElement list =
    let invalid = edit.AmountFieldError.IsSome
    [ directionSegments "amount-direction" edit.AmountIsOutflow (fun isOutflow -> dispatch (AmountDirectionChanged isOutflow))
      Html.div [
          prop.custom ("data-testid", "amount-input")
          prop.children [
              Input.text
                  { Input.textInputDefaults with
                      Value = edit.AmountDraft
                      OnChange = fun text -> dispatch (AmountDraftChanged text)
                      Placeholder = "0,00"
                      Size = Input.Large
                      InputMode = Some "decimal"
                      AriaLabel = Some "Betrag"
                      DescribedBy = (if invalid then Some amountFieldErrorId else None)
                      AriaInvalid = invalid
                      ClassName = Some (Input.amountFieldClass true invalid)
                      OnKeyDown =
                        Some (fun e ->
                            if e.key = "Enter" then
                                e.preventDefault ()
                                dispatch (StartSaveAmount entry.Id)) }
              match edit.AmountFieldError with
              | Some message ->
                  Html.div [
                      prop.id amountFieldErrorId
                      prop.custom ("data-testid", amountFieldErrorId)
                      prop.children [ ErrorDisplay.inline' message ]
                  ]
              | None -> ()
          ]
      ]
      if not (List.isEmpty entry.Splits) then ErrorDisplay.notice amountSplitNote
      Html.p [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"; prop.text amountBankReferenceNote ] ]

/// "Abbrechen" und "Speichern" des Sheets "Betrag", nebeneinander in voller Breite.
let private amountButtons (dispatch: Msg -> unit) (busy: bool) (entry: LedgerEntryView) : ReactElement =
    Html.div [
        prop.className "grid w-full grid-cols-2 gap-3"
        prop.children [
            Button.view
                { Button.defaultProps with
                    Text = "Abbrechen"
                    // Im Fuß neben der Hauptaktion ohne Füllung (Styleguide §2, ledger-gy77x).
                    Variant = Button.Outline
                    IsDisabled = busy
                    ClassName = Some "w-full"
                    OnClick = fun () -> dispatch CancelAmountEdit }
            // "Speichern" nimmt dem Betragsfeld den Fokus nicht: nach einem abgelehnten Speichern
            // bleibt die Tastatur am Handy offen und Roman tippt gleich weiter (ledger-q42pg).
            Button.view
                { Button.defaultProps with
                    Text = "Speichern"
                    Variant = Button.Primary
                    IsBusy = busy
                    ClassName = Some "w-full"
                    KeepsFocus = true
                    OnClick = fun () -> dispatch (StartSaveAmount entry.Id) }
        ]
    ]

/// Der Fuß des Sheets "Betrag". Scheitert das Speichern, steht der Grund über den Knöpfen (R3 Platz 2, `Feedback.sheetLine`,
/// ledger-enjex), abgelehnt rot, unklar gelb, ohne Toast; das Sheet bleibt mit dem Entwurf offen.
let private amountFooter (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) : ReactElement =
    let row = model.AmountRows |> Map.tryFind entry.Id
    Html.div [
        prop.className "flex w-full flex-col gap-2"
        prop.children [
            match row with
            | Some (AmountCommandFailed line) -> Feedback.sheetLine (failureSheetLine "Nicht geändert" line)
            | _ -> ()
            amountButtons dispatch (row = Some AmountSending) entry
        ]
    ]

/// Am PC öffnet "Betrag" als Dialog über der Liste, das Panel bleibt rechts stehen (Prototyp).
let private amountDialog (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) : ReactElement =
    match amountEditOf model entry with
    | None -> Html.none
    | Some edit ->
        Modal.view
            { Modal.defaultProps with
                IsOpen = true
                OnClose = fun () -> dispatch CancelAmountEdit
                Size = Modal.Large
                Title = Some "Betrag"
                Subtitle = Some (payeeLabel entry) }
            [ Modal.body [
                  Html.div [
                      prop.custom ("data-testid", "amount-form")
                      prop.className "flex flex-col gap-4"
                      prop.children (amountFormBody dispatch entry edit)
                  ]
              ]
              Modal.footer [ amountFooter dispatch model entry ] ]

/// Das Detail im Panel. `backToOverview` (Tab „Buchungen“, ledger-dxxj7, Skizze „Kassenbuch am PC, Buchung gewählt“):
/// oben `Detail.backRow` mit „‹ Übersicht“ und ✕, beide mit dem Schließschritt (`detailCloseStep`), darunter der Kopf
/// ohne zweites ✕. Im Durchgehen bleibt der Kopf mit ✕ (`backToOverview = false`).
let private detailPanelView (today: DateTime) (dispatch: Msg -> unit) (model: Model) (backToOverview: bool) (entry: LedgerEntryView) : ReactElement =
    match splitEditorFor model entry with
    | Some editor ->
        let saving = isSavingSplit model editor
        Detail.panel
            $"Aufteilen {payeeLabel entry}"
            // × führt zurück ins Detail wie Esc und „Abbrechen“ (ledger-hme9k), im Durchgehen nach „Aufteilen“ auf der Karte
            // zur Karte (ledger-k7e3s, `CloseSplitEditor`).
            [ splitEditorHead today model entry editor (Some (fun () -> dispatch (Components.Ledger.State.detailCloseStep model entry)))
              // Die Fußleiste steht im scrollenden Bereich, am unteren Rand haftend: bei wenigen Zeilen
              // folgt sie dem Inhalt, bei vielen bleibt sie sichtbar. Als eigene Zeile unter dem
              // Panel läge sie bei einer kurzen Liste unterhalb des Fensters.
              Detail.scrollBody (
                  [ yield Detail.sectionLabel "AUFTEILEN"
                    yield! splitEditorBody dispatch model entry editor
                    yield
                        SplitUi.footer
                            (splitSaveMessage editor)
                            (SplitLogic.canSave editor)
                            saving
                            (fun () -> dispatch CloseSplitEditor)
                            (fun () -> dispatch StartSaveSplits) ]
              ) ]
    | None ->
        React.Fragment [
            Detail.panel
                $"Detail {payeeLabel entry}"
                [ let close () = dispatch (Components.Ledger.State.detailCloseStep model entry)
                  if backToOverview then
                      Detail.backRow detailBackLabel "Detail schließen" close
                      detailTitleHead today model entry None
                  else
                      detailTitleHead today model entry (Some close)
                  Detail.scrollBody (detailContent dispatch model entry) ]
            amountDialog dispatch model entry
            payeeDialog dispatch model entry
        ]

/// „Seite nicht gewechselt“ im offenen Sheet der Buchung (§7.13 Platz 2, ledger-qbt3r): die Leiste liegt verdeckt darunter.
let private sheetNoticeLine (message: Feedback.Message) : ReactElement =
    Html.div [ prop.custom ("data-testid", "entry-sheet-notice"); prop.children [ Feedback.sheetLineSilentWrapping message ] ]

/// Ohne Fuß steht sie fest unter dem Kopf des Sheets, auch über einer gescrollten Auswahl.
let private pinnedNotice (notice: Feedback.Message option) : ReactElement list =
    notice |> Option.map sheetNoticeLine |> Option.toList

/// Dieselbe Zeile über dem Hauptknopf im Fuß des Sheets („Betrag“, „Aufteilen“).
let private footerWithNotice (notice: Feedback.Message option) (footer: ReactElement) : ReactElement list =
    [ Html.div [ prop.className "flex w-full flex-col gap-2"; prop.children [ (match notice with Some message -> sheetNoticeLine message | None -> Html.none); footer ] ] ]

/// Das Detail als BottomSheet (Handy, Kompaktliste, zu schmales Fenster für das Panel).
/// Das Sheet bringt den Kopf mit: der Payee als Titel, „<Tag> · <Konto>“ darunter und Schließen
/// (ledger-zfj78); der Betrag steht als erste Zeile im Inhalt. Mit offenem Editor heißt es "Aufteilen" mit Payee und Datum als Unterzeile, der
/// Schließen-Knopf kehrt zum Detail zurück, und "Speichern" klebt unten (kein "Abbrechen").
/// Payee, Betrag, Memo, Kategorie, Aufteilen und ein Formular aus der Buchung ersetzen den Inhalt desselben Sheets (§7.15): kein
/// zweites Sheet, nichts fährt beim Wechsel ein oder aus, die Abdunklung bleibt (ledger-hme9k). Beim Wechsel weg vom
/// Detail merkt sich das Sheet die Scrollposition und setzt sie bei der Rückkehr wieder (§7.10).
[<ReactComponent>]
let private DetailBottomSheet (today: DateTime, dispatch: Msg -> unit, model: Model, entryForm: EntryFormSlot, notice: Feedback.Message option, open': bool) : ReactElement =
    let body = React.useRef<Browser.Types.HTMLElement option> None
    // Die Stelle im Detail, mit der Buchung, zu der sie gehört.
    let saved = React.useRef<(Guid * float) option> None
    let entry = detailEntryOf model
    let editor = entry |> Option.bind (splitEditorFor model)
    // Ein Formular aus der Buchung (Regel ledger-hg5m5, erwartete Einnahme budgeting-sctz7) ersetzt den Inhalt wie die
    // Auswahlen darunter.
    let form = if open' && entry.IsSome then entryForm true else None
    // Das Sheet "Betrag" ersetzt den Inhalt des Detail-Sheets (kein zweites Sheet darüber, §7.15);
    // Schließen kehrt ins Detail zurück, wie beim Split-Editor.
    let amountEdit = entry |> Option.bind (amountEditOf model)
    // Die Payee-Auswahl ersetzt ebenso den Inhalt (§7.15, ledger-fxt09).
    let payeeEdit = entry |> Option.bind (payeeEditOf model)
    // Das Memo-Feld ersetzt ebenso den Inhalt (§7.15, design-system-x045q): Titel „Memo“, Payee darunter.
    let memoEdit = entry |> Option.bind (memoEditFor model)
    // Auch die Kategorie-Auswahl des Details und das Ziel einer Split-Zeile ersetzen den Inhalt (§7.15,
    // ledger-ea70s); Wahl oder Schließen führen zurück, der Entwurf steht im Modell und bleibt.
    let categoryPicker =
        entry
        |> Option.bind (fun e ->
            match editor with
            | Some ed ->
                match ed.Picker with
                | SplitLogic.SplitTargetPickerFor index ->
                    List.tryItem index ed.Lines |> Option.map (splitTargetPickerProps dispatch model e index)
                | SplitLogic.NoSplitPicker -> None
            | None when model.CategoryPickerFor = Some e.Id && amountEdit.IsNone && payeeEdit.IsNone && memoEdit.IsNone ->
                Some (detailPickerProps dispatch model e)
            | None -> None)
    let showsDetail =
        open' && entry.IsSome && form.IsNone && categoryPicker.IsNone && payeeEdit.IsNone && amountEdit.IsNone && memoEdit.IsNone && editor.IsNone
    let noticeInFooter = form.IsNone && categoryPicker.IsNone && (amountEdit.IsSome || editor.IsSome)
    let entryId = entry |> Option.map (fun e -> e.Id)
    React.useLayoutEffect (
        (fun () ->
            match body.current with
            | Some el when showsDetail ->
                // Zurück im Detail derselben Buchung: die Stelle von vorher.
                match saved.current, entryId with
                | Some (id, top), Some current when id = current -> el.scrollTop <- top
                | _ -> ()
                let remember (_: Browser.Types.Event) = saved.current <- entryId |> Option.map (fun id -> id, el.scrollTop)
                el.addEventListener ("scroll", remember)
                FsReact.createDisposable (fun () -> el.removeEventListener ("scroll", remember))
            | Some el ->
                // Ein anderer Inhalt beginnt oben; ein geschlossenes Sheet vergisst die Stelle.
                if open' then el.scrollTop <- 0.0 else saved.current <- None
                FsReact.createDisposable ignore
            | None -> FsReact.createDisposable ignore),
        [| box showsDetail; box entryId; box open' |]
    )
    BottomSheet.viewWithBody
        body
        (pinnedNotice (if open' && not noticeInFooter then notice else None))
        { IsOpen = open' && entry.IsSome
          OnClose =
            (fun () ->
                match form, categoryPicker, entry with
                | Some shown, _, _ -> shown.OnBack ()
                | None, Some picker, _ -> picker.OnClose ()
                | None, None, Some e -> dispatch (Components.Ledger.State.detailCloseStep model e)
                | None, None, None -> ())
          Title =
            (match form, categoryPicker with
             | Some shown, _ -> shown.Title
             | None, Some picker -> CategoryPicker.sheetTitle picker.Accounts
             | None, None ->
                 if payeeEdit.IsSome then "Payee"
                 elif amountEdit.IsSome then "Betrag"
                 elif memoEdit.IsSome then "Memo"
                 elif editor.IsSome then "Aufteilen"
                 // Das Detail trägt den Payee als Titel (Prototyp Version 17, ledger-zfj78).
                 else entry |> Option.map payeeLabel |> Option.defaultValue "Buchung")
          Subtitle =
            (match entry, editor with
             | _ when form.IsSome -> form |> Option.bind (fun shown -> entryFormSubtitle shown.Head)
             | Some e, _ when categoryPicker.IsSome ->
                 Some $"{payeeLabel e} · {Money.formatAmountText false true e.Amount.Amount e.Amount.Currency}"
             | Some e, _ when payeeEdit.IsSome -> Some (payeeLabel e)
             | Some e, _ when amountEdit.IsSome -> Some (payeeLabel e)
             | Some e, _ when memoEdit.IsSome -> Some (payeeLabel e)
             | Some e, Some _ -> Some $"{payeeLabel e} · {formatDateFull e.Date}"
             | Some e, None -> Some (detailSubtitleFor today (accountNameOf model e) e)
             | _ -> None)
          Footer =
            (match form, entry, amountEdit, editor with
             | Some shown, _, _, _ -> shown.Footer
             | _ when categoryPicker.IsSome -> None
             | _ when payeeEdit.IsSome -> None
             | _ when memoEdit.IsSome -> None
             | _, Some e, Some _, _ -> Some (footerWithNotice notice (amountFooter dispatch model e))
             | _, _, None, Some ed ->
                 let saving = isSavingSplit model ed
                 Some (footerWithNotice notice (SplitUi.sheetFooter (splitSaveMessage ed) (SplitLogic.canSave ed) saving (fun () -> dispatch StartSaveSplits)))
             | _ -> None) }
        // Der Inhalt steht nur im DOM, solange das Sheet offen ist: ein geschlossenes Sheet bliebe
        // sonst als verstecktes Doppel neben dem Panel stehen.
        [ match form, entry, amountEdit, editor, categoryPicker, payeeEdit, memoEdit with
          | Some shown, Some _, _, _, _, _, _ -> yield! shown.Body
          | _, Some _, _, _, Some picker, _, _ when open' -> CategoryPicker.sheetContent picker
          | _, Some entry, _, _, _, Some edit, _ when open' ->
              PayeePicker.view (payeePickerProps dispatch model entry edit (Viewport.isFinePointer ()))
          | _, Some entry, None, _, _, _, Some edit when open' ->
              memoEditorFor dispatch (model.MemoRows |> Map.tryFind entry.Id) entry edit
          | _, Some entry, Some edit, _, _, _, _ when open' ->
              Html.div [
                  prop.custom ("data-testid", "amount-form")
                  prop.className "flex flex-col gap-4"
                  prop.children (amountFormBody dispatch entry edit)
              ]
          | _, Some entry, None, Some ed, _, _, _ when open' -> yield! splitEditorBody dispatch model entry ed
          | _, Some entry, None, None, _, _, _ when open' -> yield! detailContent dispatch model entry
          | _ -> () ]

/// Das Detail-Sheet am Handy; `entryForm` füllt es mit dem Formular aus der Buchung, solange eines offen ist.
let private detailSheetView (today: DateTime) (dispatch: Msg -> unit) (model: Model) (entryForm: EntryFormSlot) (notice: Feedback.Message option) (open': bool) : ReactElement =
    DetailBottomSheet (today, dispatch, model, entryForm, notice, open')

/// Die Hülle des Formulars aus der Buchung am Handy: ein Sheet, Schließen führt zur Buchung zurück (§7.15). Immer gerendert
/// (`viewHeld`): mit `None` fährt es aus und hält dabei Titel, Inhalt und Fuß (§6, §7.10).
let private entryFormSheet (form: EntryForm option) : ReactElement =
    match form with
    | Some f ->
        BottomSheet.viewHeld
            { IsOpen = true; OnClose = f.OnBack; Title = f.Title; Subtitle = entryFormSubtitle f.Head; Footer = f.Footer }
            f.Body
    | None -> BottomSheet.viewHeld { IsOpen = false; OnClose = ignore; Title = ""; Subtitle = None; Footer = None } []

/// Die Hülle des Formulars aus der Buchung am PC über einer Seite ohne Liste (Durchgehen, §7.6): ein Dialog.
let private entryFormDialog (form: EntryForm) : ReactElement =
    Modal.view
        { Modal.defaultProps with IsOpen = true; OnClose = form.OnBack; Title = Some form.Title }
        [ Modal.bodyNoPadding form.Body ]

/// Das Panel am PC, mit offenem Formular aus der Buchung dieses statt des Details: es ersetzt den Inhalt und führt mit
/// „Zurück“ zur Buchung (ledger-hg5m5).
let private detailPanelOrEntryForm (today: DateTime) (dispatch: Msg -> unit) (model: Model) (entryForm: EntryFormSlot) (backToOverview: bool) (entry: LedgerEntryView) : ReactElement =
    match entryForm false with
    | Some form -> Detail.panel form.Title [ entryFormHead form; Detail.scrollBody form.Body ]
    | None -> detailPanelView today dispatch model backToOverview entry

// ============================================
// Nachladen beim Scrollen (AC5)
// ============================================
// Minimale IntersectionObserver-Bindung (nicht Teil von Fable.Browser.Dom, analog zu
// `Viewport.fs`s visualViewport-Bindung): sobald der Beobachter am Listenende
// sichtbar wird, ruft er `onIntersect`. Kein `root`-Parameter — die Seite scrollt im
// Fenster, nicht in einem eigenen Container.
[<Emit(
    "(function(el, cb) { var o = new IntersectionObserver(function(entries) { entries.forEach(function(e){ if (e.isIntersecting) cb(); }); }); o.observe(el); return function() { o.disconnect(); }; })($0, $1)"
)>]
let private observeIntersection (element: Browser.Types.HTMLElement) (onIntersect: unit -> unit) : (unit -> unit) =
    jsNative

/// Ein unsichtbarer Beobachter am Listenende. `active` steuert, ob gerade beobachtet
/// wird: waehrend eines laufenden Nachladens oder ohne weitere Seiten wird nicht
/// beobachtet, damit kein zweiter Aufruf ausgeloest wird, bevor der erste fertig ist.
[<ReactComponent>]
let private ScrollSentinel (onReachEnd: unit -> unit) (active: bool) =
    let elementRef = React.useRef<Browser.Types.HTMLElement option> None

    React.useEffect (
        (fun () ->
            match elementRef.current with
            | Some element when active ->
                let disconnect = observeIntersection element onReachEnd
                { new IDisposable with
                    member _.Dispose() = disconnect () }
            | _ ->
                { new IDisposable with
                    member _.Dispose() = () }),
        [| box active |]
    )

    Html.div [ prop.ref elementRef; prop.className "h-1" ]

// ============================================
// Tastatur (ledger-rjb8w)
// ============================================

[<Emit("(function(el) { el.scrollIntoView({ block: 'nearest' }); })($0)")>]
let private scrollIntoViewNearest (element: Browser.Types.Element) : unit = jsNative

/// Die Tastenbelegung am Dokument (PC): übersetzt Tastenereignisse über `keyCommandFor` in
/// Nachrichten. Ein Ereignis aus einem Eingabefeld oder mit Strg/Meta/Alt bleibt unberührt,
/// ebenso eines, das schon jemand behandelt hat. Folgt der Fokus einer anderen Zeile, rollt
/// die Liste sie ins Bild. Über einem offenen Formular aus der Buchung gilt nur Esc, eine Stufe zurück (ledger-hg5m5).
/// `leavesEscape`: Esc bleibt liegen, weil ein Sheet es braucht (`sheetOwnsEscape`), je nach Breite beim Tastendruck.
[<ReactComponent>]
let private KeyboardNavigation (focusedRow: Guid option) (dispatch: Msg -> unit) (entryForm: EntryForm option) (leavesEscape: bool -> bool) =
    let leavesEscapeRef = React.useRef leavesEscape
    leavesEscapeRef.current <- leavesEscape
    let dispatchRef = React.useRef dispatch
    dispatchRef.current <- dispatch
    let entryFormRef = React.useRef entryForm
    entryFormRef.current <- entryForm

    React.useEffect (
        (fun () ->
            let handler (e: Browser.Types.Event) =
                let ke = e :?> Browser.Types.KeyboardEvent
                let target = ke.target :?> Browser.Types.HTMLElement
                let tagName = if isNull (box target) then "" else target.tagName
                let editable = not (isNull (box target)) && target.isContentEditable
                // Aus der Suche wirken die Pfeile auf die Liste (ADR 0087 Punkt 18, ledger-cnaz3).
                let inSearch =
                    not (isNull (box target)) && (target.closest ($"[data-testid='{ledgerSearchTestId}']")).IsSome
                if not ke.defaultPrevented && not (ke.key = "Escape" && leavesEscapeRef.current (Viewport.isInspectorPanelViewport ())) then
                    let form = entryFormRef.current
                    match ledgerKeyFor form.IsSome tagName editable inSearch (ke.ctrlKey || ke.metaKey) ke.altKey ke.shiftKey ke.key with
                    | Some (PageAction msg) ->
                        ke.preventDefault ()
                        dispatchRef.current msg
                    | Some EntryFormBack ->
                        ke.preventDefault ()
                        form |> Option.iter (fun f -> f.OnBack ())
                    | None -> ()

            Browser.Dom.document.addEventListener ("keydown", handler)
            { new IDisposable with
                member _.Dispose() = Browser.Dom.document.removeEventListener ("keydown", handler) }),
        [||]
    )

    React.useEffect (
        (fun () ->
            match focusedRow with
            | Some _ ->
                let element = Browser.Dom.document.querySelector "[data-keyboard-focus='true']"
                if not (isNull element) then scrollIntoViewNearest element
            | None -> ()),
        [| box focusedRow |]
    )

    Html.none

/// Die Tasten am Dokument im Tab „Positionen“ (§7.8, `positionKeyFor`). Am Handy gibt es keine Seitentasten.
let private positionKeys (model: Model) (dispatch: Msg -> unit) : ReactElement =
    PageKeys.OnDocument (fun ke ->
        if Viewport.isInspectorPanelViewport () then
            let target = ke.target :?> Browser.Types.HTMLElement
            let tagName = if isNull (box target) then "" else target.tagName
            let editable = not (isNull (box target)) && target.isContentEditable
            match
                Components.Ledger.State.positionKeyFor
                    model
                    tagName
                    editable
                    (ke.ctrlKey || ke.metaKey || ke.altKey)
                    ke.shiftKey
                    ke.defaultPrevented
                    ke.key
            with
            | Some msg ->
                ke.preventDefault ()
                dispatch msg
            | None -> ())

/// Die kurze Zeile der Tastenleiste am PC (ledger-dxxj7, Skizze „Kassenbuch am PC“): die sechs wichtigsten Kürzel.
/// Tasten stehen ohne Kästchen (`ReviewCard.keyHintPlain`).
let keyboardHintShort (users: QuestionUsers) : ReviewCard.KeyHintPart list list =
    [ [ ReviewCard.HintKey "↑"; ReviewCard.HintKey "↓"; ReviewCard.HintKey "J"; ReviewCard.HintKey "K"; ReviewCard.HintWord "bewegen" ]
      [ ReviewCard.HintKey "Enter"; ReviewCard.HintWord "Detail" ]
      [ ReviewCard.HintKey "G"; ReviewCard.HintWord "geprüft" ]
      [ ReviewCard.HintKey "L"; ReviewCard.HintWord (match askChoiceOf users with AskOne user -> askUserLabel user | _ -> "fragen") ]
      [ ReviewCard.HintKey "Leertaste"; ReviewCard.HintWord "auswählen" ]
      [ ReviewCard.HintKey "/"; ReviewCard.HintWord "suchen" ] ]

/// Die zweite Zeile, die „Alle Kürzel“ aufklappt (ledger-dxxj7): die übrigen belegten Tasten.
let keyboardHintMore : ReviewCard.KeyHintPart list list =
    [ [ ReviewCard.HintKey "⇧"; ReviewCard.HintWord "+"; ReviewCard.HintKey "G"; ReviewCard.HintWord "ungeprüft" ]
      [ ReviewCard.HintKey "⇧"; ReviewCard.HintWord "+"; ReviewCard.HintKey "↑"
        ReviewCard.HintKey "⇧"; ReviewCard.HintWord "+"; ReviewCard.HintKey "↓"; ReviewCard.HintWord "Auswahl erweitern" ]
      [ ReviewCard.HintWord "Pfeile wirken auch in der Suche" ]
      [ ReviewCard.HintKey "Esc"; ReviewCard.HintWord "schließen" ] ]

/// Beschriftung und Name des Knopfs am Ende der Tastenleiste (ledger-dxxj7, Abweichung (i)).
let keyboardHintToggleLabel = "Alle Kürzel"

/// Die Leiste beginnt rechts von Rail (72 px) und Seitenleiste (232 px), design-system-k6kfw; ab 1024 px endet sie
/// am Panel (Panelbreite und der rechte Seitenrand `px-6`, ledger-cnaz3). Aufbau, kurze Zeile, „Alle Kürzel“ und die
/// zweite Zeile kommen aus `ReviewCard.keyHintBar` (ledger-dxxj7).
let private keyboardHint (dispatch: Msg -> unit) (users: QuestionUsers) (expanded: bool) : ReactElement =
    ReviewCard.keyHintBar
        "ledger-keys"
        ReviewCard.KeyHintsAtPageBottom
        keyboardHintToggleLabel
        expanded
        (fun () -> dispatch KeyHintsToggleClicked)
        (keyboardHintShort users)
        keyboardHintMore

// ============================================
// Seite
// ============================================

/// Die Karte der Handy-Liste mit der Wisch-Geste (ledger-th36h): Wisch nach rechts
/// markiert eine zu prüfende Buchung als geprüft, Wisch nach links bleibt unbelegt
/// (Handoff Ablauf 1, Screen 1.2). Eine schon geprüfte Zeile oder eine, die nicht mehr zählt,
/// bekommt keine Geste. Der barrierefreie Weg ist der Schalter im Detail.
let private swipeableEntryRow
    (dispatch: Msg -> unit)
    (users: QuestionUsers)
    (isOnBudget: Guid -> bool)
    (accountNameOf: (Guid -> string) option)
    (rowState: ReviewMarkRowState option)
    (entry: LedgerEntryView)
    =
    let row = entryRowWithReviewMark dispatch users isOnBudget accountNameOf rowState None None entry
    if swipeAppliesTo entry then
        Html.div [
            prop.key (string entry.Id)
            prop.children [
                Swipe.SwipeableRowRight {
                    ActionLabel = swipeActionLabel
                    ActionIcon = Some (Icons.check Icons.XS Icons.Success)
                    ActionClass = "reviewed"
                    OnCommit = (fun () -> dispatch (StartSwipeReviewed entry.Id))
                    // Deckender Grund, damit die Aktionsfläche erst beim Wischen sichtbar wird.
                    Children = Html.div [ prop.className Tokens.Backgrounds.dark; prop.children [ row ] ]
                }
            ]
        ]
    else
        row

/// Wie lange ein Finger auf einer Zeile liegen muss, bis der Auswahl-Modus beginnt.
[<Literal>]
let private LongPressMs = 500

/// Wie weit sich der Finger bewegen darf, bevor das Drücken als Wischen oder Scrollen gilt.
[<Literal>]
let private LongPressSlopPx = 10.0

/// Die Hülle um eine Handy-Zeile, die langes Drücken erkennt (ledger-r1d2f). Nur Touch.
/// Bewegt sich der Finger über die Toleranz, ist es ein Wisch oder Scrollen und der
/// Zeitgeber fällt. Nach einem ausgelösten langen Drücken schluckt die Hülle den Klick, der
/// beim Loslassen folgen kann (sonst würde die eben gewählte Zeile gleich wieder abgewählt).
/// Die Hülle bleibt im Auswahl-Modus stehen (nur `enabled` fällt), damit dieser Klick
/// dieselbe Hülle trifft, die das Drücken erkannt hat.
[<ReactComponent>]
let private LongPressRow (enabled: bool) (onLongPress: unit -> unit) (child: ReactElement) =
    let timer = React.useRef<float option> None
    let startX = React.useRef 0.0
    let startY = React.useRef 0.0
    let fired = React.useRef false

    let cancel () =
        match timer.current with
        | Some handle ->
            Browser.Dom.window.clearTimeout handle
            timer.current <- None
        | None -> ()

    React.useEffectOnce (fun () -> { new IDisposable with member _.Dispose() = cancel () })

    Html.div [
        prop.className "row-longpress"
        prop.onPointerDown (fun e ->
            fired.current <- false
            cancel ()
            if enabled && e.pointerType = "touch" then
                startX.current <- e.clientX
                startY.current <- e.clientY
                timer.current <-
                    Some (
                        Browser.Dom.window.setTimeout (
                            (fun () ->
                                timer.current <- None
                                fired.current <- true
                                Viewport.vibrate 10
                                onLongPress ()),
                            LongPressMs
                        )
                    ))
        prop.onPointerMove (fun e ->
            if timer.current.IsSome then
                if abs (e.clientX - startX.current) > LongPressSlopPx || abs (e.clientY - startY.current) > LongPressSlopPx then
                    cancel ())
        prop.onPointerUp (fun _ -> cancel ())
        prop.onPointerCancel (fun _ -> cancel ())
        prop.onContextMenu (fun e -> e.preventDefault ())
        prop.custom (
            "onClickCapture",
            fun (e: Browser.Types.MouseEvent) ->
                if fired.current then
                    fired.current <- false
                    e.stopPropagation ()
                    e.preventDefault ()
        )
        prop.children [ child ]
    ]

/// Wie eine Zeile der Handy-Liste bedient wird. Im Auswahl-Modus mit Kästchen; mit Maus
/// (ledger-m6zpd) mit Kästchen, Markierung und Hover-Schaltfläche, ohne Wisch; mit einer
/// Auswahl ohne Modus (das Fenster ist mit bestehender Auswahl von der Tabelle auf die
/// Kompaktliste geschrumpft) weder Wisch noch Schaltfläche; sonst mit Wisch.
type MobileRowMode =
    | MobileSelectionRow
    | MobileMouseRow
    | MobilePlainRow
    | MobileSwipeRow

let mobileRowMode (selectionMode: bool) (mouse: bool) (selectionActive: bool) : MobileRowMode =
    if selectionMode then MobileSelectionRow
    elif mouse then MobileMouseRow
    elif selectionActive then MobilePlainRow
    else MobileSwipeRow

/// Startet langes Drücken den Auswahl-Modus? Nicht im Modus selbst und nicht mit Maus
/// (auch nicht am Touchscreen eines Laptops).
let mobileRowLongPress (selectionMode: bool) (mouse: bool) : bool = not selectionMode && not mouse

/// Eine Zeile der Handy-Liste: im Normalbetrieb mit Wisch-Geste, im Auswahl-Modus mit
/// Kästchen und ohne Wisch (ein Wisch wäre dort überraschend, ledger-r1d2f). In beiden Fällen
/// unter derselben Hülle für das lange Drücken.
/// Der Name in der Zeile am Platz einer gelöschten Buchung: der Payee, ohne Payee `None` („Buchung gelöscht“,
/// ledger-k68sd).
let deletedRowName (entry: LedgerEntryView) : string option =
    entry.Payee |> Option.filter (fun p -> not (String.IsNullOrWhiteSpace p))

/// Die Phase des DS-Bausteins zur Zeile am Platz. „Rückgängig“ bleibt auch nach einem Fehler (ledger-k68sd).
let deletedRowPhase (undo: Feedback.Act) (phase: DeletedRowPhase) : Feedback.RemovedPhase =
    match phase with
    | DeletedRowShown -> Feedback.RemovedPhase.Removed undo
    | DeletedRowRestoring -> Feedback.RemovedPhase.Restoring
    | DeletedRowRestoreFailed line when FailureLine.isUnclear line -> Feedback.RemovedPhase.RestoreUnclear (FailureLine.sentence line, undo)
    | DeletedRowRestoreFailed line -> Feedback.RemovedPhase.RestoreFailed (line.Reason, undo)

/// Die Zeile „„Payee“ gelöscht · Rückgängig“ am Platz der Buchung (`Feedback.removedRowIn`, Regel R3).
let private deletedEntryRow (dispatch: Msg -> unit) (row: DeletedEntryRow) : ReactElement =
    let undo : Feedback.Act = { Label = undoToastLabel; OnClick = fun () -> dispatch (StartRestoreDeletedEntry row.Entry.Id) }
    let phase = deletedRowPhase undo row.Phase
    match deletedRowName row.Entry with
    | Some name -> Feedback.removedRowIn name phase
    | None -> Feedback.removedRowUnnamed "Buchung" phase

/// Am Handy: die Zeile in der Liste, mit Abstand zu den Nachbarn (ledger-k68sd).
let private deletedEntryRowMobile (dispatch: Msg -> unit) (row: DeletedEntryRow) : ReactElement =
    Html.div [
        prop.key ("deleted-" + string row.Entry.Id)
        prop.custom ("data-testid", "ledger-deleted-row")
        prop.className $"border-b {Tokens.Borders.subtle} px-3 py-1.5"
        prop.children [ deletedEntryRow dispatch row ]
    ]

/// Zellaufteilung der Tabellenzeile einer gelöschten Buchung (ledger-k68sd, ledger-t7k2w): ob die
/// Spalte Datum das Datum trägt und wie viele Spalten der Hinweis überspannt. Kästchen- und
/// Datumszelle stehen immer da (beide gibt es in jeder Spaltenstufe, `columnStages`), der Hinweis
/// beginnt also an jedem Platz im Tag in der Spalte Payee.
type DeletedRowLayout = { DateShown: bool; NoticeSpan: int }

let deletedRowLayout (mark: DayRowMark) (columnCount: int) : DeletedRowLayout =
    { DateShown = mark.ShowsDate; NoticeSpan = columnCount - 2 }

/// Am PC: eine Tabellenzeile über alle Spalten (ledger-k68sd). Sie zählt zu ihrem Tag
/// (ledger-t7k2w): trägt sie das Datum, steht es in der Spalte Datum, die Zeile beginnt
/// danach; als erste Zeile eines Tages trägt sie die Tageslinie.
let private deletedEntryTableRow (dispatch: Msg -> unit) (columnCount: int) (mark: DayRowMark) (row: DeletedEntryRow) : ReactElement =
    let layout = deletedRowLayout mark columnCount
    Html.tr [
        prop.key ("deleted-" + string row.Entry.Id)
        prop.custom ("data-testid", "ledger-deleted-row")
        if mark.DayLine then prop.className Tokens.ListRoles.dayLine
        prop.children [
            // Kästchen-Spalte leer, die Spalte Datum wie bei jeder Zeile (leer, wenn der Tag schon
            // oben steht), der Hinweis über die übrigen Spalten.
            Html.td []
            Table.roleCell Table.DateCell [ if layout.DateShown then Html.text (formatDate row.Entry.Date) ]
            Html.td [
                prop.colSpan layout.NoticeSpan
                prop.className $"{Tokens.ListRoles.cellPaddingX} py-1.5"
                prop.children [ deletedEntryRow dispatch row ]
            ]
        ]
    ]

let private mobileEntryRow
    (dispatch: Msg -> unit)
    (users: QuestionUsers)
    (isOnBudget: Guid -> bool)
    (accountNameOf: (Guid -> string) option)
    (selectionMode: bool)
    (selectionActive: bool)
    (selection: Selection)
    (mouse: MouseRowInfo option)
    (rowState: ReviewMarkRowState option)
    (isFilteredOut: bool)
    (entry: LedgerEntryView)
    =
    let inner =
        match mobileRowMode selectionMode mouse.IsSome selectionActive with
        | MobileSelectionRow ->
            entryRowWithReviewMark dispatch users isOnBudget accountNameOf rowState (Some (isSelected selection entry.Id)) None entry
        | MobileMouseRow ->
            entryRowWithReviewMark dispatch users isOnBudget accountNameOf rowState None mouse entry
        | MobilePlainRow ->
            entryRowWithReviewMark dispatch users isOnBudget accountNameOf rowState None None entry
        | MobileSwipeRow ->
            swipeableEntryRow dispatch users isOnBudget accountNameOf rowState entry
    let row = LongPressRow (mobileRowLongPress selectionMode mouse.IsSome) (fun () -> dispatch (StartSelectionMode entry.Id)) inner
    React.KeyedFragment (
        string entry.Id,
        [ if isFilteredOut then
              // Ausgegraut (Filter-Nichttreffer): die Zeile bleibt stehen, der Vermerk nennt den Grund.
              Html.div [
                  prop.custom ("data-testid", "filtered-out-row")
                  // `text-muted` bei voller Deckkraft (`.filtered-out-text`): `opacity-50` fiel unter 4,5:1 (ledger-dn4vy).
                  prop.className "filtered-out-text"
                  prop.children [
                      row
                      Html.div [
                          prop.custom ("data-testid", "filtered-out-note")
                          prop.className $"px-4 pb-1.5 {Tokens.Backgrounds.dark} border-b {Tokens.Borders.subtle} {Tokens.ListRoles.muted}"
                          prop.text filteredOutNote
                      ]
                  ]
              ]
          else
              row ]
    )

let private entryListMobile
    (dispatch: Msg -> unit)
    (users: QuestionUsers)
    (isOnBudget: Guid -> bool)
    (accountNameOf: (Guid -> string) option)
    (deletedRow: DeletedEntryRow option)
    (reviewRows: Map<Guid, ReviewMarkRowState>)
    (selectionMode: bool)
    (selectionActive: bool)
    (selection: Selection)
    (alwaysVisible: bool)
    (listInteraction: ListInteraction)
    (anchor: Guid option)
    (focusedRow: Guid option)
    (filteredOut: Set<Guid>)
    (sort: LedgerSort)
    (entries: LedgerEntryView list)
    =
    // `listInteraction`: nur `CompactMouse` gibt der Zeile Kästchen und Markierung (ledger-m6zpd).
    // `alwaysVisible`: die kompakte Liste ersetzt die Tabelle auch ab `md`, wenn die
    // Tabellenbreite für die Mindestspalten nicht reicht (`visibleColumns`).
    let wrap (children: ReactElement list) =
        if alwaysVisible then Html.div children else Primitives.Responsive.mobileOnly children

    wrap [
        let row (entry: LedgerEntryView) =
          match deletedRow with
          | Some deleted when deleted.Entry.Id = entry.Id -> deletedEntryRowMobile dispatch deleted
          | _ ->
            mobileEntryRow
                dispatch
                users
                isOnBudget
                accountNameOf
                selectionMode
                selectionActive
                selection
                (if listInteraction = CompactMouse then
                     Some { Selected = isSelected selection entry.Id
                            IsAnchor = (anchor = Some entry.Id)
                            IsFocused = (focusedRow = Some entry.Id) }
                 else
                     None)
                (reviewRows |> Map.tryFind entry.Id)
                (filteredOut.Contains entry.Id)
                entry

        Html.div [
            // Flach bei jeder Sortierung, ohne Tageskopf und ohne Linie (ledger-t7k2w, Variante F).
            prop.children (dayOrdered sort entries |> List.map row)
        ]
    ]

/// Breite der Kästchen-Spalte der PC-Tabelle (Handoff Ablauf 3: 44px).
let selectColumnWidth = 44

let private dateColumnWidth = 96
/// Die Konto-Spalte nennt den Kontonamen (Prototyp Version 17 `ledgerDesk`, 110 px), gekürzt mit `title`.
let private accountColumnWidth = 110
let private amountColumnWidth = 132

/// Mindestbreiten der flexiblen Spalten (Richtwerte aus ledger-qh9qx). Keine sichtbare
/// Spalte wird schmaler; reicht die Breite nicht, fällt erst Memo, dann Konto weg.
let payeeMinWidth = 140
let categoryMinWidth = 120
let memoMinWidth = 120

/// Mindestbreite einer Spalte in Pixeln.
let minColumnWidth (column: LedgerColumn) : int =
    match column with
    | SelectColumn -> selectColumnWidth
    | DateColumn -> dateColumnWidth
    | AccountColumn -> accountColumnWidth
    | PayeeColumn -> payeeMinWidth
    | CategoryColumn -> categoryMinWidth
    | MemoColumn -> memoMinWidth
    | AmountColumn -> amountColumnWidth

/// Die Spaltenstufen von breit nach schmal (ADR 0049 bleibt Maßstab: ruhig statt eng):
/// alle Spalten, ohne Memo, ohne Memo und Konto. Das Konto fällt nur in der Gesamtsicht
/// weg, in einem Konto gibt es die Spalte ohnehin nicht.
let private columnStages (allowMemo: bool) (showAccountColumn: bool) : LedgerColumn list list =
    let withAccount (cols: LedgerColumn list) =
        if showAccountColumn then
            [ SelectColumn; DateColumn; AccountColumn ] @ cols
        else
            [ SelectColumn; DateColumn ] @ cols

    let tail = [ AmountColumn ]

    [ if allowMemo then withAccount ([ PayeeColumn; CategoryColumn; MemoColumn ] @ tail)
      withAccount ([ PayeeColumn; CategoryColumn ] @ tail)
      if showAccountColumn then
          [ SelectColumn; DateColumn; PayeeColumn; CategoryColumn ] @ tail ]

let private minTotal (columns: LedgerColumn list) : int =
    columns |> List.sumBy minColumnWidth

/// Reine Entscheidung: welche Spalten bei welcher Breite sichtbar sind. `tableWidth` ist
/// die gemessene Breite des Tabellencontainers in Pixeln, `showAccountColumn` die
/// Gesamtsicht. Die erste Stufe, deren Mindestbreiten (inklusive) in `tableWidth` passen,
/// gewinnt; passt keine, gilt `CompactList`. Den Überschuss über die Mindestbreiten
/// teilen Payee (40 %) und Kategorie (30 %) bevor Memo (oder, ohne Memo, die Kategorie)
/// den Rest nimmt.
let private visibleColumnsWith (allowMemo: bool) (tableWidth: float) (showAccountColumn: bool) : TableLayout =
    let stage =
        columnStages allowMemo showAccountColumn
        |> List.tryFind (fun columns -> float (minTotal columns) <= tableWidth)

    match stage with
    | None -> CompactList
    | Some columns ->
        let extra = tableWidth - float (minTotal columns)
        let hasMemo = List.contains MemoColumn columns

        let width (column: LedgerColumn) =
            match column with
            | PayeeColumn -> FixedPx (payeeMinWidth + int (floor (extra * 0.4)))
            | CategoryColumn when hasMemo -> FixedPx (categoryMinWidth + int (floor (extra * 0.3)))
            | CategoryColumn
            | MemoColumn -> Rest
            | other -> FixedPx (minColumnWidth other)

        Columns [ for column in columns -> column, width column ]

let visibleColumns (tableWidth: float) (showAccountColumn: bool) : TableLayout =
    visibleColumnsWith true tableWidth showAccountColumn

/// Reine Entscheidung (ADR 0053 Punkt 6, ledger-m6zpd): wie die Liste bedient wird. Die Tabelle
/// (`Columns`) ist immer `TableRows`. Die Kompaktliste ist `CompactMouse`, wenn der primäre
/// Zeiger fein ist (`pointer: fine`) und das Fenster mindestens `md` breit ist; sonst
/// `CompactTouch`. Unter `md` bleibt es Touch, weil PC-Leiste und Hinweis erst ab `md` da sind.
let listInteractionFor (layout: TableLayout) (finePointer: bool) (desktopViewport: bool) : ListInteraction =
    match layout with
    | Columns _ -> TableRows
    | CompactList -> if finePointer && desktopViewport then CompactMouse else CompactTouch

/// Was ein Bedienmodus der Liste zeigt und erlaubt.
type ListInteractionTraits =
    { CheckboxVisible: bool
      FocusMarkVisible: bool
      GesturesEnabled: bool
      FooterHint: bool }

let listInteractionTraits (interaction: ListInteraction) : ListInteractionTraits =
    match interaction with
    | TableRows ->
        { CheckboxVisible = true; FocusMarkVisible = true; GesturesEnabled = false; FooterHint = true }
    | CompactMouse ->
        { CheckboxVisible = true; FocusMarkVisible = true; GesturesEnabled = false; FooterHint = true }
    | CompactTouch ->
        { CheckboxVisible = false; FocusMarkVisible = false; GesturesEnabled = true; FooterHint = false }

/// Was das Panel der Liste bei dieser Fensterbreite an Breite nimmt: das Panel (`Tokens.PanelWidths.panelWidthFor`,
/// dieselbe Funktion setzt die CSS-Variable) und 4 px Abstand, damit die Filterleiste (`-mx-1`, Platz für den
/// Fokus-Ring) nicht unter das Panel reicht (Layout-Sweep, Invariante 6). Die Spalte hält ihn als
/// `Tokens.PanelWidths.columnInset` (design-system-gcpws).
let panelColumnPadding (windowWidth: float) : float =
    Tokens.PanelWidths.panelWidthFor windowWidth + Tokens.PanelWidths.columnInsetGap

/// Ab dieser Fensterbreite darf die Spalte Memo stehen (Roman, 2026-11-14, ledger-cnaz3).
let memoMinWindowWidth : float = 1500.0

/// Die Spalten am PC (ab 1024 px, ledger-cnaz3): rechts steht immer das Panel, die Tabelle bekommt die
/// gemessene Breite der Spalte abzüglich des Panels. Memo nur ab `memoMinWindowWidth` Fensterbreite und nur,
/// wenn die Stufe mit Memo neben dem Panel passt; darunter entfällt sie ohne Ersatz. Reicht die Breite für
/// keine Stufe, gilt die Kompaktliste.
let visibleColumnsBesidePanel (windowWidth: float) (columnWidth: float) (showAccountColumn: bool) : TableLayout =
    visibleColumnsWith (windowWidth >= memoMinWindowWidth) (columnWidth - panelColumnPadding windowWidth) showAccountColumn

/// Breite einer Spalte in Pixeln bei gegebener Tabellenbreite: `Rest` ist, was nach den
/// festen Spalten übrig bleibt.
let columnPixelWidth (tableWidth: float) (columns: (LedgerColumn * ColumnWidth) list) (column: LedgerColumn) : float option =
    let fixedPx = columns |> List.sumBy (fun (_, w) -> match w with FixedPx px -> float px | Rest -> 0.0)

    columns
    |> List.tryFind (fun (c, _) -> c = column)
    |> Option.map (fun (_, w) -> match w with FixedPx px -> float px | Rest -> tableWidth - fixedPx)

let private col (width: ColumnWidth) =
    Html.col [
        match width with
        | FixedPx px -> prop.style [ style.width (length.px px) ]
        | Rest -> ()
    ]

let private entryListDesktop
    (dispatch: Msg -> unit)
    (columns: (LedgerColumn * ColumnWidth) list)
    (isAllAccounts: bool)
    (accountAbbreviationOf: Guid -> string)
    (users: QuestionUsers)
    (isOnBudget: Guid -> bool)
    (accountNameOf: Guid -> string)
    (deletedRow: DeletedEntryRow option)
    (reviewRows: Map<Guid, ReviewMarkRowState>)
    (headerState: HeaderCheckState)
    (selection: Selection)
    (anchor: Guid option)
    (focusedRow: Guid option)
    (filteredOut: Set<Guid>)
    (sort: LedgerSort)
    (entries: LedgerEntryView list)
    =
    let visible = columns |> List.map fst

    let sortHeader (text: string) (align: string option) (field: LedgerSortField) =
        Table.calmSortableHeaderCell text align (headerSortDirection sort field) (fun () -> dispatch (SetSort field))

    let bodyRows (entry: LedgerEntryView, mark: DayRowMark) =
      match deletedRow with
      | Some deleted when deleted.Entry.Id = entry.Id -> deletedEntryTableRow dispatch (List.length visible) mark deleted
      | _ ->
        let rowState = reviewRows |> Map.tryFind entry.Id
        React.KeyedFragment (
            string entry.Id,
            [ entryTableRow
                  dispatch
                  visible
                  isAllAccounts
                  accountAbbreviationOf
                  users
                  isOnBudget
                  accountNameOf
                  (isSelected selection entry.Id)
                  (anchor = Some entry.Id)
                  (focusedRow = Some entry.Id)
                  (filteredOut.Contains entry.Id)
                  mark
                  entry
              if filteredOut.Contains entry.Id then filteredOutNoteRow (List.length visible) entry
              match entryHintRow (List.length visible) rowState entry with
              | Some hintRow -> hintRow
              | None -> () ]
        )

    Primitives.Responsive.desktopOnly [
        Table.view
            // `FixedLayout`: feste Spaltenanteile statt Content-getriebener Breite
            // (AC5), sonst zwingt ein langer Payee/Kategorie-Text den Betrag aus dem
            // sichtbaren Bereich. Die Anteile stehen in einer `colgroup`: Payee ca.
            // 30 %, Kategorie ca. 26 %, Memo bekommt den Rest. So werden Inhalte wie
            // "Transfer : Tagesgeld ING" oder "Alltag: Essen/Einkaufen" nicht mehr
            // gekürzt, solange die Memo-Spalte leer ist (`ledger-n4vte`).
            // `Responsive = false`: `Sticky` and the wrapper's `overflow-x-auto`
            // don't mix (see `TableProps.Responsive` doc) — without this the sticky
            // header positions itself against the wrapper instead of the page and
            // ends up floating mid-list. `ClassName` reapplies the wrapper's own
            // decorative classes directly on the `<table>` so it keeps its border.
            // `Variant = Hover`: kein Zebra-Streifen (design-system-fq8dn, ADR 0031).
            { Table.defaultTableProps with
                Variant = Table.Hover
                Sticky = true
                FixedLayout = true
                Responsive = false
                ClassName = Some "rounded-xl border border-border-subtle bg-surface-card" }
            [
                Html.colgroup [ for (_, width) in columns -> col width ]
                Table.thead [
                    for column in visible do
                        match column, tableHeaderFor column with
                        | SelectColumn, _ -> selectHeaderCell dispatch headerState
                        | _, Some { HeaderText = label; HeaderAlign = align; HeaderSortField = Some field } -> sortHeader label align field
                        | _, Some { HeaderText = label; HeaderAlign = align; HeaderSortField = None } -> Table.calmHeaderCell label align
                        | _, None -> ()
                ]
                // Keine Tagesköpfe: bei Sortierung nach Datum das Datum einmal je Tag und die
                // Tageslinie über der ersten Zeile jedes Tages außer dem obersten (ledger-t7k2w, Variante E).
                Table.tbody (tableDayRows sort entries |> List.map bodyRows)
            ]
    ]

/// Wie „Alle im Budget“ im Satz heißt (ledger-k4d2r).
let budgetAccountsScope = "alle Konten im Budget"

/// Das Konto für den Klartext-Filter: Kontoname oder "alle Konten im Budget".
let accountScopeText (accounts: LedgerAccountView list) (selected: AccountFilter option) : string =
    match selected with
    | Some (OneAccount id) ->
        accounts |> List.tryFind (fun a -> a.Id = id) |> Option.map (fun a -> a.Name) |> Option.defaultValue budgetAccountsScope
    | _ -> budgetAccountsScope

/// Der Umfang im Dativ: „In allen Konten im Budget …“, „In Girokonto …“.
let private inScope (scope: string) : string =
    if scope = budgetAccountsScope then "In allen Konten im Budget" else $"In {scope}"

/// Text der Karte "Alles geprüft" nach dem letzten Prüfen (ledger-v9rq3).
let allReviewedText (scope: string) : string =
    $"{inScope scope} steht nichts mehr zu prüfen."

/// Text der Karte "Alles kategorisiert" bei „Ohne Kategorie“ ohne Treffer.
let allCategorizedText (scope: string) : string =
    $"{inScope scope} hat jede Buchung eine Kategorie."

/// Satz im leeren Zustand „Nichts zu kategorisieren“ an einem Konto außerhalb des Budgets (ledger-k4d2r).
let nothingToCategorizeText (accountName: string) : string =
    $"{accountName} steht außerhalb des Budgets, dort hat keine Buchung eine Kategorie."

/// Satz im leeren Zustand „Kein Treffer“ (ledger-d9z3n, §7.12).
let noMatchText = "Keine Buchung passt zu Suche und Filtern."

/// Der Knopf eines leeren Zustands; welche Aktion gilt, entscheidet `emptyListAction` (ledger-rb3xw).
let private emptyListButton (dispatch: Msg -> unit) (fetch: unit -> unit) (kind: EmptyListKind) : ReactElement option =
    emptyListAction kind
    |> Option.map (function
        | EmptyListAction.ClearFilters -> Button.secondary "Filter löschen" (fun () -> dispatch ClearAllFilters)
        | EmptyListAction.Fetch -> Button.secondary "Abrufen" fetch)

let private entryList
    (dispatch: Msg -> unit)
    (fetch: unit -> unit)
    (accounts: LedgerAccountView list)
    (isAllAccounts: bool)
    (handyForm: bool)
    (layout: TableLayout)
    (model: Model)
    =
    let abbreviationOf =
        let byId =
            accounts |> List.map (fun a -> a.Id, accountAbbreviation a.Name) |> Map.ofList
        fun (id: Guid) -> byId |> Map.tryFind id |> Option.defaultValue "?"
    // Die Handy-Zeile und die Konto-Spalte der Tabelle nennen das Konto beim Namen (ledger-d9z3n, ledger-cnaz3); das
    // Kürzel steht nur vor dem Payee, wenn die Konto-Spalte fehlt.
    let accountNameOf =
        let byId = accounts |> List.map (fun a -> a.Id, a.Name) |> Map.ofList
        fun (id: Guid) -> byId |> Map.tryFind id |> Option.defaultValue "?"

    // „außerhalb des Budgets“ an der Stelle der Kategorie (ledger-hhgab).
    let isOnBudget = accountOnBudget model.Accounts
    let emptyKind = emptyListKind isOnBudget model.SelectedFilter model.OnlyNeedsReview model.Filters

    // Die gelöschte Buchung steht als Zeile an ihrem Platz, auch wenn das Nachladen sie aus der Liste nahm (ledger-k68sd).
    match model.Entries |> RemoteData.map (Components.Ledger.State.withDeletedPlaced model.DeletedRow) with
    | NotAsked ->
        Card.emptyState
            (Icons.banknotes Icons.XL Icons.Default)
            "Noch kein Konto"
            "Hier stehen die Konten und ihre Buchungen, sobald es welche gibt."
            None

    | Loading when handyForm -> Loading.txListSkeleton 6

    | Loading ->
        Html.div [
            Primitives.Responsive.mobileOnly [ Loading.txListSkeleton 6 ]
            Primitives.Responsive.desktopOnly [ Loading.tableSkeleton 6 6 ]
        ]

    | Failure message ->
        ErrorDisplay.cardWithTitle
            "Buchungen konnten nicht geladen werden"
            message
            (Some (fun () -> dispatch LoadEntries))

    | Success [] when emptyKind = EmptyListKind.AllReviewed ->
        // Nach dem letzten Prüfen fehlt nichts, eine Aktion gibt es hier nicht (ledger-v9rq3).
        let scope = accountScopeText accounts model.SelectedFilter
        // Eine Aufgabenliste, die leer ist, weil alles erledigt ist (§5 Card, ledger-ef068).
        Card.allDone "ledger-all-reviewed" "Alles geprüft" (allReviewedText scope)

    | Success [] when emptyKind = EmptyListKind.AllCategorized ->
        let scope = accountScopeText accounts model.SelectedFilter
        Card.allDone "ledger-all-categorized" "Alles kategorisiert" (allCategorizedText scope)

    | Success [] when emptyKind = EmptyListKind.NothingToCategorize ->
        // Hier ist nichts erledigt, also kein grüner Punkt (§5 Card).
        Card.emptyState
            (Icons.banknotes Icons.XL Icons.Default)
            "Nichts zu kategorisieren"
            (nothingToCategorizeText (accountScopeText accounts model.SelectedFilter))
            (emptyListButton dispatch fetch EmptyListKind.NothingToCategorize)

    | Success [] when emptyKind = EmptyListKind.NoMatch ->
        // AC "Leerzustand ohne Treffer": nennt eine nächste Handlung, statt nur
        // Leere zu melden. „Filter löschen“ nimmt alle Filter und die Suche zurück, das Konto bleibt
        // (ledger-d9z3n, §7.12). Ohne jeden Filter (Zweig darunter) bietet der Zustand den Abruf an.
        Card.emptyState
            (Icons.banknotes Icons.XL Icons.Default)
            "Kein Treffer"
            noMatchText
            (emptyListButton dispatch fetch EmptyListKind.NoMatch)

    | Success [] ->
        // Kein Filter, das Konto hat keine Buchungen: §7.12 wörtlich, „Abrufen“ ist derselbe Abruf wie im Kopf
        // (`LedgerHead.Fetch`, ADR 0093, ledger-rb3xw).
        Card.emptyState
            (Icons.banknotes Icons.XL Icons.Default)
            "Keine Buchungen"
            "Buchungen erscheinen hier nach dem nächsten Import."
            (emptyListButton dispatch fetch EmptyListKind.NoEntries)

    | Success entries ->
        // Die Spalten wählt der Aufrufer (`FilterBarColumn`): am PC neben dem Panel, das immer steht (ledger-cnaz3).
        let sort = Components.Ledger.State.effectiveSort model

        Html.div [
            entryListMobile
                dispatch
                model.Users
                isOnBudget
                (if isAllAccounts then Some accountNameOf else None)
                model.DeletedRow
                model.ReviewMarkRows
                model.SelectionMode
                (hasSelection model)
                (selectionForRows model)
                (layout = CompactList)
                model.ListInteraction
                model.SelectionAnchor
                model.FocusedRow
                model.FilteredOut
                sort
                entries
            match layout with
            | CompactList -> ()
            | Columns columns ->
                entryListDesktop
                    dispatch
                    columns
                    isAllAccounts
                    abbreviationOf
                    model.Users
                    isOnBudget
                    accountNameOf
                    model.DeletedRow
                    model.ReviewMarkRows
                    (headerCheckState model)
                    (selectionForRows model)
                    model.SelectionAnchor
                    model.FocusedRow
                    model.FilteredOut
                    sort
                    entries

            if nextPageLoading model then
                Html.div [
                    prop.className "mt-2"
                    prop.children [
                        Primitives.Responsive.mobileOnly [ Loading.txListSkeleton 2 ]
                        Primitives.Responsive.desktopOnly [ Loading.tableSkeleton (if isAllAccounts then 7 else 6) 2 ]
                    ]
                ]

            if model.HasMoreEntries then
                ScrollSentinel (fun () -> dispatch LoadMoreEntries) (model.HasMoreEntries && model.ListActivity = ListIdle)
        ]

// ============================================
// Filterleiste und Summenzeile (ledger-j8xq4)
// ============================================
// Chips, Kategorienauswahl mit Mehrfachauswahl (Click-Commit, ADR 0005/Styleguide
// 7.1), Zeitraum-Schnellwahl, Payee-Vorschläge, Memo-/Betrags-Suchfelder und die
// Summenzeile über der Liste. Beide Geräte teilen sich denselben Auswahl-Inhalt
// (`*PickerBody`); nur die Chrome darum unterscheidet sich: `FilterPopover` am PC
// (`filterChrome`), das Filter-Sheet am Handy (`filterSheet`). Welche Form gerendert
// wird, entscheidet `Viewport.isInspectorPanelViewport()` zur Renderzeit, NICHT der übliche
// CSS-Doppel-Render-Trick (`Primitives.Responsive.mobileOnly`/`desktopOnly`): ein
// `BottomSheet` portalt immer nach `document.body`, unabhängig von einem
// versteckten Wrapper um die Aufrufstelle, ein doppelter Render würde also zwei
// echte Overlays für denselben Zustand erzeugen.

/// Dünner Wrapper um `CategoryMultiSelect.view` (herausgezogen in design-system-bz0gn):
/// baut den Props-Record aus Model und dispatch.
let private categoryPickerBody (dispatch: Msg -> unit) (model: Model) (categories: YnabCategory list) =
    CategoryMultiSelect.view {
        Categories = categories
        Selected = model.CategoryDraft
        Search = model.CategorySearch
        Recent =
            model.RecentCategories
            |> List.choose (fun g -> categories |> List.tryFind (fun c -> let (YnabCategoryId id) = c.Id in id = g))
        ApplyDisabled = categoryApplyDisabled model.CategoryDraft model.Filters.CategoryIds
        OnToggle = fun guid -> dispatch (ToggleCategoryDraft guid)
        OnSearchChange = fun text -> dispatch (SetCategorySearch text)
        OnReset = fun () -> dispatch ResetCategoryDraft
        OnApply = fun () -> dispatch ApplyCategoryFilter
    }

/// Ein Knopf der Schnellwahl Zeitraum (`Segmented`, ledger-dn4vy): gewählt mit `aria-pressed`.
let private dateQuickSegment (dispatch: Msg -> unit) (model: Model) (quick: DateQuick) : Segmented.Segment =
    Segmented.segment (dateQuickLabel quick) (model.DateDraft.Quick = Some quick) (fun () -> dispatch (SetDateQuick quick))

/// Feldbeschriftung der Filter-Popover: 12px gedämpft (`ListRoles.muted`)
let private fieldLabel (label: string) (child: ReactElement) : ReactElement =
    Html.div [
        prop.className "space-y-1.5"
        prop.children [
            Html.label [ prop.className Tokens.ListRoles.muted; prop.text label ]
            child
        ]
    ]

let private dateDraftInput
    (label: string)
    (value: DateTime option)
    (invalid: bool)
    (onChange: DateField.DateEntry -> unit)
    =
    fieldLabel label (
        DateField.view { Value = value; OnChange = onChange; Invalid = invalid; Disabled = false; ReadOnly = false; Label = label; Id = None; Text = None; Flagged = false; DescribedBy = None }
    )

/// Die Zeitraum-Auswahl (AC: Schnellwahl trägt Von/Bis sichtbar ein).
let private datePickerBody (dispatch: Msg -> unit) (model: Model) =
    Html.div [
        prop.className "flex flex-col gap-4"
        prop.children [
            // Der Kopf wie beim Sortieren (ledger-ef068).
            BottomSheet.sectionTitle "Schnellwahl"
            // Zwei Reihen: vier Texte nebeneinander passen bei 320 px nicht sicher (ledger-dn4vy).
            Segmented.viewColumns
                "date-quick"
                "Schnellwahl"
                [ for quick in [ ThisMonth; LastMonth; ThisYear; Last12Months ] -> dateQuickSegment dispatch model quick ]
            // Am schmalen Handy untereinander: nebeneinander schnitte das Feld den Platzhalter ab (infrastructure-nx14s).
            Html.div [
                prop.className "grid grid-cols-1 gap-3 sm:grid-cols-2 md:grid-cols-1"
                prop.children [
                    dateDraftInput "Von" model.DateDraft.From model.DateDraftFromInvalid (fun v -> dispatch (SetDateDraftFrom v))
                    dateDraftInput "Bis" model.DateDraft.To model.DateDraftToInvalid (fun v -> dispatch (SetDateDraftTo v))
                ]
            ]
            Primitives.HStack.spaceBetween [
                Button.ghost "Zurücksetzen" (fun () -> dispatch ResetDateDraft)
                PickerParts.applyButtonWhen (dateDraftHasError model) 0 (fun () -> dispatch ApplyDateFilter)
            ]
        ]
    ]

/// Betragsfeld des Filters mit sichtbarem Euro-Hinweis rechts im Feld (ledger-dn4vy): Zifferntastatur
/// (`decimal`), Mono, 48 px und 16 px am Handy (`Input.Medium`), benannt als „Betrag von“ bzw. „Betrag bis“.
/// Ein unlesbarer Text gilt sofort beim Tippen als ungültig und nennt den Grund am Feld.
let private amountField (name: string) (value: string) (onChange: string -> unit) (placeholder: string) : ReactElement =
    let invalid = amountFilterTextInvalid value
    let hintId = "amount-filter-hint-" + (name.Replace(" ", "-").ToLowerInvariant())
    Html.div [
        prop.className "space-y-1"
        prop.children [
            Html.div [
                prop.className "relative"
                prop.children [
                    Input.text { Input.textInputDefaults with
                                    Value = value
                                    OnChange = onChange
                                    Placeholder = placeholder
                                    InputMode = Some "decimal"
                                    AriaLabel = Some name
                                    State = (if invalid then Input.Error Capture.amountInvalidText else Input.Normal)
                                    AriaInvalid = invalid
                                    DescribedBy = (if invalid then Some hintId else None)
                                    ClassName = Some (Input.amountFieldClass false invalid + " pr-8") }
                    Html.span [
                        prop.className $"absolute inset-y-0 right-3 flex items-center pointer-events-none {Tokens.ListRoles.muted}"
                        prop.text "€"
                    ]
                ]
            ]
            if invalid then
                Html.div [ prop.id hintId; prop.children [ ErrorDisplay.inline' Capture.amountInvalidText ] ]
        ]
    ]

/// Der Umschalter „Alle | Ausgaben | Einnahmen“ unter dem Betrag (ADR 0095): die Felder nehmen kein
/// Vorzeichen an, die Richtung kommt von hier. Wirkt sofort und auch ohne Betrag.
let private amountDirectionSegments (testId: string) (direction: AmountDirection) (dispatch: Msg -> unit) : ReactElement =
    Segmented.view
        testId
        "Richtung"
        [ for value, label in directionOptions ->
              Segmented.segment label (direction = value) (fun () -> dispatch (SetAmountDirection value)) ]

/// Das Betrags-Suchfeld, Von/Bis (AC: Suchfeld mit kurzer Verzögerung beim Tippen), darunter die Richtung.
let private amountPickerBody (dispatch: Msg -> unit) (model: Model) =
    Html.div [
        prop.className "space-y-3"
        prop.children [
            Html.div [
                prop.className "grid grid-cols-2 gap-3"
                prop.children [
                    fieldLabel "Von" (amountField "Betrag von" model.AmountMinDraft (fun text -> dispatch (SetAmountMinDraft text)) "z. B. 5")
                    fieldLabel "Bis" (amountField "Betrag bis" model.AmountMaxDraft (fun text -> dispatch (SetAmountMaxDraft text)) "z. B. 50")
                ]
            ]
            amountDirectionSegments "amount-filter-direction" model.Filters.AmountDirection dispatch
        ]
    ]

let private chipTitle (chip: ChipId) : string =
    match chip with
    | NeedsReviewChip -> ""
    | QuestionChip _ -> ""
    | CategoryChip -> "Kategorie"
    | WithoutCategoryChip -> "Ohne Kategorie"
    | DateChip -> "Zeitraum"
    | AmountChip -> "Betrag"

/// Breite des PC-Popovers: Kategorie 460px, sonst 320px (K5).
let popoverWidth (chip: ChipId) : string =
    match chip with
    | CategoryChip -> FilterPopover.categoryWidthClass
    | _ -> FilterPopover.defaultWidthClass

let private popoverBody (dispatch: Msg -> unit) (model: Model) (categories: YnabCategory list) (chip: ChipId) : ReactElement =
    match chip with
    | NeedsReviewChip
    | QuestionChip _
    | WithoutCategoryChip -> Html.none
    | CategoryChip -> categoryPickerBody dispatch model categories
    | DateChip -> datePickerBody dispatch model
    | AmountChip -> amountPickerBody dispatch model

/// Die Chrome um einen Popover-Inhalt am PC: `FilterPopover`. Die Chipleiste steht nur
/// ab 1024 px (`filterChipBar`), darunter stehen Kategorie und Zeitraum im Filter-Sheet
/// an Stelle der Filter (ledger-npqcb, `filterSheet`).
let private filterChrome (dispatch: Msg -> unit) (chip: ChipId) (isOpen: bool) (body: ReactElement) : ReactElement =
    FilterPopover.view
        { IsOpen = isOpen; OnClose = (fun () -> dispatch CloseFilterPopover); WidthClassName = popoverWidth chip }
        [ body ]

let private categoryChipLabel (filters: Filters) : string = $"Kategorie: {Set.count filters.CategoryIds}"

let private dateChipLabel (filters: Filters) : string =
    filters.DateRange
    |> Option.bind (fun r -> r.Quick)
    |> Option.map dateQuickLabel
    |> Option.defaultValue "Zeitraum"

let chipLabel (model: Model) (chip: ChipId) : string =
    match chip with
    | NeedsReviewChip -> needsReviewChipLabel model.NeedsReviewCount
    | QuestionChip asked -> questionFilterLabel model.Users asked
    | CategoryChip -> if hasCategoryFilter model.Filters then categoryChipLabel model.Filters else "Kategorie"
    | WithoutCategoryChip -> "Ohne Kategorie"
    | DateChip -> if hasDateFilter model.Filters then dateChipLabel model.Filters else "Zeitraum"
    | AmountChip -> "Betrag"

let private isChipActive (model: Model) (chip: ChipId) : bool =
    match chip with
    | NeedsReviewChip -> model.OnlyNeedsReview
    | QuestionChip asked -> model.Filters.QuestionFor = Some asked
    | CategoryChip -> hasCategoryFilter model.Filters
    | WithoutCategoryChip -> model.Filters.WithoutCategory
    | DateChip -> hasDateFilter model.Filters
    | AmountChip -> hasAmountFilter model.Filters || hasDirectionFilter model.Filters

let private removeChipMsg (chip: ChipId) : Msg option =
    match chip with
    | NeedsReviewChip -> None
    | QuestionChip _ -> None
    | CategoryChip -> Some RemoveCategoryFilter
    | WithoutCategoryChip -> None
    | DateChip -> Some RemoveDateFilter
    | AmountChip -> Some RemoveAmountAndDirection

let private chipOnClick (dispatch: Msg -> unit) (chip: ChipId) : unit -> unit =
    match chip with
    | NeedsReviewChip -> fun () -> dispatch ToggleOnlyNeedsReview
    | QuestionChip asked -> fun () -> dispatch (ToggleQuestionFilter asked)
    | WithoutCategoryChip -> fun () -> dispatch ToggleWithoutCategory
    | other -> fun () -> dispatch (OpenFilterPopover other)

/// Der Text eines Chips der Filterleiste am PC (ledger-cnaz3, Prototyp Version 17): die Umschalter ohne Zahl (sie
/// steht klein dahinter, `pcChipCount`), `questionFilterLabel` für die Rückfragen, die Kategorie mit Namen.
let pcChipLabel (model: Model) (categoryNames: string list) (chip: ChipId) : string =
    match chip with
    | NeedsReviewChip -> "Zu prüfen"
    | QuestionChip asked -> questionFilterLabel model.Users asked
    | WithoutCategoryChip -> "Ohne Kategorie"
    | CategoryChip -> categoryChipText categoryNames
    | DateChip
    | AmountChip -> chipLabel model chip

/// Die offenen Fragen an diesen Nutzer im gewählten Umfang.
let questionCountOf (model: Model) (UserId asked) : int =
    model.QuestionCounts |> Map.tryFind asked |> Option.defaultValue 0

/// Die Zahl hinter einem Umschalter am PC: „Zu prüfen 4“, „An dich 2“, „Ohne Kategorie 1“, nur über 0 (Roman 2026-12-14,
/// ledger-gssdy); bei 0 steht der Chip ohne Zahl.
let pcChipCount (model: Model) (chip: ChipId) : int option =
    let overZero (n: int) = if n > 0 then Some n else None
    match chip with
    | NeedsReviewChip -> overZero model.NeedsReviewCount
    | QuestionChip asked -> overZero (questionCountOf model asked)
    | WithoutCategoryChip -> overZero model.WithoutCategoryCount
    | CategoryChip
    | DateChip
    | AmountChip -> None

/// Die Kennung der Chips „An dich“ und „An <Name>“; die übrigen tragen keine.
let private chipTestId (users: QuestionUsers) (chip: ChipId) : string option =
    match chip with
    | QuestionChip asked -> Some (if users.Me = Some asked then "chip-questions-me" else "chip-questions-other")
    | _ -> None

/// Ein Chip samt seiner Chrome (Sheet/Popover), wenn er eine eigene Auswahl hat.
let private filterChip (dispatch: Msg -> unit) (model: Model) (categories: YnabCategory list) (chip: ChipId) : ReactElement =
    let chipElement =
        let user = match chip with QuestionChip (UserId id) -> Some (string id) | _ -> None
        ChipBar.chipWith (chipTestId model.Users chip) user (pcChipCount model chip) (chip = CategoryChip) {
            Label = pcChipLabel model (selectedCategoryNames categories model.Filters.CategoryIds) chip
            IsActive = isChipActive model chip
            OnClick = chipOnClick dispatch chip
            OnRemove = removeChipMsg chip |> Option.map (fun msg -> fun () -> dispatch msg)
        }
    match chip with
    | NeedsReviewChip
    | QuestionChip _
    | WithoutCategoryChip -> chipElement
    | _ ->
        let isOpen = model.OpenPopover = Some chip
        ChipBar.chipWithPopover chipElement (filterChrome dispatch chip isOpen (popoverBody dispatch model categories chip))

/// Der Sortier-Chip steht nur, wenn die Liste als Handy-Liste gerendert wird.
let sortChipVisible (layout: TableLayout) : bool = layout = CompactList

/// Der Sortier-Chip am Ende der Filterleiste samt Sheet (ledger-skpcx). Er steht nur,
/// wenn die Liste als Handy-Liste gerendert wird (`visibleColumns` liefert `CompactList`);
/// dann ist er die einzige Chrome dieser Art (ADR 0043). Aktiv gefärbt, wenn die wirksame
/// Sortierung von der Standardsortierung abweicht. Ohne "×", kein Teil von `hasAnyFilter`.
/// Die Optionen der Sortierung, nach Feld gruppiert: Inhalt des Sortier-Sheets am Sortier-Chip und der Auswahl
/// „Sortieren“ im Filter-Sheet (ledger-npqcb).
let private sortOptionRows (dispatch: Msg -> unit) (model: Model) (isAllAccounts: bool) : ReactElement list =
    let sort = Components.Ledger.State.effectiveSort model
    let options = Components.Ledger.State.sortOptions isAllAccounts
    [ for (field, group) in options |> List.groupBy (fun ((s: LedgerSort), _) -> s.Field) do
          React.KeyedFragment (
              Components.Ledger.State.sortFieldName field,
              [ BottomSheet.sectionTitle (Components.Ledger.State.sortFieldName field)
                for (optionSort, label) in group do
                    React.KeyedFragment (
                        label,
                        [ BottomSheet.optionRow label (optionSort = sort) (fun () -> dispatch (SetSortExactly optionSort)) ]
                    ) ]
          ) ]

let private sortSheet (dispatch: Msg -> unit) (model: Model) (isAllAccounts: bool) : ReactElement =
    // Aus dem Filter-Sheet heraus steht die Sortierung in diesem (ledger-npqcb); hier nur der Sortier-Chip.
    BottomSheet.view
            { IsOpen = model.SortSheetOpen && not model.FilterSheetOpen
              OnClose = (fun () -> dispatch CloseSortSheet)
              Title = "Sortieren"
              Subtitle = None
              Footer = None }
            (sortOptionRows dispatch model isAllAccounts)

let private sortChip (dispatch: Msg -> unit) (model: Model) (isAllAccounts: bool) : ReactElement =
    let sort = Components.Ledger.State.effectiveSort model
    let chipElement =
        ChipBar.chip {
            Label = Components.Ledger.State.sortChipLabel sort
            IsActive = Components.Ledger.State.sortChipActive sort
            OnClick = (fun () -> dispatch OpenSortSheet)
            OnRemove = None
        }
    ChipBar.chipWithPopover chipElement (sortSheet dispatch model isAllAccounts)

/// Das Suchfeld (ledger-d9z3n): Teiltext in Payee, Memo und Kategoriename, mit Verzögerung beim Tippen.
let private ledgerSearchField (dispatch: Msg -> unit) (model: Model) : ReactElement =
    Input.searchField ledgerSearchTestId "Buchungen durchsuchen" "Suchen…" model.SearchDraft (fun text -> dispatch (SetSearchDraft text))

/// Die Filterleiste selbst: Reihenfolge und „Filter löschen“ (sitzt am Ende der Chips
/// und erscheint nur, wenn mindestens ein Filter aktiv ist).
/// `elementRef` (dritte Iteration, seit der vierten Iteration ein
/// Callback-Ref statt eines Objekt-Refs, siehe `ChipBar.bar`): an
/// `ChipBar.bar` durchgereicht, damit `FilterBarColumn` unten die
/// tatsächlich gerenderte Höhe messen kann.
let private filterChipBar
    (dispatch: Msg -> unit)
    (model: Model)
    (categories: YnabCategory list)
    (showSortChip: bool)
    (isAllAccounts: bool)
    (elementRef: (Browser.Types.Element -> unit) option)
    : ReactElement =
    // Prototyp Version 17 `ledgerDesk`: die Chips, „Filter löschen“ als Chip, sobald etwas gesetzt ist, und das
    // Suchfeld rechtsbündig am Ende (ledger-cnaz3). Die Leiste bricht um.
    ChipBar.bar
        elementRef
        ((chipOrder model.Users model.Filters.QuestionFor |> List.map (filterChip dispatch model categories))
         @ (if showSortChip then [ sortChip dispatch model isAllAccounts ] else [])
         @ (if clearFiltersChipVisible model.OnlyNeedsReview model.Filters then
                [ ChipBar.chip { Label = "Filter löschen"; IsActive = false; OnClick = (fun () -> dispatch ClearAllFilters); OnRemove = None } ]
            else [])
         @ [ Input.searchFieldCompact ledgerSearchTestId "Buchungen durchsuchen" "Suchen…" model.SearchDraft (fun text -> dispatch (SetSearchDraft text)) ])

// ============================================
// Bankvergleich (ledger-j7ke3, ADR 0114 Punkt 5)
// ============================================

/// Was der Kopf zum Bankvergleich des gewählten Kontos zeigt (ledger-j7ke3, ADR 0114 Punkt 5).
type BankComparisonDisplay =
    /// Differenz 0: „Bank stimmt · heute 21:30“.
    | BankMatches of text: string
    /// Differenz ungleich 0: „Weicht um +12,40 € von der Bank ab“ und die Zeilen Bank, Bestätigt, Noch nicht bei der Bank.
    | BankDiffers of headline: string * rows: Card.BankComparisonRow list

/// Der Bankvergleich im Kopf: nur bei einem gewählten Konto mit Bankstand und geladenem Vergleich. „Alle im Budget“, ein
/// Konto ohne Bankstand, ein laufender oder gescheiterter Abruf: nichts. Die Differenz trägt immer ein Vorzeichen, die
/// Beträge stehen wie im übrigen Kassenbuch (`Money.formatAmountText`), der Zeitpunkt wie „Abgerufen …“ (`dayTimeText`).
let bankComparisonDisplay
    (today: DateTime)
    (comparisons: RemoteData<BankComparisonView list>)
    (selected: AccountFilter option)
    : BankComparisonDisplay option =
    match selected, comparisons with
    | Some (OneAccount accountId), Success loaded ->
        loaded
        |> List.tryFind (fun c -> c.AccountId = accountId)
        |> Option.map (fun c ->
            let at = dayTimeText today c.BankBalanceObservedAt
            let amount (signed: bool) (money: Money) = Money.formatAmountText signed true money.Amount money.Currency
            // „Bank, …“ und „Bestätigt“ sind Kontostände (§2): neutral hell, nur negativ Rot wie im Kopf und in der
            // Seitenleiste. „Noch nicht bei der Bank“ ist kein Stand und bleibt gedämpft.
            let balanceColor (money: Money) =
                match Money.balanceTextColor false money.Amount with
                | "" -> Tokens.Colors.textPrimary
                | color -> color
            if Components.Ledger.State.differs c then
                BankDiffers (
                    $"Weicht um {amount true c.Difference} von der Bank ab",
                    [ { Label = $"Bank, {at}"; Value = amount false c.BankBalance; ValueColor = balanceColor c.BankBalance }
                      { Label = "Bestätigt"; Value = amount false c.ConfirmedBalance; ValueColor = balanceColor c.ConfirmedBalance }
                      { Label = "Noch nicht bei der Bank"; Value = amount false c.NotYetAtBank; ValueColor = Tokens.Colors.textSecondary } ]
                )
            else
                BankMatches $"Bank stimmt · {at}")
    | _ -> None

/// Der Bankvergleich als Element. `extraClass` an der Abweichung: am PC links bündig mit Mindestbreite, am Handy volle
/// Breite.
let private bankComparisonView (extraClass: string) (display: BankComparisonDisplay) : ReactElement =
    match display with
    | BankMatches text -> Card.bankMatch "ledger-bank-match" text
    | BankDiffers (headline, rows) -> Card.bankDeviation "ledger-bank-deviation" extraClass headline rows

// ============================================
// Depot-Ansicht: Texte und Zahlen (ledger-qj7tk, ADR 0117 Punkt 7)
// ============================================

/// Ein Zeitpunkt der Bank als „18.12. 17:30“ (Kurszeit, Kurswert), nur der Tag als „18.12.“. Ohne „heute“ oder
/// „gestern“: die Kurszeit steht in jeder Zeile gleich lesbar (Skizze). Rein.
let depotTimeText (time: DepotTimeView) : string =
    match time with
    | DepotTimeAt at -> at.ToString("dd.MM. HH:mm", germanCulture ())
    | DepotTimeOn day -> dayMonthText day

/// Der letzte Werktag (Montag bis Freitag, ohne Feiertage) vor `today`. Rein.
let lastWorkdayBefore (today: DateTime) : DateTime =
    let rec back (day: DateTime) =
        match day.DayOfWeek with
        | DayOfWeek.Saturday
        | DayOfWeek.Sunday -> back (day.AddDays -1.0)
        | _ -> day
    back (today.Date.AddDays -1.0)

/// Ist ein Kurs älter als ein Handelstag? Ja, wenn der Berliner Tag der Kurszeit vor dem letzten Werktag vor heute
/// liegt (`lastWorkdayBefore`): am Montag ist ein Kurs vom Freitag nicht alt, einer vom Donnerstag schon. Die Kurszeit
/// steht schon in Berliner Ortszeit (`DepotTimeView`), `today` ist der Berliner Kalendertag. Rein.
let priceStale (today: DateTime) (time: DepotTimeView) : bool =
    let day =
        match time with
        | DepotTimeAt at -> at.Date
        | DepotTimeOn on -> on.Date
    day < lastWorkdayBefore today

/// Eine Stückzahl deutsch: Tausenderpunkt, Komma, so viele Nachkommastellen wie nötig, höchstens sechs („152,318“,
/// „40“, „1.250“). Rein, ohne Formatstring (Fable ignoriert die Kultur, siehe `Money.formatCount`).
let quantityText (quantity: decimal) : string =
    let scaled = roundHalfUp (abs quantity * 1000000m) |> int64
    let whole = Money.formatCount (int (scaled / 1000000L))
    let fraction = (string (scaled % 1000000L)).PadLeft(6, '0').TrimEnd('0')
    let sign = if quantity < 0m && scaled > 0L then "-" else ""
    if fraction = "" then $"{sign}{whole}" else $"{sign}{whole},{fraction}"

/// Ein Kurs: je Stück als Betrag („98,46 €“), in Prozent vom Nennwert als „101,25 %“. Rein.
let depotPriceText (price: DepotPriceView) : string =
    match price with
    | DepotPricePerUnit money -> Money.formatAmountText false true money.Amount money.Currency
    | DepotPriceInPercent percent -> Money.formatAmountText false false percent "" + " %"

/// „<Stück> × <Kurs>“, ohne Kurs nur die Stückzahl. Rein.
let quantityTimesPriceText (position: DepotPositionView) : string =
    match position.Price with
    | Some price -> $"{quantityText position.Quantity} × {depotPriceText price}"
    | None -> quantityText position.Quantity

/// Ein Betrag ohne Vorzeichen („14.997,23 €“), ohne Betrag „–“. Rein.
let depotMoneyText (money: Money option) : string =
    match money with
    | Some m -> Money.formatAmountText false true m.Amount m.Currency
    | None -> "–"

/// Gewinn oder Verlust mit Vorzeichen („+2.945,83 €“, „-192,00 €“, „0,00 €“), ohne Einstand „–“. Rein.
let gainText (gain: Money option) : string =
    match gain with
    | Some m when roundHalfUp (m.Amount * 100m) = 0m -> Money.formatAmountText false true 0m m.Currency
    | Some m -> Money.formatAmountText true true m.Amount m.Currency
    | None -> "–"

/// Prozent mit Vorzeichen und einer Nachkommastelle („+24,4 %“, „-29,4 %“, „0,0 %“), ohne Wert „–“. Rein.
let gainPercentText (percent: decimal option) : string =
    match percent with
    | Some p ->
        let tenths = roundHalfUp (abs p * 10m) |> int64
        let sign = if tenths = 0L then "" elif p > 0m then "+" else "-"
        $"{sign}{Money.formatCount (int (tenths / 10L))},{tenths % 10L}" + " %"
    | None -> "–"

/// Die Farbe von Gewinn oder Verlust: grün bei Plus, rot bei Minus, `text-secondary` bei 0 oder ohne Wert (Skizze).
let gainColor (gain: Money option) : string =
    match gain with
    | Some m when roundHalfUp (m.Amount * 100m) > 0m -> Tokens.Colors.successSoft
    | Some m when roundHalfUp (m.Amount * 100m) < 0m -> Tokens.Colors.error
    | _ -> Tokens.Colors.textSecondary

/// „1 Position“, „4 Positionen“. Rein.
let positionCountText (count: int) : string =
    if count = 1 then "1 Position" else $"{Money.formatCount count} Positionen"

/// Was der Kopf eines Wertpapierkontos zum Abgleich mit der Bank zeigt (ledger-qj7tk): die Lücke zwischen Kurswert und
/// Stand neutral (`Card.valuationGap`), oder bei einem nicht zugeordneten Kauf oder Verkauf die echte Abweichung
/// (`Card.bankDeviation`): Kurswert minus Stand minus Kursänderung seit der Bewertung.
type DepotGapDisplay =
    | DepotGapNeutral of headline: string * rows: Card.ValuationGapRow list
    | DepotGapDeviates of headline: string * rows: Card.BankComparisonRow list

/// Der Monatsname der nächsten Bewertung: der Monat nach `today` („Januar“). Rein.
let nextValuationMonth (today: DateTime) : string =
    Shared.Budgeting.monthNameLabel (Client.BerlinDate.monthKey (DateTime(today.Year, today.Month, 1).AddMonths 1))

/// Der Kopf eines Wertpapierkontos aus seiner Depot-Ansicht; ohne Kurswert nichts. Beträge wie im übrigen Kassenbuch,
/// der Kurszeitpunkt als „18.12. 17:30“ (`depotTimeText`), der Tag der Bewertung als „01.12.“. Im Budget steht unten der
/// Betrag, den die Bewertung bucht (`NextValuation`); weicht er bei einem Übertrag ohne Stücke im Bestand von Kurswert
/// minus Stand ab, erklärt eine Zeile davor die Differenz (ledger-qg85z). Rein.
let depotGapDisplay (today: DateTime) (view: DepotAccountView) : DepotGapDisplay option =
    match view.MarketValue with
    | None -> None
    | Some market ->
        let amount (signed: bool) (money: Money) = Money.formatAmountText signed true money.Amount money.Currency
        let pricedAt =
            view.PricedAt |> Option.map (fun at -> depotTimeText (DepotTimeAt (at.ToLocalTime())))
        let balanceColor (money: Money) =
            match Money.balanceTextColor false money.Amount with
            | "" -> Tokens.Colors.textPrimary
            | color -> color
        let stand =
            match view.ValuedOn with
            | Some day -> $"Stand, bewertet am {dayMonthText day}"
            | None -> "Stand, noch nicht bewertet"
        let over =
            view.MarketValueOverBalance
            |> Option.defaultValue { Amount = market.Amount - view.Balance.Amount; Currency = market.Currency }
        match Components.Ledger.State.budgetUnassignedTrade view with
        | Some _ ->
            let change = view.PriceChangeSinceValuation
            let deviation =
                { over with Amount = over.Amount - (change |> Option.map (fun c -> c.Amount) |> Option.defaultValue 0m) }
            Some (
                DepotGapDeviates (
                    $"Weicht um {amount true deviation} von der Bank ab",
                    [ ({ Label = (match pricedAt with Some at -> $"Bank, Kurswert {at}" | None -> "Bank, Kurswert")
                         Value = amount false market
                         ValueColor = balanceColor market } : Card.BankComparisonRow)
                      ({ Label = stand; Value = amount false view.Balance; ValueColor = balanceColor view.Balance } : Card.BankComparisonRow)
                      match change with
                      | Some c ->
                          ({ Label = "Davon Kursänderung, erwartet"; Value = amount true c; ValueColor = Tokens.Colors.textSecondary } : Card.BankComparisonRow)
                      | None -> () ]
                )
            )
        | None ->
            let cents (money: Money) = roundHalfUp (money.Amount * 100m)
            let compared : Card.ValuationGapRow list =
                [ { Label = (match pricedAt with Some at -> $"Kurswert, {at}" | None -> "Kurswert")
                    Value = amount false market
                    ValueColor = balanceColor market
                    Mono = true }
                  { Label = stand; Value = amount false view.Balance; ValueColor = balanceColor view.Balance; Mono = true } ]
            let outlook : Card.ValuationGapRow list =
                match view.OnBudget, view.NextValuation with
                | false, _ ->
                    [ { Label = "Nächste Bewertung, ohne Budget-Wirkung"
                        Value = nextValuationMonth today
                        ValueColor = Tokens.Colors.textSecondary
                        Mono = false } ]
                | true, None -> []
                | true, Some next ->
                    [ if cents over <> cents next then
                          ({ Label = "Übertrag ohne Änderung im Bestand"
                             Value = gainText (Some { over with Amount = over.Amount - next.Amount })
                             ValueColor = Tokens.Colors.textSecondary
                             Mono = true } : Card.ValuationGapRow)
                      ({ Label = "Mit der nächsten Bewertung nach „Zu verteilen“"
                         Value = gainText (Some next)
                         ValueColor = gainColor (Some next)
                         Mono = true } : Card.ValuationGapRow) ]
            Some (
                DepotGapNeutral (
                    $"Kurswert heute {gainText (Some over)} gegenüber dem Stand",
                    compared @ outlook
                )
            )

/// Der Satz des Hinweises „Kauf oder Verkauf nicht zugeordnet“ (ledger-qj7tk, Entscheidung Roman 2026-12-21). Mit
/// Basis-Bewertung: „<Papier>: <n> Stück mehr als bei der Bewertung am <Datum>.“ (bei einem Verkauf „weniger“), dahinter
/// mit Kauf-Kandidaten „Ordne die Buchung vom <Konto> als Übertrag zu, dann bewertet BB den vollen Kurswert.“, ohne
/// „Setze den Kauf als Übertrag auf dieses Konto.“, bei einem Verkauf „Setze den Verkauf als Übertrag von diesem
/// Konto.“. Ohne Basis: „<Papier>: <n> Stück, noch nicht bewertet. Setze den Kauf als Übertrag auf dieses Konto, dann
/// bewertet BB den vollen Kurswert.“ `accountName` nennt das Konto einer Buchung. Rein.
let unassignedTradeText (accountName: Guid -> string option) (trade: DepotUnassignedTradeView) : string =
    let count = quantityText (abs trade.QuantityDifference)
    let instruction =
        if trade.QuantityDifference < 0m then "Setze den Verkauf als Übertrag von diesem Konto"
        else "Setze den Kauf als Übertrag auf dieses Konto"
    match trade.BaseValuationDate with
    | None ->
        $"{trade.SecurityName}: {count} Stück, noch nicht bewertet. {instruction}, dann bewertet BB den vollen Kurswert."
    | Some day ->
        let direction = if trade.QuantityDifference < 0m then "weniger" else "mehr"
        // Der Tag endet mit einem Punkt („01.12.“), der zugleich den Satz schließt.
        let head = $"{trade.SecurityName}: {count} Stück {direction} als bei der Bewertung am {dayMonthText day}"
        match trade.Candidate |> Option.map (fun c -> accountName c.AccountId) with
        | Some (Some name) -> $"{head} Ordne die Buchung vom {name} als Übertrag zu, dann bewertet BB den vollen Kurswert."
        | Some None -> $"{head} Ordne die Buchung als Übertrag zu, dann bewertet BB den vollen Kurswert."
        | None -> $"{head} {instruction}."

/// „ · Bewertet am 01.12. · Abgerufen heute 07:19“ hinter Konto und Stand im Kopf am PC, bei einem Wertpapierkonto
/// (ledger-qj7tk). Ohne Bewertung oder Abruf fehlt der jeweilige Teil; ohne beides `None`. Rein.
let depotHeaderExtra (today: DateTime) (view: DepotAccountView) : string option =
    let parts =
        [ match view.ValuedOn with
          | Some day -> $"Bewertet am {dayMonthText day}"
          | None -> ()
          match view.Fetch.FetchedAt with
          | Some at -> $"Abgerufen {dayTimeText today at}"
          | None -> () ]
    if List.isEmpty parts then None else Some (" · " + String.Join(" · ", parts))

/// Wo der Bankvergleich steht: am PC zwischen Kopfzeile und Tabs (Skizze Board B), am Handy unter dem Feld „Konto“
/// (Skizze Board D).
type private BankComparisonPlace =
    | BesideHeader
    | UnderAccountField

/// Der Bankvergleich des gewählten Kontos an seinem Platz; ohne Vergleich nichts. Am PC links bündig mit mindestens
/// 340 px, nur ab 1024 px; am Handy volle Breite, `-mt-1.5` rückt ihn auf 10 px an das Feld wie in der Skizze.
let private bankComparisonSlot (today: DateTime) (model: Model) (place: BankComparisonPlace) : ReactElement =
    let widthClass =
        match place with
        | BesideHeader -> "min-w-[340px]"
        | UnderAccountField -> "w-full"
    let wrapClass =
        match place with
        | BesideHeader -> "hidden lg:flex -mt-2 mb-3"
        | UnderAccountField -> "-mt-1.5"
    // Ein Wertpapierkonto zeigt statt des Bankvergleichs die Bewertungslücke oder die Abweichung abzüglich der
    // Kursänderung (ledger-qj7tk), an derselben Stelle.
    if Components.Ledger.State.selectedIsSecurities model then
        match Components.Ledger.State.selectedDepotView model |> Option.bind (depotGapDisplay today) with
        | Some (DepotGapNeutral (headline, rows)) ->
            Html.div [ prop.className wrapClass; prop.children [ Card.valuationGap "ledger-valuation-gap" widthClass headline rows ] ]
        | Some (DepotGapDeviates (headline, rows)) ->
            Html.div [ prop.className wrapClass; prop.children [ Card.bankDeviation "ledger-bank-deviation" widthClass headline rows ] ]
        | None -> Html.none
    else
        match bankComparisonDisplay today model.BankComparison model.SelectedFilter with
        | Some display -> Html.div [ prop.className wrapClass; prop.children [ bankComparisonView widthClass display ] ]
        | None -> Html.none

// ============================================
// Kassenbuch unter 1024 px: Kontowahl, Suche, Filter-Knopf, gesetzte Filter (ledger-d9z3n)
// ============================================

/// Der Saldo im Auswahlfeld „Konto“ als Betrag samt Text: rechts vor dem Pfeil groß in Mono, negativ Rot (§2,
/// `Input.selectFieldWithAmount`, ledger-gssdy). Beim Laden und nach einem Fehler steht nichts (die Zeile „Kontostände konnten nicht geladen werden“ nennt den Fehler).
let private accountFieldBalance (balance: CardBalance) : (decimal * string) option =
    match balance with
    | BalanceShown money -> Some (money.Amount, Money.formatAmountText false true money.Amount money.Currency)
    | BalancePending
    | BalanceUnavailable -> None

/// Die eine Kontowahl unter 1024 px (ledger-d9z3n, §7.5): ein Auswahlfeld „Konto“ mit Saldo, das ein Sheet
/// „Konto“ öffnet: „Alle im Budget“ mit Gesamtsaldo, danach jedes Konto mit Saldo. Ein Tipp wählt und schließt.
let private accountField
    (dispatch: Msg -> unit)
    (model: Model)
    (accounts: LedgerAccountView list)
    (balances: RemoteData<LedgerAccountBalanceView list>)
    : ReactElement =
    if List.isEmpty accounts then
        Html.none
    else
        let cards = buildAccountCards accounts balances
        let active = cards |> List.tryFind (fun c -> Some c.Filter = model.SelectedFilter)
        React.Fragment [
            // Der Stand groß rechts vor dem Pfeil (ledger-gssdy, Skizze „Kassenbuch am Handy“).
            Input.selectFieldWithAmount
                "ledger-account-field"
                "Konto"
                (active |> Option.map (fun c -> c.Label) |> Option.defaultValue allInBudgetLabel)
                (active |> Option.bind (fun c -> accountFieldBalance c.Balance))
                model.AccountSheetOpen
                (fun () -> dispatch OpenAccountSheet)
            BottomSheet.view
                { IsOpen = model.AccountSheetOpen
                  OnClose = (fun () -> dispatch CloseAccountSheet)
                  Title = "Konto"
                  Subtitle = None
                  Footer = None }
                (let groups = buildAccountGroups accounts balances
                 let hintOf = Components.Ledger.State.accountHint model.Accounts model
                 let choices (testId: string option) (group: AccountCard list) =
                    Html.div [
                        prop.className $"flex flex-col overflow-hidden rounded-xl border {Tokens.Borders.subtle} {Tokens.Backgrounds.dark}"
                        match testId with
                        | Some id -> prop.custom ("data-testid", id)
                        | None -> ()
                        prop.children [
                            for card in group ->
                                let isActive = model.SelectedFilter = Some card.Filter
                                React.KeyedFragment (
                                    card.Label,
                                    [ Money.accountChoiceRow
                                          "ledger-account-choice"
                                          card.Label
                                          (hintOf card.Filter)
                                          // Saldo in Primärtext auf jeder Zeile, negativ rot (Prototyp).
                                          (cardBalanceElement true card.Balance)
                                          isActive
                                          (fun () -> dispatch (SelectFilter card.Filter)) ]
                                )
                        ]
                    ]
                 // Getrennt wie die Seitenleiste (ledger-qj7tk): „Budget“, darunter „Vermögen“ mit den Konten außerhalb und
                 // ihrer Summe (ledger-t0na2).
                 match groups.Wealth with
                 | [] -> [ choices (Some "ledger-account-sheet") groups.Budget ]
                 | wealth ->
                    [ Html.div [
                          prop.custom ("data-testid", "ledger-account-sheet")
                          prop.className "flex flex-col"
                          prop.children [
                              Html.div [ prop.className $"pb-2 {Tokens.ListRoles.groupHeader}"; prop.text "Budget" ]
                              choices None groups.Budget
                              Html.div [
                                  prop.custom ("data-testid", "ledger-account-wealth-head")
                                  // So hoch wie der Platzhalter: kommt die Summe nach, springt nichts.
                                  prop.className "mt-4 mb-2 flex min-h-5 items-center justify-between gap-3 md:min-h-6"
                                  prop.children [
                                      Html.span [ prop.className Tokens.ListRoles.groupHeader; prop.text "Vermögen" ]
                                      // Größe und Farbe wie am Kopf der Seitenleiste.
                                      match groups.WealthTotal with
                                      | BalanceShown money ->
                                          Money.balanceInline
                                              "ledger-account-wealth-total"
                                              true
                                              $"{Tokens.FontSizes.xs} whitespace-nowrap"
                                              money.Amount
                                              money.Currency
                                      | other -> cardBalanceElement false other
                                  ]
                              ]
                              choices None wealth
                          ]
                      ] ])
        ]

/// Die Werte der Zeilen im Filter-Sheet: Kategorie „alle“ oder die gewählten Namen, Zeitraum „alle“ oder kurz.
let filterSheetCategoryValue (categoryNames: string list) (selectedCount: int) : string =
    match categoryNames with
    | [] when selectedCount = 0 -> "alle"
    | [] -> $"{selectedCount} gewählt"
    | names -> String.Join(", ", names)

let filterSheetDateValue (filters: Filters) : string =
    filters.DateRange |> Option.map dateRangeShortText |> Option.defaultValue "alle"

/// Der Text des Hauptknopfs im Fuß des Filter-Sheets: „n zeigen“ mit der Trefferzahl, beim Laden nur „Zeigen“.
let filterSheetShowLabel (entries: RemoteData<LedgerEntryView list>) (totalCount: int) : string =
    match entries with
    | Success _ -> $"{Money.formatCount totalCount} zeigen"
    | _ -> "Zeigen"

/// Das Filter-Sheet (ledger-d9z3n, Prototyp `sheetHtml` Zweig `filter`): Schalter „Zu prüfen“, „An <Name>“ je Nutzer,
/// „Ohne Kategorie“ mit Anzahl, Zeilen „Kategorie“ und „Zeitraum“, „Betrag von“ und „bis“, Zeile „Sortieren“ und
/// „Gelöschte zeigen“, wenn es gelöschte Buchungen gibt. Jede Änderung wirkt sofort. Kategorie, Zeitraum und
/// Sortieren ersetzen den Inhalt des Sheets, mit „Zurück“ oben (ledger-npqcb, §7.15, `filterSheetView`).
/// Der Knopf unten links im Filter-Sheet heißt wie der Chip „Filter löschen“, ein Wort für dieselbe Wirkung
/// (Roman, 2026-11-15).
let filterSheetClearLabel = "Filter löschen"

/// „Zurück“ oben in einer Auswahl des Filter-Sheets (ledger-npqcb): zu den Filtern, ohne Änderung.
let private filterSheetBack (dispatch: Msg -> unit) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "filter-sheet-back")
        prop.className "mb-2"
        prop.children [ PageHeader.backButtonFor (Some "Zurück zu den Filtern") (fun () -> dispatch BackToFilterSheet) ]
    ]

let private filterSheet (dispatch: Msg -> unit) (model: Model) (categories: YnabCategory list) (isAllAccounts: bool) : ReactElement =
    // Die Auswahlen wählen auf dem echten `click` (Übernehmen, `optionRow`), danach folgt kein synthetischer Klick
    // mehr, der die Filter an derselben Stelle treffen könnte.
    let view = Components.Ledger.State.filterSheetView model
    let names = selectedCategoryNames categories model.Filters.CategoryIds
    let sort = Components.Ledger.State.effectiveSort model
    let footer =
        Html.div [
            prop.className "grid w-full grid-cols-2 gap-3"
            prop.children [
                Button.view
                    { Button.defaultProps with
                        Text = filterSheetClearLabel
                        Variant = Button.Outline
                        ClassName = Some "w-full"
                        OnClick = fun () -> dispatch ClearAllFilters }
                Button.view
                    { Button.defaultProps with
                        Text = filterSheetShowLabel model.Entries model.TotalCount
                        Variant = Button.Primary
                        ClassName = Some "w-full"
                        OnClick = fun () -> dispatch CloseFilterSheet }
            ]
        ]
    let choice (testId: string) (body: ReactElement) =
        Html.div [
            prop.custom ("data-testid", testId)
            prop.children [ filterSheetBack dispatch; body ]
        ]
    // × schließt aus einer Auswahl heraus das ganze Sheet (ledger-npqcb), die Zurücktaste führt erst zu den Filtern (§7.15).
    let back =
        match view with
        | FilterSheetCategory
        | FilterSheetDate
        | FilterSheetSort -> Some (fun () -> dispatch BackToFilterSheet)
        | FilterSheetClosed
        | FilterSheetFilters -> None
    BottomSheet.viewWithBack
        back
        { IsOpen = view <> FilterSheetClosed
          OnClose = (fun () -> dispatch CloseFilterSheet)
          Title =
            (match view with
             | FilterSheetCategory -> chipTitle CategoryChip
             | FilterSheetDate -> chipTitle DateChip
             | FilterSheetSort -> "Sortieren"
             | FilterSheetClosed
             | FilterSheetFilters -> "Filter")
          Subtitle = None
          Footer = (if view = FilterSheetFilters then Some [ footer ] else None) }
        [ match view with
          | FilterSheetCategory -> choice "filter-sheet-category" (categoryPickerBody dispatch model categories)
          | FilterSheetDate -> choice "filter-sheet-date" (datePickerBody dispatch model)
          | FilterSheetSort ->
              choice "filter-sheet-sort" (Html.div [ prop.children (sortOptionRows dispatch model isAllAccounts) ])
          | FilterSheetClosed
          | FilterSheetFilters ->
              Html.div [
                prop.custom ("data-testid", "ledger-filter-sheet")
                prop.className "flex flex-col"
                prop.children [
                    Input.countSwitchRow "filter-needs-review" "Zu prüfen" (Some model.NeedsReviewCount) model.OnlyNeedsReview (fun _ -> dispatch ToggleOnlyNeedsReview)
                    for UserId id as asked in questionFilterUsers model.Users model.Filters.QuestionFor do
                        React.KeyedFragment (
                            string id,
                            [ Input.countSwitchRowFor
                                  (string id)
                                  (if model.Users.Me = Some asked then "filter-question-me" else "filter-question-other")
                                  (questionFilterLabel model.Users asked)
                                  (Some (questionCountOf model asked))
                                  (model.Filters.QuestionFor = Some asked)
                                  (fun _ -> dispatch (ToggleQuestionFilter asked)) ]
                        )
                    Input.countSwitchRow "filter-without-category" "Ohne Kategorie" (Some model.WithoutCategoryCount) model.Filters.WithoutCategory (fun _ -> dispatch ToggleWithoutCategory)
                    Input.valueRow
                        "filter-category"
                        "Kategorie"
                        (filterSheetCategoryValue names (Set.count model.Filters.CategoryIds))
                        (hasCategoryFilter model.Filters)
                        (fun () -> dispatch (OpenFilterPopover CategoryChip))
                    Input.valueRow
                        "filter-date"
                        "Zeitraum"
                        (filterSheetDateValue model.Filters)
                        (hasDateFilter model.Filters)
                        (fun () -> dispatch (OpenFilterPopover DateChip))
                    Html.div [
                        prop.className $"space-y-3 py-3 border-b {Tokens.Borders.subtle}"
                        prop.children [
                            Html.div [
                                prop.className "grid grid-cols-2 gap-3"
                                prop.children [
                                    fieldLabel "Betrag von" (amountField "Betrag von" model.AmountMinDraft (fun text -> dispatch (SetAmountMinDraft text)) "0,00")
                                    fieldLabel "bis" (amountField "Betrag bis" model.AmountMaxDraft (fun text -> dispatch (SetAmountMaxDraft text)) "0,00")
                                ]
                            ]
                            amountDirectionSegments "filter-sheet-direction" model.Filters.AmountDirection dispatch
                        ]
                    ]
                    Input.valueRow
                        "filter-sort"
                        "Sortieren"
                        (Components.Ledger.State.sortValueText sort)
                        (sort <> LedgerSort.defaultSort)
                        (fun () -> dispatch OpenSortSheet)
                    if model.DeletedCount > 0 || model.IncludeDeleted then
                        Input.countSwitchRow "filter-deleted" "Gelöschte zeigen" (Some model.DeletedCount) model.IncludeDeleted (fun _ -> dispatch ToggleIncludeDeleted)
                ]
              ]
        ]

/// Der Knopf „Filter“ neben der Suche: mit gesetzten Filtern „Filter (n)“ in Akzentrahmen und Akzentschrift.
let private filterButton (dispatch: Msg -> unit) (model: Model) (count: int) : ReactElement =
    Button.view
        { Button.defaultProps with
            Text = filterButtonText count
            Icon = Some (Icons.filter Icons.SM Icons.Default)
            Variant = (if count > 0 then Button.OutlineSelected else Button.Outline)
            AriaExpanded = Some model.FilterSheetOpen
            ClassName = Some "shrink-0 min-h-12"
            OnClick = fun () -> dispatch OpenFilterSheet }

/// Die gesetzten Filter als Chips mit „×“ (§7.5): sie brechen um, die Zeile wischt nicht seitlich. Ohne gesetzten
/// Filter gibt es die Zeile nicht. Ein Tipp auf den Chip öffnet das Filter-Sheet, „×“ nimmt genau diesen Filter zurück.
let private activeFilterChipRow (dispatch: Msg -> unit) (chips: (ActiveFilter * string) list) : ReactElement =
    match chips with
    | [] -> Html.none
    | _ ->
        Html.div [
            prop.custom ("data-testid", "ledger-active-filters")
            prop.className "flex flex-wrap gap-2"
            prop.children [
                for (filter, label) in chips ->
                    React.KeyedFragment (
                        string filter,
                        [ ChipBar.chip
                              { Label = label
                                IsActive = true
                                OnClick = (fun () -> dispatch OpenFilterSheet)
                                OnRemove = Some (fun () -> dispatch (Components.Ledger.State.removeActiveFilterMsg filter)) } ]
                    )
            ]
        ]

/// Kontowahl, Suche mit Filter-Knopf und die gesetzten Filter unter 1024 px, samt ihrer Sheets (ledger-d9z3n).
/// Suche, Filter-Knopf und Chips haften beim Scrollen oben (`.ledger-handy-filters` in `styles.css`, §7.3,
/// ledger-zqst5), Kontowahl und Tabs scrollen weg. Ein Fragment statt eines umschließenden `div`: ein haftendes
/// Element haftet nur innerhalb seines Elternelements, das muss die Spalte samt Liste sein. Die Sheets portalen nach
/// `document.body` und nehmen in der Spalte keinen Platz.
let private handyControls
    (dispatch: Msg -> unit)
    (today: DateTime)
    (model: Model)
    (accounts: LedgerAccountView list)
    (balances: RemoteData<LedgerAccountBalanceView list>)
    (categories: YnabCategory list)
    (isAllAccounts: bool)
    : ReactElement =
    let chips = Components.Ledger.State.activeFilters model
    React.Fragment [
        accountField dispatch model accounts balances
        // Der Bankvergleich unter dem Feld „Konto“, über Suche und Filter (ledger-j7ke3, Skizze Board D).
        bankComparisonSlot today model UnderAccountField
        Html.div [
            prop.custom ("data-testid", "ledger-handy-filters")
            // `-mt-2` zieht die Zone um 8 px in den 16-px-Abstand des umgebenden `Primitives.Stack.md`, mit `py-1`
            // stehen Suche und Filter-Knopf 12 px unter der Kontowahl wie vorher; `-mb-1` gleicht den Innenabstand unten
            // aus. `-mx-1 px-1` geben dem Fokusring des Suchfelds seitlich 4 px Platz in der Zone, ohne die Felder zu
            // verschieben; oben und unten tut das `py-1`, damit das haftende Suchfeld nicht an der Bildkante klebt.
            prop.className "ledger-handy-filters flex flex-col gap-3 -mx-1 px-1 py-1 -mt-2 -mb-1"
            prop.children [
                Html.div [
                    prop.className "flex items-center gap-2"
                    prop.children [
                        ledgerSearchField dispatch model
                        filterButton dispatch model (List.length chips)
                    ]
                ]
                activeFilterChipRow dispatch chips
            ]
        ]
        filterSheet dispatch model categories isAllAccounts
        sortSheet dispatch model isAllAccounts
    ]

/// Zustand der Summenzeile: ohne Filter nichts, beim Laden ein Platzhalter, danach
/// Trefferzahl und Summe (auch bei 0 Treffern). Ein Ladefehler zeigt keine Zeile, weil
/// Zahl und Summe dann nicht zum Filter passen.
[<RequireQualifiedAccess>]
type SummaryState =
    | Hidden
    | Loading
    | Ready

let summaryState (model: Model) : SummaryState =
    if not (hasSummaryFilter model.OnlyNeedsReview model.Filters) then
        SummaryState.Hidden
    else
        match model.Entries with
        | Success _ -> SummaryState.Ready
        | Loading
        | NotAsked -> SummaryState.Loading
        | Failure _ -> SummaryState.Hidden

/// "0 Buchungen", "1 Buchung", "12.116 Buchungen"
let summaryCountText (count: int) : string =
    let noun = if count = 1 then "Buchung" else "Buchungen"
    $"{Money.formatCount count} {noun}"

/// Text der Summenzeile: am PC Trefferzahl und Filter im Klartext, am Handy nur die Trefferzahl.
let summaryLineText (desktop: bool) (count: int) (plainText: unit -> string) : string =
    if desktop then $"{summaryCountText count} · {plainText ()}" else summaryCountText count

/// Die Summenzeile über der Liste (AC: erscheint genau dann, wenn mindestens ein
/// Filter aktiv ist; Trefferzahl und Summe über den ganzen Treffer, nicht die Seite
/// (beide kommen unverändert vom Server, `model.TotalCount`/`model.TotalAmount`).
/// Ohne Karte, eine schlanke Zeile; beim Laden bleibt sie als Skeleton stehen.

let private summaryRow (accounts: LedgerAccountView list) (categories: YnabCategory list) (model: Model) : ReactElement =
    match summaryState model with
    | SummaryState.Hidden -> Html.none
    | state ->
        Html.div [
            prop.className $"flex items-center justify-between gap-3 px-1 h-6"
            prop.children [
                match state with
                | SummaryState.Loading ->
                    Html.div [ prop.className "w-28"; prop.children [ Loading.line "100" ] ]
                    Html.div [ prop.className "w-20"; prop.children [ Loading.line "100" ] ]
                | _ ->
                    Html.span [
                        prop.className Tokens.ListRoles.secondary
                        prop.custom ("data-testid", "ledger-summary-text")
                        prop.text (
                            summaryLineText (Viewport.isInspectorPanelViewport ()) model.TotalCount (fun () ->
                                filterPlainText
                                    (accountScopeText accounts model.SelectedFilter)
                                    model.OnlyNeedsReview
                                    (selectedCategoryNames categories model.Filters.CategoryIds)
                                    model.Filters)
                        )
                    ]
                    Money.listAmount model.TotalAmount.Amount model.TotalAmount.Currency
            ]
        ]

/// Die Summenzeile im Auswahl-Zustand (ledger-r1d2f): "Auswahl: n von N Buchungen" mit der
/// Summe der Auswahl und der Akzent-Kante. Sie ersetzt den Treffer-Zustand, solange die Auswahl
/// nicht leer ist, und steht auch ohne aktiven Filter da. Anzahl und Summe liefert nur
/// `selectionTotals`.
let private selectionSummaryRow (model: Model) : ReactElement =
    let totals = selectionTotals model
    MultiSelect.summaryRow (selectionSummaryText totals.Count model.TotalCount) totals.Amount

/// Welche Summenzeile über der Liste steht.
type SummaryRowKind =
    | SelectionSummary
    | HitSummary

let summaryRowKind (model: Model) : SummaryRowKind =
    if hasSelection model then SelectionSummary else HitSummary

/// Summenzeile über der Liste: die Auswahl, solange sie nicht leer ist, sonst der Treffer.
let private summaryOrSelectionRow (accounts: LedgerAccountView list) (categories: YnabCategory list) (model: Model) : ReactElement =
    match summaryRowKind model with
    | SelectionSummary -> selectionSummaryRow model
    | HitSummary -> summaryRow accounts categories model

/// Steht der Tastaturhinweis da? Nur mit geladenen Zeilen und ohne Auswahl, an deren Stelle
/// die Leiste tritt. In der Kompaktliste nur mit Maus (ledger-m6zpd): das Modellfeld
/// `ListInteraction` trägt, was die Ansicht gemessen hat, so bleibt die Funktion rein.
let keyboardHintVisible (model: Model) : bool =
    match model.Entries with
    | Success (_ :: _) -> (listInteractionTraits model.ListInteraction).FooterHint && not (hasSelection model)
    | _ -> false

/// Die feste Leiste unten am PC (Auswahl-Leiste oder Tastatur-Hinweis) schreibt ihre gemessene Höhe als
/// `--ledger-bottom-bar-height` auf das Dokument; die Rückmeldungen stehen darüber (`.toast-above-bar` in
/// `styles.css`, §7.13, ledger-cnaz3). Die
/// Leiste bricht um und wächst mit der Schrift, eine feste Höhe passte dann nicht (Layout-Sweep, Zustand
/// kassenbuch-grosse-schrift). Gemessen wird das erste Kind der Hülle, die Hülle selbst hat keine Höhe,
/// weil die Leiste `fixed` ist. Der Aufrufer gibt jeder Leiste einen eigenen Schlüssel, damit ein Wechsel
/// einen neuen Knoten bindet.
[<ReactComponent>]
let private MeasuredBar (variable: string) (bar: ReactElement) =
    let disconnect = React.useRef<(unit -> unit) option> None
    let measure =
        React.useCallback (
            (fun (element: Browser.Types.Element) ->
                disconnect.current |> Option.iter (fun stop -> stop ())
                disconnect.current <- None
                if not (isNull (box element)) then
                    disconnect.current <- Some (Viewport.mirrorChildHeight variable element)),
            [| box variable |]
        )
    Html.div [ prop.ref measure; prop.children [ bar ] ]

/// Die feste Leiste unten am PC, gemessen nach `--ledger-bottom-bar-height`.
let private MeasuredBottomBar (bar: ReactElement) =
    MeasuredBar "--ledger-bottom-bar-height" bar

/// Die Props des Pickers der Auswahl-Leiste ("Kategorie setzen" für mehrere): nur Kategorien,
/// keine Konten (Roman, ledger-qvjvs: ein Übertrag geht nur einzeln im Detail).
let batchPickerProps (dispatch: Msg -> unit) (model: Model) : CategoryPicker.CategoryPickerProps =
    { basePickerProps dispatch model with
        OnSelect = CategoryPicker.categoryChoice (fun choice -> dispatch (StartCategoryBatch choice))
        OnClose = fun () -> dispatch CloseBatchCategoryPicker }

/// Sperre und Ladezustand der Auswahl-Leiste (ledger-sjbvc).
type SelectionBarRun =
    { /// Läuft ein Sammelaufruf, sind alle Sammelaktionen gesperrt.
      Locked: bool
      ReviewBusy: bool
      CategoryBusy: bool
      /// Der Ladezustand steht an „fragen“, auch beim Zurücknehmen und beim Rückgängig.
      QuestionBusy: bool }

/// Leitet aus dem laufenden Sammellauf ab, welche Schaltfläche lädt und ob die Leiste sperrt.
/// Ein Rückgängig lädt an der Schaltfläche seiner Aktion. Rein.
let selectionBarRun (running: BatchRun option) : SelectionBarRun =
    { Locked = running.IsSome
      ReviewBusy = (running = Some ReviewMarkBatchRun)
      CategoryBusy = (running = Some CategoryBatchRun)
      QuestionBusy = (running = Some QuestionBatchRun) }

// ============================================
// Zusammenfassung der Auswahl (ledger-cnaz3, §7.7, Prototyp Version 17 `selSummary`)
// ============================================

/// Eine Zeile „Nach Kategorie“: Name, Summe und Ton: „ohne Kategorie“ in Gelb, „außerhalb des Budgets“ gedämpft.
type SelectionCategoryLine = {
    Label: string
    Amount: decimal
    Tone: MultiSelect.SummaryTone
}

/// Was die Zusammenfassung über die gewählten Buchungen sagt: die geladenen, unter `Picked` dazu die nicht geladenen
/// mit ihrem gemerkten Stand (`pickedRowsOutsideWindow`). Buchungen, die nicht mehr zählen, werden mitgezählt, gehen aber in keine
/// Summe ein (dieselbe Regel wie `selectionTotals`).
type SelectionSummary = {
    Count: int
    Sum: decimal
    Outflows: decimal
    Inflows: decimal
    ToReview: int
    ByCategory: SelectionCategoryLine list
}

/// Name und Ton einer Zeile „Nach Kategorie“ für eine Buchung ohne Split: die Kategorie wie im Kopf des Details, ein
/// Übertrag als „Übertrag“, auf einem Konto außerhalb des Budgets „außerhalb des Budgets“, sonst „ohne Kategorie“.
let private summaryCategoryKey (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : string * MultiSelect.SummaryTone =
    let tone =
        if entryOutsideBudget isOnBudget entry then MultiSelect.SummaryMuted
        elif isWithoutCategory isOnBudget entry then MultiSelect.SummaryNeedsYou
        else MultiSelect.SummaryPlain
    categoryLabelQualified isOnBudget entry, tone

/// Die Zusammenfassung der Auswahl, rein: Summe, Ausgaben, Einnahmen, Anzahl zu prüfen und die Aufteilung nach
/// Kategorie. Eine Split-Buchung geht mit ihren Zeilen ein (eine Zeile ohne Ziel als „ohne Kategorie“), auf einem Konto
/// außerhalb des Budgets im Ganzen als „außerhalb des Budgets“ (ledger-hhgab). Sortiert von der größten Ausgabe zur
/// größten Einnahme; gleiche Beträge nach Name.
let selectionSummaryOf (isOnBudget: Guid -> bool) (entries: LedgerEntryView list) : SelectionSummary =
    let counted = entries |> List.filter (fun e -> e.Removal.IsNone)
    let amounts = counted |> List.map (fun e -> e.Amount.Amount)
    let parts =
        counted
        |> List.collect (fun entry ->
            if List.isEmpty entry.Splits || entryOutsideBudget isOnBudget entry then
                [ summaryCategoryKey isOnBudget entry, entry.Amount.Amount ]
            else
                entry.Splits
                |> List.map (fun split ->
                    match split.Target with
                    | Uncategorized -> ("ohne Kategorie", MultiSelect.SummaryNeedsYou), split.Amount.Amount
                    | _ -> (splitTargetLabel entry.SplitCategoryGroupNames split, MultiSelect.SummaryPlain), split.Amount.Amount))
    let byCategory =
        parts
        |> List.groupBy fst
        |> List.map (fun ((label, tone), items) ->
            { Label = label; Amount = items |> List.sumBy snd; Tone = tone })
        |> List.sortBy (fun line -> line.Amount, line.Label)
    { Count = List.length entries
      Sum = List.sum amounts
      Outflows = amounts |> List.filter (fun a -> a < 0m) |> List.sum
      Inflows = amounts |> List.filter (fun a -> a > 0m) |> List.sum
      ToReview = entries |> List.filter (fun e -> e.NeedsReview) |> List.length
      ByCategory = byCategory }

/// Die Zusammenfassung der laufenden Auswahl im Panel: die gewählten geladenen Buchungen und unter `Picked` die nicht
/// geladenen mit ihrem gemerkten Stand (ledger-fp4wn), damit Ausgaben, Einnahmen und Kategorien zur Summe passen.
let selectionSummaryFor (model: Model) : SelectionSummary =
    selectionSummaryOf (accountOnBudget model.Accounts) (selectedEntries model @ pickedRowsOutsideWindow model)

/// Kopf der Zusammenfassung: „n Buchungen ausgewählt“.
let selectionSummaryTitle (count: int) : string =
    $"{Money.formatCount count} Buchungen ausgewählt"

let selectionSummaryHint = "Umschalt-Klick wählt einen Bereich, Strg- oder Cmd-Klick einzelne"
let selectionAllReviewedLabel = "Alle geprüft"

/// Der Satz unter der Karte, wenn die Auswahl mehr Buchungen meint als geladen sind („alle“ über das
/// Kopfzeilen-Kästchen): Summe und Anzahl stimmen (`selectionTotals`), die Aufteilung kennt nur die geladenen.
let selectionPartialNote (selectedCount: int) (loadedCount: int) : string option =
    if loadedCount < selectedCount then
        Some $"Ausgaben, Einnahmen und Kategorien aus den {Money.formatCount loadedCount} geladenen Buchungen."
    else
        None

/// Die Zeile unter der Karte (ledger-fp4wn): unter `Picked` „und n weitere, gerade nicht in der Liste“ für gewählte
/// Buchungen, die das Nachladen aus dem geladenen Fenster geschoben hat (ihre Beträge und Kategorien rechnet die
/// Karte mit); sonst `selectionPartialNote`.
let selectionSummaryNote (selection: Selection) (selectedCount: int) (loadedCount: int) : string option =
    match selection with
    | Picked _ when loadedCount < selectedCount ->
        Some $"und {Money.formatCount (selectedCount - loadedCount)} weitere, gerade nicht in der Liste"
    | Picked _ -> None
    | _ -> selectionPartialNote selectedCount loadedCount

/// Steht „Frage zurücknehmen“ in der Zusammenfassung? Nur, wenn an einer gewählten Buchung eine Frage an jemand anderen
/// offen ist (die eigene schließt „Erledigt“). Unter
/// `Picked` zählt auch eine nicht geladene mit ihrem gemerkten Stand (`pickedRowsOutsideWindow`). Unter „alle“ kennt
/// die Liste nur die geladenen; dann reichen auch die Zähler vom Server.
let selectionOffersWithdraw (model: Model) : bool =
    let asked = selectedEntries model @ pickedRowsOutsideWindow model |> List.exists (fun e -> e.OpenQuestion |> Option.exists (asksMe model.Users >> not))
    match model.Selection with
    | AllExcept _ -> asked || model.QuestionCounts |> Map.exists (fun asked count -> count > 0 && model.Users.Me <> Some (UserId asked))
    | _ -> asked

/// Was das Panel am PC zeigt (ledger-cnaz3, ADR 0087 Punkte 16 und 17): „Neue Buchung“, ab zwei gewählten Buchungen
/// die Zusammenfassung, sonst das Detail der offenen Buchung oder den leeren Zustand. Rein.
type PanelContent =
    | PanelCapture
    | PanelSelectionSummary
    | PanelDetail
    | PanelEmpty

let panelContentFor (model: Model) : PanelContent =
    if model.Capture.IsSome then PanelCapture
    elif (selectionTotals model).Count >= 2 then PanelSelectionSummary
    elif (detailEntryOf model).IsSome then PanelDetail
    else PanelEmpty

// ============================================
// Übersicht im Panel (ledger-rd7gb, Skizze „Kassenbuch am PC, nichts gewählt“)
// ============================================

/// Der Satz unter dem Stand in der Übersicht.
let overviewNoSelectionText = "Keine Buchung gewählt"

/// Die Kacheln „Eingänge im …“ und „Ausgaben im …“: laden noch, geladen oder gescheitert.
type OverviewFlow =
    | FlowPending
    | FlowShown of LedgerMonthFlow
    | FlowFailed

/// Was die Übersicht im Panel zeigt, wenn keine Buchung gewählt ist (`PanelEmpty`). Rein aus dem Modell
/// (`panelOverview`); die View ruft nur die Bausteine `Detail.overview*` damit auf.
type PanelOverview = {
    /// Kontoname oder „Alle im Budget“.
    Account: string
    Balance: CardBalance
    /// Der laufende Monat ohne Jahr („Dezember“).
    MonthName: string
    Flow: OverviewFlow
    NeedsReview: Detail.OverviewCheck
    /// `None` auf einem Konto außerhalb des Budgets: dort gibt es keine Kategorien, die Zeile fehlt (ledger-nhaa2).
    WithoutCategory: Detail.OverviewCheck option
    /// Nur in „Alle im Budget“: je Konto, dessen Stand von der Bank abweicht, Id und Name.
    Deviating: (Guid * string) list
    /// Je Bank (Comdirect, ING) ihr Name und die Zeit des letzten erfolgreichen Abrufs.
    Fetches: (string * string) list
    /// Der Text des Knopfs zu den Gelöschten; `None`: kein Knopf.
    DeletedToggle: string option
    /// Bei einem Wertpapierkonto mit geladener Depot-Ansicht ihr Teil der Übersicht (ledger-qj7tk), sonst `None`.
    Depot: DepotOverview option
}

/// Der Teil der Übersicht eines Wertpapierkontos (ledger-qj7tk, Skizze „Direkt-Depot“): die Budget-Achse im Kopf, der
/// Tag der Bewertung, Einstand und Gewinn/Verlust als Kacheln, die offenen Punkte („nicht zugeordnet“ nur im Budget,
/// je neues Papier eine Zeile) und der Abruf des Depots.
and DepotOverview = {
    /// „im Budget“ oder „außerhalb des Budgets“.
    Scope: string
    /// „Stand der Bewertung vom 01.12.“, ohne Bewertung „Noch nicht bewertet“.
    ValuedNote: string
    Cost: Money option
    Gain: Money option
    /// Satz und Kauf-Kandidat des Befunds „Kauf oder Verkauf nicht zugeordnet“.
    Unassigned: (string * DepotPurchaseCandidateView option) option
    NewPositions: DepotPositionView list
    /// „ING, Depot ····4711“ und die Zeit des Abrufs, ohne Abruf `None`.
    Fetch: (string * string) option
}

/// Der Teil der Übersicht eines Wertpapierkontos aus seiner Depot-Ansicht. `accountName` nennt das Konto des
/// Kauf-Kandidaten im Satz. Rein.
let depotOverview (today: DateTime) (accountName: Guid -> string option) (view: DepotAccountView) : DepotOverview =
    { Scope = (if view.OnBudget then "im Budget" else "außerhalb des Budgets")
      ValuedNote =
        match view.ValuedOn with
        | Some day -> $"Stand der Bewertung vom {dayMonthText day}"
        | None -> "Noch nicht bewertet"
      Cost = view.TotalCost
      Gain = view.TotalGain
      Unassigned =
        Components.Ledger.State.budgetUnassignedTrade view
        |> Option.map (fun t -> unassignedTradeText accountName t, t.Candidate)
      NewPositions = view.Positions |> List.filter (fun p -> p.IsNew)
      Fetch =
        view.Fetch.FetchedAt
        |> Option.map (fun at -> $"{view.Fetch.Bank}, Depot ····{view.Fetch.DepotNumberEnd}", dayTimeText today at) }

/// Wohin die Zeile „Kauf oder Verkauf · nicht zugeordnet ›“ in der Übersicht führt: mit Kauf-Kandidat zu dessen
/// Buchung, ohne zum Hinweis im Tab „Positionen“. Rein.
let unassignedTradeTarget (candidate: DepotPurchaseCandidateView option) : Msg =
    match candidate with
    | Some c -> JumpToPurchaseCandidate c
    | None -> ShowPositions

/// Der Text des Knopfs zu den Gelöschten unten in der Übersicht: ausgeblendet „n gelöschte Buchungen zeigen“ (bei 1
/// „1 gelöschte Buchung zeigen“, bei 0 kein Knopf), eingeblendet „n gelöschte Buchungen ausblenden“ (bei 0
/// „Gelöschte ausblenden“). Rein.
let deletedToggleText (deletedCount: int) (includeDeleted: bool) : string option =
    let counted verb =
        if deletedCount = 1 then $"1 gelöschte Buchung {verb}"
        else $"{Money.formatCount deletedCount} gelöschte Buchungen {verb}"
    if includeDeleted then
        Some (if deletedCount <= 0 then "Gelöschte ausblenden" else counted "ausblenden")
    elif deletedCount > 0 then
        Some (counted "zeigen")
    else
        None

/// Der Stand einer Zeile in „Braucht dich“: solange die Liste nicht geladen ist ein Platzhalter, sonst offen mit Zahl
/// oder erledigt mit `doneText`. Rein.
let overviewCheck (entriesLoaded: bool) (count: int) (doneText: string) : Detail.OverviewCheck =
    if not entriesLoaded then Detail.CheckPending
    elif count > 0 then Detail.CheckOpen count
    else Detail.CheckDone doneText

/// Je Bank (in der Reihenfolge Comdirect, ING) die Zeit ihres jüngsten Laufs, in dem sie ohne Problem lief
/// (`BankRan` ohne Problem): `CompletedAt`, fehlt sie, `StartedAt`. Ein späterer Fehlschlag ändert die Zeit nicht,
/// `BankSkipped` zählt nicht; eine Bank ohne solchen Lauf fehlt. Rein.
let lastSuccessfulFetches (sessions: SyncSession list) : (ImportBank * DateTime) list =
    let succeeded (bank: ImportBank) (session: SyncSession) =
        session.Banks
        |> List.exists (fun fetch ->
            fetch.Bank = bank
            && (match fetch.Outcome with
                | BankRan (_, None) -> true
                | BankRan (_, Some _)
                | BankSkipped _ -> false))
    [ ImportBank.Comdirect; ImportBank.Ing ]
    |> List.choose (fun bank ->
        match sessions |> List.filter (succeeded bank) with
        | [] -> None
        | runs -> Some (bank, runs |> List.map (fun s -> s.CompletedAt |> Option.defaultValue s.StartedAt) |> List.max))

/// Die Zeilen im Abschnitt „Abruf“: je Bank Name und Zeit („heute 21:30“). Ohne geladene Läufe keine. Rein.
let fetchRows (today: DateTime) (history: RemoteData<SyncSession list>) : (string * string) list =
    match history with
    | Success sessions -> lastSuccessfulFetches sessions |> List.map (fun (bank, at) -> importBankName bank, dayTimeText today at)
    | NotAsked | Loading | Failure _ -> []

/// „Abgerufen <Zeit>“ unter „Kassenbuch“ am Handy: der jüngste Erfolg über alle Banken. Ohne Abruf `None`. Rein.
let handyFetchText (today: DateTime) (history: RemoteData<SyncSession list>) : string option =
    match history with
    | Success sessions ->
        match lastSuccessfulFetches sessions |> List.map snd with
        | [] -> None
        | times -> Some $"Abgerufen {dayTimeText today (List.max times)}"
    | NotAsked | Loading | Failure _ -> None

/// Die Übersicht im Panel aus dem Modell (ledger-rd7gb): Konto und Saldo wie im Kopf (`ledgerHeaderLine`), Summen des
/// Monats von `today`, „Braucht dich“ aus den Zählern der Liste und dem Bankvergleich, „Abruf“ aus den Abrufläufen,
/// der Knopf zu den Gelöschten. Rein.
let panelOverview
    (today: DateTime)
    (accounts: LedgerAccountView list)
    (balances: RemoteData<LedgerAccountBalanceView list>)
    (model: Model)
    : PanelOverview =
    let cards = buildAccountCards accounts balances
    let active =
        cards
        |> List.tryFind (fun c -> Some c.Filter = model.SelectedFilter)
        |> Option.orElse (List.tryHead cards)
    let entriesLoaded = RemoteData.isSuccess model.Entries
    let deviating = Components.Ledger.State.deviatingIds model
    let outsideBudget =
        accounts |> List.exists (fun a -> not a.OnBudget && model.SelectedFilter = Some (OneAccount a.Id))
    let accountName (id: Guid) = accounts |> List.tryFind (fun a -> a.Id = id) |> Option.map (fun a -> a.Name)
    { Account = active |> Option.map (fun c -> c.Label) |> Option.defaultValue allInBudgetLabel
      Balance = active |> Option.map (fun c -> c.Balance) |> Option.defaultValue BalancePending
      MonthName = Shared.Budgeting.monthNameLabel (Client.BerlinDate.monthKey today)
      Flow =
        match model.MonthFlow with
        | Success flow -> FlowShown flow
        | Failure _ -> FlowFailed
        | NotAsked | Loading -> FlowPending
      NeedsReview = overviewCheck entriesLoaded model.NeedsReviewCount "✓ alles geprüft"
      WithoutCategory =
        if outsideBudget then None else Some (overviewCheck entriesLoaded model.WithoutCategoryCount "✓ keine")
      Deviating =
        match model.SelectedFilter with
        | Some AllAccounts -> accounts |> List.filter (fun a -> deviating.Contains a.Id) |> List.map (fun a -> a.Id, a.Name)
        | Some (OneAccount _)
        | None -> []
      Fetches = fetchRows today model.SyncHistory
      DeletedToggle = deletedToggleText model.DeletedCount model.IncludeDeleted
      Depot = Components.Ledger.State.selectedDepotView model |> Option.map (depotOverview today accountName) }

/// Der Fehlertext an Stelle der Kacheln.
let monthFlowFailedText = "Monatssummen konnten nicht geladen werden"

/// Die Übersicht im Panel am PC (ledger-rd7gb): Kopf mit Stand, die Kacheln, „Braucht dich“, „Abruf“ und der Knopf zu
/// den Gelöschten, gebaut aus `Detail.overview*`.
let private overviewPanelView (dispatch: Msg -> unit) (overview: PanelOverview) : ReactElement =
    let balance =
        match overview.Balance with
        | BalanceShown money -> Some (Detail.overviewBalance money.Amount money.Currency)
        | BalancePending -> Some (Detail.overviewBalancePlaceholder ())
        | BalanceUnavailable -> None
    // Ein Wertpapierkonto (ledger-qj7tk): die Budget-Achse hinter dem Namen, der Tag der Bewertung statt des Satzes,
    // Einstand und Gewinn/Verlust als zweite Reihe Kacheln, die offenen Punkte des Depots und sein Abruf.
    let head, note =
        match overview.Depot with
        | Some depot -> $"{overview.Account} · {depot.Scope}", depot.ValuedNote
        | None -> overview.Account, overviewNoSelectionText
    let depotTiles (depot: DepotOverview) =
        [ Detail.overviewTile
              "overview-cost"
              "Einstand"
              (Detail.overviewTileText Tokens.Colors.textPrimary (depotMoneyText depot.Cost))
          Detail.overviewTile
              "overview-gain"
              "Gewinn/Verlust"
              (Detail.overviewTileText (gainColor depot.Gain) (gainText depot.Gain)) ]
    let extraTiles = overview.Depot |> Option.map depotTiles |> Option.defaultValue []
    Detail.overviewPanel [
        Detail.overviewHead head balance note
        match overview.Flow with
        | FlowFailed ->
            ErrorDisplay.cardCompactWith "Erneut versuchen" monthFlowFailedText (Some (fun () -> dispatch (LoadMonthFlow (Client.BerlinDate.today ()))))
            if not (List.isEmpty extraTiles) then Detail.overviewTiles extraTiles
        | FlowPending ->
            Detail.overviewTiles (
                [ Detail.overviewTile "overview-inflow" $"Eingänge im {overview.MonthName}" (Detail.overviewTilePlaceholder ())
                  Detail.overviewTile "overview-outflow" $"Ausgaben im {overview.MonthName}" (Detail.overviewTilePlaceholder ()) ]
                @ extraTiles
            )
        | FlowShown flow ->
            Detail.overviewTiles (
                [ Detail.overviewTile
                      "overview-inflow"
                      $"Eingänge im {overview.MonthName}"
                      (Detail.overviewTileAmount flow.Inflow.Amount flow.Inflow.Currency)
                  Detail.overviewTile
                      "overview-outflow"
                      $"Ausgaben im {overview.MonthName}"
                      (Detail.overviewTileAmount flow.Outflow.Amount flow.Outflow.Currency) ]
                @ extraTiles
            )
        Detail.overviewSection "overview-needs-you" "Braucht dich" [
            Detail.overviewCheckRow "overview-needs-review" "Zu prüfen" overview.NeedsReview (fun () -> dispatch ShowOnlyNeedsReview)
            match overview.WithoutCategory with
            | Some check ->
                Detail.overviewCheckRow "overview-without-category" "Ohne Kategorie" check (fun () -> dispatch ShowWithoutCategory)
            | None -> ()
            for id, name in overview.Deviating do
                Html.div [
                    prop.key (string id)
                    prop.children [ Detail.overviewAccountRow name (fun () -> dispatch (SelectFilter (OneAccount id))) ]
                ]
            match overview.Depot with
            | Some depot ->
                match depot.Unassigned with
                | Some (sentence, candidate) ->
                    Detail.overviewWordRow
                        "overview-unassigned-trade"
                        "Kauf oder Verkauf"
                        "nicht zugeordnet"
                        (Some sentence)
                        (fun () -> dispatch (unassignedTradeTarget candidate))
                | None -> ()
                for position in depot.NewPositions do
                    React.KeyedFragment (
                        position.Isin,
                        [ Detail.overviewWordRow "overview-new-position" position.Name "neu" None (fun () -> dispatch (PositionClicked position)) ]
                    )
                if depot.Unassigned.IsNone && List.isEmpty depot.NewPositions then
                    Detail.overviewCheckRow "overview-depot-done" "Käufe und Verkäufe" (Detail.CheckDone "✓ zugeordnet") ignore
            | None -> ()
        ]
        match overview.Depot |> Option.bind (fun d -> d.Fetch) with
        | Some (label, at) ->
            Detail.overviewSection "overview-fetch" "Abruf" [ Detail.overviewFetchRow label at ]
        | None ->
            if not (List.isEmpty overview.Fetches) then
                Detail.overviewSection "overview-fetch" "Abruf" [
                    for bank, at in overview.Fetches do
                        Html.div [ prop.key bank; prop.children [ Detail.overviewFetchRow bank at ] ]
                ]
        match overview.DeletedToggle with
        | Some text -> Button.quietMutedLink "overview-deleted-toggle" text (fun () -> dispatch ToggleIncludeDeleted)
        | None -> ()
    ]

/// Die Leiste am PC je Auswahl (ledger-cnaz3): ohne Auswahl die Tastenleiste, bei einer Buchung die Leiste mit allen
/// Aktionen, ab zwei nur Anzahl, Summe und „Auswahl aufheben“ (die Aktionen stehen im Panel). Rein.
type DesktopBar =
    | KeysBar
    | SingleSelectionBar
    | CompactSelectionBar
    | NoDesktopBar

let private desktopBarOfCount (count: int) (model: Model) : DesktopBar =
    match count with
    | 0 -> if keyboardHintVisible model then KeysBar else NoDesktopBar
    | 1 -> SingleSelectionBar
    | _ -> CompactSelectionBar

let desktopBarFor (model: Model) : DesktopBar = desktopBarOfCount (selectionTotals model).Count model

/// Die Aktionen der Auswahl zur Rückfrage (ledger-y54gr, ledger-p2hd0): „<Name> fragen“, ab drei Nutzern „Fragen“ mit
/// Auswahl, und „Frage zurücknehmen“. Am PC ohne Zahl im Text (Prototyp), am Handy mit der Zahl der Auswahl. `popover`: die
/// Auswahl steht über der Leiste am PC, sonst unter den Knöpfen. `totals` rechnet der Aufrufer einmal je Render
/// (`selectionTotals`).
let private askActions (dispatch: Msg -> unit) (model: Model) (totals: SelectionTotals) (withCount: bool) (popover: bool) : MultiSelect.AskAction * MultiSelect.AskAction =
    let run = selectionBarRun model.BatchRunning
    let label (text: string) = if withCount then withSelectionCount text totals.Count else text
    let choice = askChoiceOf model.Users
    let menu =
        askMenuView dispatch model (not popover) AskMenuInSelection (BatchAsk >> StartQuestionBatch)
        |> Option.map (fun view ->
            if popover then
                FilterPopover.viewAbove
                    { IsOpen = true; OnClose = (fun () -> dispatch CloseAskMenu); WidthClassName = FilterPopover.menuWidthClass }
                    [ view ]
            else view)
        |> Option.defaultValue Html.none
    { Label = label (askLabel choice)
      IsBusy = run.QuestionBusy
      IsLocked = run.Locked
      Reason = askBlockedReason model.Users
      OnClick =
        (fun () ->
            match choice with
            | AskOne user -> dispatch (StartQuestionBatch (BatchAsk user))
            | AskFromMenu _ -> dispatch (ToggleAskMenu AskMenuInSelection)
            | NobodyToAsk -> ())
      MenuOpen = askMenuOpenAt model AskMenuInSelection (TargetAsk choice)
      Menu = menu },
    { Label = label withdrawQuestionLabel
      IsBusy = false
      IsLocked = run.Locked
      Reason = None
      OnClick = (fun () -> dispatch (StartQuestionBatch BatchWithdraw))
      MenuOpen = None
      Menu = Html.none }

/// „Kategorie setzen“ der Auswahl mit seinem Picker: `popover` am PC (über der Leiste oder im Panel), sonst das
/// Sheet am Handy. `totals` wie bei `askActions`.
let private categoryAction (dispatch: Msg -> unit) (model: Model) (totals: SelectionTotals) (popover: CategoryPicker.CategoryPickerProps -> ReactElement option) : MultiSelect.CategoryAction =
    let run = selectionBarRun model.BatchRunning
    let pickerProps = batchPickerProps dispatch model
    { Label = selectionCategoryLabel
      IsBusy = run.CategoryBusy
      IsLocked = run.Locked
      Reason = selectionCategoryDisabledReason model
      OnClick = fun () -> dispatch ToggleBatchCategoryPicker
      Popover = popover pickerProps |> Option.defaultValue Html.none
      Sheet =
        (match popover pickerProps with
         | Some _ -> Html.none
         | None ->
            CategoryPicker.selectionSheet
                model.BatchCategoryPickerOpen
                (Some (selectionPickerSubtitle totals.Count totals.Amount))
                pickerProps) }

/// Die Zusammenfassung der Auswahl im Panel (ledger-cnaz3, §7.7): Anzahl, Summe, Ausgaben, Einnahmen, „Davon zu
/// prüfen“, die Aufteilung nach Kategorie und die Sammelaktionen („Alle geprüft“ primär). Unter `Picked` rechnet die
/// Karte nicht geladene gewählte Buchungen mit ihrem gemerkten Stand mit, sodass alle Zahlen zur Summe passen.
let private selectionSummaryPanel (dispatch: Msg -> unit) (model: Model) : ReactElement =
    let totals = selectionTotals model
    let summary = selectionSummaryFor model
    let currency = model.TotalAmount.Currency
    let money (amount: decimal) : Money = { Amount = amount; Currency = currency }
    let moneyText (amount: decimal) = Money.formatAmountText false true amount currency
    let run = selectionBarRun model.BatchRunning
    let ask, withdraw = askActions dispatch model totals false false
    Detail.panel
        "Auswahl"
        (MultiSelect.summaryPanel {
            Title = selectionSummaryTitle totals.Count
            Hint = selectionSummaryHint
            SumLabel = "Summe"
            Sum = totals.Amount
            Figures =
                [ "Ausgaben", moneyText summary.Outflows
                  "Einnahmen", moneyText summary.Inflows
                  "Davon zu prüfen", Money.formatCount summary.ToReview ]
            CategoryHeading = "Nach Kategorie"
            Categories =
                summary.ByCategory
                |> List.map (fun line -> { MultiSelect.SummaryLine.Label = line.Label; Amount = money line.Amount; Tone = line.Tone })
            Note = selectionSummaryNote model.Selection totals.Count (List.length (selectedEntries model))
            ReviewedLabel = selectionAllReviewedLabel
            ReviewedBusy = run.ReviewBusy
            Locked = run.Locked
            OnReviewed = fun () -> dispatch StartReviewMarkBatch
            Category =
                categoryAction dispatch model totals (fun props -> Some (CategoryPicker.selectionPopoverInPanel model.BatchCategoryPickerOpen props))
            Ask = ask
            Withdraw = (if selectionOffersWithdraw model then Some withdraw else None)
            ClearLabel = selectionClearLabel
            OnClear = fun () -> dispatch ClearSelection
        })

/// Die Auswahl-Leiste am unteren Rand (ledger-r1d2f), mit der einen primären Aktion
/// "Geprüft" (ledger-nhwrt). Am Handy erscheint sie im Auswahl-Modus und ersetzt die Tab-Bar
/// (zwei Reihen); am PC steht sie, solange die Auswahl nicht leer ist (`desktopBarFor`): bei einer
/// Buchung mit allen Aktionen, ab zwei nur mit Anzahl, Summe und „Auswahl aufheben“ (ledger-cnaz3).
/// Sie ist `fixed` und steht deshalb außerhalb der Seitenhülle mit der Eintrittsanimation
/// (`animate-page-enter` setzt einen Transform, in dem `fixed` an der Hülle statt am Fenster
/// haftet): der Haupt-`View.fs` rendert sie neben den Toasts.
let selectionBars (dispatch: Msg -> unit) (model: Model) : ReactElement =
    let totals = selectionTotals model
    let countText = selectionBarCountText totals.Count
    let run = selectionBarRun model.BatchRunning
    let locked = run.Locked
    // Popover am PC, Sheet am Handy: nie beide, denn das Sheet portalt in den Body (ADR 0043).
    let desktop = Viewport.isDesktopViewport ()
    let category =
        categoryAction dispatch model totals (fun props ->
            if desktop then Some (CategoryPicker.selectionPopover model.BatchCategoryPickerOpen props) else None)
    React.Fragment [
        if model.SelectionMode then
            let ask, withdraw = askActions dispatch model totals true false
            // Gemessen nach `--ledger-mobile-bar-height`: die Meldungsleiste steht direkt darüber
            // (`.feedback-dock-selection`, design-system-gkded).
            React.KeyedFragment (
                "selection-bar-mobile",
                [ MeasuredBar
                      "--ledger-mobile-bar-height"
                      (MultiSelect.barMobile
                          countText
                          totals.Amount
                          selectionAllLabel
                          (isAllSelected model.Selection)
                          (fun () -> dispatch ToggleSelectAll)
                          selectionReviewedLabel
                          run.ReviewBusy
                          locked
                          (fun () -> dispatch StartReviewMarkBatch)
                          category
                          ask
                          withdraw
                          selectionClearLabel
                          (fun () -> dispatch ClearSelection)) ]
            )
        match desktopBarOfCount totals.Count model with
        | SingleSelectionBar ->
            let ask, withdraw = askActions dispatch model totals false true
            React.KeyedFragment (
                "selection-bar",
                [ MeasuredBottomBar
                      (MultiSelect.barDesktop
                          Tokens.PanelWidths.fixedRight
                          countText
                          totals.Amount
                          selectionReviewedLabel
                          run.ReviewBusy
                          locked
                          (fun () -> dispatch StartReviewMarkBatch)
                          category
                          ask
                          withdraw
                          selectionClearLabel
                          selectionClearKeyHint
                          (fun () -> dispatch ClearSelection)) ]
            )
        | CompactSelectionBar ->
            React.KeyedFragment (
                "selection-bar-compact",
                [ MeasuredBottomBar (
                      MultiSelect.barDesktopCompact
                          Tokens.PanelWidths.fixedRight
                          countText
                          totals.Amount
                          selectionClearLabel
                          selectionClearKeyHint
                          (fun () -> dispatch ClearSelection)
                  ) ]
            )
        | KeysBar -> React.KeyedFragment ("keyboard-hint", [ MeasuredBottomBar (keyboardHint dispatch model.Users model.KeyHintsExpanded) ])
        | NoDesktopBar -> ()
    ]

/// Je ein Abstandshalter in Höhe der Leiste unter der Liste, damit die letzte Zeile
/// erreichbar bleibt: sie ist nie dauerhaft verdeckt.
let private selectionBarSpacers (model: Model) : ReactElement =
    React.Fragment [
        // Am Handy wächst die Leiste mit der offenen Auswahl „Fragen“ und mit Gründen: so hoch, wie `MeasuredBar` sie misst,
        // vor der ersten Messung 13 rem (ledger-p2hd0).
        if model.SelectionMode then
            Html.div [
                prop.className "md:hidden"
                prop.style [ style.custom ("height", "var(--ledger-mobile-bar-height, 13rem)") ]
                prop.ariaHidden true
            ]
        // Die Leiste bricht neben Seitenleiste und Panel mehrzeilig um: der Abstandshalter ist so hoch, wie
        // `MeasuredBottomBar` sie misst (`--ledger-bottom-bar-height`), vor der ersten Messung 7 rem (ledger-cnaz3).
        if hasSelection model || keyboardHintVisible model then
            Html.div [
                prop.className "hidden md:block"
                prop.style [ style.custom ("height", "var(--ledger-bottom-bar-height, 7rem)") ]
                prop.ariaHidden true
            ]
    ]

/// Steht "+ Buchung" am Handy in der Meldungsleiste (design-system-gkded)? Nicht bei offenem Formular und nicht im
/// Auswahl-Modus (dort steht die Auswahl-Leiste).
let captureFabVisible (model: Model) : bool =
    model.Capture.IsNone && not model.SelectionMode

/// Die Hinweisleiste über der Liste, wenn eine Kategorieänderung den Sortierschlüssel verschoben
/// hat (ADR 0055, Punkt 9). Sie steht nur bei `OrderStale`; "Neu laden" setzt die Liste ab
/// Seite 1 mit der aktiven Sortierung neu auf.
let private orderStaleBar (dispatch: Msg -> unit) (model: Model) : ReactElement =
    if not model.OrderStale then
        Html.none
    else
        Html.div [
            prop.custom ("data-testid", "order-stale-bar")
            prop.className $"overflow-hidden rounded-xl border {Tokens.Borders.subtle}"
            prop.children [
                Detail.notice
                    { Tone = Detail.NoticeYellow
                      Badge = "Liste nicht mehr aktuell"
                      Reason = orderStaleText
                      Action =
                        Some
                            { Label = orderStaleActionLabel
                              Busy = RemoteData.isLoading model.Entries
                              Disabled = false
                              OnClick = fun () -> dispatch LoadEntries } }
            ]
        ]

// ============================================
// Neue Buchung (ledger-at63w)
// ============================================

let captureTitle = "Neue Buchung"
let captureSubmitLabel = "Buchung anlegen"
let captureCancelLabel = "Abbrechen"
let captureOpenLabel = "Buchung"
let captureRecentLabel = "Zuletzt"
let captureAccountPickerTitle = "Konto wählen"

/// Das Konto des Formulars als Kassenbuch-Konto, wenn es bekannt ist.
let captureAccountOf (model: Model) (form: Capture.CaptureForm) : LedgerAccountView option =
    match model.Accounts, form.AccountId with
    | Success view, Some id -> view.Accounts |> List.tryFind (fun a -> a.Id = id)
    | _ -> None

/// Der Text im Feld "Kategorie": der Name der Kategorie oder "Übertrag → Konto", `None` ohne Ziel.
let captureTargetLabel (model: Model) (target: LedgerBookingTarget option) : string option =
    match target with
    | Some (BookOnCategory id) ->
        model.Categories
        |> RemoteData.toOption
        |> Option.bind (List.tryFind (fun c -> c.Id = id))
        |> Option.map (fun c -> c.Name)
        |> Option.orElse (Some "Kategorie")
    | Some (BookAsTransfer account) ->
        // Dieselbe Namensregel wie im Detail: auch ein Ziel außerhalb der Sicht „Übertragsziele“ trägt seinen Namen.
        let name = transferAccountName model account |> Option.defaultValue "Konto"
        Some $"Übertrag → {name}"
    | None -> None

/// Die Nachricht einer Wahl im Picker des Formulars: eine Kategorie, "Ohne Kategorie" oder ein
/// Konto (Übertrag). "Zu verteilen" bietet das Formular nicht an.
let capturePickerMsg (choice: CategoryPicker.PickerChoice) : Msg option =
    match choice with
    | CategoryPicker.ChoseAccount account -> Some (ChooseCaptureTarget (Some (BookAsTransfer account)))
    | CategoryPicker.ChoseCategory id -> Some (ChooseCaptureTarget (id |> Option.map BookOnCategory))
    | CategoryPicker.ChoseToBeBudgeted -> None

/// Der Picker des Formulars: die Ziel-Konten sind die Sicht „Übertragsziele“ ohne das gewählte Konto. Steht das
/// gewählte Konto außerhalb des Budgets, fehlt der Abschnitt „Übertrag auf Konto“ ganz, auch sein Ladehinweis: der
/// Server lehnt jeden Übertrag mit einem Konto außerhalb ab (`transferAccountNotBudgetText`, ledger-zhcmq).
let capturePickerProps (dispatch: Msg -> unit) (model: Model) (form: Capture.CaptureForm) : CategoryPicker.CategoryPickerProps =
    let offersTransfer = form.AccountId |> Option.forall (accountOnBudget model.Accounts)
    { basePickerProps dispatch model with
        Current = (match form.Target with Some (BookOnCategory id) -> Some id | _ -> None)
        Accounts =
            if offersTransfer then
                transferTargetsExcluding (form.AccountId |> Option.map LedgerAccountId) model |> List.map pickerAccountOfTarget
            else []
        CurrentAccount =
            match form.Target with
            | Some (BookAsTransfer a) when offersTransfer -> Some a
            | _ -> None
        AccountsLoad = if offersTransfer then transferTargetsLoadState model.TransferTargets else CategoryPicker.PickerReady
        OnSelect = fun choice -> capturePickerMsg choice |> Option.iter dispatch
        OnClose = fun () -> dispatch CloseCapturePicker }

/// Der Saldo eines Kontos für das Konto-Feld und die Konto-Auswahl.
let private captureBalanceOf (model: Model) (accountId: Guid) : Money option =
    match model.Balances with
    | Success balances -> balances |> List.tryFind (fun b -> b.AccountId = accountId) |> Option.map (fun b -> b.Balance)
    | _ -> None

/// Die Konto-Auswahl: jedes wählbare Konto mit Saldo, das gewählte markiert. Ohne Konten sagt sie, warum: lädt
/// (Spinner mit Text), Ladefehler oder kein wählbares Konto (ledger-vf6z5, `State.captureAccountChoice`).
let private captureAccountList (dispatch: Msg -> unit) (model: Model) (capture: Capture.CaptureState) : ReactElement =
    let choice = State.captureAccountChoice model capture
    let accounts =
        match choice with
        | Capture.BookableAccounts accounts -> accounts
        | _ -> []
    // Kurze Auswahl ohne Suche (§7.9, F7): Fokus auf dem gewählten Konto, ↑↓ und Enter.
    PickerParts.ShortChoice "capture-account-list" [
            match choice with
            | Capture.CaptureAccountsLoading ->
                yield Html.div [
                    prop.role "status"
                    prop.className $"flex items-center gap-2 px-3 py-2 {Tokens.FontSizes.sm} {Tokens.Colors.textMuted}"
                    prop.children [ Loading.spinner Loading.SM Loading.Default; Html.span [ prop.text Capture.accountsLoadingText ] ]
                ]
            | Capture.CaptureAccountsFailed ->
                yield Html.div [ prop.className "px-3 py-2"; prop.children [ ErrorDisplay.inline' Capture.accountsFailedText ] ]
            | Capture.NoBookableAccount ->
                yield Html.p [ prop.className $"px-3 py-2 {Tokens.FontSizes.sm} {Tokens.Colors.textMuted}"; prop.text Capture.noBookableAccountText ]
            | Capture.BookableAccounts _ -> ()
            for account in accounts ->
                let isActive = capture.Form.AccountId = Some account.Id
                let pick = fun () -> dispatch (ChooseCaptureAccount account.Id)
                React.KeyedFragment (
                    account.Id,
                    // Dieselbe Zeile wie im Sheet „Konto“ (ledger-zf6zg): Haken und Akzentrahmen am gewählten Konto,
                    // Saldo in Primärtext, negativ rot; ohne bekannten Saldo bleibt die Stelle leer.
                    [ Money.accountChoiceRow
                          "capture-account-choice"
                          account.Name
                          None
                          (match captureBalanceOf model account.Id with
                           | Some balance -> cardBalanceElement true (BalanceShown balance)
                           | None -> Html.none)
                          isActive
                          pick ]
                )
    ]

/// Wo das Formular steht: im Panel rechts (Kassenbuch am PC), im Dialog (Übersicht am PC, ledger-s1weh) oder im
/// Sheet. Im Panel und im Dialog öffnen Konto und Kategorie an Ort und Stelle, im Sheet ersetzen sie den Inhalt
/// (§7.15, ledger-ea70s).
type private CapturePlace =
    | CaptureInPanel
    | CaptureInDialog
    | CaptureInSheet

/// Die Felder des Formulars von oben nach unten wie im Prototyp: Ausgabe/Einnahme, Betrag,
/// Zuletzt, Konto, Kategorie oder Konto, Payee, Datum und Memo, dazu Fehler. `place`: im Panel
/// öffnen die Auswahlen im Panel, im Sheet ersetzen sie den Inhalt (`captureSheetView`).
let private captureFields (dispatch: Msg -> unit) (model: Model) (capture: Capture.CaptureState) (place: CapturePlace) : ReactElement list =
    let form = capture.Form
    let account = captureAccountOf model form
    let accountOpen = capture.Picker = Some Capture.CaptureAccountPicker
    let targetOpen = capture.Picker = Some Capture.CaptureTargetPicker
    let outsideBudget = Capture.accountOutsideBudget (accountOnBudget model.Accounts) form
    let amountInvalid = capture.AmountError.IsSome
    let label (text: string) =
        Html.span [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"; prop.text text ]
    [
        directionSegments "capture-direction" form.IsOutflow (fun isOutflow -> dispatch (SetCaptureDirection isOutflow))

        // Betrag ohne Vorzeichen: die Zifferntastatur zu `decimal` hat je nach App kein Minus, die
        // Richtung kommt aus Ausgabe oder Einnahme.
        Html.div [
            prop.custom ("data-testid", "capture-amount")
            prop.children [
                Input.text
                    { Input.textInputDefaults with
                        Value = form.AmountText
                        OnChange = fun text -> dispatch (SetCaptureAmount text)
                        Placeholder = "0,00 €"
                        Size = Input.Large
                        InputMode = Some "decimal"
                        AriaLabel = Some "Betrag"
                        // Am PC beim Öffnen gleich tippen (wie vorher Quick Add, ledger-ea70s); am Handy kein
                        // Autofokus, die Tastatur verdeckte sonst Zuletzt und Konto.
                        AutoFocus = Viewport.isFinePointer ()
                        DescribedBy = (if amountInvalid then Some Capture.amountErrorId else None)
                        AriaInvalid = amountInvalid
                        ClassName = Some (Input.amountFieldClass true amountInvalid) }
                // Der Fehler steht am Feld (Styleguide §5, ledger-vf6z5); `RevealCaptureAmountError` rollt ihn ins Bild.
                match capture.AmountError with
                | Some message ->
                    Html.div [
                        prop.id Capture.amountErrorId
                        prop.custom ("data-testid", Capture.amountErrorId)
                        prop.children [ ErrorDisplay.inline' message ]
                    ]
                | None -> ()
            ]
        ]

        let recent =
            match capture.Defaults with
            | Success defaults -> Capture.templatesFor capture.Form.AccountId defaults
            | _ -> []
        match recent with
        | _ :: _ ->
            Html.div [
                prop.className "flex flex-col gap-1.5"
                prop.custom ("data-testid", "capture-recent")
                prop.children [
                    label captureRecentLabel
                    Html.div [
                        prop.className "flex flex-wrap gap-2"
                        prop.children [
                            for template in recent ->
                                React.KeyedFragment (
                                    Capture.templateKey template,
                                    [ BottomSheet.chipButtonTouch
                                          (Capture.templateLabel template)
                                          (fun () -> dispatch (ApplyCaptureTemplate template)) ]
                                )
                        ]
                    ]
                ]
            ]
        | [] -> ()

        Html.div [
            prop.className "relative"
            prop.children [
                Input.pickerField
                    "capture-account"
                    "Konto"
                    (account |> Option.map (fun a -> a.Name))
                    "wählen"
                    (account
                     |> Option.bind (fun a -> captureBalanceOf model a.Id)
                     |> Option.map (fun b -> Money.accountBalance b.Amount b.Currency))
                    accountOpen
                    (fun () -> dispatch (if accountOpen then CloseCapturePicker else OpenCapturePicker Capture.CaptureAccountPicker))
                // `pickerField` ist ein Knopf, `aria-invalid` gilt dort nicht: die Meldung trägt `role="alert"`.
                match capture.AccountError with
                | Some message ->
                    Html.div [
                        prop.custom ("data-testid", "capture-account-error")
                        prop.children [ ErrorDisplay.inline' message ]
                    ]
                | None -> ()
                if place <> CaptureInSheet && accountOpen then
                    Html.div [
                        prop.className $"mt-1 rounded-lg border {Tokens.Borders.default'} {Tokens.Backgrounds.elevated} p-1"
                        prop.children [ captureAccountList dispatch model capture ]
                    ]
            ]
        ]

        Html.div [
            prop.className "relative"
            prop.children [
                // Außerhalb des Budgets gibt es kein Ziel (ledger-hhgab): der Text wie im Detail, kein Picker.
                if outsideBudget then
                    Input.staticField "capture-target" "Kategorie" outsideBudgetText
                else
                    Input.pickerField
                        "capture-target"
                        "Kategorie"
                        (captureTargetLabel model form.Target)
                        "wählen"
                        None
                        targetOpen
                        (fun () -> dispatch (if targetOpen then CloseCapturePicker else OpenCapturePicker Capture.CaptureTargetPicker))
                match place with
                | _ when outsideBudget -> ()
                | CaptureInPanel -> CategoryPicker.popoverInPanel targetOpen (capturePickerProps dispatch model form)
                // Im scrollenden Körper des Dialogs rückt das Popover beim Öffnen ins Bild (FilterPopover.viewRevealed).
                | CaptureInDialog -> CategoryPicker.popoverInPanelRevealed targetOpen (capturePickerProps dispatch model form)
                | CaptureInSheet -> ()
            ]
        ]

        Html.label [
            prop.className "flex flex-col gap-1.5"
            prop.children [
                label "Payee"
                Input.text
                    { Input.textInputDefaults with
                        Value = form.Payee
                        OnChange = fun text -> dispatch (SetCapturePayee text)
                        OnBlur = Some (fun _ -> dispatch CommitCapturePayee)
                        Placeholder = "optional"
                        ClassName = Some "w-full" }
            ]
        ]

        // Am Handy steht Memo unter dem Datum (ledger-yhemh, in ledger-ea70s): nebeneinander war das Memo zu schmal.
        // Ab md nebeneinander wie in der Skizze.
        Html.div [
            prop.className "grid grid-cols-1 gap-3 md:grid-cols-2"
            prop.children [
                Html.div [
                    prop.className "flex min-w-0 flex-col gap-1.5"
                    prop.custom ("data-testid", "capture-date")
                    prop.children [
                        // "Heute" und "Gestern" stehen in der Zeile der Bezeichnung: ein Tipp setzt das Datum.
                        Html.div [
                            prop.className "flex items-center justify-between gap-2"
                            prop.children [
                                label "Datum"
                                match capture.Defaults with
                                | Success defaults ->
                                    Html.div [
                                        prop.className "flex items-center gap-3"
                                        prop.children [
                                            Button.quietText "capture-date-today" "Heute" (fun () -> dispatch (SetCaptureDate (DateField.ValidDate defaults.Today)))
                                            Button.quietText
                                                "capture-date-yesterday"
                                                "Gestern"
                                                (fun () -> dispatch (SetCaptureDate (DateField.ValidDate (defaults.Today.AddDays -1.0))))
                                        ]
                                    ]
                                | _ -> ()
                            ]
                        ]
                        DateField.view
                            { Value = (match form.Date with DateField.ValidDate day -> Some day | _ -> None)
                              OnChange = fun entry -> dispatch (SetCaptureDate entry)
                              Invalid = Capture.dateInvalid form
                              Disabled = false
                              ReadOnly = false
                              Label = "Datum"
                              Id = Some Capture.dateFieldId
                              // Am Handy zeichnet die Auswahl von Konto oder Kategorie das Feld neu: die ungültige
                              // Eingabe steht danach wieder da.
                              Text = (match form.Date with DateField.InvalidDate text -> Some text | _ -> None)
                              Flagged = false
                              DescribedBy = None }
                    ]
                ]
                Html.label [
                    prop.className "flex min-w-0 flex-col gap-1.5"
                    prop.children [
                        // Ab md gleich hoch wie die Zeile "Datum" mit "Heute" und "Gestern", damit die Felder bündig stehen.
                        Html.div [ prop.className "flex items-center md:min-h-9"; prop.children [ label "Memo" ] ]
                        Input.text
                            { Input.textInputDefaults with
                                Value = form.Memo
                                OnChange = fun text -> dispatch (SetCaptureMemo text)
                                Placeholder = "optional"
                                ClassName = Some "w-full" }
                    ]
                ]
            ]
        ]

        // Der gescheiterte Aufruf steht über "Buchung anlegen": `validateLedgerBooking` liefert die Gründe ohne Feldbezug.
        // Im Sheet steht er im festen Fuß (`captureSheetFooter`), hier läge er unter dem Bildrand.
        match capture.SubmitFailure with
        | Some line when place <> CaptureInSheet ->
            Html.div [
                prop.custom ("data-testid", "capture-errors")
                prop.children [ ErrorDisplay.fieldProblem (failureAtField captureRefusedText line) ]
            ]
        | _ -> ()
    ]

/// Der Inhalt des Formulars je nach Ladezustand der Vorbelegung.
let private captureBody (dispatch: Msg -> unit) (model: Model) (capture: Capture.CaptureState) (place: CapturePlace) : ReactElement list =
    match capture.Defaults with
    | Success _ -> captureFields dispatch model capture place
    | Failure message ->
        [ ErrorDisplay.cardWithTitle "Vorbelegung konnte nicht geladen werden" message (Some (fun () -> dispatch RetryCaptureDefaults)) ]
    | NotAsked | Loading -> [ Loading.centered "Formular wird vorbereitet…" ]

let private captureSubmitButton (dispatch: Msg -> unit) (capture: Capture.CaptureState) (fullWidth: bool) : ReactElement =
    Button.view
        { Button.defaultProps with
            Text = captureSubmitLabel
            Variant = Button.Primary
            // Beschäftigt statt gesperrt, damit der Fokus am Knopf bleibt (Styleguide §5); ein zweiter
            // Tipp tut nichts (`SubmitCapture` prüft `Saving`).
            IsBusy = capture.Saving
            IsDisabled = not (RemoteData.isSuccess capture.Defaults)
            ClassName = (if fullWidth then Some "w-full" else None)
            OnClick = fun () -> dispatch SubmitCapture }

let private captureCancelButton (dispatch: Msg -> unit) (capture: Capture.CaptureState) (fullWidth: bool) : ReactElement =
    Button.view
        { Button.defaultProps with
            Text = captureCancelLabel
            Variant = Button.Outline
            IsDisabled = capture.Saving
            ClassName = (if fullWidth then Some "w-full" else None)
            OnClick = fun () -> dispatch CloseCapture }

/// Das Formular im Panel rechts (PC): Kopf mit Titel und Schließen, die Felder, unten haftend
/// "Abbrechen" und "Buchung anlegen".
let private capturePanelView (dispatch: Msg -> unit) (model: Model) (capture: Capture.CaptureState) : ReactElement =
    Detail.panel
        captureTitle
        [ Detail.formHead captureTitle "Formular schließen" capture.Saving (fun () -> dispatch CloseCapture)
          Detail.scrollBody [
              Html.div [
                  prop.custom ("data-testid", "capture-form")
                  prop.className "flex flex-col gap-3 px-4 py-3"
                  prop.children (captureBody dispatch model capture CaptureInPanel)
              ]
              // Wie im Prototyp direkt unter den Feldern, nicht am unteren Rand des Panels: das Panel reicht
              // ohne Scrollen der Seite unter den Fensterrand.
              Html.div [
                  prop.className $"grid grid-cols-2 gap-3 border-t {Tokens.Borders.default'} px-4 py-3"
                  prop.children [ captureCancelButton dispatch capture true; captureSubmitButton dispatch capture true ]
              ]
          ] ]

/// Die Unterzeile der Auswahlen aus dem Formular im Sheet (Skizze `capAcct`).
let captureChoiceSubtitle = "Für die neue Buchung"

/// Der Fuß des Sheets: scheitert „Buchung anlegen“, steht es über den Knöpfen (§7.13 Platz 2, wie `amountFooter`), abgelehnt
/// rot, abgebrochen gelb, sichtbar ohne Scrollen.
let private captureSheetFooter (dispatch: Msg -> unit) (capture: Capture.CaptureState) : ReactElement =
    Html.div [
        prop.className "flex w-full flex-col gap-2"
        prop.children [
            match capture.SubmitFailure with
            | None -> ()
            | Some line ->
                Html.div [
                    prop.custom ("data-testid", "capture-errors")
                    prop.children [ Feedback.sheetLine (failureSheetLine (captureRefusedTitle line) line) ]
                ]
            Html.div [
                prop.className "grid w-full grid-cols-2 gap-3"
                prop.children [ captureCancelButton dispatch capture true; captureSubmitButton dispatch capture true ]
            ]
        ]
    ]

/// Das Formular als Sheet (Handy, schmales Fenster). Die Auswahl von Konto und Kategorie ersetzt den Inhalt des
/// Sheets (§7.15, ledger-ea70s); Wahl oder Schließen führt zum Formular zurück, die Eingaben stehen im Modell und
/// bleiben.
let private captureSheetView (dispatch: Msg -> unit) (model: Model) (capture: Capture.CaptureState option) (open': bool) : ReactElement =
    let isOpen = open' && capture.IsSome
    let picker = capture |> Option.bind (fun c -> if isOpen then c.Picker else None)
    BottomSheet.view
        { IsOpen = isOpen
          OnClose = fun () -> dispatch (if picker.IsSome then CloseCapturePicker else CloseCapture)
          Title =
            (match picker, capture with
             | Some Capture.CaptureAccountPicker, _ -> captureAccountPickerTitle
             | Some Capture.CaptureTargetPicker, Some c -> CategoryPicker.sheetTitle (capturePickerProps dispatch model c.Form).Accounts
             | _ -> captureTitle)
          Subtitle = (if picker.IsSome then Some captureChoiceSubtitle else None)
          Footer =
            match picker, capture with
            | None, Some c -> Some [ captureSheetFooter dispatch c ]
            | _ -> None }
        [ match capture with
          | Some c when isOpen ->
              match c.Picker with
              | Some Capture.CaptureAccountPicker ->
                  // Nach der Wahl steht das Formular an derselben Stelle: ein später synthetischer Klick soll dort
                  // nichts treffen (ADR 0005, wie `CategoryPicker.sheetContent`).
                  let choosing msg =
                      match msg with
                      | ChooseCaptureAccount _ -> Viewport.swallowNextClick 350
                      | _ -> ()
                      dispatch msg
                  captureAccountList choosing model c
              | Some Capture.CaptureTargetPicker -> CategoryPicker.sheetContent (capturePickerProps dispatch model c.Form)
              | None ->
                  Html.div [
                      prop.custom ("data-testid", "capture-form")
                      prop.className "flex flex-col gap-4"
                      prop.children (captureBody dispatch model c CaptureInSheet)
                  ]
          | _ -> () ]

/// Die Frage vor dem Öffnen eines Details, solange in „Neue Buchung“ etwas angefangen ist (ledger-p2pgd). Auch unter
/// 1024 px ein Dialog, dort über dem Sheet: der Fall kommt nur über die Route vor.
let private captureQuestionView (dispatch: Msg -> unit) (model: Model) : ReactElement =
    Modal.confirmDangerWith
        { IsOpen = model.CaptureQuestion.IsSome
          Title = "Angefangene Buchung verwerfen?"
          Message = "Deine Eingaben in „Neue Buchung“ gehen verloren."
          CancelText = "Weiter eingeben"
          ConfirmText = "Verwerfen"
          OnConfirm = fun () -> dispatch DiscardCaptureInput
          OnCancel = fun () -> dispatch KeepCaptureInput
          TestId = Some "capture-question" }

/// Die Form des Formulars außerhalb des Kassenbuchs (ledger-s1weh): ab 1024 px (`panelViewport`, dieselbe Schwelle
/// wie das Panel im Kassenbuch, §7.6) ein Dialog in der Mitte, darunter das Sheet.
let captureShellFor (panelViewport: bool) : CaptureShell =
    if panelViewport then CaptureDialog else CaptureSheet

/// Esc am Dokument, solange der Dialog „Neue Buchung“ offen ist: auch wenn der Fokus noch auf „Buchung“ im Kopf
/// der Übersicht steht. Aus einem Feld verlässt Esc erst das Feld (`captureEscapeFor`). Ein Ereignis, das schon jemand behandelt hat (Popover der Kategorie), bleibt unberührt.
[<ReactComponent>]
let private CaptureDialogEscape (capture: Capture.CaptureState) (dispatch: Msg -> unit) =
    let latest = React.useRef (capture, dispatch)
    latest.current <- (capture, dispatch)
    React.useEffect (
        (fun () ->
            let onKey (event: Browser.Types.Event) =
                let e = event :?> Browser.Types.KeyboardEvent
                if e.key = "Escape" && not e.defaultPrevented then
                    let current, send = latest.current
                    e.preventDefault ()
                    let target = e.target :?> Browser.Types.HTMLElement
                    let fromField = not (isNull target) && isTypingTarget target.tagName target.isContentEditable
                    match captureEscapeFor fromField current with
                    | LeaveField -> target.blur ()
                    | CaptureStep step -> send step
            Browser.Dom.document.addEventListener ("keydown", onKey)
            FsReact.createDisposable (fun () -> Browser.Dom.document.removeEventListener ("keydown", onKey))),
        [||]
    )
    Html.none

/// Das Formular als Dialog in der Mitte (Übersicht ab 1024 px, ledger-s1weh). Felder, Kontoliste und Popover der
/// Kategorie wie im Panel des Kassenbuchs; Esc, Hintergrund und Schließen schließen wie „Abbrechen“.
let private captureDialogView (dispatch: Msg -> unit) (model: Model) (capture: Capture.CaptureState) : ReactElement =
    React.Fragment [
        CaptureDialogEscape capture dispatch
        Modal.view
            { Modal.defaultProps with
                IsOpen = true
                OnClose = fun () -> dispatch CloseCapture
                Size = Modal.Large
                Title = Some captureTitle }
            [ Modal.body [
                  Html.div [
                      prop.custom ("data-testid", "capture-form")
                      prop.className "flex flex-col gap-3"
                      prop.children (captureBody dispatch model capture CaptureInDialog)
                  ]
              ]
              Modal.footer [
                  Html.div [
                      prop.className "grid w-full grid-cols-2 gap-3"
                      prop.children [ captureCancelButton dispatch capture true; captureSubmitButton dispatch capture true ]
                  ]
              ] ]
    ]

/// Das Formular außerhalb des Kassenbuchs (Übersicht, ledger-s1weh): ab 1024 px als Dialog, darunter als Sheet.
/// Die Breite wird einmal je Render gelesen (wie `isInspectorPanelViewport` sonst, ADR 0043): beide Formen
/// portalen nach `document.body`, deshalb steht genau eine im DOM.
let captureSheet (dispatch: Msg -> unit) (model: Model) : ReactElement =
    match captureShellFor (Viewport.isInspectorPanelViewport ()), model.Capture with
    | CaptureDialog, Some capture -> captureDialogView dispatch model capture
    | CaptureDialog, None -> Html.none
    | CaptureSheet, _ -> captureSheetView dispatch model model.Capture true

// Wie `Viewport.observeHeight`, nur für die Breite: die Tabellenbreite entscheidet, welche
// Spalten sichtbar sind (`visibleColumns`, ledger-qh9qx).
[<Emit(
    "(function(el, cb) { var o = new ResizeObserver(function() { cb(el.getBoundingClientRect().width); }); o.observe(el); return function() { o.disconnect(); }; })($0, $1)"
)>]
let private observeWidth (element: Browser.Types.Element) (onResize: float -> unit) : (unit -> unit) =
    jsNative

/// Breite, die gilt, bevor der erste Messwert da ist (Tabellenbreite bei 1440px).
let private assumedTableWidth = 1090.0

/// Die Spalte mit Filterleiste, Summenzeile, Lösch-Umschalter und Liste (dritte
/// Iteration, ledger-j8xq4, Verifier-Fund): der sticky Tabellenkopf
/// (`.table-sticky-thead thead`, `styles.css`) braucht die tatsächlich gerenderte
/// Höhe der sticky Filterleiste darüber, nicht eine geschätzte Konstante, sonst
/// kollidieren beide, sobald die Leiste bei aktivem Filter zweizeilig umbricht
/// (`md:flex-wrap`, `ChipBar.bar`) oder auf einer schmaleren Breite anders hoch
/// ausfällt als angenommen. Ein `ResizeObserver` auf der Leiste selbst schreibt
/// ihre Höhe als CSS-Variable `--ledger-filter-bar-height` auf diese Spalte;
/// `styles.css` liest sie mit einem Fallback von `0px`, sodass jede sticky
/// Tabelle ohne eine solche Spalte darüber (der dokumentierte Vertrag von
/// `Table.fs`s `Sticky`-Feld) unverändert direkt unter der Navbar klebt.
///
/// Vierte Iteration, Verifier-Fund: die Kinder dieser Spalte sind eine
/// keylose Liste, an deren erster Stelle damals bedingt der Spiegel-Lauf-Hinweis
/// stand. Kam er, NACHDEM diese Komponente schon
/// gemountet war, verschob sich die Leiste von Kindposition 0 auf 1; React
/// vergibt den DOM-Knoten an Position 0 an den (typgleichen) Hinweis-`div`
/// weiter und legt für die Leiste an Position 1 einen neuen Knoten an. Ein
/// Objekt-Ref (`React.useRef`) bekäme diesen neuen Knoten zwar korrekt
/// zugewiesen, aber ein `useEffect` mit `[||]`-Abhängigkeiten, das den
/// `ResizeObserver` beim allerersten Mount an den DAMALIGEN Knoten bindet,
/// bemerkt den späteren Wechsel nie: er beobachtet danach den wiederverwendeten
/// Knoten weiter, der jetzt der Hinweis ist, nicht die Leiste. Der
/// Callback-Ref unten löst das, weil React ihn bei JEDEM Knotenwechsel neu
/// aufruft (mit dem neuen Knoten, oder mit `null` beim Unmount): er trennt
/// zuerst einen zuvor gemerkten Observer, dann beobachtet er den neuen
/// Knoten, falls einer da ist.
[<ReactComponent>]
let private FilterBarColumn
    (today: DateTime)
    (dispatch: Msg -> unit)
    (model: Model)
    (categories: YnabCategory list)
    (accounts: LedgerAccountView list)
    (balances: RemoteData<LedgerAccountBalanceView list>)
    (isAllAccounts: bool)
    (entryForm: EntryFormSlot)
    (sheetNotice: Feedback.Message option)
    (fetch: unit -> unit)
    =
    let barHeight, setBarHeight = React.useState 0.0
    // 0 = noch nicht gemessen, dann gilt `assumedTableWidth`.
    let measuredWidth, setMeasuredWidth = React.useState 0.0
    let tableWidth = if measuredWidth > 0.0 then measuredWidth else assumedTableWidth
    // Unter 1024 px gilt die Handy-Form (ledger-d9z3n): Kontowahl, Suche, Filter-Knopf, Handy-Liste, Detail als
    // Sheet. Zur Renderzeit gelesen; die Spalte zeichnet bei jeder Größenänderung neu (`observeWidth`).
    let handyForm = not (Viewport.isInspectorPanelViewport ())
    // Ab 1024 px steht rechts immer das Panel (ledger-cnaz3, §7.6): die Tabelle bekommt die Breite daneben, Memo erst
    // ab 1500 px Fensterbreite; reicht die Breite für keine Stufe, steht die Kompaktliste. Das Panel reserviert seinen
    // Platz als Innenabstand, die gemessene Außenbreite der Spalte bleibt gleich.
    let tableLayout =
        if handyForm then CompactList
        else visibleColumnsBesidePanel Browser.Dom.window.innerWidth tableWidth isAllAccounts
    let detailForm = if handyForm then DetailSheet else DetailPanel
    let panelShown = not handyForm
    React.useEffect (
        (fun () -> if model.DetailForm <> detailForm then dispatch (DetailFormChanged detailForm)),
        [| box detailForm; box model.DetailForm |]
    )
    // Bedienung der Liste: Layout aus der Breite, dazu Zeigerart und Fensterbreite (zur
    // Renderzeit gelesen, ein Gerätewechsel im Betrieb wird nicht nachgeführt). Der Hinweis
    // und sein Abstandshalter lesen nur das Modellfeld (ledger-m6zpd).
    let listInteraction =
        listInteractionFor tableLayout (Viewport.isFinePointer ()) (Viewport.isDesktopViewport ())
    React.useEffect (
        (fun () -> if model.ListInteraction <> listInteraction then dispatch (ListInteractionChanged listInteraction)),
        [| box listInteraction; box model.ListInteraction |]
    )
    let disconnectRef = React.useRef<(unit -> unit) option> None
    let widthDisconnectRef = React.useRef<(unit -> unit) option> None

    let columnCallbackRef =
        React.useCallback (
            (fun (element: Browser.Types.Element) ->
                match widthDisconnectRef.current with
                | Some disconnect ->
                    disconnect ()
                    widthDisconnectRef.current <- None
                | None -> ()

                if not (isNull (box element)) then
                    widthDisconnectRef.current <- Some (observeWidth element setMeasuredWidth)),
            [||]
        )

    let barCallbackRef =
        React.useCallback (
            (fun (element: Browser.Types.Element) ->
                match disconnectRef.current with
                | Some disconnect ->
                    disconnect ()
                    disconnectRef.current <- None
                | None -> ()

                if not (isNull (box element)) then
                    disconnectRef.current <- Some (Viewport.observeHeight element setBarHeight)),
            [||]
        )

    Html.div [
        prop.className "flex-1 min-w-0 relative"
        prop.ref columnCallbackRef
        prop.style [ style.custom ("--ledger-filter-bar-height", sprintf "%.0fpx" barHeight) ]
        prop.children [
            // Das Sheet portalt nach `document.body`; es steht hier, weil die Form hier bekannt ist.
            detailSheetView today dispatch model entryForm sheetNotice (model.DetailFor.IsSome && detailForm = DetailSheet)
            captureSheetView dispatch model model.Capture (detailForm = DetailSheet)
            if panelShown then
                match panelContentFor model, model.Capture, detailEntryOf model with
                | PanelCapture, Some capture, _ -> capturePanelView dispatch model capture
                | PanelSelectionSummary, _, _ -> selectionSummaryPanel dispatch model
                | PanelDetail, _, Some entry -> detailPanelOrEntryForm today dispatch model entryForm true entry
                | _ -> overviewPanelView dispatch (panelOverview today accounts balances model)
            Html.div [
                // Neben dem Panel macht die Spalte Platz; die Mindesthöhe hält das haftende
                // Panel auch bei kurzer Liste im Bild.
                prop.className (if panelShown then $"{Tokens.PanelWidths.columnInset} md:min-h-[calc(100vh-7rem)]" else "")
                prop.children [
            Primitives.Stack.md [
                // Eine Stelle für beide Formen, damit die keylosen Kinder ihre Plätze behalten.
                if handyForm then
                    handyControls dispatch today model accounts balances categories isAllAccounts
                else
                    filterChipBar dispatch model categories (sortChipVisible tableLayout) isAllAccounts (Some barCallbackRef)
                summaryOrSelectionRow accounts categories model
                orderStaleBar dispatch model
                entryList dispatch fetch accounts isAllAccounts handyForm tableLayout model
                selectionBarSpacers model
            ]
                ]
            ]
        ]
    ]

// ============================================
// Tab „Positionen“ (ledger-qj7tk, Skizze design/skizzen/ledger-qj7tk/)
// ============================================

/// Die Kurszeit einer Position; ist der Kurs älter als ein Handelstag (`priceStale`), mit „, alt“ in Gelb.
let private priceTimeElement (today: DateTime) (position: DepotPositionView) : ReactElement =
    match position.PriceTime with
    | Some time when priceStale today time ->
        Html.span [
            prop.custom ("data-testid", "depot-price-stale")
            prop.className Tokens.Colors.attention
            prop.title "Kurs älter als ein Handelstag"
            prop.text $"{depotTimeText time}, alt"
        ]
    | Some time -> Html.span [ prop.text (depotTimeText time) ]
    | None -> Html.none

/// Die Klassen einer Zelle der Positionen-Tabelle, links mit 20 px Einzug wie die ruhige Tabelle des Kassenbuchs.
let private positionCellLeft = "pl-[20px] pr-[var(--table-cell-px,0.75rem)] py-[var(--table-cell-py,0.5rem)]"
let private positionCellRight = "px-[var(--table-cell-px,0.75rem)] py-[var(--table-cell-py,0.5rem)] text-right"
let private monoLine = $"{Tokens.Fonts.mono} tabular-nums whitespace-nowrap"

/// Die Positionen als Tabelle ab 1280 px: „Position · WKN“, „Stück × Kurs · Zeit“, „Wert · Einstand“,
/// „Gewinn/Verlust“, je Zeile zwei Zeilen (`Table.calmRowTwoLine`), im Fuß die Summe.
let private positionsTable (today: DateTime) (dispatch: Msg -> unit) (selected: string option) (view: DepotAccountView) : ReactElement =
    let head (text: string) (first: bool) =
        Html.th [
            prop.className (
                $"{Tokens.ListRoles.columnHeader} bg-surface-elevated "
                + (if first then "pl-[20px] pr-[var(--table-cell-px,0.75rem)] text-left" else "px-[var(--table-cell-px,0.75rem)] text-right")
            )
            prop.text text
        ]
    Html.table [
        prop.custom ("data-testid", "depot-positions")
        prop.className "hidden xl:table w-full [&_tr:hover]:bg-white/5 table-sticky-thead table-fixed rounded-xl border border-border-subtle bg-surface-card"
        prop.children [
            Html.colgroup [
                Html.col []
                Html.col [ prop.style [ style.width 176 ] ]
                Html.col [ prop.style [ style.width 132 ] ]
                Html.col [ prop.style [ style.width 132 ] ]
            ]
            Html.thead [
                Html.tr [
                    head "Position · WKN" true
                    head "Stück × Kurs · Zeit" false
                    head "Wert · Einstand" false
                    head "Gewinn/Verlust" false
                ]
            ]
            Html.tbody [
                for position in view.Positions ->
                    let color = gainColor position.Gain
                    React.KeyedFragment (
                        position.Isin,
                        [ Table.calmRowTwoLine
                              position.IsNew
                              (selected = Some position.Isin)
                              (fun () -> dispatch (PositionClicked position))
                              [ prop.custom ("data-testid", "depot-position-row") ]
                              [ Html.td [
                                    prop.className positionCellLeft
                                    prop.children [
                                        Html.div [
                                            prop.className "flex min-w-0 items-center gap-2"
                                            prop.children [
                                                Html.span [
                                                    prop.className $"min-w-0 truncate {Tokens.FontSizes.sm} font-medium {Tokens.Colors.textPrimary}"
                                                    prop.title position.Name
                                                    prop.text position.Name
                                                ]
                                                if position.IsNew then Badge.warningSmallWithTestId "depot-position-new" "neu"
                                            ]
                                        ]
                                        Html.div [
                                            prop.className $"{Tokens.Fonts.mono} {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                                            prop.text (position.Wkn |> Option.defaultValue position.Isin)
                                        ]
                                    ]
                                ]
                                Html.td [
                                    prop.className positionCellRight
                                    prop.children [
                                        Html.div [
                                            prop.className $"{monoLine} {Tokens.FontSizes.sm} {Tokens.Colors.textPrimary}"
                                            prop.text (quantityTimesPriceText position)
                                        ]
                                        Html.div [
                                            prop.className $"{monoLine} {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                                            prop.children [ priceTimeElement today position ]
                                        ]
                                    ]
                                ]
                                Html.td [
                                    prop.className positionCellRight
                                    prop.children [
                                        Html.div [
                                            prop.className $"{monoLine} {Tokens.FontSizes.sm} font-medium {Tokens.Colors.textPrimary}"
                                            prop.text (depotMoneyText position.Value)
                                        ]
                                        Html.div [
                                            prop.className $"{monoLine} {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                                            prop.text (depotMoneyText position.Cost)
                                        ]
                                    ]
                                ]
                                Html.td [
                                    prop.className positionCellRight
                                    prop.children [
                                        Html.div [ prop.className $"{monoLine} {Tokens.FontSizes.sm} {color}"; prop.text (gainText position.Gain) ]
                                        Html.div [
                                            prop.className $"{monoLine} {Tokens.FontSizes.xs} {color}"
                                            prop.text (gainPercentText position.GainPercent)
                                        ]
                                    ]
                                ] ] ]
                    )
            ]
            Html.tfoot [
                Html.tr [
                    prop.custom ("data-testid", "depot-positions-total")
                    prop.className $"h-14 border-t {Tokens.Borders.default'}"
                    prop.children [
                        Html.td [
                            prop.className $"pl-[20px] pr-[var(--table-cell-px,0.75rem)] {Tokens.FontSizes.sm} font-semibold {Tokens.Colors.textPrimary}"
                            prop.children [
                                Html.text "Summe "
                                Html.span [
                                    prop.className $"{Tokens.FontSizes.xs} font-normal {Tokens.Colors.textMuted}"
                                    prop.text (positionCountText (List.length view.Positions))
                                ]
                            ]
                        ]
                        Html.td []
                        Html.td [
                            prop.className "px-[var(--table-cell-px,0.75rem)] text-right"
                            prop.children [
                                Html.div [
                                    prop.className $"{monoLine} {Tokens.FontSizes.sm} font-semibold {Tokens.Colors.textPrimary}"
                                    prop.text (depotMoneyText view.TotalValue)
                                ]
                                Html.div [
                                    prop.className $"{monoLine} {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                                    prop.text (depotMoneyText view.TotalCost)
                                ]
                            ]
                        ]
                        Html.td [
                            prop.className "px-[var(--table-cell-px,0.75rem)] text-right"
                            prop.children [
                                Html.div [
                                    prop.className $"{monoLine} {Tokens.FontSizes.sm} font-semibold {gainColor view.TotalGain}"
                                    prop.text (gainText view.TotalGain)
                                ]
                                Html.div [
                                    prop.className $"{monoLine} {Tokens.FontSizes.xs} {gainColor view.TotalGain}"
                                    prop.text (gainPercentText view.TotalGainPercent)
                                ]
                            ]
                        ]
                    ]
                ]
            ]
        ]
    ]

/// Die Positionen als Liste unter 1280 px (am Handy und am PC neben dem Panel): eine Karte, je Position die Zeile wie die
/// Handy-Zeile des Kassenbuchs mit drei Zeilen, im Fuß die Summe auf `bg-surface-elevated`. `marked`: die Position, die
/// ↑↓ am PC markiert hat (§7.8), gewählt wie in der Tabelle.
let private positionsList (today: DateTime) (dispatch: Msg -> unit) (marked: string option) (view: DepotAccountView) : ReactElement =
    let line1 = Tokens.ListRoles.mobileLine1
    Html.div [
        prop.custom ("data-testid", "depot-positions-list")
        prop.className $"xl:hidden rounded-xl border {Tokens.Borders.subtle} {Tokens.Backgrounds.dark} overflow-hidden"
        prop.children [
            for position in view.Positions do
                let color = gainColor position.Gain
                Html.button [
                    prop.key position.Isin
                    prop.type' "button"
                    prop.custom ("data-testid", "depot-position-row")
                    if marked = Some position.Isin then prop.custom ("aria-selected", "true")
                    prop.className (
                        entryRowClassName
                        + (if position.IsNew then " " + Tokens.ListRoles.statusEdge else "")
                        + (if marked = Some position.Isin then " bg-surface-hover" else "")
                    )
                    prop.onClick (fun _ -> dispatch (PositionClicked position))
                    prop.children [
                        Html.div [
                            prop.className line1
                            prop.children [
                                Html.span [
                                    prop.className "flex min-w-0 items-center gap-2"
                                    prop.children [
                                        Html.span [
                                            prop.className $"{Tokens.ListRoles.primary} truncate min-w-0"
                                            prop.title position.Name
                                            prop.text position.Name
                                        ]
                                        if position.IsNew then Badge.warningSmallWithTestId "depot-position-new" "neu"
                                    ]
                                ]
                                Html.span [
                                    prop.className $"shrink-0 {monoLine} {Tokens.ListRoles.primary}"
                                    prop.text (depotMoneyText position.Value)
                                ]
                            ]
                        ]
                        Html.div [
                            prop.className $"{line1} mt-0.5 {Tokens.FontSizes.xs}"
                            prop.children [
                                Html.span [
                                    prop.className $"min-w-0 truncate {Tokens.Colors.textSecondary}"
                                    prop.children [
                                        Html.span [ prop.className Tokens.Fonts.mono; prop.text (quantityText position.Quantity) ]
                                        match position.Price with
                                        | Some price ->
                                            Html.text " × "
                                            Html.span [ prop.className Tokens.Fonts.mono; prop.text (depotPriceText price) ]
                                        | None -> ()
                                        match position.PriceTime with
                                        | Some _ ->
                                            Html.text " · "
                                            priceTimeElement today position
                                        | None -> ()
                                    ]
                                ]
                                Html.span [ prop.className $"shrink-0 {monoLine} {color}"; prop.text (gainText position.Gain) ]
                            ]
                        ]
                        Html.div [
                            prop.className $"{line1} {Tokens.FontSizes.xs}"
                            prop.children [
                                Html.span [
                                    prop.className $"min-w-0 truncate {Tokens.Colors.textMuted}"
                                    prop.children [
                                        match position.Wkn with
                                        | Some wkn ->
                                            Html.text "WKN "
                                            Html.span [ prop.className Tokens.Fonts.mono; prop.text wkn ]
                                        | None ->
                                            Html.text "ISIN "
                                            Html.span [ prop.className Tokens.Fonts.mono; prop.text position.Isin ]
                                        Html.text " · Einstand "
                                        Html.span [ prop.className Tokens.Fonts.mono; prop.text (depotMoneyText position.Cost) ]
                                    ]
                                ]
                                Html.span [
                                    prop.className $"shrink-0 {monoLine} {color}"
                                    prop.text (gainPercentText position.GainPercent)
                                ]
                            ]
                        ]
                    ]
                ]
            Html.div [
                prop.custom ("data-testid", "depot-positions-total")
                prop.className $"{Tokens.ListRoles.mobileRowPadding} bg-surface-elevated"
                prop.children [
                    Html.div [
                        prop.className line1
                        prop.children [
                            Html.span [ prop.className $"{Tokens.ListRoles.primarySize} font-semibold {Tokens.Colors.textPrimary}"; prop.text "Summe" ]
                            Html.span [
                                prop.className $"{monoLine} {Tokens.ListRoles.primarySize} font-semibold {Tokens.Colors.textPrimary}"
                                prop.text (depotMoneyText view.TotalValue)
                            ]
                        ]
                    ]
                    Html.div [
                        prop.className $"{line1} mt-0.5 {Tokens.FontSizes.xs}"
                        prop.children [
                            Html.span [
                                prop.className Tokens.Colors.textMuted
                                prop.children [
                                    Html.text "Einstand "
                                    Html.span [ prop.className Tokens.Fonts.mono; prop.text (depotMoneyText view.TotalCost) ]
                                ]
                            ]
                            Html.span [
                                prop.className $"{monoLine} {gainColor view.TotalGain}"
                                prop.text $"{gainText view.TotalGain} · {gainPercentText view.TotalGainPercent}"
                            ]
                        ]
                    ]
                ]
            ]
        ]
    ]

/// „Budget-Geld“ oder „Vermögen, außerhalb des Budgets“: die Zeile „Konto“ im Detail einer Position. Rein.
let positionAccountScope (onBudget: bool) : string =
    if onBudget then "Budget-Geld" else "Vermögen, außerhalb des Budgets"

/// „<Betrag> je Stück“ unter dem Einstand, ohne Einstandskurs nichts. Rein.
let costPerUnitText (position: DepotPositionView) : string option =
    match position.CostPrice, position.Price with
    | Some cost, Some (DepotPriceInPercent _) -> Some (Money.formatAmountText false false cost.Amount "" + " %")
    | Some cost, _ -> Some $"{Money.formatAmountText false true cost.Amount cost.Currency} je Stück"
    | None, _ -> None

/// Die Feldzeilen im Detail einer Position, im Panel wie im Sheet, ohne Knöpfe (Entscheidung Roman 2026-12-20).
let private positionFields (today: DateTime) (accountName: string) (onBudget: bool) (position: DepotPositionView) : ReactElement list =
    let mono (extra: string) (text: string) =
        Html.span [ prop.className ($"{Tokens.Fonts.mono} tabular-nums {Tokens.FontSizes.sm} " + extra); prop.text text ]
    let small (mono': bool) (extra: string) (child: ReactElement) =
        Html.span [
            prop.className ((if mono' then $"{Tokens.Fonts.mono} tabular-nums " else "") + $"{Tokens.FontSizes.xs} " + extra)
            prop.children [ child ]
        ]
    let color = gainColor position.Gain
    [ Detail.fieldRow "position-field-quantity" "Stück" (mono Tokens.Colors.textPrimary (quantityText position.Quantity)) None
      Detail.fieldRowStacked
          "position-field-price"
          "Kurs"
          (mono Tokens.Colors.textPrimary (position.Price |> Option.map depotPriceText |> Option.defaultValue "–"))
          (small false Tokens.Colors.textMuted (priceTimeElement today position))
      Detail.fieldRow "position-field-value" "Wert" (mono $"font-semibold {Tokens.Colors.textPrimary}" (depotMoneyText position.Value)) None
      Detail.fieldRowStacked
          "position-field-cost"
          "Einstand"
          (mono Tokens.Colors.textPrimary (depotMoneyText position.Cost))
          (small true Tokens.Colors.textMuted (Html.text (costPerUnitText position |> Option.defaultValue "")))
      Detail.fieldRowStacked
          "position-field-gain"
          "Gewinn/Verlust"
          (mono color (gainText position.Gain))
          (small true color (Html.text (gainPercentText position.GainPercent)))
      Detail.fieldRowStacked
          "position-field-account"
          "Konto"
          (Html.span [ prop.className $"{Tokens.FontSizes.sm} {Tokens.Colors.textPrimary}"; prop.text accountName ])
          (small false Tokens.Colors.textMuted (Html.text (positionAccountScope onBudget))) ]

/// „WKN <wkn> · ISIN <isin>“ unter dem Namen einer Position. Rein.
let positionSubtitle (position: DepotPositionView) : string =
    match position.Wkn with
    | Some wkn -> $"WKN {wkn} · ISIN {position.Isin}"
    | None -> $"ISIN {position.Isin}"

/// Das Detail einer Position im Panel ab 1024 px: „‹ Übersicht“ und Schließen, der Name mit WKN und ISIN, die Felder.
let private positionPanel (today: DateTime) (dispatch: Msg -> unit) (accountName: string) (onBudget: bool) (position: DepotPositionView) : ReactElement =
    Detail.panel "Position" [
        Html.div [
            prop.custom ("data-testid", "ledger-panel-position")
            prop.className "flex min-h-0 flex-1 flex-col overflow-y-auto"
            prop.children [
                Detail.backRow "Übersicht" "Panel schließen" (fun () -> dispatch ClosePosition)
                Detail.titleHeadWith
                    position.Name
                    false
                    [ match position.Wkn with
                      | Some wkn ->
                          Html.text "WKN "
                          Html.span [ prop.className Tokens.Fonts.mono; prop.text wkn ]
                          Html.text " · "
                      | None -> ()
                      Html.text "ISIN "
                      Html.span [ prop.className Tokens.Fonts.mono; prop.text position.Isin ] ]
                    None
                yield! positionFields today accountName onBudget position
            ]
        ]
    ]

/// Das Detail einer Position am Handy als Sheet: Name und „WKN · ISIN“ im Kopf, dieselben Felder, ohne Knöpfe.
let private positionSheet (today: DateTime) (dispatch: Msg -> unit) (accountName: string) (onBudget: bool) (position: DepotPositionView option) : ReactElement =
    BottomSheet.viewBelowLg
        "position-sheet"
        { IsOpen = position.IsSome
          OnClose = (fun () -> dispatch ClosePosition)
          Title = position |> Option.map (fun p -> p.Name) |> Option.defaultValue ""
          Subtitle = position |> Option.map positionSubtitle
          Footer = None }
        (match position with
         | Some p -> positionFields today accountName onBudget p
         | None -> [])

/// Der Inhalt von „Neues Papier im Depot“, im Dialog wie im Sheet: Zeilen „WKN“, „Stück × Kurs, <Kurszeit>“, „Wert“,
/// der Abschnitt „Was passiert“ mit beiden Folgen und das Feld „Name des Kontos“, darunter eine Ablehnung.
let private classifyBody (dispatch: Msg -> unit) (accountName: string) (draft: ClassifyDraft) (position: DepotPositionView) : ReactElement list =
    let row (label: string) (mono': bool) (value: string) =
        Html.div [
            prop.className $"flex items-baseline justify-between gap-3 {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
            prop.children [
                Html.dt [ prop.className "min-w-0"; prop.text label ]
                Html.dd [
                    prop.className ($"{Tokens.Fonts.mono} " + (if mono' then "tabular-nums " else "") + $"whitespace-nowrap {Tokens.Colors.textPrimary}")
                    prop.text value
                ]
            ]
        ]
    let consequence (testId: string) (title: string) (text: string) (extra: string) (children: ReactElement list) =
        Html.div [
            prop.custom ("data-testid", testId)
            prop.className ("flex flex-col gap-0.5 py-2" + extra)
            prop.children [
                Html.span [ prop.className $"{Tokens.FontSizes.sm} {Tokens.Colors.textPrimary}"; prop.text title ]
                Html.span [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textSecondary}"; prop.text text ]
                yield! children
            ]
        ]
    let fieldId = "depot-new-account-name"
    [ Html.dl [
          prop.className "flex flex-col gap-[3px] pb-4"
          prop.children [
              row "WKN" false (position.Wkn |> Option.defaultValue position.Isin)
              row
                  (match position.PriceTime with
                   | Some time -> $"Stück × Kurs, {depotTimeText time}"
                   | None -> "Stück × Kurs")
                  true
                  (quantityTimesPriceText position)
              row "Wert" true (depotMoneyText position.Value)
          ]
      ]
      Html.div [ prop.className $"pb-2 {Tokens.ListRoles.groupHeader}"; prop.text "Was passiert" ]
      consequence
          "depot-assign-consequence-outside"
          "Vermögen"
          $"Bleibt im {accountName}, außerhalb des Budgets. Im Budget ändert sich nichts."
          $" border-b {Tokens.Borders.subtle}"
          []
      consequence
          "depot-assign-consequence-budget"
          "Neues Budget-Konto"
          "BB legt für das Papier ein eigenes Konto im Budget an, wie ein Tagesgeld, ohne Buchung. Den Kauf setzt du danach als Übertrag auf dieses Konto."
          ""
          [ Html.div [
                prop.className "pt-2"
                prop.children [
                    Input.groupForSmallLabel
                        fieldId
                        "Name des Kontos"
                        None
                        (Input.text
                            { Input.textInputDefaults with
                                Value = draft.AccountName
                                OnChange = (fun name -> dispatch (ClassifyAccountNameEdited name))
                                Id = Some fieldId
                                TestId = Some fieldId
                                EnterKeyHint = Some "done"
                                ClassName = Some "w-full" })
                ]
            ] ]
      match draft.Send with
      | ClassifyRejected reasons when not (List.isEmpty reasons) ->
          Html.div [
              prop.custom ("data-testid", "depot-classify-error")
              prop.role "alert"
              prop.className $"pt-2 {Tokens.FontSizes.xs} {Tokens.Colors.error}"
              prop.children [ for index, reason in List.indexed reasons -> Html.p [ prop.key index; prop.text (ErrorDisplay.sentenceStart reason) ] ]
          ]
      | ClassifyIdle
      | ClassifySending _
      | ClassifyRejected _ -> () ]

/// Lauf und Sperre eines Knopfs in „Neues Papier im Depot“ als (`IsBusy`, `IsDisabled`): während „Papier einordnen“
/// läuft, zeigt nur der gewählte Knopf den Lauf, der andere ist gesperrt. Sonst beide frei. Rein.
let classifyButtonState (send: ClassifySend) (choice: SecurityClassificationChoice) : bool * bool =
    match send with
    | ClassifySending (_, sent) ->
        let chosen =
            match sent, choice with
            | ClassifyAsWealth, ClassifyAsWealth
            | ClassifyIntoNewAccount _, ClassifyIntoNewAccount _ -> true
            | ClassifyAsWealth, ClassifyIntoNewAccount _
            | ClassifyIntoNewAccount _, ClassifyAsWealth -> false
        chosen, not chosen
    | ClassifyIdle
    | ClassifyRejected _ -> false, false

/// Die zwei gleich gewichteten Knöpfe von „Neues Papier im Depot“: „Vermögen“ und „Neues Budget-Konto“.
let private classifyButtons (dispatch: Msg -> unit) (draft: ClassifyDraft) : ReactElement list =
    let button (testId: string) (text: string) (choice: SecurityClassificationChoice) =
        let busy, disabled = classifyButtonState draft.Send choice
        Button.view {
            Button.defaultProps with
                Text = text
                Variant = Button.Outline
                TestId = Some testId
                IsBusy = busy
                IsDisabled = disabled
                OnClick = fun () -> dispatch (ClassifySecurity choice)
        }
    [ button "depot-assign-outside" "Vermögen" ClassifyAsWealth
      button "depot-assign-budget" "Neues Budget-Konto" (ClassifyIntoNewAccount draft.AccountName) ]

/// „Neues Papier im Depot“ (ledger-qj7tk): ab 1024 px als Dialog (`Modal.view`, `max-w-md`), darunter als Sheet. Titel
/// und Frage „Ist <Papier> Budget-Geld oder Vermögen?“. Die Ablehnung von „Papier einordnen“ steht im Inhalt, der Dialog
/// bleibt offen; nach Erfolg schließt er.
let private classifyDialog (dispatch: Msg -> unit) (accountName: string) (draft: ClassifyDraft option) (view: DepotAccountView) : ReactElement =
    let position = draft |> Option.bind (fun d -> view.Positions |> List.tryFind (fun p -> p.Isin = d.Isin))
    let question (p: DepotPositionView) = $"Ist {p.Name} Budget-Geld oder Vermögen?"
    // Die Breite wird einmal je Render gelesen (ADR 0043, wie `captureSheet`): Dialog und Sheet portalen nach
    // `document.body`, deshalb steht genau eine Hülle im DOM und das Feld „Name des Kontos“ nur einmal.
    if Viewport.isInspectorPanelViewport () then
        match draft, position with
        | Some d, Some p ->
            Modal.view
                { Modal.defaultProps with
                    IsOpen = true
                    OnClose = (fun () -> dispatch CloseClassify)
                    Size = Modal.Medium
                    Title = Some "Neues Papier im Depot"
                    Subtitle = Some (question p)
                    TestId = Some "depot-move-dialog" }
                [ Modal.body (classifyBody dispatch accountName d p)
                  Modal.footer (classifyButtons dispatch d) ]
        | _ -> Html.none
    else
        // Am Handy immer gerendert, damit das Sheet ein- und ausfährt (§7.10).
        BottomSheet.viewBelowLg
            "depot-move-sheet"
            { IsOpen = position.IsSome
              OnClose = (fun () -> dispatch CloseClassify)
              Title = "Neues Papier im Depot"
              Subtitle = position |> Option.map question
              Footer =
                match draft, position with
                | Some d, Some _ -> Some [ Html.div [ prop.className "flex w-full flex-col gap-2.5"; prop.children (classifyButtons dispatch d) ] ]
                | _ -> None }
            (match draft, position with
             | Some d, Some p -> classifyBody dispatch accountName d p
             | _ -> [])

/// Der Hinweis „Kauf oder Verkauf nicht zugeordnet“ über den Positionen, nur bei einem Konto im Budget. „Zur Buchung ›“
/// nur mit Kauf-Kandidat.
let private unassignedTradeHint (dispatch: Msg -> unit) (accounts: LedgerAccountView list) (view: DepotAccountView) : ReactElement =
    match Components.Ledger.State.budgetUnassignedTrade view with
    | Some trade ->
        let accountName (id: Guid) = accounts |> List.tryFind (fun a -> a.Id = id) |> Option.map (fun a -> a.Name)
        Card.unassignedTrade
            "depot-unassigned-trade"
            "Kauf oder Verkauf nicht zugeordnet"
            (unassignedTradeText accountName trade)
            (trade.Candidate
             |> Option.map (fun candidate ->
                 Button.quietAccentText "depot-unassigned-trade-jump" "Zur Buchung ›" (fun () -> dispatch (JumpToPurchaseCandidate candidate))))
    | None -> Html.none

/// Der Tab „Positionen“ eines Wertpapierkontos: links (am Handy oben) Feld „Konto“ und Lücke, der Hinweis, die
/// Positionen als Tabelle ab 1280 px oder als Liste; ab 1024 px rechts das Panel mit der Übersicht oder dem Detail der
/// gewählten Position, darunter das Detail als Sheet; dazu „Neues Papier im Depot“.
let private positionsColumn
    (today: DateTime)
    (dispatch: Msg -> unit)
    (model: Model)
    (accounts: LedgerAccountView list)
    (balances: RemoteData<LedgerAccountBalanceView list>)
    : ReactElement =
    let accountId = match model.SelectedFilter with Some (OneAccount id) -> Some id | _ -> None
    let accountName =
        accountId
        |> Option.bind (fun id -> accounts |> List.tryFind (fun a -> a.Id = id))
        |> Option.map (fun a -> a.Name)
        |> Option.defaultValue ""
    let depot = accountId |> Option.bind (fun id -> model.DepotViews.TryFind id)
    let selected =
        match depot, model.SelectedPosition with
        | Some (Success view), Some isin -> view.Positions |> List.tryFind (fun p -> p.Isin = isin && not p.IsNew)
        | _ -> None
    let onBudget = match depot with Some (Success view) -> view.OnBudget | _ -> false
    // Wie die Skizze stehen Panel (ab 1024 px) und Feld „Konto“ samt Lücke (darunter) in jeder Breite im DOM, die
    // Breakpoint-Klassen blenden sie aus.
    Html.div [
        prop.className "flex-1 min-w-0 relative"
        prop.children [
            Html.div [
                prop.className "hidden lg:block"
                prop.children [
                    match selected with
                    | Some position -> positionPanel today dispatch accountName onBudget position
                    | None -> overviewPanelView dispatch (panelOverview today accounts balances model)
                ]
            ]
            positionSheet today dispatch accountName onBudget selected
            match depot with
            | Some (Success view) -> classifyDialog dispatch accountName model.Classify view
            | _ -> ()
            Html.div [
                prop.className "lg:pr-[calc(var(--panel-w)+4px)] lg:min-h-[calc(100vh-7rem)]"
                prop.children [
                    Primitives.Stack.md [
                        Html.div [
                            prop.className "lg:hidden flex flex-col gap-4"
                            prop.children [
                                accountField dispatch model accounts balances
                                bankComparisonSlot today model UnderAccountField
                            ]
                        ]
                        match depot with
                        | Some (Success view) ->
                            unassignedTradeHint dispatch accounts view
                            if List.isEmpty view.Positions then
                                Card.emptyStateCompact "Keine Positionen" "Im letzten Depotbestand steht kein Papier für dieses Konto."
                            else
                                positionsTable today dispatch (Components.Ledger.State.positionCursor model) view
                                positionsList today dispatch model.FocusedPosition view
                        | Some (Failure message) ->
                            ErrorDisplay.cardWithTitle "Positionen konnten nicht geladen werden" message (Some (fun () -> dispatch LoadDepotViews))
                        | Some Loading
                        | Some NotAsked
                        | None -> Loading.centered "Positionen werden geladen…"
                    ]
                ]
            ]
        ]
    ]

/// Was der Kopf des Kassenbuchs außerhalb der Seite auslöst oder von dort weiß.
type LedgerHead = {
    /// „Regeln“ (categorization-eap1c): öffnet die Unterseite.
    ShowRules: unit -> unit
    /// „Abrufen“ im Kopf (ledger-d9z3n): derselbe Abruf wie auf der Übersicht.
    Fetch: unit -> unit
    /// Ist „Abrufen“ offen? Das Sheet liegt über der Seite, sein Zustand gehört nicht zum Kassenbuch.
    FetchOpen: bool
    /// Die Zahl „Zu prüfen“ im ganzen Kassenbuch, wie die Übersicht sie kennt (ledger-cnaz3, „n durchgehen“).
    OverviewReviewCount: int
    /// „n durchgehen“ im Kopf (ledger-cnaz3): öffnet das Durchgehen.
    StartReview: unit -> unit
}

/// Was im Kopf des Kassenbuchs steht, ohne Inhalt. Rein, damit die Zusicherungen unter .NET prüfbar sind.
type LedgerHeaderAction =
    /// „Regeln“ (categorization-eap1c) als Symbolknopf unter 1024 px, wie `FetchIcon` (ledger-s7chc).
    | RulesIcon
    /// „Regeln“ von 1024 bis 1279 px: Knopf wie `FetchButton`, nur mit Symbol.
    | RulesCompactButton
    /// „Regeln“ mit Symbol und Text ab 1280 px.
    | RulesButton
    /// „Abrufen“ als Symbolknopf unter 1024 px (ledger-d9z3n).
    | FetchIcon
    /// „Abrufen“ mit Symbol und Text ab 1024 px (ledger-cnaz3).
    | FetchButton
    /// „n durchgehen“ ab 1024 px und nur bei n > 0 (ledger-cnaz3).
    | ReviewButton of count: int
    /// „+ Buchung“, ab 1024 px (darunter der FAB).
    | CaptureBooking

/// Die Kopf-Aktionen in der Reihenfolge der Kopfzeile. „Regeln“ steht nur mit `offersRules`
/// (`Components.Ledger.State.offersRules`, nicht bei einem Wertpapierkonto), „n durchgehen“ nur bei n > 0.
let headerActionsFor (offersRules: bool) (reviewCount: int) : LedgerHeaderAction list =
    [ if offersRules then
          RulesIcon
          RulesCompactButton
          RulesButton
      FetchIcon
      FetchButton
      if reviewCount > 0 then ReviewButton reviewCount
      CaptureBooking ]

/// Der Text von „n durchgehen“.
let reviewButtonLabel (count: int) : string = $"{Money.formatCount count} durchgehen"

/// Die Zahl hinter „n durchgehen“: die zu prüfenden Buchungen im ganzen Kassenbuch. In „Alle im Budget“ mit geladener
/// Liste ist es die Zahl des Kassenbuchs selbst (sie folgt jedem Prüfen sofort), in einem Konto die der Übersicht.
/// Auf dem Tab „Positionen“ (`positionsShown`) 0: dort steht kein „n durchgehen“ (ledger-qj7tk).
let headerReviewCount (positionsShown: bool) (isAllAccounts: bool) (entriesLoaded: bool) (ledgerCount: int) (overviewCount: int) : int =
    if positionsShown then 0
    elif isAllAccounts && entriesLoaded then ledgerCount
    else overviewCount

/// Die Zeile unter dem Titel am PC (ledger-cnaz3, Prototyp Version 17 `ledgerDesk`): das Konto oder „Alle im Budget“,
/// sein Saldo (fehlt, solange die Stände laden oder nicht lesbar sind).
type LedgerHeaderLine = {
    Account: string
    Balance: Money option
}

let ledgerHeaderLine
    (accounts: LedgerAccountView list)
    (balances: RemoteData<LedgerAccountBalanceView list>)
    (selected: AccountFilter option)
    : LedgerHeaderLine =
    let cards = buildAccountCards accounts balances
    let active =
        cards
        |> List.tryFind (fun c -> Some c.Filter = selected)
        |> Option.orElse (List.tryHead cards)
    { Account = active |> Option.map (fun c -> c.Label) |> Option.defaultValue allInBudgetLabel
      Balance =
        active
        |> Option.bind (fun c -> match c.Balance with BalanceShown money -> Some money | _ -> None) }

/// Die Zeile als Element: am PC „Konto · Saldo“ mit dem Saldo in Mono, unter 1024 px `handy` („Abgerufen …“,
/// ledger-rd7gb; Konto und Saldo stehen dort im Auswahlfeld „Konto“).
let private ledgerHeaderLineView (line: LedgerHeaderLine) (extra: string option) (handy: string option) : ReactElement =
    Html.span [
        prop.custom ("data-testid", "ledger-header-line")
        prop.children [
            Html.span [
                prop.className "hidden lg:inline"
                prop.children [
                    Html.span [ prop.text line.Account ]
                    match line.Balance with
                    | Some money ->
                        Html.span [ prop.text " · " ]
                        Money.balanceInline "ledger-header-balance" false "" money.Amount money.Currency
                    | None -> ()
                    // Bei einem Wertpapierkonto „ · Bewertet am … · Abgerufen …“ (ledger-qj7tk, `depotHeaderExtra`).
                    match extra with
                    | Some text -> Html.span [ prop.text text ]
                    | None -> ()
                ]
            ]
            match handy with
            | Some text -> Html.span [ prop.custom ("data-testid", "ledger-header-handy"); prop.className "lg:hidden"; prop.text text ]
            | None -> ()
        ]
    ]

/// Springt ohne Animation (`scroll-behavior: smooth` der Seite gilt hier nicht): die Liste soll stehen wie vorher.
[<Emit("window.scrollTo({ top: $0, behavior: 'instant' })")>]
let private scrollWindowTo (y: float) : unit = jsNative

/// Setzt den gemerkten Scrollstand (`BookingsScroll` im Modell), sobald die Buchungen wieder stehen (nach dem Aufbau,
/// vor dem Zeichnen), und verbraucht ihn.
[<ReactComponent>]
let private BookingsScrollRestore (scroll: float option) (dispatch: Msg -> unit) =
    React.useLayoutEffectOnce (fun () ->
        match scroll with
        | Some y ->
            scrollWindowTo y
            dispatch BookingsScrollDropped
        | None -> ())
    Html.none

/// Die Tabs „Buchungen“ und „Positionen“ eines Wertpapierkontos (ledger-qj7tk). „Positionen“ ist kein eigener Ort: der
/// Tab steht auf der Route des Kassenbuchs, das Modell merkt ihn (`PositionsShown`).
let private tabsBar (model: Model) (dispatch: Msg -> unit) =
    let onPositions = Components.Ledger.State.positionsOpen model
    Html.div [
        prop.className "md:max-w-[320px] mb-3"
        prop.children [
            Tabs.bar "ledger-tabs" "Kassenbuch" [
                ({ Label = "Buchungen"
                   IsActive = not onPositions
                   OnClick = fun () -> dispatch ShowBookingsList } : Tabs.Tab)
                ({ Label = "Positionen"
                   IsActive = onPositions
                   OnClick =
                     fun () ->
                         if not onPositions then dispatch (BookingsScrollRemembered Browser.Dom.window.scrollY)
                         dispatch ShowPositions } : Tabs.Tab)
            ]
        ]
    ]

let view (model: Model) (dispatch: Msg -> unit) (head: LedgerHead) (entryForm: EntryFormSlot) (sheetNotice: Feedback.Message option) =
    // Der Berliner Kalendertag einmal je Rendern der Seite, für die Unterzeile des Details (`detailSubtitleFor`).
    let today = Client.BerlinDate.today ()
    let accounts = model.Accounts |> RemoteData.toOption |> Option.map (fun a -> a.Accounts) |> Option.defaultValue []
    let balances = model.Balances
    let isAllAccounts = model.SelectedFilter = Some AllAccounts
    let categories = model.Categories |> RemoteData.toOption |> Option.defaultValue []

    let showRules () =
        dispatch (BookingsScrollRemembered Browser.Dom.window.scrollY)
        head.ShowRules ()

    let rulesButton =
        { Button.defaultProps with
            Icon = Some (Icons.rules Icons.SM Icons.Default)
            Variant = Button.Secondary
            TestId = Some "ledger-rules-button"
            OnClick = showRules }

    // Was wo im Kopf steht, legt `headerActionsFor` fest.
    let headerActions =
        let reviewCount =
            headerReviewCount
                (Components.Ledger.State.positionsOpen model)
                (model.SelectedFilter = Some AllAccounts)
                (match model.Entries with Success _ -> true | _ -> false)
                model.NeedsReviewCount
                head.OverviewReviewCount
        headerActionsFor (Components.Ledger.State.offersRules model) reviewCount
        |> List.map (function
            // Symbolknöpfe wie auf der Übersicht (ledger-gy77x): ohne Rand, Symbol 22 px, der Name über `aria-label`.
            // Die Hülle blendet sie ab `lg` aus.
            | RulesIcon ->
                Html.div [
                    prop.className "lg:hidden"
                    prop.children [ PageHeader.iconButton "Regeln" Icons.rules showRules ]
                ]
            // Ohne Text, weil der Kopf neben einem langen Kontonamen hier am engsten ist. So hoch wie die Knöpfe daneben,
            // weil die Zeile der Aktionen ihre Kinder streckt.
            | RulesCompactButton ->
                Button.view {
                    rulesButton with
                        AriaLabel = Some "Regeln"
                        Title = Some "Regeln"
                        ClassName = Some "hidden lg:inline-flex xl:hidden"
                }
            | RulesButton ->
                Button.view {
                    rulesButton with
                        Text = "Regeln"
                        ClassName = Some "hidden xl:inline-flex"
                }
            | FetchIcon ->
                Html.div [
                    prop.className "lg:hidden"
                    prop.children [ PageHeader.iconButton "Abrufen" Icons.fetch head.Fetch ]
                ]
            | FetchButton ->
                Button.view {
                    Button.defaultProps with
                        Text = "Abrufen"
                        Icon = Some (Icons.fetch Icons.SM Icons.Default)
                        Variant = Button.Secondary
                        ClassName = Some "hidden lg:inline-flex"
                        OnClick = head.Fetch
                }
            | ReviewButton count ->
                Button.view {
                    Button.defaultProps with
                        Text = reviewButtonLabel count
                        Variant = Button.Secondary
                        ClassName = Some "hidden lg:inline-flex"
                        OnClick = head.StartReview
                }
            | CaptureBooking ->
                Button.view {
                    Button.defaultProps with
                        Text = captureOpenLabel
                        Icon = Some (Icons.plus Icons.SM Icons.Default)
                        Variant = Button.Primary
                        AriaLabel = Some captureTitle
                        ClassName = Some "hidden lg:inline-flex"
                        OnClick = (fun () -> dispatch OpenCapture)
                })

    // Ruhige Liste (ADR 0049 Punkt 9): schlanker Seitenkopf, Liste füllt die Breite.
    Html.div [
      prop.className "contents"
      prop.children [
       Primitives.Container.full [
        // Unter dem Titel am PC Konto und Saldo (ledger-cnaz3, Abweichung (a)).
        PageHeader.view
            { PageHeader.defaultProps with
                Title = "Kassenbuch"
                SubtitleView =
                    Some (
                        ledgerHeaderLineView
                            (ledgerHeaderLine accounts balances model.SelectedFilter)
                            (Components.Ledger.State.selectedDepotView model |> Option.bind (depotHeaderExtra today))
                            (handyFetchText today model.SyncHistory))
                Actions = headerActions
                TitleStyle = PageHeader.Calm }
        // Der Bankvergleich am PC unter der Kopfzeile (ledger-j7ke3, Skizze Board B); am Handy steht er
        // unter dem Feld „Konto“ (`handyControls`). Ohne Vergleich fehlt das Element ganz.
        bankComparisonSlot today model BesideHeader
        if Components.Ledger.State.selectedIsSecurities model then tabsBar model dispatch

        match model.Accounts with
        | Failure message ->
            ErrorDisplay.cardWithTitle "Konten konnten nicht geladen werden" message (Some (fun () -> dispatch LoadAccounts))
        | Loading -> Loading.centered "Kassenbuch wird geöffnet…"
        | NotAsked | Success _ ->
            // Unter 1024 px gibt es keine Konten-Spalte mehr (ledger-d9z3n): die Kontowahl steht als Feld
            // in der Spalte, ab 1024 px in der Seitenleiste. Der Hinweis zu gescheiterten Ständen steht oben.
            match balancesNoticeView dispatch balances model.BalancesRefreshError with
            | Some card when not (List.isEmpty accounts) -> Html.div [ prop.className "pb-3"; prop.children [ card ] ]
            | _ -> ()
            if Components.Ledger.State.positionsOpen model then
                // Der Tab „Positionen“ eines Wertpapierkontos (ledger-qj7tk).
                Html.div [
                    prop.className "flex flex-col"
                    prop.children [ positionsColumn today dispatch model accounts balances ]
                ]
            else
                Html.div [
                    prop.className "flex flex-col"
                    prop.children [ FilterBarColumn today dispatch model categories accounts balances isAllAccounts entryForm sheetNotice head.Fetch ]
                ]
                BookingsScrollRestore model.BookingsScroll dispatch

        captureQuestionView dispatch model

        if Components.Ledger.State.positionsOpen model then
            positionKeys model dispatch
        else
            KeyboardNavigation
                model.FocusedRow
                dispatch
                (entryForm (not (Viewport.isInspectorPanelViewport ())))
                (fun panelViewport -> Components.Ledger.State.sheetOwnsEscape panelViewport head.FetchOpen model)
       ]
      ]
    ]

// ============================================
// Durchgehen Karte für Karte (ledger-v6s7c, Prototyp Version 17 `review()`)
// ============================================

/// Der Wert im Feld „Kategorie“ der Karte.
type ReviewCategoryValue =
    | ReviewCategoryNamed of string
    /// Eine aufgeteilte Buchung: „Aufgeteilt“ ohne Pfeil, geändert wird im Detail.
    | ReviewSplit
    /// Konto außerhalb des Budgets: „außerhalb des Budgets“ in `text-muted`, ohne Klick und Pfeil (ledger-hhgab).
    | ReviewOutsideBudget
    /// Ohne Ziel: gedämpft-gelb „Kategorie wählen“.
    | ReviewMissing

/// Der Wert des Felds: die Kategorie, „→ <Konto>“ bei einem Übertrag, „Aufgeteilt“ bei einer Aufteilung.
let reviewCategoryValue (model: Model) (entry: LedgerEntryView) : ReviewCategoryValue =
    if entryOutsideBudget (accountOnBudget model.Accounts) entry then ReviewOutsideBudget
    elif not (List.isEmpty entry.Splits) then ReviewSplit
    elif entry.IsTransfer && entry.CategoryId.IsNone then
        let name = entry.TransferAccountId |> Option.bind (transferAccountName model) |> Option.defaultValue "Konto"
        ReviewCategoryNamed $"→ {name}"
    else
        match entry.CategoryName with
        | Some name -> ReviewCategoryNamed name
        | None -> ReviewMissing

/// „<Tag> · <Konto> · <Herkunft>“ oben auf der Karte; der Tag wie in der Kassenbuch-Liste.
let reviewMetaText (today: DateTime) (accountName: string) (entry: LedgerEntryView) : string =
    $"{formatEntryDate today entry.Date} · {accountName} · {entryOriginText entry.UserName entry.Origin}"

/// Die Vorschläge unter dem Feld: höchstens drei, ohne die aktuelle Kategorie, nur bekannte Kategorien. Auf einem Konto
/// außerhalb des Budgets keine (ledger-hhgab).
let reviewSuggestionChips (model: Model) (entry: LedgerEntryView) : YnabCategory list =
    let categories = model.Categories |> RemoteData.toOption |> Option.defaultValue []
    let current = entry.CategoryId |> Option.map YnabCategoryId
    match model.Review with
    | Some _ when entryOutsideBudget (accountOnBudget model.Accounts) entry -> []
    | Some review ->
        review.Suggestions
        |> List.filter (fun id -> Some id <> current)
        |> List.choose (fun id -> categories |> List.tryFind (fun c -> c.Id = id))
        |> List.truncate 3
    | None -> []

/// Die Zeile der schon vorhandenen Buchung auf der Duplikat-Karte als (Payee, „<Tag> · <Konto> · <Kategorie>“,
/// Betrag): die aufgelöste Kassenbuch-Buchung, ohne sie der Schnappschuss aus dem Ereignis (Konto dann das der
/// wartenden Buchung). `isOnBudget` wie in der Liste: außerhalb des Budgets steht statt der Kategorie „außerhalb des
/// Budgets“.
let reviewMatchRow
    (isOnBudget: Guid -> bool)
    (today: DateTime)
    (accountName: Guid -> string)
    (held: LedgerEntryView)
    (resolved: LedgerEntryView option)
    (duplicate: PossibleDuplicateView)
    : string * string * Money =
    match resolved with
    | Some e ->
        payeeLabel e, $"{formatEntryDate today e.Date} · {accountName e.AccountId} · {categoryLabel isOnBudget e}", e.Amount
    | None ->
        let payee = duplicate.MatchPayee |> Option.filter (fun p -> p.Trim() <> "") |> Option.defaultValue "ohne Payee"
        let category =
            if entryOutsideBudget isOnBudget held then outsideBudgetText
            else duplicate.MatchCategoryName |> Option.defaultValue "ohne Kategorie"
        payee, $"{formatEntryDate today duplicate.MatchDate} · {accountName held.AccountId} · {category}", duplicate.MatchAmount

/// Die Tastenleiste am PC zu „Fragen an dich“ (ledger-g6jy5): Enter erledigt, L fragt den zurück, der gefragt hat. Rein.
let questionKeysFor (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : (string * string) list =
    [ "Enter", "erledigt"
      "S", "später"
      if not (entryOutsideBudget isOnBudget entry) then
          "K", "Kategorie"
          "A", "aufteilen"
      match entry.OpenQuestion with
      | Some question -> "L", askBackLabel question
      | None -> ()
      "Z", "rückgängig"
      "Esc", "zurück" ]

/// Die Tastenleiste am PC zur Karte (Prototyp `renderDesk`). Auf einem Konto außerhalb des Budgets ohne K und A: beide
/// tun dort nichts (ledger-hhgab). Rein.
let reviewKeysFor (users: QuestionUsers) (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : (string * string) list =
    [ "Enter", "passt"
      "S", "später"
      if not (entryOutsideBudget isOnBudget entry) then
          "K", "Kategorie"
          "A", "aufteilen"
      "L", (match askChoiceOf users with AskOne user -> user.Name | _ -> "fragen")
      "Z", "rückgängig"
      "Esc", "zurück" ]

/// Steht „aus Bestellnummer“ unter dem Feld „Kategorie“ der Karte? Nicht auf einem Konto außerhalb des Budgets: der Satz
/// nennt die Herkunft einer Kategorie, die dort nicht steht (ledger-hhgab). Rein.
let reviewShowsOrderIdOrigin (isOnBudget: Guid -> bool) (entry: LedgerEntryView) : bool =
    entry.CategoryFromOrderId && not (entryOutsideBudget isOnBudget entry)

let reviewSwipeHintText = "Wischen: rechts „Passt“, links „Später“"
/// Der Wisch-Hinweis bei „Fragen an dich“ (Skizze ledger-g6jy5).
let questionSwipeHintText = "Wischen: rechts „Erledigt“, links „Später“"
/// Während eines Wischs nach rechts ohne Kategorie in der Zeile unter dem Knopf (ledger-s2cg3, statt eines Toasts).
let reviewNeedsTargetFootText = "Erst Kategorie wählen"

/// Eine Zeile aus `reviewLastLine` als Meldung des DS (`Feedback.line`, ledger-pz5wv), ohne Knopf.
let private reviewLineMessage (line: ReviewLastLine) : Feedback.Message =
    { Tone = noteTone line.Tone
      Action = line.Action
      Detail = Some line.Detail
      Act = None }

/// Die Zeile der letzten Aktion unter dem Hauptknopf: Text aus `reviewLastLine`, der Knopf schickt „Rückgängig“ bzw.
/// „Erneut“ der Zeile.
let reviewLastMessage (dispatch: Msg -> unit) (last: ReviewLast) : Feedback.Message =
    let line = reviewLastLine last
    { reviewLineMessage line with
        Act =
            line.Button
            |> Option.map (fun label ->
                { Label = label
                  OnClick =
                    fun () ->
                        match last.Act with
                        | Some (LastRetry _) -> dispatch ReviewRetryLast
                        | _ -> dispatch ReviewUndoLast }) }

/// Was unter dem Hauptknopf steht: während eines Wischs ohne Ziel „Erst Kategorie wählen“, sonst die letzte Aktion,
/// ohne sie `idle` (Wisch-Hinweis am Handy, leer am PC und unter der Duplikat-Karte).
let private reviewFoot (dispatch: Msg -> unit) (review: ReviewSession) (needsTarget: bool) (idle: ReviewCard.FootLine) : ReviewCard.FootLine =
    if needsTarget then ReviewCard.FootNeed reviewNeedsTargetFootText
    else
        match review.Last with
        | Some last -> ReviewCard.FootLast (reviewLastMessage dispatch last)
        | None -> idle

/// Der Weg, auf dem Knöpfe und Tasten die Karte am Handy hinausfliegen lassen (Skizze ledger-vf5h6 `leave`).
type ReviewLeaveSlot = IRefValue<(ReviewCard.SwipeLeave -> (unit -> unit) -> unit) option>

/// Wie eine Taste die Karte verlässt: S nach links mit eingerasteter Fläche, L nach links ohne Fläche, nur wenn gefragt
/// wird (nicht beim Zurücknehmen, nicht gesperrt, nicht beim Öffnen der Auswahl). S bleibt, solange die Karte festgehalten ist
/// (`reviewCardHeld`, ledger-cyd1t). Enter fliegt über `Confirming`, alles andere bleibt. Rein.
let reviewLeaveOf (model: Model) (action: ReviewKeyAction) : ReviewCard.SwipeLeave option =
    match action, reviewCardOf model with
    | KeySkip, Some card when reviewCardHeld model card.Id -> None
    | KeySkip, Some _ -> Some ReviewCard.LeaveSkip
    // Bei „Fragen an dich“ geht „<Fragender> fragen“ immer weiter, außer der Schritt ist gesperrt.
    | KeyAsk, Some card when isQuestionWalk model ->
        if reviewCardHeld model card.Id || questionBusy model card.Id || not (entryAsksMe model.Users card) then None
        else Some ReviewCard.LeaveQuiet
    | KeyAsk, Some card when reviewCardKindOf card = NormalCard && not (reviewAskHeld model card) ->
        let ask = questionActionFor model.Users card
        match ask.Target, ask.DisabledReason with
        | TargetAsk (AskOne _), None -> Some ReviewCard.LeaveQuiet
        | _ -> None
    | _ -> None

/// „Aufteilen“ auf der Karte, solange eine Eingabe offen ist: gesperrt mit ihrem Grund, `ReviewOpenSplit` täte nichts. Rein.
let reviewSplitLinkHeld (heldBy: string option) (link: ReviewSplitLink) : ReviewSplitLink =
    match link, heldBy with
    | SplitLinkFree, Some reason -> SplitLinkLocked reason
    | link, _ -> link

/// Führt `action` aus; steht die Bühne (Handy), fliegt die Karte vorher hinaus.
let private leaveThen (slot: ReviewLeaveSlot) (kind: ReviewCard.SwipeLeave option) (action: unit -> unit) =
    match kind, slot.current with
    | Some k, Some leave -> leave k action
    | _ -> action ()
/// Der Rest des Hinweises auf der Karte hinter dem Namen des Gefragten.
let reviewAskedHintText (name: string) = $"ist gefragt. Die Buchung bleibt offen, bis {name} oder du sie prüft."

/// Liegt etwas über der Karte, das Tasten selbst behandelt (Picker, Payee, Memo, Betrag, Split)? Dann
/// gelten die Tasten des Durchgehens nicht (§7.8 Punkt 6); nur Esc beim Split-Editor (`reviewKeyFor`).
let reviewOverlayOpen (model: Model) : bool =
    model.CategoryPickerFor.IsSome || model.PayeeEdit.IsSome || model.MemoEdit.IsSome
    || model.AmountEdit.IsSome || model.SplitEditor.IsSome

/// Was eine Taste im Durchgehen auslöst, aus dem Ereignis: nichts aus einem Eingabefeld, mit Strg, Meta
/// oder Alt, bei offener Auswahl über der Karte; Enter auf einem Knopf bleibt dessen eigene Aktivierung. Mit
/// offenem Detail gilt nur Esc (schließt das Detail). Rein.
let reviewKeyFor (model: Model) (tagName: string) (isContentEditable: bool) (modifier: bool) (key: string) : ReviewKeyAction option =
    // Der Split-Editor im Detail behandelt Esc nicht selbst: Esc schließt eine Stufe (`KeyLeave`), auch aus einem Feld
    // des Editors, wie im Kassenbuch (ledger-cyd1t). Seine Auswahl hält Esc selbst an.
    if key = "Escape" && not modifier && model.SplitEditor.IsSome then Some KeyLeave
    elif reviewOverlayOpen model || modifier || isTypingTarget tagName isContentEditable then None
    elif key = "Enter" && isActivatable tagName then None
    else
        let card =
            match reviewCardOf model with
            | Some entry when not (model.Review |> Option.exists (fun r -> r.DetailShown)) ->
                Some (reviewCardKindOf entry, reviewCanFinish model entry)
            | _ -> None
        match model.Review with
        | Some r when r.DetailShown -> if key = "Escape" then Some KeyLeave else None
        | Some r -> reviewKeyAction card (reviewUndoTarget r).IsSome key
        | None -> reviewKeyAction card false key

/// Die Tasten des Durchgehens mit Blick auf ein offenes Formular aus der Buchung (`reviewKeyFor`, `routePageKey`). Rein.
let reviewKeyRoute
    (model: Model)
    (entryFormOpen: bool)
    (tagName: string)
    (isContentEditable: bool)
    (modifier: bool)
    (key: string)
    : PageKeyTarget<ReviewKeyAction> option =
    routePageKey entryFormOpen modifier key (reviewKeyFor model tagName isContentEditable modifier key)

[<ReactComponent>]
let private ReviewKeyboard (model: Model) (dispatch: Msg -> unit) (entryForm: EntryForm option) (leave: ReviewLeaveSlot) =
    let modelRef = React.useRef model
    modelRef.current <- model
    let dispatchRef = React.useRef dispatch
    dispatchRef.current <- dispatch
    let entryFormRef = React.useRef entryForm
    entryFormRef.current <- entryForm
    React.useEffect (
        (fun () ->
            let handler (e: Browser.Types.Event) =
                let ke = e :?> Browser.Types.KeyboardEvent
                let target = ke.target :?> Browser.Types.HTMLElement
                let tagName = if isNull (box target) then "" else target.tagName
                let editable = not (isNull (box target)) && target.isContentEditable
                if not ke.defaultPrevented then
                    let form = entryFormRef.current
                    match reviewKeyRoute modelRef.current form.IsSome tagName editable (ke.ctrlKey || ke.metaKey || ke.altKey) ke.key with
                    | Some (PageAction action) ->
                        ke.preventDefault ()
                        leaveThen leave (reviewLeaveOf modelRef.current action) (fun () -> dispatchRef.current (ReviewKey action))
                    | Some EntryFormBack ->
                        ke.preventDefault ()
                        form |> Option.iter (fun f -> f.OnBack ())
                    | None -> ()
            Browser.Dom.document.addEventListener ("keydown", handler)
            { new IDisposable with
                member _.Dispose() = Browser.Dom.document.removeEventListener ("keydown", handler) }),
        [||]
    )
    Html.none

/// Der Name eines Kontos des Kassenbuchs.
let private reviewAccountName (model: Model) (accountId: Guid) : string =
    match model.Accounts with
    | Success view ->
        view.Accounts |> List.tryFind (fun a -> a.Id = accountId) |> Option.map (fun a -> a.Name) |> Option.defaultValue "Konto"
    | _ -> "Konto"

/// Die normale Karte mit den Knöpfen darunter. Am Handy steht sie auf der Bühne (`ReviewCard.SwipeStage`): sie füllt
/// den Platz bis zu den Knöpfen, wischt mit Fläche darunter, und unter „Passt, weiter“ steht die Zeile mit fester Höhe.
[<ReactComponent>]
let private ReviewNormalCard (dispatch: Msg -> unit) (model: Model) (review: ReviewSession) (entry: LedgerEntryView) (desk: bool) (leave: ReviewLeaveSlot) =
    let today = DateTime.Today
    // Ein Wisch nach rechts ohne Kategorie läuft: Satz in der Zeile, Feld in Gelb (Skizze `needHint`).
    let needsTarget, setNeedsTarget = React.useState false
    let pickerOpen = model.CategoryPickerFor = Some entry.Id && not review.DetailShown
    let pickerProps = detailPickerProps dispatch model entry
    let questions = review.Kind = QuestionWalk
    let ids = if questions then "questions" else "review"
    let hasTarget = reviewCanFinish model entry
    let ask = questionActionFor model.Users entry
    // Bei „Fragen an dich“ geht die Frage an den Fragenden zurück, ohne Auswahl; der Name steht an der Frage selbst. Ohne
    // Frage an dich steht die Karte da, solange „Rückgängig“ läuft (dann ist beides gesperrt) oder nachdem „Details“ sie
    // erledigt hat: dann geht der Hauptknopf nur weiter.
    let askText, askReason, noQuestion =
        match entry.OpenQuestion with
        | Some question when questions && asksMe model.Users question -> askBackLabel question, None, false
        | _ when questions -> ask.Label, questionGoneReason model.Users (questionBusy model entry.Id) entry, true
        | _ -> ask.Label, ask.DisabledReason, false
    let askLeave = reviewLeaveOf model KeyAsk
    // Eine offene Eingabe (am PC im Panel daneben) oder eine laufende Kategorie hält die Karte fest.
    let held = reviewCardHeld model entry.Id
    let askHeld = reviewAskHeld model entry
    // „Passt, weiter“ bzw. „Erledigt, weiter“ läuft.
    let finishing = review.Confirming = Some entry.Id
    // Am PC steht die Eingabe im Panel neben der Karte: die gedämpften Knöpfe nennen den Grund per `title`.
    let heldTitle = inputHeldTitle model
    // Die Bestätigung am Feld nach Kategorie oder Übertrag auf der Karte (ledger-mf2bg).
    let fieldNote = review.FieldNote |> Option.filter (fun n -> n.EntryId = entry.Id)
    let flashing = fieldNote |> Option.exists (fun n -> n.Flashing)
    // Mehrere Regeln passen (ADR 0128) oder eine gilt nur bei einem anderen Betrag.
    let rules = cardRulesFor model entry
    let keepingFocus (testId: string) (block: ReactElement) =
        React.KeyedFragment (testId, [ Feedback.KeepFocus $"[data-testid='{testId}']" (cardFieldOf ids entry.Id); block ])
    // Der Link „Aufteilen“ unter dem Feld (ledger-cyd1t); ein Tipp auf „Aufgeteilt“ tut dasselbe, wenn er frei ist.
    // Am PC steht die offene Eingabe im Panel daneben, dann ist er gesperrt und nennt den Grund; am Handy deckt ihn das Sheet.
    let cardLink = reviewSplitLink (accountOnBudget model.Accounts) entry
    let splitLink = reviewSplitLinkHeld (if desk then heldTitle else None) cardLink
    let openSplit () = dispatch ReviewOpenSplit
    let field =
        match reviewCategoryValue model entry with
        | ReviewOutsideBudget -> Input.staticField $"{ids}-category" "Kategorie" outsideBudgetText
        | ReviewSplit ->
            ReviewCard.field $"{ids}-category" "Kategorie" (Some "Aufgeteilt") "" false (if splitLink = SplitLinkFree then Some openSplit else None)
        | value ->
            let shown = match value with ReviewCategoryNamed n -> Some n | _ -> None
            let state =
                if needsTarget && not hasTarget then ReviewCard.FieldNeed
                elif flashing then ReviewCard.FieldFlash
                else ReviewCard.FieldRest
            ReviewCard.fieldIn state $"{ids}-category" "Kategorie" shown rules.MissingText pickerOpen (Some (fun () -> dispatch ReviewOpenCategory))
    // Am PC öffnet die Auswahl unter dem Feld. Die Karte „Fragen an dich“ füllt auch dort den Platz und scrollt selbst, das
    // Popover rückt sich darin ins Bild.
    let deskPicker = if questions then CategoryPicker.popoverRevealed else CategoryPicker.popoverWithWidth
    let content = [
            if questions then
                match entry.OpenQuestion with
                | Some question when asksMe model.Users question ->
                    ReviewCard.askedBy "questions-from" (questionText model.Users question) (dayTimeText today question.AskedAt)
                | _ -> ()
            ReviewCard.meta ids (reviewMetaText today (reviewAccountName model entry.AccountId) entry)
            ReviewCard.payeeHeld
                (payeeHeldTitle model entry)
                ids
                (payeeLabel entry)
                (payeeMissing entry)
                payeeEditLabel
                (payeeEditMsg model entry |> Option.map (fun msg -> fun () -> dispatch msg))
            ReviewCard.amount ids entry.Amount.Amount entry.Amount.Currency
            Html.div [
                prop.className "relative"
                prop.children [
                    field
                    if desk then deskPicker "w-full" pickerOpen pickerProps
                ]
            ]
            match splitLink with
            | SplitLinkFree -> ReviewCard.fieldLink $"{ids}-split" "Aufteilen" (ReviewCard.LinkFree openSplit)
            | SplitLinkLocked reason -> ReviewCard.fieldLink $"{ids}-split" "Aufteilen" (ReviewCard.LinkLocked reason)
            | SplitLinkHidden -> ()
            // Passen mehrere Regeln, wählt Roman hier (categorization-gkrpn); danach steht an derselben Stelle, wer gewinnt, statt der
            // Bestätigung am Feld.
            match rules.UnderField with
            | RuleQuestion conflicting ->
                let options : ReviewCard.ConflictOption list =
                    EntryRules.conflictOptions (model.Categories |> RemoteData.toOption |> Option.defaultValue []) conflicting
                    |> List.map (fun (category, rule, choice) ->
                        let (RuleId id) = choice.Winner.RuleId
                        let note = if conflicting.Standing = Some choice.Winner.RuleId then Some EntryRules.standingText else None
                        { Key = string id; Title = category; Detail = rule; Note = note; OnChoose = fun () -> dispatch (StartRuleChoice choice) })
                keepingFocus
                    "review-conflict"
                    (ReviewCard.conflict "review-conflict" (EntryRules.conflictQuestionText conflicting.Rules) options EntryRules.conflictOnlyHereText rules.Locked)
            | RuleChoiceNote line ->
                let act =
                    match line.Act with
                    | EntryRules.UndoChoice -> StartUndoRuleChoice entry.Id
                    | EntryRules.RetryPrecedence -> RetryRulePrecedence entry.Id
                keepingFocus
                    "review-conflict-done"
                    (Feedback.outcomeNote
                        (noteTone line.Tone)
                        "review-conflict-done"
                        "review-conflict-undo"
                        line.Text
                        { Label = line.Label; OnClick = fun () -> dispatch act }
                        line.Running)
            | CategoryNote note ->
                ReviewCard.fieldNote note.Text note.Available { Label = "Rückgängig"; OnClick = fun () -> dispatch ReviewUndoField }
            | NothingUnderField -> Html.none
            // ledger-xbgv2: der Abruf hat mit dieser Buchung die Gegenbuchung eines Übertrags ersetzt; nach der
            // Bestätigung am Feld, wie im Detail.
            match counterpartTakeoverHint entry with
            | Some text ->
                ReviewCard.stateNote
                    "review-takeover"
                    text
                    { Label = undoToastLabel; OnClick = fun () -> dispatch (StartRevokeCounterpartTakeover entry.Id) }
                    (counterpartTakeoverRunning model entry.Id)
            | None -> ()
            // Der neue Preis einer Regel (categorization-gkrpn). Mit offenen „Details“ steht er dort.
            match rules.NewPrice with
            | Some amount ->
                // Die 48 px hohen Knöpfe beider Zeilen stoßen sonst aneinander (§7.15: 8 px).
                Html.div [
                    prop.className (match rules.UnderField with CategoryNote _ -> "pt-2" | _ -> "")
                    prop.children [ ruleAmountBlock dispatch (ruleAmountOnCard ids entry.Id) amount ]
                ]
            | None -> Html.none
            if reviewShowsOrderIdOrigin (accountOnBudget model.Accounts) entry then ReviewCard.caption "review-order-id" "aus Bestellnummer"
            match reviewSuggestionChips model entry with
            | [] -> ()
            | chips ->
                Html.div [
                    prop.custom ("data-testid", $"{ids}-suggestions")
                    prop.className "flex flex-col gap-1.5"
                    prop.children [
                        ReviewCard.caption "review-suggested-label" "Vorgeschlagen"
                        Html.div [
                            prop.className "flex flex-wrap gap-1.5"
                            prop.children [
                                for c in chips ->
                                    Html.span [
                                        prop.key (string c.Id)
                                        prop.children [ BottomSheet.chipButtonTouch c.Name (fun () -> dispatch (ReviewPickSuggestion c.Id)) ]
                                    ]
                            ]
                        ]
                    ]
                ]
            for (title, detail, url) in reviewLinks entry do ReviewCard.linkRow title detail url
            match memoTextOf entry with
            // Bei „Fragen an dich“ ist das Memo ein Feld der Karte (Skizze ledger-g6jy5); gesperrt ohne Pfeil.
            | memo when questions ->
                ReviewCard.optionalField
                    heldTitle
                    "questions-memo"
                    "Memo"
                    memo
                    "Notiz hinzufügen"
                    (memoEditFor model entry).IsSome
                    (if (memoActionFor entry).DisabledReason.IsSome then None
                     else Some (fun () -> memoActionMsg model entry |> Option.iter dispatch))
            // Beim Prüfen nur lesen (ledger-wg42w, C3): bearbeitet wird es in „Details“; ohne Memo kein Block.
            | Some memo -> ReviewCard.memoBlock "review-memo" memo
            | None -> ()
            match entry.OpenQuestion with
            // Wer gefragt hat, steht bei „Fragen an dich“ oben, „Erledigt“ ist der Hauptknopf.
            | _ when questions -> ()
            // An dich: „Lena fragt dich“ mit dem Link „Erledigt“ im selben Kasten wie eine Frage an andere (ledger-xh9mz); die
            // Karte bleibt, der Prüfvermerk auch (ledger-p2hd0).
            | Some question when asksMe model.Users question ->
                ReviewCard.questionNote
                    "review-question-note"
                    question.AskedByUserName
                    asksYouText
                    (Some { Label = resolveQuestionLabel; OnClick = fun () -> dispatch (ReviewQuestion (ResolveQuestion question.QuestionId)) })
                    (questionBusy model entry.Id)
            | Some question ->
                ReviewCard.questionNote "review-question-note" question.AskedUserName (reviewAskedHintText question.AskedUserName) None false
            | None -> ()
            // „Regel anlegen“ wie im Detail (ledger-hg5m5), ohne Payee keiner; neben „Details“, damit „Passt, weiter“
            // am Handy im Bild bleibt.
            if (Components.Ledger.State.ruleSeedIn model entry).IsSome then
                ReviewCard.linksWithDetails
                    ids
                    $"{ids}-rule"
                    ruleFromEntryLabel
                    (fun () -> dispatch (RuleFromEntryRequested entry.Id))
                    (fun () -> dispatch ReviewShowDetails)
            else
                ReviewCard.detailsLink ids (fun () -> dispatch ReviewShowDetails)
        ]
    let cardProps = [ prop.custom ("data-testid", $"{ids}-card"); prop.custom ("data-entry", string entry.Id) ]
    React.Fragment [
        // Die Karte „Fragen an dich“ füllt auch am PC den Platz (Skizze ledger-g6jy5), gewischt wird nur am Handy.
        if desk && questions then
            Html.div [
                // An dieser Hülle misst die Auswahl der Kategorie ihre Höhe (`CategoryPicker.popoverRevealed`).
                prop.className "relative flex min-h-0 flex-1 flex-col [container-type:size]"
                prop.children [ ReviewCard.cardFill false cardProps content ]
            ]
        elif desk then ReviewCard.card false cardProps content
        else
            ReviewCard.SwipeStage
                { Enabled = true
                  ConfirmWord = (if questions then resolveQuestionLabel else "Passt")
                  CardKey = string entry.Id
                  Holding = review.Confirming = Some entry.Id
                  OffsetOf = reviewSwipeOffset hasTarget
                  SurfaceOf = reviewStageSurface model entry
                  OnRelease = fun dx dy -> dispatch (ReviewSwiped (dx, dy))
                  OnSurface = fun surface -> setNeedsTarget (surface = ReviewCard.SurfaceNoTarget)
                  Leave = leave
                  ReturnFrom =
                    review.ReturnFrom
                    |> Option.map (function ReturnFromLeft -> ReviewCard.ReturnLeft | ReturnFromRight -> ReviewCard.ReturnRight)
                  Card = ReviewCard.cardFill false cardProps content }
        Html.div [
            prop.className "grid grid-cols-2 gap-2"
            prop.children [
                Button.view
                    { Button.defaultProps with
                        // Text und Flagge wie im Detail (`detailActionRow`), aus `questionActionFor` (ledger-gy77x).
                        Text = askText
                        Variant = Button.Secondary
                        Size = Button.Choice
                        // „zurücknehmen“ ist bei 320 px breiter als die halbe Karte: es trennt statt über den Rand zu
                        // laufen.
                        ClassName = Some (if questions then "min-h-[52px]" else "min-h-[52px] hyphens-auto")
                        TestId = (if questions then Some "questions-ask-back" else None)
                        FullWidth = true
                        Icon = Some (Icons.flag Icons.SM Icons.Question)
                        MenuOpen = (if questions then None else askMenuOpenAt model AskMenuOnCard ask.Target)
                        IsDisabled = askReason.IsSome || noQuestion || askHeld || (questions && finishing)
                        Title = askReason |> Option.orElse (if askHeld then heldTitle else None)
                        IsBusy = questionBusy model entry.Id && not finishing
                        // „<Name> fragen“ fliegt nach links ohne Fläche, „Fragen“ (Auswahl) und „Frage zurücknehmen“ lassen die
                        // Karte stehen.
                        OnClick = fun () -> leaveThen leave askLeave (fun () -> dispatch ReviewAsk) }
                Button.view
                    { Button.defaultProps with
                        Text = "Später"
                        Variant = Button.Secondary
                        Size = Button.Choice
                        ClassName = Some "min-h-[52px]"
                        FullWidth = true
                        TestId = (if questions then Some "questions-later" else None)
                        IsDisabled = held
                        Title = heldTitle
                        OnClick = fun () -> leaveThen leave (reviewLeaveOf model KeySkip) (fun () -> dispatch ReviewSkip) }
            ]
        ]
        // Die Auswahl „Fragen“ ab drei Nutzern, unter den Knöpfen wie im Detail (ledger-p2hd0). „Fragen an dich“ öffnet sie nie.
        askMenuView dispatch model true AskMenuOnCard (AskUser >> ReviewQuestion) |> Option.defaultValue Html.none
        // Der Grund der Sperre steht als Text da, nicht nur im `title` (ledger-dn4vy, wie im Detail).
        match askReason with
        | Some reason -> ReviewCard.meta ids reason
        | None ->
            // Der Grund der offenen Eingabe ebenso, außer er steht schon am Link „Aufteilen“ oder am Handy das Sheet davor.
            match heldTitle with
            | Some reason when desk && (cardLink <> SplitLinkFree || reviewCategoryValue model entry = ReviewSplit) -> ReviewCard.meta ids reason
            | _ -> ()
        let primary =
            Button.view
                { Button.defaultProps with
                    Text = (if questions then "Erledigt, weiter" elif hasTarget then "Passt, weiter" else "Erst Kategorie wählen")
                    TestId = (if questions then Some "questions-done" else None)
                    Variant = Button.Primary
                    Size = Button.Choice
                    FullWidth = true
                    Glow = false
                    ClassName = Some "min-h-[54px]"
                    IsDisabled = not hasTarget || held || (noQuestion && questionBusy model entry.Id)
                    Title = heldTitle
                    IsBusy = finishing
                    OnClick = fun () -> dispatch ReviewConfirm }
        // Knopf und Zeile ohne Abstand dazwischen: die Zeile trägt ihn selbst (Skizze `.ph-foot`). Am PC steht die Zeile der
        // letzten Aktion ebenso unter „Passt, weiter“ (ledger-pz5wv), ohne Aktion leer mit derselben Höhe.
        Html.div [
            prop.className "flex shrink-0 flex-col"
            prop.children [
                primary
                ReviewCard.foot ids (
                    reviewFoot
                        dispatch
                        review
                        (needsTarget && not hasTarget)
                        (if desk then ReviewCard.FootEmpty
                         else ReviewCard.FootHint (if questions then questionSwipeHintText else reviewSwipeHintText))
                )
            ]
        ]
        // Kategorieauswahl am Handy: das Sheet über der Seite (die Karte ist kein Sheet).
        if not desk then
            CategoryPicker.sheet pickerOpen (Some $"{payeeLabel entry} · {Money.entryAmountText entry.Amount.Amount entry.Amount.Currency}") pickerProps
    ]

/// Die Duplikat-Karte einer wartenden Buchung (ADR 0093): gelber Rand, der Treffer im Kassenbuch, „Ist neu“
/// und „Ist doppelt, verwerfen“. Kein Wischen. Am Handy füllt sie den Platz, darunter steht die leere Zeile, damit die
/// Knöpfe über alle Kartenarten an derselben Stelle stehen.
let private reviewDuplicateCard (dispatch: Msg -> unit) (model: Model) (review: ReviewSession) (entry: LedgerEntryView) (duplicate: PossibleDuplicateView) (desk: bool) =
    let today = DateTime.Today
    let resolved = duplicate.MatchEntryId |> Option.bind (fun id -> review.Matches |> Map.tryFind id)
    let matchPayee, matchMeta, matchAmount = reviewMatchRow (accountOnBudget model.Accounts) today (reviewAccountName model) entry resolved duplicate
    let buttons = duplicateButtons review entry.Id
    React.Fragment [
        (if desk then ReviewCard.card else ReviewCard.cardFill) true [ prop.custom ("data-testid", "review-duplicate-card") ] [
            ReviewCard.metaAttention reviewDuplicateMetaText
            ReviewCard.payee "review" (payeeLabel entry) (payeeMissing entry) "" None
            ReviewCard.amount "review" entry.Amount.Amount entry.Amount.Currency
            ReviewCard.metaSecondary (reviewMetaText today (reviewAccountName model entry.AccountId) entry)
            ReviewCard.sectionHead "Schon im Kassenbuch"
            ReviewCard.matchRow matchPayee matchMeta matchAmount.Amount matchAmount.Currency
            ReviewCard.caption "review-duplicate-reason" duplicate.Reason
        ]
        Html.div [
            prop.className "grid grid-cols-2 gap-2"
            prop.children [
                Button.view
                    { Button.defaultProps with
                        Text = "Ist neu"
                        Variant = Button.Secondary
                        Size = Button.Choice
                        ClassName = Some "min-h-[52px]"
                        FullWidth = true
                        IsBusy = (buttons.ConfirmNew = DuplicateButtonBusy)
                        IsDisabled = (buttons.ConfirmNew = DuplicateButtonLocked)
                        OnClick = fun () -> dispatch ReviewConfirmNew }
                Button.view
                    { Button.defaultProps with
                        Text = "Ist doppelt, verwerfen"
                        Variant = Button.Primary
                        Size = Button.Choice
                        ClassName = Some "min-h-[52px]"
                        FullWidth = true
                        Glow = false
                        IsBusy = (buttons.Discard = DuplicateButtonBusy)
                        IsDisabled = (buttons.Discard = DuplicateButtonLocked)
                        OnClick = fun () -> dispatch ReviewDiscard }
            ]
        ]
        // Die Zeile der letzten Aktion steht auch unter der Duplikat-Karte (ledger-pz5wv), ohne Aktion leer.
        ReviewCard.foot "review" (reviewFoot dispatch review false ReviewCard.FootEmpty)
    ]

/// Payee der Karte, bei „Fragen an dich“ auch das Memo (ledger-g6jy5): am Handy ein Sheet, am PC ein Dialog. Das Memo ist
/// derselbe Editor wie in „Details“.
let private reviewEditors (dispatch: Msg -> unit) (model: Model) (entry: LedgerEntryView) (sheetNotice: Feedback.Message option) (desk: bool) =
    let payeeEdit = payeeEditOf model entry
    React.Fragment [
        if desk then
            payeeDialog dispatch model entry
        else
            BottomSheet.viewPinned
                (pinnedNotice sheetNotice)
                { IsOpen = payeeEdit.IsSome
                  OnClose = fun () -> dispatch CancelPayeeEdit
                  Title = "Payee"
                  Subtitle = Some (payeeLabel entry)
                  Footer = None }
                [ match payeeEdit with
                  | Some edit -> PayeePicker.view (payeePickerProps dispatch model entry edit (Viewport.isFinePointer ()))
                  | None -> () ]
        if isQuestionWalk model then
            let memoEdit = memoEditFor model entry
            let editor =
                [ match memoEdit with
                  | Some edit -> memoEditorFor dispatch (model.MemoRows |> Map.tryFind entry.Id) entry edit
                  | None -> () ]
            if desk then
                Modal.view
                    { Modal.defaultProps with
                        IsOpen = memoEdit.IsSome
                        OnClose = fun () -> dispatch CancelMemoEdit
                        Title = Some "Memo"
                        Subtitle = Some (payeeLabel entry) }
                    [ Modal.body editor ]
            else
                BottomSheet.viewPinned
                    (pinnedNotice sheetNotice)
                    { IsOpen = memoEdit.IsSome
                      OnClose = fun () -> dispatch CancelMemoEdit
                      Title = "Memo"
                      Subtitle = Some (payeeLabel entry)
                      Footer = None }
                    editor
    ]

/// Das Ende von „Fragen an dich“ (ledger-g6jy5), gebaut wie `reviewEnd`. Solange die letzte Antwort fehlt, sagt es noch
/// nichts über offene Fragen.
let private questionEnd (model: Model) (review: ReviewSession) (count: int) (onBack: unit -> unit) =
    Html.div [
        prop.custom ("data-testid", "questions-end")
        prop.className "flex flex-col items-center gap-3"
        prop.children [
            match questionsStillOpen model with
            | None -> Card.sheetMessageBusy "questions-end-message" "Einen Moment" "Die letzte Frage wird gespeichert."
            | Some stillOpen ->
                let title, text, allAnswered = questionEndText model.Users.Load count stillOpen
                Card.sheetMessage "questions-end-message" allAnswered title text
            Button.view { Button.defaultProps with Text = "Zur Übersicht"; Variant = Button.Primary; OnClick = onBack }
            match reviewEndLine review with
            | Some line ->
                Html.div [ prop.className "w-full max-w-[420px] px-4"; prop.children [ Feedback.line (reviewLineMessage line) ] ]
            | None -> ()
        ]
    ]

/// Die Endansicht: „Alles geprüft“ in Grün, die Zahl der durchgegangenen Buchungen, „Zur Übersicht“. Ein Rückgängig
/// gibt es hier nicht (Skizze 13 hatte „Letzte rückgängig“, Roman hat es am 20.11. gestrichen). Ist der Ton der letzten
/// Aktion nicht grün, steht ihre Zeile ohne Knopf darunter (`reviewEndLine`), sonst ginge sie verloren. Ein Fehler kommt
/// hier praktisch nicht an, weil nach jedem gescheiterten Befehl wieder eine Karte mit „Erneut“ steht.
let private reviewEnd (review: ReviewSession) (count: int) (onBack: unit -> unit) =
    Html.div [
        prop.custom ("data-testid", "review-end")
        prop.className "flex flex-col items-center gap-3"
        prop.children [
            Card.sheetMessage "review-end-message" true "Alles geprüft" (reviewDoneText count)
            Button.view { Button.defaultProps with Text = "Zur Übersicht"; Variant = Button.Primary; OnClick = onBack }
            match reviewEndLine review with
            | Some line ->
                Html.div [ prop.className "w-full max-w-[420px] px-4"; prop.children [ Feedback.line (reviewLineMessage line) ] ]
            | None -> ()
        ]
    ]

/// Die Seite „Durchgehen“ unter der Übersicht (Styleguide §7.4): Kopf mit „Zurück“ und „i von n“, Fortschritt,
/// Karte und Knöpfe; am PC als Spalte von höchstens 620 px mit Tastenleiste. „Fragen an dich“ (ledger-g6jy5) ist dieselbe
/// Seite mit eigener Schlange (`ReviewSession.Kind`), dort füllt die Karte auch am PC den Platz.
[<ReactComponent>]
let ReviewPage (model: Model) (dispatch: Msg -> unit) (onBack: unit -> unit) (entryForm: EntryFormSlot) (sheetNotice: Feedback.Message option) =
    let desk = Viewport.isInspectorPanelViewport ()
    let today = Client.BerlinDate.today ()
    // Das Formular aus der Buchung (ledger-hg5m5, budgeting-sctz7): mit Detail ersetzt es dessen Inhalt, sonst steht es über der
    // Karte, am PC als Dialog, am Handy als Sheet. Nach Anlegen oder Abbrechen steht dieselbe Karte da.
    let openEntryForm = entryForm (not desk)
    let leave : ReviewLeaveSlot = React.useRef None
    let form = if desk then DetailPanel else DetailSheet
    React.useEffect ((fun () -> if model.DetailForm <> form then dispatch (DetailFormChanged form)), [| box form; box model.DetailForm |])
    match model.Review with
    | None -> Html.none
    | Some review ->
        let count = reviewQueueOf model |> Option.map List.length |> Option.defaultValue 0
        let card = reviewCardOf model
        let questions = review.Kind = QuestionWalk
        let ids = if questions then "questions" else "review"
        let header =
            PageHeader.topNamed
                $"{ids}-title"
                (Some (PageHeader.backButtonFor (Some "Zurück zur Übersicht") onBack))
                (if questions then "Fragen an dich" else "Durchgehen")
                [ match reviewProgressText review.Index count with
                  | Some text when card.IsSome ->
                      Html.span [ prop.custom ("data-testid", $"{ids}-position"); prop.className $"{Tokens.Fonts.mono} {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"; prop.text text ]
                  | _ -> () ]
        let body =
            match review.Queue with
            | NotAsked | Loading -> [ ReviewCard.skeleton () ]
            | Failure message ->
                [ ErrorDisplay.cardWithTitle (if questions then "Fragen konnten nicht geladen werden" else "Buchungen konnten nicht geladen werden") message (Some (fun () -> dispatch (if questions then QuestionsOpened else ReviewOpened))) ]
            | Success _ ->
                [ ReviewCard.progress ids (reviewProgressPercent review.Index count) (reviewProgressText review.Index count)
                  match card with
                  | Some entry ->
                      match entry.PossibleDuplicate with
                      | Some duplicate -> reviewDuplicateCard dispatch model review entry duplicate desk
                      | None -> ReviewNormalCard dispatch model review entry desk leave
                      // Mit offenem Detail öffnet der Payee dort (Inhalt des Sheets, am PC ein Dialog), keine zweite
                      // Ebene darüber (ledger-hme9k). Das Memo bearbeitet nur „Details“ (ledger-wg42w).
                      if reviewEditorPlace review = ReviewEditorPlace.OverCard then reviewEditors dispatch model entry sheetNotice desk
                  // Ohne Karte steht die Endansicht: `update` zeigt nach jedem Schritt eine Karte oder überspringt
                  // eine Buchung ohne Stand bis hinter die letzte (`showReviewCardAt`).
                  | None -> if questions then questionEnd model review count onBack else reviewEnd review count onBack ]
        let detail =
            match card with
            | Some entry when desk && review.DetailShown -> detailPanelOrEntryForm today dispatch model entryForm false entry
            | Some _ when desk ->
                match openEntryForm with
                | Some f -> entryFormDialog f
                | None -> Html.none
            | _ when desk -> Html.none
            // Am Handy steht das Detail-Sheet immer im DOM und fährt über `IsOpen` ein und aus (§6, §7.10).
            | _ -> detailSheetView today dispatch model entryForm sheetNotice (reviewDetailSheetOpen card review)
        // Am Handy steht das Sheet des Formulars über der Karte immer im DOM und fährt über `IsOpen` ein und aus; mit offenem
        // Detail ersetzt das Formular dessen Inhalt (`detailSheetView`).
        let entryFormOverCard =
            if desk then Html.none
            else entryFormSheet (if card.IsSome && not review.DetailShown then openEntryForm else None)
        Html.div [
            prop.custom ("data-testid", $"{ids}-page")
            // Am Handy genau so hoch wie der sichtbare Bereich (`review-page-fit`): die Seite scrollt nicht, die Karte nimmt
            // den Rest (ledger-s2cg3).
            prop.className (
                let inset = if desk && review.DetailShown then $" {Tokens.PanelWidths.columnInsetPlain}" else ""
                if desk && not questions then "relative flex min-h-full flex-col" + inset
                else "review-page-fit relative flex flex-col" + inset
            )
            prop.children [
                Html.div [
                    prop.className "mx-auto flex min-h-0 w-full max-w-[620px] flex-1 flex-col gap-3"
                    prop.children [ header; yield! body ]
                ]
                match card with
                | Some entry when desk ->
                    Html.div [
                        prop.className (if questions then "mx-auto w-full max-w-[620px] pb-4" else "mx-auto mt-4 w-full max-w-[620px]")
                        prop.children [
                            ReviewCard.keyBar (
                                if questions then questionKeysFor (accountOnBudget model.Accounts) entry
                                else reviewKeysFor model.Users (accountOnBudget model.Accounts) entry
                            )
                        ]
                    ]
                | _ -> ()
                detail
                entryFormOverCard
                // Über dem Formular gelten die Tasten des Durchgehens nicht, Esc führt zur Karte zurück (`reviewKeyRoute`).
                ReviewKeyboard model dispatch openEntryForm leave
            ]
        ]
