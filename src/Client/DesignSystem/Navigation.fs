module Client.DesignSystem.Navigation

open Feliz
open Client.DesignSystem.Tokens
open Client.DesignSystem.Icons

// ============================================
// Orte (Styleguide §7.4, ADR 0087 Punkt 9, design-system-k6kfw)
// ============================================
//
// Fünf Orte: Übersicht, Kassenbuch, Budget, Reports (budgeting-jjy6p) und Steckbrief (factsheets-rxszj, ADR 0116). Erfasst wird über „+ Buchung“ in Übersicht und Kassenbuch
// (ledger-ea70s). Die Einstellungen liegen hinter dem Zahnrad.
//   - unter 768 px: Leiste unten (Prototyp `nav`, `.nav`)
//   Leiste und Rail tragen an der Übersicht Buddys Kopf statt des Hauses (design-system-jynde).
//   - 768 bis 1023 px: schmale Rail links ohne Konten (Abweichung vom Prototyp, Roman 2026-11-11)
//   - ab 1024 px: Seitenleiste links mit Marke, Orten, Konten und Einstellungen (Prototyp `sidebar`, `.side`)

/// Die Orte der Navigation. Spiegelt `Types.Place`, steht hier, weil das DS vor `Types.fs` kompiliert.
type NavPage =
    | Overview
    | Ledger
    | Budget
    | Reports
    | Factsheets

type NavItem = {
    Page: NavPage
    Label: string
    Icon: IconSize -> IconColor -> ReactElement
}

let navItems: NavItem list = [
    { Page = Overview; Label = "Übersicht"; Icon = home }
    { Page = Ledger; Label = "Kassenbuch"; Icon = book }
    { Page = Budget; Label = "Budget"; Icon = pie }
    { Page = Reports; Label = "Reports"; Icon = bars }
    { Page = Factsheets; Label = "Steckbriefe"; Icon = idCard }
]

/// Der Stand einer Kontozeile der Seitenleiste.
type AccountValue =
    | AccountAmount of amount: decimal * currency: string
    | AccountPending
    | AccountUnavailable

/// Eine Zeile im Abschnitt „Konten“ der Seitenleiste: „Alle Konten“ oder ein Konto.
type SidebarAccount = {
    Key: string
    Label: string
    Value: AccountValue
    /// Gewählt im Kassenbuch: Akzentstrich links und `surface-elevated`.
    IsActive: bool
    /// Ein kurzer Hinweis unter dem Namen, 11 px in `attention` („weicht ab“, ledger-j7ke3). Ohne Hinweis bleibt die
    /// Zeile 34 px hoch.
    Hint: string option
    OnClick: unit -> unit
}

/// Die Konten der Seitenleiste in zwei Gruppen (ledger-qj7tk, ADR 0117 Punkt 1): „Budget“ mit „Alle im Budget“ und den
/// Konten im Budget, darunter „Vermögen“ mit den Konten außerhalb des Budgets und ihrer Summe im Kopf. Ohne Konto
/// außerhalb fehlt die Gruppe „Vermögen“ (`Wealth = None`).
type SidebarAccountGroups = {
    Budget: SidebarAccount list
    Wealth: (AccountValue * SidebarAccount list) option
}

/// Der Abschnitt „Budget“ (und „Vermögen“) der Seitenleiste.
type SidebarAccounts =
    /// Platzhalter statt der Zeilen.
    | SidebarAccountsLoading
    /// Ladefehler: kompakte Fehlerzeile mit „Erneut laden“.
    | SidebarAccountsFailed of message: string * retry: (unit -> unit)
    /// Noch kein Konto: kurzer leerer Zustand (Styleguide §7.12).
    | SidebarAccountsEmpty of title: string * text: string
    | SidebarAccountsShown of SidebarAccountGroups

type Props = {
    /// Der markierte Ort, `None` auf Einstellungen und Styleguide.
    Current: NavPage option
    OnNavigate: NavPage -> unit
    /// Stehen die Einstellungen offen? Dann ist das Zahnrad in Rail und Seitenleiste markiert.
    SettingsActive: bool
    OnSettings: unit -> unit
    /// Der Name des Nutzers dieses Geräts, rechts am Eintrag „Einstellungen“ der Seitenleiste (infrastructure-hndrc).
    /// `None`, bis die Nutzer geladen sind.
    UserName: string option
    OnBrand: unit -> unit
    Accounts: SidebarAccounts
    /// Die Zahl an der Übersicht in Rail und Seitenleiste: die zu prüfenden Buchungen (ledger-s1weh). Bei 0 steht
    /// nichts. Die Leiste unten am Handy trägt keinen Zähler (Prototyp Version 17).
    OverviewCount: int
    /// Die Leiste unten weicht am Handy der Auswahl-Leiste des Kassenbuchs (ledger-r1d2f).
    HideBottomBar: bool
}

