/// Der Kategorie-Picker mit Einfachauswahl (design-system-gffps, ADR 0053, ADR 0049):
/// ein Inhalt, zwei Hüllen. Am PC hängt er als Popover am Auslöser (Mechanik von
/// `FilterPopover`), am Handy liegt er in der BottomSheet-Hülle. Ein Klick auf eine Zeile
/// übernimmt sofort (Click-Commit nach ADR 0005, kein Übernehmen-Knopf). `OnSelect` bekommt
/// `None` für die Zeile "Ohne Kategorie". Der Baustein kennt weder Kassenbuch-Model noch
/// -Msg: der Aufrufer liefert Kategorien, die aktuelle Kategorie, die Vorschläge zum Payee
/// und die Beschriftung der Stand-Zeile.
///
/// Der Split-Editor nutzt denselben Picker für das Ziel einer Zeile (design-system-bym4m, ADR 0006):
/// mit `Accounts` kommt unter den Kategorien der Abschnitt "Übertrag auf Konto" dazu, die Suche
/// läuft über beides und das Präfix "Konto:" schränkt sie auf die Konten ein. Ohne `Accounts`
/// bleibt es ein reiner Kategorie-Picker.
///
/// Die Budget-Seite wählt damit die Gegenseite einer Verschiebung (budgeting-afd8h): mit
/// `ToBeBudgeted` steht ganz oben der Eintrag "Zu verteilen" samt Betrag. Ohne ihn fehlt die Zeile.
///
/// Darunter liegt `CategoryChangeCard`, die rein darstellende Karte "Budget nach dem
/// Wechsel" (Tafel 4.3 des Handoffs Ablauf 4).
module Client.DesignSystem.CategoryPicker

open System
open Fable.Core
open Fable.Core.JsInterop
open Feliz
open Shared.Domain
open Client.DesignSystem.Tokens

// ============================================
// Typen
// ============================================

/// Ladezustand der Kategorien aus Sicht des Pickers (ledger-dmw83). `PickerLoading` zählt nur
/// ohne vorhandene Liste; mit Liste (Nachladen) bleibt der Picker unverändert. `PickerFailed`
/// trägt einen Grund, den der Hinweis statt des allgemeinen Satzes zeigt (die Regeln übergeben
/// den Fehlertext des Ladens); `None` zeigt den allgemeinen Satz.
type PickerLoadState =
    | PickerReady
    | PickerLoading
    | PickerFailed of reason: string option

/// Was die Wahl einer Zeile an den Aufrufer meldet
type PickerChoice =
    /// `None` ist "Ohne Kategorie"
    | ChoseCategory of YnabCategoryId option
    | ChoseAccount of YnabAccountId
    /// Die Zeile "Zu verteilen"
    | ChoseToBeBudgeted

type CategoryPickerProps = {
    /// Alle wählbaren Kategorien (interne YNAB-Kategorien filtert der Aufrufer heraus)
    Categories: YnabCategory list
    /// Aktuelle Kategorie der Buchung, `None` bei "Ohne Kategorie"
    Current: YnabCategoryId option
    /// Vorgeschlagene Kategorien zum Payee, häufigste zuerst (der Baustein kürzt auf drei)
    Suggested: YnabCategoryId list
    /// Zuletzt vergebene Kategorien, neueste zuerst (der Baustein kürzt auf fünf). Darf sich mit
    /// `Suggested` überschneiden. Leer blendet den Abschnitt "Zuletzt verwendet" aus.
    Recent: YnabCategoryId list
    /// Wählbare Übertrag-Konten, vom Aufrufer vorgefiltert. Leer zeigt keine Konten: der Picker
    /// verhält sich dann wie ein reiner Kategorie-Picker.
    Accounts: YnabAccount list
    /// Ladezustand der Übertrag-Konten (ledger-vq2g8): lädt oder gescheitert zeigt im Abschnitt
    /// "Übertrag auf Konto" einen Hinweis statt einer stillen Lücke. `PickerReady` bei Aufrufern
    /// ohne Konten.
    AccountsLoad: PickerLoadState
    /// Aktuelles Übertrag-Konto der Zeile, `None` ohne Übertrag
    CurrentAccount: YnabAccountId option
    /// Steht die Zeile "Ohne Kategorie" zur Wahl? Der Import-Split bietet sie nicht an.
    OfferWithout: bool
    /// Betrag von Zu verteilen. `Some` zeigt ganz oben die Zeile "Zu verteilen", `None` lässt sie weg.
    ToBeBudgeted: Money option
    /// Beschriftung der Fußzeile, zum Beispiel "Stand 14:02". `None` blendet sie aus.
    StandLabel: string option
    /// Ladezustand der Kategorien: statt der Liste ein Ladehinweis oder ein Fehlerhinweis
    LoadState: PickerLoadState
    /// "Erneut versuchen" im Fehlerzustand
    OnRetry: unit -> unit
    OnSelect: PickerChoice -> unit
    OnClose: unit -> unit
}

/// Eine wählbare Zeile in der Reihenfolge, in der sie gerendert wird
type PickerRow =
    | WithoutCategory
    | Category of YnabCategory
    | Account of YnabAccount
    | ToBeBudgetedRow

/// Hinweis, der die Liste ersetzt. `FailedNotice` trägt den Satz, der angezeigt wird.
type PickerNotice =
    | LoadingNotice
    | FailedNotice of text: string