let private isCurrent (props: Props) (page: NavPage) = props.Current = Some page

let private ariaCurrent (active: bool) =
    prop.custom ("aria-current", (if active then "page" else "false"))

// ============================================
// Eintrag der Leiste unten (Handy)
// ============================================

/// Ein Ort der Leiste: Symbol über Beschriftung. `extraClass` und `extra` für den Ort mit Buddys Kopf.
let private bottomButton (active: bool) (label: string) (symbol: ReactElement) (extraClass: string) (extra: IReactProperty list) (onClick: Browser.Types.MouseEvent -> unit) =
    Html.button [
        prop.type' "button"
        ariaCurrent active
        prop.className (
            $"h-[60px] flex flex-col items-center justify-center gap-[3px] text-xs min-w-0 {extraClass} "
            + if active then Colors.accent else Colors.textMuted
        )
        prop.onClick onClick
        yield! extra
        prop.children [
            symbol
            // Fünf Spalten (factsheets-rxszj): bei 412 px passt jede Beschriftung, bei 320 px kürzt „Kassenbuch“ mit
            // Ellipse und `title` (Invariante 4). `block`, damit `truncate` am Span greift.
            Html.span [ prop.className "block truncate max-w-full px-0.5"; prop.title label; prop.text label ]
        ]
    ]

let private bottomItem (props: Props) (item: NavItem) =
    let active = isCurrent props item.Page
    bottomButton active item.Label (item.Icon Tab (if active then Accent else Muted)) "" [] (fun _ -> props.OnNavigate item.Page)

let private bottomBarClass = $"grid grid-cols-5 border-t border-border-default {Backgrounds.dark}"

// ============================================
// Eintrag der Rail (768 bis 1023 px)
// ============================================

/// Das Wort zum Zähler an der Übersicht: Gelb braucht ein Wort (Styleguide §2).
let reviewCountLabel (count: int) : string = $"{count} zu prüfen"

/// Der Zähler an einem Ort: Mono 11 px in „braucht dich“. Die Zahl steht ohne Wort wie im Prototyp. Das Wort liest
/// der Screenreader aus einem `sr-only`-Span daneben, die sichtbare Zahl ist für ihn verborgen: ein `aria-label` an
/// einem `span` ohne Rolle erreicht ihn nicht verlässlich (Styleguide §2, Gelb immer mit Wort).
let private countBadge (extraClass: string) (count: int) =
    React.Fragment [
        Html.span [
            prop.custom ("data-testid", "nav-overview-count")
            prop.ariaHidden true
            prop.title (reviewCountLabel count)
            prop.className $"{extraClass} {Fonts.mono} {FontSizes.microPlus} leading-none {Colors.attention}"
            prop.text (string count)
        ]
        Html.span [ prop.className "sr-only"; prop.text (reviewCountLabel count) ]
    ]

/// Der Zähler eines Orts: nur an der Übersicht und nur über null. Rein, die Views rufen es nur auf.
let navCount (overviewCount: int) (page: NavPage) : int option =
    if page = Overview && overviewCount > 0 then Some overviewCount else None

let private countOf (props: Props) (page: NavPage) : int option = navCount props.OverviewCount page

/// Ein Eintrag der Rail. Beschriftung 10 px, damit „Kassenbuch“ in die 72 px passt; `showLabel = false` zeigt nur
/// das Symbol (das Zahnrad), der Name steht dann als `aria-label` und `title`.
/// `extraClass` und `extra` für den Ort mit Buddys Kopf.
let private railButtonWith (active: bool) (label: string) (showLabel: bool) (symbol: ReactElement) (count: int option) (extraClass: string) (extra: IReactProperty list) (onClick: Browser.Types.MouseEvent -> unit) =
    Html.button [
        prop.type' "button"
        ariaCurrent active
        if not showLabel then
            prop.ariaLabel label
            prop.title label
        prop.className (
            $"relative w-full flex flex-col items-center justify-center gap-1 py-2 rounded-[10px] {FontSizes.micro} transition-colors {extraClass} "
            + if active then $"{Backgrounds.surface} {Colors.accent}"
              else $"{Colors.textSecondary} hover:bg-surface-hover hover:text-text-primary"
        )
        prop.onClick onClick
        yield! extra
        prop.children [
            symbol
            // `title` trägt den ganzen Namen, falls er doch gekürzt wird.
            if showLabel then Truncate.text "max-w-full" label
            // Rechts oben neben Buddys Kopf, an der Ecke, damit zwei Ziffern den Kopf nicht berühren. Unter dem Symbol steht der Name.
            match count with
            | Some n -> countBadge "absolute top-1 right-1" n
            | None -> Html.none
        ]
    ]

let private railButton (active: bool) (label: string) (showLabel: bool) (icon: IconSize -> IconColor -> ReactElement) (count: int option) (onClick: unit -> unit) =
    railButtonWith active label showLabel (icon Tab (if active then Accent else Default)) count "" [] (fun _ -> onClick ())

let private railItem (props: Props) (item: NavItem) =
    railButton (isCurrent props item.Page) item.Label true item.Icon (countOf props item.Page) (fun () -> props.OnNavigate item.Page)

// ============================================
// Buddys Kopf
// ============================================

/// Größe des Zeichens: 24, 30 (Seitenleiste) oder 64 px. Unter 64 px steht nur der Kopf, nie die ganze Figur.
type BrandMarkSize =
    | MarkSmall
    | MarkSide
    | MarkLarge

/// `brandMark` mit Eigenschaften für die Kachel, etwa dem Auslöser für den Flug.
let private brandMarkWith (size: BrandMarkSize) (face: BuddyFace.Face) (trigger: IReactProperty list) =
    let small, large = BuddyFace.tileImages face
    let sizeClass, displayPx =
        match size with
        | MarkSmall -> BrandMark.small, BrandMark.smallPx
        | MarkSide -> BrandMark.side, BrandMark.sidePx
        | MarkLarge -> BrandMark.large, BrandMark.largePx
    Html.span [
        prop.ariaHidden true
        prop.className $"{sizeClass} shrink-0 overflow-hidden {BrandMark.radius} {Backgrounds.void'} flex"
        yield! trigger
        prop.children [
            Html.img [
                prop.src small
                prop.custom ("srcSet", $"{small} 64w, {large} 128w")
                prop.custom ("sizes", $"{displayPx}px")
                prop.alt ""
                prop.className "block w-full h-full"
            ]
        ]
    ]

/// Das Zeichen der Marke: Buddys Kopf, eng zugeschnitten aus `buddy-kopf-2048.jpeg` (`npm run brand:icons`), als
/// Kachel mit dem Grund der App, ohne Rand (ADR 0087, Nachtrag 2026-12-18: der Akzent steht als Marke nur im
/// Schriftzug „Buddy“). Das Bild wird nicht freigestellt oder umgefärbt; 64 px und 128 px liegen unter
/// `public/brand/`, der Browser wählt nach Pixeldichte. Es gibt drei Gesichter (design-system-de2yr): grün lächelt, gelb
/// schaut neutral, rot ist traurig, die beiden letzten aus `buddy-kopf-gelb-1024.jpeg` und `buddy-kopf-rot-1024.jpeg`.
///
/// Drei Ausnahmen. In Leiste und Rail steht der Kopf freigestellt (`freeHead`). Die beiden anderen in der Bühne
/// (`buddyFlight`): Im Flug (Roman, 2026-12-22, design-system-bf7ry) erscheint die ganze
/// Figur, freigestellt, als 3D-Form mit Schattierung und mit neu gestalteten Rückseiten von Kopf und Rumpf. Im Wechsel des
/// Gesichts (Roman, 2026-12-31, design-system-de2yr) wächst der freigestellte Kopf auf 120 px, Augen und Mund liegen als
/// eigene Schichten darauf. Regeln in `standards/frontend/brand/README.md`.
let brandMark (size: BrandMarkSize) (face: BuddyFace.Face) = brandMarkWith size face []

/// Buddys Kopf ohne Kachel an der Stelle des Hauses in Leiste und Rail (Roman, 2026-12-31, design-system-jynde): 36 px,
/// freigestellt.
let private freeHead (face: BuddyFace.Face) (trigger: IReactProperty list) =
    Html.span [
        prop.ariaHidden true
        prop.className $"{BrandMark.free} shrink-0 overflow-hidden {BrandMark.radius} flex"
        yield! trigger
        prop.children [
            Html.img [
                prop.src (BuddyFace.freeImage face)
                prop.custom ("sizes", $"{BrandMark.freePx}px")
                prop.alt ""
                prop.draggable false
                prop.className "block w-full h-full"
            ]
        ]
    ]