/// Aufbau der Liste für einen Suchtext
type Layout = {
    /// Ist ein Hinweis gesetzt, hat das Layout keine Kategorie-Zeilen. Konten bleiben wählbar:
    /// ein Übertrag braucht keine Kategorien.
    Notice: PickerNotice option
    /// Die Zeile "Zu verteilen" mit ihrem Betrag, ganz oben in der Liste
    ToBeBudgeted: Money option
    ShowWithout: bool
    Suggested: YnabCategory list
    /// Abschnitt "Zuletzt verwendet" (ledger-d4msf)
    Recent: YnabCategory list
    Groups: (string * YnabCategory list) list
    /// Anzahl aller versteckten Kategorien (die Zahl im Kopf "Versteckt (n)")
    HiddenCount: int
    /// Versteckte Kategorien, die zur Suche passen; sie erscheinen nur aufgeklappt
    Hidden: YnabCategory list
    ShowAllHeader: bool
    /// Abschnitt "Übertrag auf Konto", immer unter den Kategorien
    Accounts: YnabAccount list
    /// Hinweis im Abschnitt "Übertrag auf Konto", solange die Konten laden oder wenn ihr Abruf
    /// scheiterte (ledger-vq2g8)
    AccountsNotice: PickerNotice option
}

/// Was eine Taste im Picker auslöst
type KeyAction =
    | MoveTo of int
    | Choose of PickerChoice
    | CloseOnly
    | NoAction

// ============================================
// Reine Funktionen
// ============================================

let withoutCategoryLabel = "Ohne Kategorie"

/// Die Zeile für Geld, das noch keiner Kategorie gehört (budgeting-afd8h)
let toBeBudgetedLabel = "Zu verteilen"

/// Höchstzahl der Vorschläge
let maxSuggestions = 3

let isSearching (search: string) : bool = not (String.IsNullOrWhiteSpace search)

/// Enthält `text` die Suche? Groß- und Kleinschreibung sowie Leerzeichen außen sind egal,
/// eine leere Suche trifft alles. Auch die Budget-Seite sucht damit (budgeting-rxxb4).
let matchesText (search: string) (text: string) : bool =
    not (isSearching search) || text.ToLowerInvariant().Contains(search.Trim().ToLowerInvariant())

/// Treffer in Gruppe oder Name, ohne Beachtung der Groß- und Kleinschreibung
let matchesSearch (search: string) (c: YnabCategory) : bool =
    matchesText search c.Name || matchesText search c.GroupName

/// Vorschläge: Reihenfolge der Eingabe, ohne Dubletten, ohne unbekannte Ids, ohne die
/// aktuelle Kategorie, höchstens drei
let suggestedCategories
    (categories: YnabCategory list)
    (current: YnabCategoryId option)
    (suggested: YnabCategoryId list)
    : YnabCategory list =
    suggested
    |> List.distinct
    |> List.choose (fun id -> categories |> List.tryFind (fun c -> c.Id = id))
    |> List.filter (fun c -> Some c.Id <> current)
    |> List.truncate maxSuggestions

/// Höchstzahl der zuletzt verwendeten Kategorien
let maxRecent = 5

/// Zuletzt verwendet (ledger-d4msf): Reihenfolge der Eingabe (neueste zuerst), ohne Dubletten,
/// ohne unbekannte Ids, ohne versteckte Kategorien, ohne die aktuelle Kategorie, höchstens
/// fünf. Eine Kategorie darf zugleich unter "Vorgeschlagen" stehen.
let recentCategories
    (categories: YnabCategory list)
    (current: YnabCategoryId option)
    (recent: YnabCategoryId list)
    : YnabCategory list =
    recent
    |> List.distinct
    |> List.choose (fun id -> categories |> List.tryFind (fun c -> c.Id = id))
    |> List.filter (fun c -> not c.Hidden && Some c.Id <> current)
    |> List.truncate maxRecent

/// Beschriftung einer Vorschlagszeile: "Gruppe: Name", denn der Gruppenkopf fehlt dort
let suggestedLabel (c: YnabCategory) : string = $"{c.GroupName}: {c.Name}"

/// Ist das die aktuelle Kategorie der Buchung?
let isCurrentCategory (current: YnabCategoryId option) (c: YnabCategory) : bool =
    current = Some c.Id

/// Steht die Zeile "Ohne Kategorie" in der Liste? Bei einer Suche nur, wenn sie passt.
let showWithoutRow (search: string) : bool =
    not (isSearching search) || withoutCategoryLabel.ToLowerInvariant().Contains(search.Trim().ToLowerInvariant())

let accountsHeader = "Übertrag auf Konto"
let loadingText = "Kategorien werden geladen"
let failedText = "Kategorien konnten nicht geladen werden"
let retryLabel = "Erneut versuchen"
let accountsLoadingText = "Übertrag-Ziele werden geladen"
let accountsFailedText = "Übertrag-Ziele konnten nicht geladen werden"

/// Welcher Hinweis die Liste ersetzt. Beim Nachladen mit vorhandener Liste keiner.
let noticeFor (loadState: PickerLoadState) (categories: YnabCategory list) : PickerNotice option =
    match loadState with
    | PickerFailed reason -> Some (FailedNotice (reason |> Option.defaultValue failedText))
    | PickerLoading when List.isEmpty categories -> Some LoadingNotice
    | _ -> None