/// Die Marke: Zeichen 30 × 30 px (`brandMark MarkSide`), „BudgetBuddy“ in der Display-Schrift 17 px, „Buddy“ im Akzent.
/// Ohne `title`: der Tooltip läge beim Halten über Buddys Kopf.
let private brandWith (mark: ReactElement) (onClick: Browser.Types.MouseEvent -> unit) =
    Html.button [
        prop.type' "button"
        prop.ariaLabel "Zur Übersicht"
        prop.className $"flex items-center gap-2.5 px-2 pt-1 pb-[18px] text-left {Fonts.display} {FontWeights.semibold} {FontSizes.brand}"
        prop.onClick onClick
        prop.children [
            mark
            Html.span [
                prop.className Colors.textPrimary
                prop.children [ Html.text "Budget"; Html.span [ prop.className Colors.accent; prop.text "Buddy" ] ]
            ]
        ]
    ]

/// Was ein Kopf der Navigation für Gesicht und Flug braucht.
type private HeadParts =
    { /// Das Gesicht beim ersten Erscheinen. React rendert nur dieses Bild, danach setzt es `BuddyFlight.showFace`, damit es beim
      /// Ende eines Wechsels und bei der Landung im selben Bild da ist.
      Face: BuddyFace.Face
      /// Am Kopf: Ruht der Mauszeiger eine Sekunde darauf, fliegt Buddy eine Runde. Geht er vorher weg, passiert nichts.
      Tile: IReactProperty list
      /// Am ganzen Ort: Hält der Finger eine Sekunde, fliegt Buddy eine Runde. Loslassen, Wegziehen und Scrollen brechen ab.
      Place: IReactProperty list
      /// Ein Klick bricht das Halten ab und führt zum Ziel, das Loslassen nach dem Start eines Flugs nicht.
      Click: (unit -> unit) -> Browser.Types.MouseEvent -> unit }

/// Hook: die Auslöser eines Kopfs (`BuddyFlight.hold`).
let private useHead () : HeadParts =
    let cancel = React.useRef<(unit -> unit) option> None
    let pressedAt = React.useRef<(float * float) option> None
    let byFinger = React.useRef false
    let started = React.useRef false
    let firstFace, _ = React.useState BuddyFlight.shownFace
    let calm () =
        cancel.current |> Option.iter (fun stop -> stop ())
        cancel.current <- None
        pressedAt.current <- None
    let isMouse (event: Browser.Types.PointerEvent) = string event.pointerType = "mouse"
    { Face = firstFace
      Tile =
        [ prop.custom ("data-testid", BuddyFlight.tileTestId)
          prop.onPointerEnter (fun event ->
              if isMouse event then
                  calm ()
                  cancel.current <- BuddyFlight.hold "mouse" BuddyFlight.Rests (event.currentTarget :?> Browser.Types.HTMLElement) ignore)
          prop.onPointerLeave (fun event -> if isMouse event then calm ()) ]
      Place =
        [ prop.onPointerDown (fun event ->
              started.current <- false
              byFinger.current <- not (isMouse event)
              if byFinger.current then
                  calm ()
                  let place = event.currentTarget :?> Browser.Types.HTMLElement
                  let head = place.querySelector $"[data-testid=\"{BuddyFlight.tileTestId}\"]" :?> Browser.Types.HTMLElement
                  pressedAt.current <- Some (event.clientX, event.clientY)
                  cancel.current <- BuddyFlight.hold (string event.pointerType) BuddyFlight.Presses head (fun () -> started.current <- true))
          prop.onPointerMove (fun event ->
              match pressedAt.current with
              | Some start when BuddyFlight.pulledAway start (event.clientX, event.clientY) -> calm ()
              | _ -> ())
          prop.onPointerUp (fun event -> if not (isMouse event) then calm ())
          // Der Browser übernimmt den Finger, etwa zum Scrollen.
          prop.onPointerCancel (fun _ -> calm ())
          // Langes Drücken öffnet sonst ein Menü. Der Rechtsklick der Maus bleibt.
          prop.onContextMenu (fun event -> if byFinger.current then event.preventDefault ())
          prop.custom ("style", Fable.Core.JsInterop.createObj [ "WebkitTouchCallout", box "none" ]) ]
      Click =
        fun onClick event ->
            calm ()
            // Eine Taste (`detail` 0) hat nie gehalten.
            let releasedAfterStart = started.current && event.detail > 0.0
            started.current <- false
            if not releasedAfterStart then onClick () }

/// Die Marke der Seitenleiste mit Auslöser für die Maus. Ihr Gesicht zeigt den Budgetstatus.
[<ReactComponent>]
let private FlyingBrand (onClick: unit -> unit) =
    let head = useHead ()
    brandWith (brandMarkWith MarkSide head.Face head.Tile) (fun event -> head.Click onClick event)