/// Welcher Hinweis im Konten-Abschnitt steht (ledger-vq2g8), nach derselben Regel wie
/// `noticeFor`: Fehler immer, Laden nur ohne vorhandene Konten.
let accountsNoticeFor (loadState: PickerLoadState) (accounts: YnabAccount list) : PickerNotice option =
    match loadState with
    | PickerFailed reason -> Some (FailedNotice (reason |> Option.defaultValue accountsFailedText))
    | PickerLoading when List.isEmpty accounts -> Some LoadingNotice
    | _ -> None

/// Das Präfix, das die Suche auf die Konten einschränkt
let accountPrefix = "konto:"

/// Worauf sich ein Suchtext bezieht
type SearchScope =
    | AllTargets of search: string
    | AccountsOnly of search: string

/// Liest das Präfix "Konto:" aus dem Suchtext, ohne Beachtung von Groß- und Kleinschreibung und
/// Leerzeichen. Ohne wählbare Konten gibt es kein Präfix: der Text sucht dann in den Kategorien.
let searchScope (accounts: YnabAccount list) (search: string) : SearchScope =
    let trimmed = search.Trim()
    if not accounts.IsEmpty && trimmed.ToLowerInvariant().StartsWith accountPrefix then
        AccountsOnly (trimmed.Substring(accountPrefix.Length).Trim())
    else
        AllTargets search

/// Die Konten, deren Name den Suchtext enthält; leerer Suchtext lässt alle durch
let filterAccounts (search: string) (accounts: YnabAccount list) : YnabAccount list =
    if not (isSearching search) then accounts
    else
        let needle = search.Trim().ToLowerInvariant()
        accounts |> List.filter (fun a -> a.Name.ToLowerInvariant().Contains needle)

/// Beschriftung einer Konto-Zeile und des Ziel-Felds nach der Wahl
let accountLabel (a: YnabAccount) : string = $"→ {a.Name}"

let private buildLayout
    (toBeBudgeted: Money option)
    (offerWithout: bool)
    (accounts: YnabAccount list)
    (accountsLoad: PickerLoadState)
    (loadState: PickerLoadState)
    (rawSearch: string)
    (current: YnabCategoryId option)
    (suggested: YnabCategoryId list)
    (recent: YnabCategoryId list)
    (categories: YnabCategory list)
    : Layout =
    let notice = noticeFor loadState categories
    let accountsOnly, search =
        match searchScope accounts rawSearch with
        | AccountsOnly s -> true, s
        | AllTargets s -> false, s
    let searching = isSearching search
    // Während einer Suche steht der Abschnitt Vorgeschlagen nicht da (wie im Sheet bisher)
    let suggestedList = if searching then [] else suggestedCategories categories current suggested
    let recentList = if searching then [] else recentCategories categories current recent
    let hiddenAll = categories |> List.filter (fun c -> c.Hidden)
    let full = {
        Notice = None
        ToBeBudgeted = toBeBudgeted |> Option.filter (fun _ -> matchesText search toBeBudgetedLabel)
        ShowWithout = offerWithout && showWithoutRow search
        Suggested = suggestedList
        Recent = recentList
        Groups =
            categories
            |> List.filter (fun c -> not c.Hidden && matchesSearch search c)
            |> List.groupBy (fun c -> c.GroupName)
        HiddenCount = List.length hiddenAll
        Hidden = hiddenAll |> List.filter (matchesSearch search)
        ShowAllHeader = PickerParts.showAllCategoriesHeader (not suggestedList.IsEmpty) (not recentList.IsEmpty) searching
        Accounts = filterAccounts search accounts
        AccountsNotice = accountsNoticeFor accountsLoad accounts
    }
    let withoutCategories (l: Layout) =
        { l with
            ToBeBudgeted = None
            ShowWithout = false
            Suggested = []
            Recent = []
            Groups = []
            HiddenCount = 0
            Hidden = []
            ShowAllHeader = false }
    match notice with
    | _ when accountsOnly -> withoutCategories full
    | None -> full
    | Some n -> { withoutCategories full with Notice = Some n }

let layoutForRecent
    (loadState: PickerLoadState)
    (search: string)
    (current: YnabCategoryId option)
    (suggested: YnabCategoryId list)
    (recent: YnabCategoryId list)
    (categories: YnabCategory list)
    : Layout =
    buildLayout None true [] PickerReady loadState search current suggested recent categories

/// Das Layout für die Props eines offenen Pickers
let layoutForPicker (props: CategoryPickerProps) (search: string) : Layout =
    buildLayout
        props.ToBeBudgeted
        props.OfferWithout
        props.Accounts
        props.AccountsLoad
        props.LoadState
        search
        props.Current
        props.Suggested
        props.Recent
        props.Categories

let layoutFor
    (loadState: PickerLoadState)
    (search: string)
    (current: YnabCategoryId option)
    (suggested: YnabCategoryId list)
    (categories: YnabCategory list)
    : Layout =
    layoutForRecent loadState search current suggested [] categories

let layout
    (search: string)
    (current: YnabCategoryId option)
    (suggested: YnabCategoryId list)
    (categories: YnabCategory list)
    : Layout =
    layoutFor PickerReady search current suggested categories

/// Die Zeilen in Anzeigereihenfolge, auf der die Pfeiltasten laufen
let navigableRows (hiddenExpanded: bool) (l: Layout) : PickerRow list =
    [ if l.ToBeBudgeted.IsSome then yield ToBeBudgetedRow
      if l.ShowWithout then yield WithoutCategory
      for c in l.Suggested -> Category c
      for c in l.Recent -> Category c
      for (_, items) in l.Groups do
          for c in items -> Category c
      if hiddenExpanded then
          for c in l.Hidden -> Category c
      for a in l.Accounts -> Account a ]

/// Was Wählen einer Zeile an den Aufrufer meldet
let choiceOf (row: PickerRow) : PickerChoice =
    match row with
    | WithoutCategory -> ChoseCategory None
    | Category c -> ChoseCategory (Some c.Id)
    | Account a -> ChoseAccount a.Id
    | ToBeBudgetedRow -> ChoseToBeBudgeted

/// Für Aufrufer ohne `Accounts` und `ToBeBudgeted`: die Kategorie-Wahl weiterreichen. Etwas
/// anderes kann dort nicht gewählt werden.
let categoryChoice (onCategory: YnabCategoryId option -> unit) (choice: PickerChoice) : unit =
    match choice with
    | ChoseCategory id -> onCategory id
    | ChoseAccount _
    | ChoseToBeBudgeted -> ()

/// Hakt die Zeile "Ohne Kategorie" nur, wenn die Zeile weder Kategorie noch Übertrag trägt
let isWithoutCurrent (current: YnabCategoryId option) (currentAccount: YnabAccountId option) : bool =
    current.IsNone && currentAccount.IsNone

/// Suchfeld und Sheet-Titel nennen die Konten nur, wenn es welche zur Wahl gibt
let searchPlaceholder (accounts: YnabAccount list) : string =
    if accounts.IsEmpty then "Kategorie suchen…" else "Kategorie oder Konto suchen…"

let sheetTitle (accounts: YnabAccount list) : string =
    if accounts.IsEmpty then "Kategorie wählen" else "Ziel wählen"

/// Pfeil, Enter und Esc. Enter ohne markierte Zeile wählt bei aktiver Suche den ersten
/// Treffer. Esc schließt nur den Picker (ADR 0053, Punkt 5).
let keyAction (key: string) (rows: PickerRow list) (active: int option) (searching: bool) : KeyAction =
    let count = List.length rows
    match key with
    | "ArrowDown" when count > 0 ->
        MoveTo (match active with None -> 0 | Some i -> min (count - 1) (i + 1))
    | "ArrowUp" when count > 0 ->
        MoveTo (match active with None -> count - 1 | Some i -> max 0 (i - 1))
    | "Enter" ->
        match active with
        | Some i when i >= 0 && i < count -> Choose (choiceOf (List.item i rows))
        | None when searching && count > 0 -> Choose (choiceOf (List.head rows))
        | _ -> NoAction
    | "Escape" -> CloseOnly
    | _ -> NoAction

// ============================================
// Inhalt
// ============================================

/// Die Liste der Optionen und die Id einer Zeile, auf die das Suchfeld verweist, solange sie markiert ist.
let listboxId = "category-picker-listbox"
let optionId (index: int) : string = $"category-picker-option-{index}"

let private rowClassFor (isActive: bool) : string =
    let tone = if isActive then "bg-surface-hover" else "hover:bg-surface-hover"
    $"px-2 {TouchTargets.mobileMinHeight} md:min-h-9 rounded-lg cursor-pointer {tone}"

type private ContentProps = {
    Picker: CategoryPickerProps
    /// Fokus ins Suchfeld beim Öffnen (am Handy nur mit Maus, sonst käme die Tastatur)
    FocusSearch: bool
    /// Klassen der Liste: im Popover begrenzte Höhe mit Scroll, im Sheet scrollt der Körper
    ListClass: string
    /// Markiert der Picker die aktuelle Kategorie mit Haken? Für eine Auswahl aus mehreren
    /// Buchungen gibt es keine aktuelle Kategorie: dann steht kein Haken, auch nicht bei
    /// "Ohne Kategorie" (ledger-w29y6).
    MarkCurrent: bool
    /// Der Fußtext mit der Bedienung (Tafel 4.2): nur in der Popover-Hülle am PC, nie im Sheet
    /// am Handy. `None` blendet ihn aus.
    FooterHint: string option
}

/// Der Fußtext des Pickers am PC (Tafel 4.2, ledger-fa1fp).
let popoverFooterHint = "Esc schließt ohne zu ändern · Klick wählt sofort"