/// Klassen des Orts mit dem Kopf: beim Halten markiert der Browser keinen Text, ein Doppeltipp zoomt nicht.
let private headPlaceClass = "select-none touch-manipulation"

/// Der Ort „Übersicht“ der Leiste mit Buddys Kopf, der den Budgetstatus zeigt.
[<ReactComponent>]
let private BottomHeadItem (active: bool, label: string, onClick: unit -> unit) =
    let head = useHead ()
    let place = prop.custom ("data-testid", "buddy-ort") :: head.Place
    bottomButton active label (freeHead head.Face (prop.custom (BuddyFlight.freeHeadAttribute, "") :: head.Tile)) headPlaceClass place (head.Click onClick)

/// Derselbe Ort in der Rail, mit Zähler.
[<ReactComponent>]
let private RailHeadItem (active: bool, label: string, count: int option, onClick: unit -> unit) =
    let head = useHead ()
    let place = prop.custom ("data-testid", "buddy-ort") :: head.Place
    railButtonWith active label true (freeHead head.Face (prop.custom (BuddyFlight.freeHeadAttribute, "") :: head.Tile)) count headPlaceClass place (head.Click onClick)

/// Die Bühne für Buddys Flug und den Wechsel seines Gesichts (Styleguide §6): Figur, Flamme, Funken und der große Kopf über
/// Seite, Navigation und Dialogen, unter Toast, offenem Sheet und der Rückfrage über einem Sheet. Sie nimmt keine Klicks an,
/// ist für Screenreader verborgen und außerhalb von Flug und Wechsel unsichtbar. Der große Kopf (`buddy-wechsel`) hat ein eigenes `invisible`, sonst erschiene er im Flug mit.
/// Einmal in der Haupt-`View.fs`. Die Bilder haben erst eine Quelle, wenn das Modul mit dem Zeichner geladen ist
/// (`BuddyFlight`).
let buddyFlight () =
    let testId (name: string) = prop.custom ("data-testid", name)
    /// Eine Schicht des großen Kopfs, `buddy-wechsel.mjs` findet sie am Namen.
    let layer (name: string) (isFace: bool) =
        Html.img [
            prop.key name
            prop.custom ("data-schicht", name)
            prop.alt ""
            prop.className (if isFace then "absolute inset-0 w-full h-full opacity-0" else "absolute inset-0 w-full h-full")
        ]
    Html.div [
        testId BuddyFlight.stageTestId
        prop.ariaHidden true
        prop.className "fixed inset-0 z-[60] overflow-hidden pointer-events-none invisible"
        prop.children [
            Html.div [
                testId "buddy-wechsel"
                prop.className "invisible absolute top-0 left-0 w-[120px] h-[120px] will-change-transform"
                prop.children [
                    layer "kopf" false
                    for face in BuddyFace.all do
                        for part in [ "augen"; "mund" ] do
                            layer $"{part}-{BuddyFace.key face}" true
                ]
            ]
            Html.canvas [ testId "buddy-funken"; prop.className "absolute inset-0 w-full h-full" ]
            Html.canvas [
                testId "buddy-figur"
                prop.className "absolute top-0 left-0 origin-top-left max-w-none will-change-transform"
            ]
            Html.img [ testId "buddy-teile"; prop.alt ""; prop.className "hidden" ]
            Html.img [ testId "buddy-flamme"; prop.alt ""; prop.className "hidden" ]
        ]
    ]

// ============================================
// Seitenleiste (ab 1024 px)
// ============================================

let private sideRowClass (active: bool) =
    "w-full h-10 flex items-center gap-2.5 px-2.5 rounded-[10px] text-sm text-left transition-colors "
    + if active then $"{Backgrounds.surface} {Colors.accent}"
      else $"{Colors.textSecondary} hover:bg-surface-hover hover:text-text-primary"

/// Der Name des Nutzers dieses Geräts am rechten Rand des Eintrags „Einstellungen“: 12 px `text-muted`, bei Platzmangel
/// gekürzt (infrastructure-hndrc).
let userName (name: string) =
    Html.span [
        prop.custom ("data-testid", "nav-user")
        prop.className $"ml-auto min-w-0 truncate pl-2 {FontSizes.xs} {Colors.textMuted}"
        prop.title name
        prop.text name
    ]