[<ReactComponent>]
let private Content (input: ContentProps) =
    let props = input.Picker
    let search, setSearch = React.useState ""
    let hiddenExpanded, setHiddenExpanded = React.useState false
    let active, setActive = React.useState<int option> None
    let containerRef = React.useRef<Browser.Types.HTMLElement option> None

    let lay = layoutForPicker props search
    let rows = navigableRows hiddenExpanded lay
    let searching = isSearching search

    // Wo der Fokus vor dem Öffnen stand (der Auslöser): Esc führt dorthin zurück (§7.8 Punkt 6, design-system-gcpws).
    let returnTo = React.useRef<Browser.Types.HTMLElement option> None
    // Fokus ins Suchfeld beim Öffnen
    React.useEffectOnce (fun () ->
        let previous = Browser.Dom.document.activeElement
        if not (isNull previous) && not (obj.ReferenceEquals (previous, Browser.Dom.document.body)) then
            returnTo.current <- Some (previous :?> Browser.Types.HTMLElement)
        if input.FocusSearch then
            match containerRef.current with
            | Some el ->
                let field = el.querySelector "input"
                if not (isNull field) then (field :?> Browser.Types.HTMLElement).focus ()
            | None -> ())

    // Die markierte Zeile bleibt sichtbar
    React.useEffect (
        (fun () ->
            match active, containerRef.current with
            | Some i, Some el ->
                let target = el.querySelector $"[data-row-index='{i}']"
                if not (isNull target) then target?scrollIntoView (createObj [ "block" ==> "nearest" ])
            | _ -> ()),
        [| box active |]
    )

    let counter = ref 0
    let nextIndex () =
        let i = counter.Value
        counter.Value <- i + 1
        i

    let itemRow (keyPrefix: string) (label: string) (c: YnabCategory) =
        let index = nextIndex ()
        let isCurrent = input.MarkCurrent && isCurrentCategory props.Current c
        let (YnabCategoryId guid) = c.Id
        PickerParts.row
            (rowClassFor (active = Some index))
            [
                prop.key $"{keyPrefix}-{guid}"
                prop.role "option"
                prop.custom ("aria-selected", isCurrent)
                prop.custom ("data-row-index", index)
                prop.id (optionId index)
                // Der Fokus bleibt im Suchfeld, damit zwischen Tippen und Klick nichts springt.
                prop.onMouseDown (fun e -> e.preventDefault ())
                prop.onClick (fun e ->
                    e.stopPropagation ()
                    props.OnSelect (ChoseCategory (Some c.Id)))
            ]
            (Html.span [
                prop.className "flex items-center gap-2 min-w-0"
                prop.children [
                    PickerParts.name label
                    if isCurrent then Icons.check Icons.SM Icons.Accent
                ]
            ])
            (c.Available |> Option.map (fun m -> m.Amount, m.Currency))

    let toBeBudgetedRow (amount: Money) =
        let index = nextIndex ()
        PickerParts.row
            (rowClassFor (active = Some index))
            [
                prop.key "to-be-budgeted"
                prop.role "option"
                prop.custom ("aria-selected", false)
                prop.custom ("data-row-index", index)
                prop.id (optionId index)
                prop.custom ("data-testid", "category-picker-to-be-budgeted")
                prop.onMouseDown (fun e -> e.preventDefault ())
                prop.onClick (fun e ->
                    e.stopPropagation ()
                    props.OnSelect ChoseToBeBudgeted)
            ]
            (PickerParts.name toBeBudgetedLabel)
            (Some (amount.Amount, amount.Currency))

    let withoutRow () =
        let index = nextIndex ()
        let isCurrent = input.MarkCurrent && isWithoutCurrent props.Current props.CurrentAccount
        PickerParts.row
            (rowClassFor (active = Some index))
            [
                prop.key "without-category"
                prop.role "option"
                prop.custom ("aria-selected", isCurrent)
                prop.custom ("data-row-index", index)
                prop.id (optionId index)
                prop.onMouseDown (fun e -> e.preventDefault ())
                prop.onClick (fun e ->
                    e.stopPropagation ()
                    props.OnSelect (ChoseCategory None))
            ]
            (Html.span [
                prop.className "flex items-center gap-2 min-w-0"
                prop.children [
                    PickerParts.name withoutCategoryLabel
                    if isCurrent then Icons.check Icons.SM Icons.Accent
                ]
            ])
            None

    let accountRow (a: YnabAccount) =
        let index = nextIndex ()
        let isCurrent = input.MarkCurrent && props.CurrentAccount = Some a.Id
        let (YnabAccountId guid) = a.Id
        PickerParts.row
            (rowClassFor (active = Some index))
            [
                prop.key $"a-{guid}"
                prop.role "option"
                prop.custom ("aria-selected", isCurrent)
                prop.custom ("data-row-index", index)
                prop.id (optionId index)
                prop.custom ("data-testid", "category-picker-account-row")
                prop.onMouseDown (fun e -> e.preventDefault ())
                prop.onClick (fun e ->
                    e.stopPropagation ()
                    props.OnSelect (ChoseAccount a.Id))
            ]
            (Html.span [
                prop.className "flex items-center gap-2 min-w-0"
                prop.children [
                    PickerParts.name (accountLabel a)
                    if isCurrent then Icons.check Icons.SM Icons.Accent
                ]
            ])
            None

    Html.div [
        prop.ref containerRef
        prop.className "flex flex-col gap-3"
        prop.onKeyDown (fun e ->
            match keyAction e.key rows active searching with
            | MoveTo i ->
                e.preventDefault ()
                setActive (Some i)
            | Choose choice ->
                e.preventDefault ()
                props.OnSelect choice
            | CloseOnly ->
                // Esc bleibt im Picker: das Dokument schließt sonst zugleich das Detail.
                e.stopPropagation ()
                props.OnClose ()
                match returnTo.current with
                | Some trigger when (trigger?isConnected: bool) -> trigger.focus ()
                | _ -> ()
            | NoAction -> ())
        prop.children [
            Html.div [
                prop.className "sticky top-0 z-10 bg-surface-elevated"
                prop.children [
                    // Das Suchfeld verweist per `aria-activedescendant` auf die markierte Zeile (§7.9, design-system-gcpws).
                    PickerParts.comboSearchField
                        search
                        (fun v ->
                            setSearch v
                            setActive None)
                        (searchPlaceholder props.Accounts)
                        listboxId
                        (active |> Option.filter (fun i -> i < List.length rows) |> Option.map optionId)
                ]
            ]

            Html.div [
                prop.role "listbox"
                prop.id listboxId
                prop.className ("flex flex-col gap-3 " + input.ListClass)
                prop.children [
                    match lay.Notice with
                    | Some LoadingNotice ->
                        Html.div [
                            prop.key "notice-loading"
                            prop.role "status"
                            prop.className $"flex items-center gap-2 py-3 {ListRoles.muted}"
                            prop.children [
                                Loading.spinner Loading.SM Loading.Default
                                Html.span [ prop.text loadingText ]
                            ]
                        ]
                    | Some (FailedNotice text) ->
                        Html.div [
                            prop.key "notice-failed"
                            prop.role "alert"
                            prop.className "flex flex-col items-start gap-2 py-3"
                            prop.children [
                                Html.span [ prop.className ListRoles.muted; prop.text text ]
                                Button.secondary retryLabel (fun () -> props.OnRetry ())
                            ]
                        ]
                    | None -> ()

                    if lay.ToBeBudgeted.IsSome || lay.ShowWithout || not lay.Suggested.IsEmpty || not lay.Recent.IsEmpty then
                        Html.div [
                            prop.key "top"
                            prop.className "flex flex-col"
                            prop.children [
                                match lay.ToBeBudgeted with
                                | Some amount -> toBeBudgetedRow amount
                                | None -> ()

                                if lay.ShowWithout then withoutRow ()

                                if not lay.Suggested.IsEmpty then
                                    Html.div [
                                        prop.key "suggested"
                                        prop.className "pt-2"
                                        prop.children [
                                            PickerParts.groupHeader "Vorgeschlagen"
                                            Html.div [
                                                prop.className "flex flex-col"
                                                prop.children (
                                                    lay.Suggested |> List.map (fun c -> itemRow "s" (suggestedLabel c) c)
                                                )
                                            ]
                                        ]
                                    ]

                                if not lay.Recent.IsEmpty then
                                    Html.div [
                                        prop.key "recent"
                                        prop.custom ("data-testid", "category-picker-recent")
                                        prop.className "pt-2"
                                        prop.children [
                                            PickerParts.groupHeader "Zuletzt verwendet"
                                            Html.div [
                                                prop.className "flex flex-col"
                                                prop.children (
                                                    lay.Recent |> List.map (fun c -> itemRow "r" (suggestedLabel c) c)
                                                )
                                            ]
                                        ]
                                    ]
                            ]
                        ]

                    if lay.ShowAllHeader then
                        PickerParts.groupHeader "Alle Kategorien"

                    for (groupName, items) in lay.Groups do
                        Html.div [
                            prop.key groupName
                            prop.children [
                                PickerParts.groupHeader groupName
                                Html.div [
                                    prop.className "flex flex-col"
                                    prop.children (items |> List.map (fun c -> itemRow "g" c.Name c))
                                ]
                            ]
                        ]

                    if lay.HiddenCount > 0 then
                        Html.div [
                            prop.key "hidden"
                            prop.children [
                                Html.button [
                                    prop.type' "button"
                                    // Am Handy 48 px Trefferfläche wie jede Zeile im Sheet (§4, ledger-ea70s), ab md kompakt. Am PC Hover wie in
                                    // „Braucht dich“ (design-system-r7e1m).
                                    prop.className $"w-full flex items-center justify-between py-2 {TouchTargets.mobileMinHeight} md:min-h-0 {Colors.textSecondary} {FontSizes.xs} font-semibold {RowHover.row}"
                                    prop.onMouseDown (fun e -> e.preventDefault ())
                                    prop.onClick (fun _ -> setHiddenExpanded (not hiddenExpanded))
                                    prop.children [
                                        Html.span [ prop.text $"Versteckt ({lay.HiddenCount})" ]
                                        if hiddenExpanded then Icons.chevronUp Icons.XS Icons.Default
                                        else Icons.chevronDown Icons.XS Icons.Default
                                    ]
                                ]
                                if hiddenExpanded then
                                    Html.div [
                                        prop.className "flex flex-col"
                                        prop.children (lay.Hidden |> List.map (fun c -> itemRow "h" c.Name c))
                                    ]
                            ]
                        ]

                    if not lay.Accounts.IsEmpty || lay.AccountsNotice.IsSome then
                        Html.div [
                            prop.key "accounts"
                            prop.custom ("data-testid", "category-picker-accounts")
                            prop.children [
                                PickerParts.groupHeader accountsHeader
                                match lay.AccountsNotice with
                                | Some LoadingNotice ->
                                    Html.div [
                                        prop.role "status"
                                        prop.className $"flex items-center gap-2 py-2 {ListRoles.muted}"
                                        prop.children [
                                            Loading.spinner Loading.SM Loading.Default
                                            Html.span [ prop.text accountsLoadingText ]
                                        ]
                                    ]
                                | Some (FailedNotice text) ->
                                    Html.div [
                                        prop.role "alert"
                                        prop.className $"py-2 {ListRoles.muted}"
                                        prop.text text
                                    ]
                                | None -> ()
                                Html.div [
                                    prop.className "flex flex-col"
                                    prop.children (lay.Accounts |> List.map accountRow)
                                ]
                            ]
                        ]

                    if lay.Notice.IsNone && lay.AccountsNotice.IsNone && List.isEmpty rows && lay.HiddenCount = 0 then
                        Html.div [
                            prop.className $"py-2 {ListRoles.muted}"
                            prop.text "Keine Treffer"
                        ]
                ]
            ]

            match props.StandLabel with
            | Some label ->
                Html.div [
                    prop.className $"pt-2 border-t border-border-default {ListRoles.muted}"
                    prop.text label
                ]
            | None -> ()

            match input.FooterHint with
            | Some hint ->
                Html.div [
                    prop.custom ("data-testid", "category-picker-footer-hint")
                    prop.className $"pt-2 {ListRoles.muted}"
                    prop.text hint
                ]
            | None -> ()
        ]
    ]

// ============================================
// Hüllen
// ============================================

/// Der Inhalt der Popover mit Haken an der aktuellen Kategorie.
let private popoverChildren (props: CategoryPickerProps) : ReactElement list =
    [ Content { Picker = props; FocusSearch = true; ListClass = "max-h-72 overflow-y-auto"; MarkCurrent = true; FooterHint = Some popoverFooterHint } ]

/// Hülle für den PC: Popover unter dem Auslöser. Der Aufrufer stellt den Auslöser in einen
/// `position:relative`-Wrapper (siehe `FilterPopover`). Esc oder ein Klick außerhalb
/// schließen, ohne zu ändern.
let popoverWithWidth (widthClassName: string) (isOpen: bool) (props: CategoryPickerProps) : ReactElement =
    FilterPopover.view
        { IsOpen = isOpen; OnClose = props.OnClose; WidthClassName = widthClassName }
        (popoverChildren props)

/// Das Popover für die Auswahl-Leiste (ledger-w29y6): öffnet über dem Auslöser und
/// rechtsbündig mit ihm (die Leiste sitzt fest am unteren Bildschirmrand) und markiert keine
/// Zeile mit Haken, denn mehrere Buchungen haben keine gemeinsame aktuelle Kategorie. Der
/// Auslöser steht in einem `position:relative`-Wrapper.
let private selectionContent (props: CategoryPickerProps) : ReactElement =
    Content { Picker = props; FocusSearch = true; ListClass = "max-h-72 overflow-y-auto"; MarkCurrent = false; FooterHint = Some popoverFooterHint }