/// Eine Zeile der Seitenleiste mit `trailing` am rechten Rand. Der Name des Eintrags bleibt bei Platzmangel ganz.
let private sideRowWith (active: bool) (label: string) (icon: IconSize -> IconColor -> ReactElement) (trailing: ReactElement) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        ariaCurrent active
        prop.className (sideRowClass active)
        prop.onClick (fun _ -> onClick ())
        prop.children [
            icon Side (if active then Accent else Default)
            Html.span [ prop.className "shrink-0"; prop.text label ]
            trailing
        ]
    ]

/// Ein Ort der Seitenleiste, rechts der Zähler (ledger-s1weh, Mono 11 px, „braucht dich“).
let private sideRow (active: bool) (label: string) (icon: IconSize -> IconColor -> ReactElement) (count: int option) (onClick: unit -> unit) =
    let badge =
        match count with
        | Some n when n > 0 -> countBadge "ml-auto" n
        | _ -> Html.none
    sideRowWith active label icon badge onClick

/// Der Eintrag „Einstellungen“ unten in der Seitenleiste, rechts der Name des Nutzers dieses Geräts. Bei Platzmangel
/// kürzt der Name, „Einstellungen“ bleibt ganz.
let private settingsRow (props: Props) =
    sideRowWith props.SettingsActive "Einstellungen" gear (props.UserName |> Option.map userName |> Option.defaultValue Html.none) props.OnSettings

let private accountValue (value: AccountValue) =
    match value with
    | AccountAmount (amount, currency) ->
        Html.span [
            prop.className ($"{Fonts.mono} text-xs tabular-nums whitespace-nowrap " + (if amount < 0m then Colors.error else ""))
            prop.text (Money.formatAmountText false true amount currency)
        ]
    | AccountPending -> Loading.amountSkeleton ()
    | AccountUnavailable -> Money.balanceUnavailable ()

/// Kontozeile: 34 px, Schrift 13 px, Saldo rechts in Mono, negativ in Rot. Gewählt mit Akzentstrich links.
let private accountRow (account: SidebarAccount) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", "sidebar-account")
        if account.IsActive then prop.custom ("aria-current", "true")
        prop.className (
            $"w-full shrink-0 flex items-center justify-between gap-2 px-2.5 rounded-sm border-l-2 {FontSizes.compact} text-left transition-colors "
            + (if account.Hint.IsSome then "min-h-[34px] py-1.5 " else "h-[34px] ")
            + if account.IsActive then $"{Backgrounds.surface} border-l-accent {Colors.textPrimary}"
              else $"border-l-transparent {Colors.textSecondary} hover:bg-surface-hover hover:text-text-primary"
        )
        prop.onClick (fun _ -> account.OnClick ())
        prop.children [
            match account.Hint with
            | Some hint ->
                Html.span [
                    prop.className "flex min-w-0 flex-col"
                    prop.children [
                        Truncate.text "min-w-0" account.Label
                        Money.accountHint "sidebar-account-hint" hint
                    ]
                ]
            | None -> Truncate.text "min-w-0" account.Label
            accountValue account.Value
        ]
    ]

/// Kopf einer Kontengruppe der Seitenleiste: Mono 11 px, Großschrift, gesperrt, `text-muted`. `total`: die Summe der
/// Gruppe rechts in Mono 12 px `tabular-nums` ohne Großschrift (Gruppe „Vermögen“, ledger-qj7tk); ohne Summe nur der
/// Name (Gruppe „Budget“).
let sidebarGroupHead (label: string) (total: AccountValue option) =
    match total with
    | None ->
        Html.div [
            prop.className $"px-2.5 pt-[18px] pb-1.5 {Fonts.mono} {FontSizes.microPlus} uppercase tracking-[0.14em] {Colors.textMuted}"
            prop.text label
        ]
    | Some value ->
        Html.div [
            prop.custom ("data-testid", "sidebar-account-group")
            prop.className (
                $"flex items-baseline justify-between gap-2 px-2.5 pt-[18px] pb-1.5 {Fonts.mono} {FontSizes.microPlus} uppercase "
                + $"tracking-[0.14em] {Colors.textMuted}"
            )
            prop.children [
                Html.span [ prop.text label ]
                match value with
                | AccountAmount (amount, currency) ->
                    Html.span [
                        prop.className $"{Fonts.mono} {FontSizes.xs} tabular-nums normal-case tracking-normal whitespace-nowrap"
                        prop.text (Money.formatAmountText false true amount currency)
                    ]
                | AccountPending -> Loading.amountSkeleton ()
                | AccountUnavailable -> Money.balanceUnavailable ()
            ]
        ]