let selectionPopover (isOpen: bool) (props: CategoryPickerProps) : ReactElement =
    FilterPopover.viewAbove
        { IsOpen = isOpen; OnClose = props.OnClose; WidthClassName = FilterPopover.categoryWidthClass }
        [ selectionContent props ]

/// Wie `selectionPopover`, aber für „Kategorie setzen“ in der Zusammenfassung im Panel (ledger-cnaz3): es öffnet
/// unter dem Knopf (links im Inhalt des Panels), rückt beim Öffnen ins Bild und nimmt die Breite des Inhalts
/// (Panel minus 2 × 16 px Rand, `Tokens.PanelWidths.panelContent`); keine Zeile trägt einen Haken.
let selectionPopoverInPanel (isOpen: bool) (props: CategoryPickerProps) : ReactElement =
    FilterPopover.viewRevealed
        { IsOpen = isOpen; OnClose = props.OnClose; WidthClassName = Tokens.PanelWidths.panelContent }
        [ selectionContent props ]

let popover (isOpen: bool) (props: CategoryPickerProps) : ReactElement =
    popoverWithWidth FilterPopover.categoryWidthClass isOpen props

/// Wie `popover`, aber für einen Auslöser im Scrollbereich eines Dialogs: das Popover rückt beim
/// Öffnen ins Bild (`FilterPopover.viewRevealed`).
let popoverInDialog (isOpen: bool) (props: CategoryPickerProps) : ReactElement =
    FilterPopover.viewRevealed
        { IsOpen = isOpen; OnClose = props.OnClose; WidthClassName = FilterPopover.categoryWidthClass }
        (popoverChildren props)

/// Wie `popover`, aber für den engen Wrapper des Seitenpanels (`FilterPopover.panelWidthClass`).
let popoverInPanel (isOpen: bool) (props: CategoryPickerProps) : ReactElement =
    popoverWithWidth FilterPopover.panelWidthClass isOpen props

/// Wie `popoverInPanel`, aber für einen Auslöser im Scrollbereich des Panels: das Popover rückt beim
/// Öffnen ins Bild, statt am Rand des Panels abgeschnitten zu werden. Der Auslöser sitzt schon im
/// eingerückten Inhalt, deshalb volle Breite.
let popoverInPanelRevealed (isOpen: bool) (props: CategoryPickerProps) : ReactElement =
    FilterPopover.viewRevealed
        { IsOpen = isOpen; OnClose = props.OnClose; WidthClassName = "w-full" }
        (popoverChildren props)

let private sheetWith (markCurrent: bool) (isOpen: bool) (subtitle: string option) (props: CategoryPickerProps) : ReactElement =
    // Das Sheet schließt gleich: ein später synthetischer Klick soll nicht die Liste dahinter
    // treffen (ADR 0005, Click-Commit).
    let closing =
        { props with
            OnSelect =
                fun choice ->
                    Viewport.swallowNextClick 350
                    Viewport.vibrate 8
                    props.OnSelect choice
            OnClose =
                fun () ->
                    Viewport.swallowNextClick 350
                    props.OnClose () }
    let sheetProps : BottomSheet.BottomSheetProps =
        { IsOpen = isOpen
          OnClose = closing.OnClose
          Title = sheetTitle props.Accounts
          Subtitle = subtitle
          Footer = None }
    let children =
        [ if isOpen then
              Content { Picker = closing; FocusSearch = Viewport.isFinePointer (); ListClass = ""; MarkCurrent = markCurrent; FooterHint = None } ]
    BottomSheet.view sheetProps children

/// Der Inhalt des Pickers für ein offenes Sheet, dessen Inhalt er ersetzt (§7.15, Sheets werden nicht gestapelt).
/// Titel und Schließen stellt das Sheet. Nach der Wahl kehrt das Sheet zu seinem Inhalt zurück; ein später
/// synthetischer Klick soll dort nichts treffen (ADR 0005). Nutzer: das Sheet einer Regel (categorization-n3sxw),
/// Neue Buchung, Kategorie und Split im Buchungs-Detail, Geld verschieben im Budget (ledger-ea70s).
let sheetContent (props: CategoryPickerProps) : ReactElement =
    let returning =
        { props with
            OnSelect =
                fun choice ->
                    Viewport.swallowNextClick 350
                    Viewport.vibrate 8
                    props.OnSelect choice }
    Content { Picker = returning; FocusSearch = Viewport.isFinePointer (); ListClass = ""; MarkCurrent = true; FooterHint = None }

/// Hülle für das Handy, wenn kein anderes Sheet offen ist: BottomSheet mit Titel "Kategorie wählen" und
/// optionaler Unterzeile (zum Beispiel Payee und Betrag). Aus einem offenen Sheet heraus `sheetContent`.
let sheet (isOpen: bool) (subtitle: string option) (props: CategoryPickerProps) : ReactElement =
    sheetWith true isOpen subtitle props

/// Das Sheet für die Auswahl am Handy (ledger-w29y6): wie `sheet`, aber ohne Haken, denn
/// mehrere Buchungen haben keine gemeinsame aktuelle Kategorie. Die Unterzeile nennt Zahl
/// und Summe der Auswahl.
let selectionSheet (isOpen: bool) (subtitle: string option) (props: CategoryPickerProps) : ReactElement =
    sheetWith false isOpen subtitle props

// ============================================
// Karte "Budget nach dem Wechsel"
// ============================================

/// Die rein darstellende Karte nach einem Kategoriewechsel (Tafel 4.3): je Zeile das
/// Kategorie-Label, der alte Wert durchgestrichen, ein Pfeil, der neue Wert. Die Texte kommen
/// fertig formatiert vom Aufrufer; Sichtbarkeit und Dauer steuert er ebenfalls.
module CategoryChangeCard =

    type ChangeLine = {
        Label: string
        OldText: string option
        NewText: string option
    }

    /// Welche Teile eine Zeile zeigt
    type LineParts =
        | LabelOnly
        | Transition of oldText: string option * newText: string option

    let heading = "Budget nach dem Wechsel"

    let lineParts (line: ChangeLine) : LineParts =
        match line.OldText, line.NewText with
        | None, None -> LabelOnly
        | o, n -> Transition (o, n)

    /// Eine Karte ohne Zeilen gibt es nicht
    let hasContent (lines: ChangeLine list) : bool = not (List.isEmpty lines)

    /// Alter Wert: gedämpft und durchgestrichen
    let oldValueClass = $"font-mono tabular-nums line-through {ListRoles.primarySize} {Colors.textMuted}"

    /// Neuer Wert: Hauptfarbe, Mono, ohne Glow
    let newValueClass = $"font-mono font-medium tabular-nums {ListRoles.primarySize} {Colors.textPrimary}"

    let private lineView (line: ChangeLine) : ReactElement =
        Html.div [
            prop.key line.Label
            prop.className "flex items-center justify-between gap-3 min-w-0"
            prop.children [
                PickerParts.name line.Label
                match lineParts line with
                | LabelOnly -> ()
                | Transition (oldText, newText) ->
                    Html.span [
                        prop.className "shrink-0 flex items-center gap-2 whitespace-nowrap"
                        prop.children [
                            match oldText with
                            | Some t -> Html.span [ prop.className oldValueClass; prop.text t ]
                            | None -> ()
                            if oldText.IsSome && newText.IsSome then
                                Html.span [ prop.className $"{Colors.textMuted} {ListRoles.primarySize}"; prop.text "→" ]
                            match newText with
                            | Some t -> Html.span [ prop.className newValueClass; prop.text t ]
                            | None -> ()
                        ]
                    ]
            ]
        ]

    let view (lines: ChangeLine list) : ReactElement =
        if not (hasContent lines) then
            Html.none
        else
            Html.div [
                prop.role "status"
                prop.className "flex flex-col gap-2 bg-surface-card border border-border-default rounded-xl px-4 py-3"
                prop.children [
                    PickerParts.groupHeader heading
                    yield! lines |> List.map lineView
                ]
            ]