/// Die Zeilen unter „Budget“ (und die Gruppe „Vermögen“) je Zustand.
let private accountsSection (accounts: SidebarAccounts) =
    React.Fragment [
        match accounts with
        | SidebarAccountsLoading ->
            for i in 1..3 do
                Html.div [
                    prop.key (string i)
                    prop.className "h-[34px] flex items-center px-2.5"
                    prop.children [ Loading.amountSkeleton () ]
                ]
        | SidebarAccountsFailed (message, retry) ->
            ErrorDisplay.cardCompactWith "Erneut laden" message (Some retry)
        | SidebarAccountsEmpty (title, text) -> Card.emptyStateCompact title text
        | SidebarAccountsShown groups ->
            for account in groups.Budget do React.KeyedFragment (account.Key, [ accountRow account ])
            match groups.Wealth with
            | Some (total, rows) ->
                sidebarGroupHead "Vermögen" (Some total)
                for account in rows do React.KeyedFragment (account.Key, [ accountRow account ])
            | None -> ()
    ]

/// Seitenleiste ab 1024 px: feste Spalte 232 px, Marke, Orte, „Konten“ und unten die Einstellungen.
let sidebar (props: Props) =
    Html.aside [
        prop.className (
            $"hidden lg:flex fixed top-0 bottom-0 left-0 z-50 {NavWidths.sidebar} flex-col gap-0.5 px-3 py-4 overflow-y-auto "
            + $"border-r border-border-default {Backgrounds.dark}"
        )
        prop.children [
            FlyingBrand props.OnBrand
            Html.nav [
                prop.ariaLabel "Orte"
                prop.className "flex flex-col gap-0.5"
                prop.children [
                    for item in navItems do
                        React.KeyedFragment (item.Label, [ sideRow (isCurrent props item.Page) item.Label item.Icon (countOf props item.Page) (fun () -> props.OnNavigate item.Page) ])
                ]
            ]
            sidebarGroupHead "Budget" None
            accountsSection props.Accounts
            Html.div [ prop.className "flex-1 min-h-4" ]
            settingsRow props
        ]
    ]

// ============================================
// Leiste unten und Rail (mit Buddys Kopf)
// ============================================

let private bottomPlace (props: Props) (item: NavItem) =
    if item.Page = Overview then
        BottomHeadItem (isCurrent props Overview, item.Label, fun () -> props.OnNavigate Overview)
    else
        bottomItem props item

/// Leiste unten am Handy: gleich breite Spalten, Symbol 22 px über Beschriftung 12 px, 60 px plus Safe-Area. An der Übersicht
/// Buddys Kopf.
let bottomBar (props: Props) =
    Html.nav [
        prop.ariaLabel "Orte"
        prop.className $"md:hidden fixed bottom-0 left-0 right-0 z-50 safe-area-pb {bottomBarClass}"
        prop.children [ for item in navItems do React.KeyedFragment (item.Label, [ bottomPlace props item ]) ]
    ]

let private railPlace (props: Props) (item: NavItem) =
    if item.Page = Overview then
        RailHeadItem (isCurrent props Overview, item.Label, countOf props Overview, fun () -> props.OnNavigate Overview)
    else
        railItem props item

/// Schmale Rail links (rund 72 px): Orte als Symbol mit kurzer Beschriftung, unten das Zahnrad. Keine Konten. An der
/// Übersicht Buddys Kopf.
let rail (props: Props) =
    Html.nav [
        prop.ariaLabel "Orte"
        prop.className (
            $"hidden md:flex lg:hidden fixed top-0 bottom-0 left-0 z-50 {NavWidths.rail} flex-col gap-1 px-1 py-3 "
            + $"border-r border-border-default {Backgrounds.dark}"
        )
        prop.children [
            for item in navItems do
                React.KeyedFragment (item.Label, [ railPlace props item ])
            Html.div [ prop.className "flex-1" ]
            railButton props.SettingsActive "Einstellungen" false gear None props.OnSettings
        ]
    ]

// ============================================
// Zusammen
// ============================================

/// Die Navigation für jede Breite. Einmal in der Haupt-`View.fs`.
let navigation (props: Props) =
    React.Fragment [
        sidebar props
        rail props
        if not props.HideBottomBar then bottomBar props
    ]

// ============================================
// Vorschau ohne `fixed` (Styleguide-Galerie, Export-Bundle)
// ============================================

/// Leiste unten ohne `fixed` und mit ruhendem Kopf, zum Einbetten in die Galerie (`/styleguide`, `design-system-t82sg`).
let bottomBarPreview (props: Props) =
    let place (item: NavItem) =
        if item.Page = Overview then
            bottomButton (isCurrent props Overview) item.Label (freeHead BuddyFace.Green []) headPlaceClass [] (fun _ -> props.OnNavigate Overview)
        else
            bottomItem props item
    Html.nav [
        prop.ariaLabel "Orte (Vorschau)"
        prop.className $"relative w-full {bottomBarClass}"
        prop.children [
            for item in navItems do React.KeyedFragment (item.Label, [ place item ])
        ]
    ]

/// Rail ohne `fixed`: gleiche Einträge wie `rail`, feste Höhe für die Galerie.
let railPreview (props: Props) =
    let place (item: NavItem) =
        if item.Page = Overview then
            railButtonWith (isCurrent props Overview) item.Label true (freeHead BuddyFace.Green []) (countOf props Overview) headPlaceClass [] (fun _ -> props.OnNavigate Overview)
        else
            railItem props item
    Html.nav [
        prop.ariaLabel "Orte (Vorschau)"
        prop.className (
            $"flex {NavWidths.rail} h-[420px] flex-col gap-1 px-1 py-3 border border-border-default rounded-lg {Backgrounds.dark}"
        )
        prop.children [
            for item in navItems do
                React.KeyedFragment (item.Label, [ place item ])
            Html.div [ prop.className "flex-1" ]
            railButton props.SettingsActive "Einstellungen" false gear None props.OnSettings
        ]
    ]

/// Seitenleiste ohne `fixed`: gleiche Zeilen wie `sidebar`, feste Höhe für die Galerie.
let sidebarPreview (props: Props) =
    Html.div [
        prop.className $"flex {NavWidths.sidebar} h-[520px] flex-col gap-0.5 px-3 py-4 border border-border-default rounded-lg {Backgrounds.dark}"
        prop.children [
            brandWith (brandMark MarkSide BuddyFace.Green) (fun _ -> props.OnBrand ())
            for item in navItems do
                React.KeyedFragment (item.Label, [ sideRow (isCurrent props item.Page) item.Label item.Icon (countOf props item.Page) (fun () -> props.OnNavigate item.Page) ])
            sidebarGroupHead "Budget" None
            accountsSection props.Accounts
            Html.div [ prop.className "flex-1" ]
            settingsRow props
        ]
    ]

// ============================================
// Seitenrahmen
// ============================================

/// Der Abstand des Inhalts zur Navigation: unten die Leiste am Handy, links Rail oder Seitenleiste. Unter 1024 px
/// kommt die Höhe der Meldungsleiste dazu (`--feedback-bar-height`, gemessen in `View.fs`, ohne Leiste 0), damit das
/// Ende jeder Seite über ihr steht, auch wenn die Aktion umbricht (design-system-gkded).
let private shellOffset =
    "pb-[calc(6rem+var(--feedback-bar-height,0px))] md:pb-[calc(2rem+var(--feedback-bar-height,0px))] lg:pb-8 "
    + $"{NavWidths.contentOffset} pt-[calc(env(safe-area-inset-top)+0.5rem)]"

/// Inhalt mit `container`-Breite.
let pageContent (children: ReactElement list) =
    Html.main [
        prop.className $"{shellOffset} animate-fade-in"
        prop.children [
            Html.div [ prop.className "container mx-auto px-4"; prop.children children ]
        ]
    ]

/// Wie `pageContent`, ohne den Abstand unten für die Navigation am Handy (nur die Meldungsleiste hält ihren Platz frei): für das Durchgehen, das die Leiste ausblendet
/// und genau so hoch ist wie der sichtbare Bereich (ledger-s2cg3). Ab 1024 px wie `pageContent`.
let pageContentFlush (children: ReactElement list) =
    Html.main [
        prop.className (
            "overflow-x-clip pb-[var(--feedback-bar-height,0px)] lg:pb-8 "
            + $"{NavWidths.contentOffset} pt-[calc(env(safe-area-inset-top)+0.5rem)] animate-fade-in"
        )
        prop.children [
            Html.div [ prop.className "container mx-auto px-4"; prop.children children ]
        ]
    ]

/// Wie `pageContent`, ohne `container`-Begrenzung und ohne seitlichen Innenabstand: für Listen-Seiten, die die
/// verfügbare Breite füllen (ADR 0049 Punkt 9). Die Seite setzt ihre Ränder selbst (`Primitives.Container.full`).
let pageContentFull (children: ReactElement list) =
    Html.main [
        prop.className $"{shellOffset} animate-fade-in"
        prop.children children
    ]

/// Main app wrapper with dark background
let appWrapper (children: ReactElement list) =
    Html.div [
        prop.className "min-h-screen bg-surface-app"
        prop.children children
    ]
