module Client.DesignSystem.Button

open Feliz
open Client.DesignSystem.Tokens
open Client.DesignSystem.Icons

// ============================================
// Button Types
// ============================================

/// Button visual variants
type ButtonVariant =
    | Primary    // Akzent gefüllt, Text dunkel, Glow (ADR 0087 Punkt 2 und 6)
    | Secondary  // Neutral mit Rand border-strong (ADR 0075 Punkt 2, ADR 0087 Punkt 5)
    | Ghost      // Transparent background
    | Danger     // Rot, Rand ohne Füllung, für Aktionen mit Folgen
    /// Wie `Danger`, aber ganz ohne Fläche (Prototyp Version 17 `.btn.danger`): nur Rand `border-error` und Schrift
    /// `text-error`, Hover `bg-surface-hover`. „Buchung löschen“ ganz unten im Buchungs-Detail (ledger-zfj78).
    | DangerOutline
    /// Neutral nur mit Rand `border-strong`, ohne Füllung (Prototyp `.btn`): „Abbrechen“ neben dem Hauptknopf im Fuß
    /// eines Panels oder Sheets und „+ Neue Regel“ unter der Liste am Handy (categorization-n3sxw).
    | Outline
    /// Wie `Outline`, aber mit Rand und Schrift im Akzent (Auswahl, ADR 0087 Punkt 2): der Knopf „Filter (n)“ im
    /// Kassenbuch, solange Filter gesetzt sind (ledger-d9z3n, Prototyp Version 17).
    | OutlineSelected
    /// Grün getönt (budgeting-hv4t8, Skizze „Budget-Kopf“, Verteilen getönt; vorher gefüllt als `SuccessFill`): Fläche
    /// `distribute-fill` (20 % `success` auf dem grünen Block), Rand 1 px `success` 50 %, Schrift `success-soft`, ohne
    /// Glow. Einziger Einsatz ist „Verteilen“ im Budget, eine Ausnahme zur Hauptaktion im Akzent (ADR 0087 Nachtrag
    /// 2026-12-14).
    | SuccessTint

/// Button size variants
type ButtonSize =
    | Small   // btn-sm
    | Medium  // default
    | Large   // btn-lg
    /// Zwei gleich breite Entscheidungen nebeneinander auf einer Karte (Durchgehen, ledger-v6s7c): 16 px am Handy,
    /// 14 px am PC, wenig Innenabstand, damit „Ist doppelt, verwerfen“ bei 412 px auf einer Zeile steht. Unter 640 px
    /// darf ein langer Text auf zwei Zeilen umbrechen (bei 320 px passt er nicht in die halbe Breite). Die Höhe setzt
    /// der Aufrufer (52 px, der Hauptknopf 54 px).
    | Choice
    /// Wie Medium mit dem Innenabstand von Choice (`px-3`): „Abbrechen“ und die Hauptaktion im Fuß eines Formulars in
    /// einer Karte, wenn der Text der Hauptaktion lang ist („Zugangsdaten speichern“ der Karte ING): bei 412 px bleibt
    /// er auf einer Zeile (Review zu banking-import-n4z2a).
    | Pair

// ============================================
// Button Props
// ============================================

type ButtonProps = {
    Text: string
    Variant: ButtonVariant
    Size: ButtonSize
    /// Der eigene Aufruf läuft (budgeting-r3wq8, design-system-bh4kx): Spinner, `aria-disabled` und `aria-busy`, aber
    /// kein `disabled`, sonst verlöre der Knopf den Fokus und am Handy schlösse die Tastatur. Ein Tipp tut nichts.
    /// Geht vor `IsDisabled`: Aufrufer dürfen den eigenen Lauf in ihre Sperre einrechnen.
    IsBusy: bool
    /// Eine fremde Sperre (Pflichtfeld fehlt, ein anderer Aufruf läuft): `disabled`.
    IsDisabled: bool
    OnClick: unit -> unit
    FullWidth: bool
    Icon: ReactElement option
    IconPosition: IconPosition
    ClassName: string option
    Title: string option  // Tooltip/accessibility title
    /// Name für Screenreader; Pflicht bei einem Knopf nur mit Icon
    AriaLabel: string option
    /// `aria-expanded` für einen Knopf, der ein Panel öffnet; `None` ohne Attribut.
    AriaExpanded: bool option
    /// Der Knopf öffnet ein Menü, und steht es offen? Setzt den Pfeil ▾ hinter den Text, `aria-haspopup` und
    /// `aria-expanded` (wie `Detail.rowActionWith`); `None` ohne Menü.
    MenuOpen: bool option
    /// Der Knopf nimmt dem Feld daneben den Fokus nicht (`preventDefault` auf `mousedown`, ADR 0005
    /// Punkt 2): am Handy bleibt die Tastatur offen. Gewirkt wird weiter auf dem `click`.
    KeepsFocus: bool
    /// Nur Primary: der Glow der Hauptaktion (ADR 0087 Punkt 6). `false` für einen gefüllten Knopf über die volle
    /// Breite in einer Karte (Prototyp `.btn.primary.block`, „Zu tun“ auf der Übersicht).
    Glow: bool
    /// `data-testid` am Knopf, `None` ohne.
    TestId: string option
}

and IconPosition = Left | Right

/// Default button props
let defaultProps = {
    Text = ""
    Variant = Primary
    Size = Medium
    IsBusy = false
    IsDisabled = false
    OnClick = ignore
    FullWidth = false
    Icon = None
    IconPosition = Left
    ClassName = None
    Title = None
    AriaLabel = None
    AriaExpanded = None
    MenuOpen = None
    KeepsFocus = false
    Glow = true
    TestId = None
}

// ============================================
// Button Implementation
// ============================================

/// Größenklassen je Button-Größe. Small ist mobil 48 px hoch (Touch-Fläche, Styleguide §4), ab `md` ohne Mindesthöhe.
let private sizeToClass = function
    | Small -> "text-xs px-3 py-1.5 min-h-[48px] md:min-h-0"
    | Medium -> "text-sm px-[18px] py-2.5 min-h-[48px] md:min-h-0"
    | Large -> "text-base px-6 py-3 min-h-[52px] md:min-h-0"
    | Choice -> "text-base md:text-sm px-3 py-3 whitespace-normal leading-tight text-center sm:whitespace-nowrap"
    | Pair -> "text-sm px-3 py-2.5 min-h-[48px] md:min-h-0"

/// Icon-only-Knöpfe (Small ohne Text) sind mobil auch 48 px breit, ab `md` ohne Mindestbreite.
let iconOnlyClass (size: ButtonSize) (text: string) =
    if size = Small && System.String.IsNullOrEmpty text then "min-w-[48px] md:min-w-0" else ""

/// Primary: `[&_svg]` macht ein Symbol im Knopf dunkel wie den Text, gleich welche Farbe der Aufrufer nennt.
let private variantToClass = function
    | Primary ->
        $"{Backgrounds.accent} {Colors.onAccent} {Colors.onAccentSvg} border-none {Glows.accent} hover:brightness-110 hover:-translate-y-0.5 active:scale-[0.98]"
    | Secondary ->
        $"bg-surface-elevated border {Borders.strong} text-text-primary hover:bg-surface-hover active:scale-[0.98]"
    | Ghost ->
        "text-text-secondary hover:text-text-primary hover:bg-surface-hover"
    | Danger ->
        $"bg-error/10 border {Borders.error} {Colors.error} hover:bg-error/20 active:scale-[0.98]"
    | DangerOutline ->
        $"bg-transparent border {Borders.error} {Colors.error} hover:bg-surface-hover active:scale-[0.98]"
    | Outline ->
        $"bg-transparent border {Borders.strong} text-text-primary hover:bg-surface-hover active:scale-[0.98]"
    | OutlineSelected ->
        $"bg-transparent border {Borders.accent} {Colors.accent} [&_svg]:text-accent hover:bg-surface-hover active:scale-[0.98]"
    | SuccessTint ->
        $"{Backgrounds.distributeFill} border border-success/50 {Colors.successSoft} hover:brightness-110 active:scale-[0.98]"

/// Setzt der Aufrufer in `ClassName` eine eigene Anzeige-Klasse ohne Breakpoint (z. B. `hidden` in `hidden md:inline-flex`)?
/// Dann entfällt das feste `inline-flex`: Tailwind 4 ordnet Utilities im erzeugten CSS,
/// nicht nach der Reihenfolge im class-Attribut, und `inline-flex` würde `hidden`
/// sonst überstimmen.
let callerSetsDisplay (extraClass: string) =
    extraClass.Split([| ' ' |], System.StringSplitOptions.RemoveEmptyEntries)
    |> Array.exists (fun c ->
        match c with
        | "hidden" | "block" | "inline-block" | "inline" | "flex" | "inline-flex" | "grid" | "inline-grid" -> true
        | _ -> false)

/// Was ein Knopf im DOM trägt: `disabled`, `aria-disabled`, `aria-busy` und ob der Spinner dreht.
type ButtonState = {
    Disabled: bool
    AriaDisabled: bool
    AriaBusy: bool
    ShowsSpinner: bool
}

/// Der Zustand aus den Props. `IsBusy` sperrt nur über ARIA, damit der Fokus bleibt; `IsDisabled` setzt `disabled`.
/// Beschäftigt geht vor gesperrt (design-system-bh4kx): Mehrere Aufrufer rechnen den eigenen Lauf in ihre Sperre ein,
/// mit dem alten Vorrang ergab das `disabled` ohne Spinner, der Fokus fiel auf `body`. Rein, die View ruft es nur auf.
let buttonState (props: ButtonProps) : ButtonState =
    let busy = props.IsBusy
    { Disabled = not busy && props.IsDisabled
      AriaDisabled = busy
      AriaBusy = busy
      ShowsSpinner = busy }

/// Die Klassen der Variante. Beschäftigt (`IsBusy`) reagiert der Knopf nicht auf Hover: ein Tipp tut
/// nichts, er soll nicht danach aussehen (budgeting-c6vn4, P3).
let variantClassFor (props: ButtonProps) : string =
    let all =
        let cls = variantToClass props.Variant
        if props.Glow then cls
        else
            cls.Split([| ' ' |], System.StringSplitOptions.RemoveEmptyEntries)
            |> Array.filter (fun c -> c <> Glows.accent)
            |> String.concat " "
    if (buttonState props).AriaDisabled then
        all.Split([| ' ' |], System.StringSplitOptions.RemoveEmptyEntries)
        |> Array.filter (fun c -> not (c.StartsWith "hover:"))
        |> String.concat " "
    else all

/// Create a button with the specified props
let view (props: ButtonProps) =
    let sizeClass = sizeToClass props.Size
    let iconOnly = iconOnlyClass props.Size props.Text
    let state = buttonState props
    let variantClass = variantClassFor props
    let widthClass = if props.FullWidth then "w-full md:w-auto" else ""
    let extraClass = props.ClassName |> Option.defaultValue ""
    let displayClass = if callerSetsDisplay extraClass then "" else "inline-flex"
    let disabledClass = "disabled:opacity-50 disabled:cursor-not-allowed disabled:shadow-none disabled:hover:shadow-none disabled:hover:translate-y-0"
    let busyClass = "aria-disabled:cursor-wait aria-disabled:active:scale-100"

    Html.button [
        prop.className $"{displayClass} items-center justify-center gap-1.5 rounded-lg font-semibold transition-all duration-200 {variantClass} {sizeClass} {iconOnly} {widthClass} {disabledClass} {busyClass} {extraClass}"
        match props.TestId with
        | Some testId -> prop.custom ("data-testid", testId)
        | None -> ()
        prop.disabled state.Disabled
        if state.AriaDisabled then prop.ariaDisabled true
        if state.AriaBusy then prop.ariaBusy true
        if props.KeepsFocus then prop.onMouseDown (fun e -> e.preventDefault ())
        prop.onClick (fun _ -> if not state.AriaDisabled then props.OnClick())
        match props.Title with
        | Some title -> prop.title title
        | None -> ()
        match props.AriaLabel with
        | Some label -> prop.ariaLabel label
        | None -> ()
        match props.AriaExpanded with
        | Some expanded -> prop.ariaExpanded expanded
        | None -> ()
        match props.MenuOpen with
        | Some isOpen ->
            prop.custom ("aria-haspopup", "menu")
            prop.ariaExpanded isOpen
        | None -> ()
        prop.children [
            // Loading spinner
            if state.ShowsSpinner then
                Html.span [
                    prop.className "proto-spinner sm"
                ]

            // Icon (left position)
            match props.Icon, props.IconPosition with
            | Some icon, Left when not state.ShowsSpinner -> icon
            | _ -> ()

            // Text
            if not (System.String.IsNullOrEmpty props.Text) then
                Html.span [ prop.text props.Text ]

            // Icon (right position)
            match props.Icon, props.IconPosition with
            | Some icon, Right when not state.ShowsSpinner -> icon
            | _ -> ()
            if props.MenuOpen.IsSome then Icons.chevronDown Icons.XS Icons.Default
        ]
    ]

/// Ein Knopf über die volle Breite auch ab `md`, wo `FullWidth` zu `w-auto` wird: ein Raster streckt ihn wie in
/// `Form.submitButtonBlock`. Der Knopf unten im Sheet und im Panel „Minus ausgleichen“ (budgeting-q8m4z, Skizze).
let viewBlock (props: ButtonProps) =
    Html.div [ prop.className "grid"; prop.children [ view { props with FullWidth = true } ] ]

// ============================================
// Convenience Functions
// ============================================

/// Primary button (Akzent gefüllt, Text dunkel)
let primary text onClick =
    view { defaultProps with Text = text; OnClick = onClick; Variant = Primary }

/// Primary button with icon
let primaryWithIcon text icon onClick =
    view { defaultProps with Text = text; OnClick = onClick; Variant = Primary; Icon = Some icon }

/// Secondary button: der neutrale Standard-Knopf (ADR 0075)
let secondary text onClick =
    view { defaultProps with Text = text; OnClick = onClick; Variant = Secondary }

/// Ghost button (transparent)
let ghost text onClick =
    view { defaultProps with Text = text; OnClick = onClick; Variant = Ghost }

/// Ghost button with icon only (no text)
let ghostIcon icon onClick =
    view { defaultProps with OnClick = onClick; Variant = Ghost; Icon = Some icon }

/// Ein Werkzeug im Kopf der Budget-Seite (budgeting-hv4t8, Skizze „Budget-Kopf“ `.ghost`): ab `md` 36 px hoch, 10 px
/// seitlich, Radius 8 px, ohne Fläche, Hover `bg-surface-hover`, ab 1280 px (`xl`) Symbol `text-secondary` und Text 14 px
/// `text-primary` mit 6 px Abstand, darunter nur das Symbol: von 1024 bis 1279 px muss die erste Zeile des Kopfs mit
/// fünfstelligem Zu verteilen in die Breite passen (F3). Am Handy nur das Symbol, 48 × 48 px. Den Namen trägt `aria-label`, er enthält den sichtbaren Text.
/// `title` trägt den sichtbaren Text: wo nur das Symbol steht, zeigt die Maus ihn beim Überfahren.
/// `expanded`: `aria-expanded` für einen Knopf, der etwas aufklappt (Monatserster).
let headTool (testId: string) (icon: Icons.IconColor -> ReactElement) (label: string) (ariaLabel: string) (expanded: bool option) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.title label
        match expanded with
        | Some open' -> prop.ariaExpanded open'
        | None -> ()
        prop.className
            $"inline-flex shrink-0 items-center justify-center gap-1.5 {Radius.tileSmall} min-w-12 min-h-12 md:min-w-0 md:min-h-0 md:h-9 md:px-2.5 {FontSizes.sm} font-normal {Colors.textPrimary} [&_svg]:text-text-secondary hover:bg-surface-hover cursor-pointer touch-manipulation transition-colors"
        prop.onClick (fun _ -> onClick ())
        prop.children [
            icon Icons.Inherit
            Html.span [ prop.className "hidden xl:inline whitespace-nowrap"; prop.text label ]
        ]
    ]

/// Der Knopf zur Überziehung neben dem Block Zu verteilen (budgeting-hv4t8, Skizze „Budget-Kopf“, Form „neben dem
/// Block“): Fläche `surface-card`, Rand 1 px `border` (offen `accent`), erste Zeile `lead`, Betrag Mono 600 in `error`
/// und `word` in `text-primary`, zweite Zeile `sub` 12 px `text-secondary`, rechts „›“ in `text-secondary`. Am PC Radius
/// 10 px, mindestens 58 px hoch wie der Block, 8 px oben und unten, 14 px links, 12 px rechts, erste Zeile 14 px; am Handy (`compact`)
/// über die volle Breite, Radius 12 px, mindestens 56 px, 16 px links, erste Zeile 15 px. Am PC so hoch wie der Block
/// (`BudgetHead.rowMinHeight`, 58 px). `expanded`: `aria-expanded`.
/// Ohne Wirkung auf `mousedown` nach außen: das Popover darunter wertet ihn sonst als Klick daneben.
let overspentAction
    (testId: string)
    (compact: bool)
    (expanded: bool)
    (lead: string)
    (amount: string)
    (word: string)
    (sub: string)
    (onClick: unit -> unit)
    =
    let shape =
        if compact then $"flex w-full gap-2.5 {Radius.sm} pl-4 pr-3"
        else "inline-flex shrink-0 gap-3 rounded-[10px] pl-3.5 pr-3"
    // Am Handy bleibt der Rand bei offenem Sheet `border` wie in der Skizze.
    // Am PC so hoch wie der Block (eine Quelle), am Handy mindestens 56 px wie in der Skizze.
    let rowHeight = if compact then "min-h-14" else BudgetHead.rowMinHeight
    let edge = if expanded && not compact then Borders.accent else Borders.default'
    let lineSize = if compact then FontSizes.fieldName else FontSizes.sm
    let arrowSize = if compact then FontSizes.resultTitle else FontSizes.emphasis
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaExpanded expanded
        prop.ariaLabel $"{lead}{amount} {word}, {sub}"
        prop.className
            $"{shape} {rowHeight} items-center py-2 border {edge} bg-surface-card text-left {Colors.textPrimary} hover:bg-surface-hover cursor-pointer touch-manipulation transition-colors"
        prop.onMouseDown (fun e -> e.stopPropagation ())
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [
                prop.className (if compact then "flex min-w-0 flex-1 flex-col" else "flex flex-col")
                prop.children [
                    Html.span [
                        prop.className $"{lineSize} whitespace-nowrap"
                        prop.children [
                            Html.text lead
                            Html.span [ prop.className $"font-mono font-semibold tabular-nums {Colors.error}"; prop.text amount ]
                            Html.text $" {word}"
                        ]
                    ]
                    Html.span [ prop.className $"{FontSizes.xs} {Colors.textSecondary} whitespace-nowrap"; prop.text sub ]
                ]
            ]
            Html.span [
                prop.ariaHidden true
                prop.className $"{arrowSize} {Colors.textSecondary}"
                prop.text "›"
            ]
        ]
    ]

/// Danger button (red outline)
let danger text onClick =
    view { defaultProps with Text = text; OnClick = onClick; Variant = Danger }

/// Full-width primary button (for mobile forms)
let primaryFullWidth text onClick =
    view { defaultProps with Text = text; OnClick = onClick; Variant = Primary; FullWidth = true }

/// Full-width secondary button
let secondaryFullWidth text onClick =
    view { defaultProps with Text = text; OnClick = onClick; Variant = Secondary; FullWidth = true }

// ============================================
// Icon Button Variants
// ============================================

/// Small icon-only button
let iconButton icon variant onClick =
    view {
        defaultProps with
            OnClick = onClick
            Variant = variant
            Icon = Some icon
            Size = Small
    }

/// Edit button (ghost with edit icon)
let editButton onClick =
    iconButton (Icons.edit SM Default) Ghost onClick

/// Delete button (ghost with trash icon)
let deleteButton onClick =
    iconButton (Icons.trash SM Error) Ghost onClick

/// Add button (primary with plus icon)
let addButton text onClick =
    view {
        defaultProps with
            Text = text
            OnClick = onClick
            Variant = Primary
            Icon = Some (Icons.plus SM IconColor.Primary)
    }

// ============================================
// Button Group
// ============================================

/// Group buttons horizontally with proper spacing
let group (buttons: ReactElement list) =
    Html.div [
        prop.className "flex flex-col sm:flex-row gap-2 sm:gap-3"
        prop.children buttons
    ]

/// Group buttons horizontally, full width on mobile
let groupMobile (buttons: ReactElement list) =
    Html.div [
        prop.className "flex flex-col gap-2 sm:flex-row sm:gap-3"
        prop.children buttons
    ]


// ============================================
// Knöpfe in Listen
// ============================================

/// Der Name in einer Listenzeile als Knopf, der etwas öffnet: sieht aus wie der Name, unterstreicht
/// beim Überfahren. `touchTarget` gibt am Handy 48 px Trefferfläche, ohne die Zeile höher zu machen;
/// `relative` hebt den Knopf über die zweite Zeile, deren Text sonst die unteren 8 px überdeckt.
let listName (testId: string) (ariaLabel: string) (touchTarget: bool) (name: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.title name
        prop.className (
            if touchTarget then
                $"{ListRoles.primary} {TouchTargets.minSize} relative -my-3 truncate min-w-0 text-left cursor-pointer touch-manipulation hover:underline"
            else
                $"{ListRoles.primary} truncate min-w-0 text-left cursor-pointer touch-manipulation hover:underline"
        )
        prop.onClick (fun _ -> onClick ())
        prop.text name
    ]

let private listRowClass =
    $"block w-full text-left cursor-pointer touch-manipulation {ListRoles.mobileRowPadding} border-b border-border-subtle"

/// Eine ganze zweizeilige Listenzeile als Knopf. In einem `button` sind nur Inline-Elemente erlaubt:
/// die Kinder sind `Html.span`.
let listRow (key: string) (testId: string) (ariaLabel: string) (onClick: unit -> unit) (children: ReactElement list) =
    Html.button [
        prop.key key
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.className $"{listRowClass} hover:bg-surface-hover"
        prop.onClick (fun _ -> onClick ())
        prop.children children
    ]

/// Wie `listRow`, die Zeile wählt etwas aus: die gewählte trägt `aria-current` und `ListRoles.selectedRow` (ADR 0087).
/// `aria-selected` gilt nur in Rollen wie `option` oder `tab`, nicht an einem `button`.
let private budgetRowClass =
    $"block w-full text-left cursor-pointer touch-manipulation {ListRoles.budgetRowPadding} border-b border-border-subtle"

let private selectableRow (dense: bool) (key: string) (testId: string) (ariaLabel: string) (isSelected: bool) (onClick: unit -> unit) (children: ReactElement list) =
    Html.button [
        prop.key key
        prop.type' "button"
        prop.custom ("data-testid", testId)
        if isSelected then prop.custom ("aria-current", "true")
        prop.ariaLabel ariaLabel
        prop.className $"""{if dense then budgetRowClass else listRowClass} {if isSelected then ListRoles.selectedRow else "hover:bg-surface-hover"}"""
        prop.onClick (fun _ -> onClick ())
        prop.children children
    ]

let selectableListRow (key: string) (testId: string) (ariaLabel: string) (isSelected: bool) (onClick: unit -> unit) (children: ReactElement list) =
    selectableRow false key testId ariaLabel isSelected onClick children

/// Wie `selectableListRow` mit 9 px Innenabstand oben und unten: die dreizeilige Kategorie-Zeile der Budget-Liste am
/// Handy (Skizze „Auge führen“, budgeting-c9z7h). Drei Zeilen und 18 px Abstand ergeben mehr als 48 px Trefferfläche.
let selectableBudgetRow (key: string) (testId: string) (ariaLabel: string) (isSelected: bool) (onClick: unit -> unit) (children: ReactElement list) =
    selectableRow true key testId ariaLabel isSelected onClick children

/// Form des Gruppenkopfs der Budget-Liste am Handy, für Knopf und statische Variante gleich: 48 px hoch über die ganze
/// Breite, Fläche und Linien aus `ListRoles.budgetGroupHead`, Seitenrand 16 px.
let private budgetGroupHeadShape = $"flex w-full h-12 items-center gap-2 px-4 {ListRoles.budgetGroupHead}"

/// Gruppenkopf der Budget-Liste am Handy als Knopf (budgeting-c9z7h, Skizze „Auge führen“): Form aus
/// `budgetGroupHeadShape`, `aria-expanded`. Ein Tipp klappt die Gruppe zu oder auf. Pfeil, Name und Summen gibt der
/// Aufrufer als `span`. Am PC Hover auf `surface-hover-strong` (`RowHover.onHoverSurface`, design-system-r7e1m).
let budgetGroupHead (isOpen: bool) (onClick: unit -> unit) (children: ReactElement list) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", "budget-group-head")
        prop.ariaExpanded isOpen
        prop.className $"{budgetGroupHeadShape} text-left cursor-pointer {RowHover.onHoverSurface}"
        prop.onClick (fun _ -> onClick ())
        prop.children children
    ]

/// Derselbe Gruppenkopf ohne Pfeil und ohne Wirkung, wenn sich die Gruppe nicht einklappen lässt (Suche oder Filter
/// gesetzt, budgeting-c9z7h). Kein Knopf, gleiche Form wie `budgetGroupHead`.
let budgetGroupHeadStatic (children: ReactElement list) =
    Html.div [
        prop.custom ("data-testid", "budget-group-head")
        prop.className budgetGroupHeadShape
        prop.children children
    ]

/// Pfeil und Name im Gruppenkopf der Budget-Liste am PC als Knopf in der Zelle Kategorie (budgeting-c9z7h), mit
/// `aria-expanded`. Die Zeile klappt selbst auch; der Klick auf den Knopf zählt deshalb nur einmal.
let budgetGroupToggle (isOpen: bool) (onClick: unit -> unit) (children: ReactElement list) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", "budget-group-toggle")
        prop.ariaExpanded isOpen
        prop.className "flex w-full min-w-0 items-center gap-2 text-left cursor-pointer"
        prop.onClick (fun e ->
            e.stopPropagation ()
            onClick ())
        prop.children children
    ]

/// Wie `listRow`, die Zeile klappt einen Block darunter auf (budgeting-c6vn4): rechts ein Chevron in
/// `text-muted`, der sich beim Öffnen dreht (`Transitions.fast`, aus unter `prefers-reduced-motion`),
/// `aria-expanded` und `aria-controls` auf die Id des Blocks. Der Block steht immer im DOM, zu ist er
/// `hidden`. Den Namen liest der Screenreader aus dem Inhalt der Zeile.
type private DisclosureKind =
    | ListRowKind
    | SectionHeadKind

let private disclosureRow (kind: DisclosureKind) (key: string) (testId: string) (controlsId: string) (isOpen: bool) (onClick: unit -> unit) (content: ReactElement) =
    let turned = if isOpen then "rotate-180" else "rotate-0"
    let kindClass =
        match kind with
        | ListRowKind -> $"{ListRoles.mobileRowPadding} hover:bg-surface-hover"
        | SectionHeadKind -> $"min-h-[52px] px-0.5 border-b border-border-subtle text-sm {Colors.textSecondary} hover:text-text-primary"
    Html.button [
        prop.key key
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaExpanded isOpen
        prop.ariaControls controlsId
        prop.className $"flex w-full items-center gap-2 text-left cursor-pointer touch-manipulation {kindClass}"
        prop.onClick (fun _ -> onClick ())
        prop.children [
            content
            Html.span [
                prop.custom ("data-testid", "disclosure-chevron")
                prop.className $"inline-flex shrink-0 {Transitions.fast} motion-reduce:transition-none {turned}"
                prop.children [ chevronDown SM Muted ]
            ]
        ]
    ]

/// Eine Listenzeile, die einen Block darunter aufklappt (Durchlauf in der Budget-Historie, Gruppe in Targets
/// prüfen). Die Linie unter Zeile und Block setzt der Aufrufer an die Hülle um beide.
let disclosureListRow (key: string) (testId: string) (controlsId: string) (isOpen: bool) (onClick: unit -> unit) (children: ReactElement list) =
    disclosureRow
        ListRowKind
        key testId controlsId isOpen onClick
        (Html.span [ prop.className "flex flex-col flex-1 min-w-0"; prop.children children ])

/// Wie `disclosureListRow` als Kopf eines eingeklappten Abschnitts (Seite Kategorien, "Deaktiviert (n)", Prototyp
/// Version 17): mindestens 52 px hoch, die Beschriftung in `text-secondary`, die Linie darunter an der Zeile.
let disclosureSectionHead (testId: string) (controlsId: string) (label: string) (isOpen: bool) (onClick: unit -> unit) =
    disclosureRow
        SectionHeadKind
        testId testId controlsId isOpen onClick
        (Html.span [ prop.className "flex-1 min-w-0"; prop.text label ])

/// Die Zellen von `disclosureTableRow`. `Date` und `Count` leer, solange die Zahlen fehlen.
type DisclosureCells = { Title: string; Detail: string; Date: string; Count: string }

/// Eine Tabellenzeile, die einen Block darunter aufklappt (Regeln nach Kategorie, categorization-k57rh): die Spalten aus
/// `DisclosureTable`, am Ende der Chevron wie bei `disclosureListRow`. Der Block steht immer im DOM, zu ist er `hidden`.
let disclosureTableRow (testId: string) (controlsId: string) (isOpen: bool) (cells: DisclosureCells) (onClick: unit -> unit) =
    let turned = if isOpen then "rotate-180" else ""
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaExpanded isOpen
        prop.ariaControls controlsId
        prop.className $"{DisclosureTable.row} {DisclosureTable.columns} hover:bg-surface-hover"
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [ prop.className $"{DisclosureTable.title} {Colors.textPrimary}"; prop.title cells.Title; prop.text cells.Title ]
            Html.span [ prop.className $"{DisclosureTable.detail} {Fonts.mono} {Colors.textSecondary}"; prop.title cells.Detail; prop.text cells.Detail ]
            Html.span [ prop.className DisclosureTable.date; prop.text cells.Date ]
            Html.span [ prop.className DisclosureTable.count; prop.text cells.Count ]
            Html.span [
                prop.className $"{DisclosureTable.trailing} {Transitions.fast} motion-reduce:transition-none {turned}"
                prop.children [ chevronDown SM Muted ]
            ]
        ]
    ]

/// Aussehen von `disclosureLead`.
type DisclosureLeadLook =
    /// Gruppe im Eingangskorb der Steckbriefe: volle Breite, Text `text-primary`, rechts die Zahl in Mono 12 px.
    | LeadGroupRow
    /// Ein Aufklapper als Textzeile („▶ Beendet (n)“ unter den Karten der Steckbriefe): 13 px `text-secondary`, so
    /// breit wie der Text.
    | LeadToggle

/// Wie `disclosureListRow`, das Dreieck „▶“ aber vorn (Skizze der Steckbriefe, factsheets-rxszj: Gruppen des
/// Eingangskorbs, „Ausgeblendet (n)“, „Beendet (n)“). Offen dreht es sich nach unten (`Transitions.fast`, aus unter
/// `prefers-reduced-motion`). `aria-expanded` und `aria-controls` auf die Id des Blocks; der Block steht immer im DOM und
/// ist zu `hidden`. Trefferfläche 48 px am Handy.
let disclosureLead (look: DisclosureLeadLook) (testId: string) (controlsId: string) (label: string) (count: string option) (isOpen: bool) (onClick: unit -> unit) =
    let turned = if isOpen then "rotate-90" else "rotate-0"
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaExpanded isOpen
        prop.ariaControls controlsId
        prop.className (
            match look with
            | LeadGroupRow -> $"flex {TouchTargets.minHeight} w-full items-center gap-2 py-2.5 text-left {Colors.textPrimary} cursor-pointer touch-manipulation"
            | LeadToggle -> $"inline-flex {TouchTargets.minHeight} self-start items-center gap-1.5 py-2 text-left {FontSizes.compact} {Colors.textSecondary} cursor-pointer touch-manipulation hover:text-text-primary"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [
                prop.ariaHidden true
                prop.className (
                    $"inline-block shrink-0 {Transitions.fast} motion-reduce:transition-none {turned} "
                    + (match look with
                       | LeadGroupRow -> $"{FontSizes.micro} {Colors.textSecondary}"
                       | LeadToggle -> "")
                )
                prop.text "▶"
            ]
            Html.span [ prop.className "min-w-0 flex-1 truncate"; prop.title label; prop.text label ]
            match count with
            | Some n -> Html.span [ prop.className $"font-mono {FontSizes.xs} {Colors.textSecondary}"; prop.text n ]
            | None -> ()
        ]
    ]

/// Ein Pfeil zum Blättern (`‹ ›`): schlichter Knopf mit 48 px Trefferfläche am Handy.
let stepArrow (testId: string) (ariaLabel: string) (arrow: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.className $"inline-flex items-center justify-center {TouchTargets.minSize} md:min-h-[36px] md:min-w-[36px] rounded-md text-lg {Colors.textSecondary} cursor-pointer touch-manipulation hover:bg-surface-hover hover:text-text-primary"
        prop.onClick (fun _ -> onClick ())
        prop.text arrow
    ]

/// Der Platz eines fehlenden Pfeils: bleibt frei, damit daneben nichts springt.
let stepArrowGap () : ReactElement =
    Html.span [
        prop.custom ("aria-hidden", true)
        prop.className $"inline-block {TouchTargets.minSize} md:min-h-[36px] md:min-w-[36px]"
    ]

/// Ein Pfeil im Kopf eines Sheets (`˄ ˅`): 48 px auf jeder Breite, ein Sheet gibt es nur auf
/// Touch-Geräten. Der negative Rand hält den Kopf so hoch wie `.sheet-close`.
let sheetArrow (testId: string) (ariaLabel: string) (icon: ReactElement) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.className $"inline-flex items-center justify-center {TouchTargets.minSize} -my-2 rounded-md {Colors.textSecondary} cursor-pointer touch-manipulation hover:text-text-primary"
        prop.onClick (fun _ -> onClick ())
        prop.children [ icon ]
    ]

/// Eine Zeile zum Ankreuzen (Prototyp Version 17 `.check`, Sheet „Angepinnt“, budgeting-w9yt4): links ein Kästchen
/// 22 px mit Radius 7 px, Rand `border-strong`, angekreuzt gefüllt im Akzent mit Häkchen in `on-accent`, danach der
/// Inhalt. Die ganze Zeile ist der Knopf (`role="checkbox"`, `aria-checked`), 52 px hoch. `marked`: die Markierung der
/// Pfeiltasten am PC, Kante im Akzent (ADR 0087 Punkt 20). `rowId`: die Id, auf die ein Suchfeld mit
/// `aria-activedescendant` zeigt.
let checkRow (testId: string) (rowId: string) (isChecked: bool) (marked: bool) (onClick: unit -> unit) (children: ReactElement list) =
    let box =
        if isChecked then $"{Backgrounds.accent} {Borders.accent}"
        else Borders.strong
    let markedClass =
        if marked then $"{Backgrounds.accentSubtle} outline outline-1 -outline-offset-1 outline-accent"
        else "hover:bg-surface-hover"
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.id rowId
        prop.role "checkbox"
        prop.ariaChecked isChecked
        if marked then prop.custom ("data-marked", "true")
        prop.className $"flex w-full items-center gap-3 min-h-[52px] px-3 py-1 text-left border-b border-border-subtle last:border-b-0 cursor-pointer touch-manipulation {markedClass}"
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [
                prop.ariaHidden true
                prop.className $"grid place-items-center shrink-0 w-[22px] h-[22px] rounded-[7px] border-[1.5px] {box}"
                prop.children [ (if isChecked then Icons.check Icons.Mark Icons.OnAccent else Html.none) ]
            ]
            yield! children
        ]
    ]

/// Der Name des Pin-Knopfs je Stand (budgeting-w9yt4).
let pinToggleLabel (pinned: bool) : string =
    if pinned then "Von der Übersicht lösen" else "Auf der Übersicht anpinnen"

/// Der Pin-Knopf im Kopf des Kategorie-Details (budgeting-w9yt4, Prototyp Version 17 `pinToggle`): Umriss in
/// `text-secondary`, beim Darüberfahren `text-primary`, angepinnt gefüllt im Akzent. 48 px wie `sheetArrow`, damit er
/// in denselben Kopf passt. Den Stand sagt das wechselnde Label; ein `aria-pressed` dazu läse ihn doppelt.
let pinToggle (testId: string) (pinned: bool) (onClick: unit -> unit) =
    let label = pinToggleLabel pinned
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel label
        prop.title label
        prop.className $"inline-flex items-center justify-center {TouchTargets.minSize} -my-2 rounded-md {Colors.textSecondary} cursor-pointer touch-manipulation hover:text-text-primary"
        prop.onClick (fun _ -> onClick ())
        prop.children [ (if pinned then Icons.pinSolid Icons.SM Icons.Accent else Icons.pin Icons.SM Icons.Inherit) ]
    ]

/// Ein randloser Knopf mit × zum Herausnehmen aus einer Liste, die der Nutzer selbst führt: „Lösen“ im Sheet
/// „Angepinnt“ (budgeting-w9yt4), „Zeile entfernen“ im Split-Editor (ledger-ng110). Symbol in `text-secondary`,
/// beim Darüberfahren `text-primary`, Name nur über `ariaLabel` (auch als `title`). Am Handy 48 px, ab md 40 px wie
/// `orderArrow` daneben. `disabled` sperrt ihn (`disabled`, `opacity-50 cursor-not-allowed`, kein Hover), etwa die
/// letzte Zeile, die bleiben muss. Kein Löschen: dafür gibt es `danger` mit Bestätigung.
let removeIconWhen (disabled: bool) (testId: string) (ariaLabel: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.title ariaLabel
        prop.disabled disabled
        prop.className (
            $"inline-flex shrink-0 items-center justify-center {TouchTargets.minSize} md:min-h-[40px] md:min-w-[40px] rounded-md {Colors.textSecondary} touch-manipulation " +
            "enabled:cursor-pointer enabled:hover:bg-surface-hover enabled:hover:text-text-primary disabled:opacity-50 disabled:cursor-not-allowed"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [ Icons.x Icons.SM Icons.Inherit ]
    ]

/// `removeIconWhen` ohne Sperre.
let removeIcon (testId: string) (ariaLabel: string) (onClick: unit -> unit) = removeIconWhen false testId ariaLabel onClick

/// Der Platz eines fehlenden Pfeils in einer Liste mit `orderArrow` (erste Zeile im Sheet „Angepinnt“): gleich breit,
/// ohne Wirkung.
let orderArrowGap () : ReactElement =
    Html.span [
        prop.custom ("aria-hidden", true)
        prop.className $"inline-block shrink-0 {TouchTargets.minSize} md:min-h-[40px] md:min-w-[40px]"
    ]

/// Der Platz eines fehlenden `sheetArrow`.
let sheetArrowGap () : ReactElement =
    Html.span [
        prop.custom ("aria-hidden", true)
        prop.className $"inline-block {TouchTargets.minSize} -my-2"
    ]

/// Ein Schritt am Handy ("+20"). Hält den Fokus im Feld daneben (ADR 0005 Punkt 2), gewirkt wird
/// auf dem `click`. Am Handy 48 px, sechs passen in 360 px Breite. `locked`: gesperrt, solange der eigene Aufruf läuft
/// (Sheet „Minus ausgleichen“): `aria-disabled` (kein `disabled`, der Fokus bleibt), gedämpft, ohne Hover, ein Tipp tut
/// nichts.
let amountStepWhen (locked: bool) (testId: string) (ariaLabel: string) (text: string) (onClick: unit -> unit) =
    let lockClass = if locked then "opacity-50 cursor-not-allowed" else "cursor-pointer hover:bg-surface-hover"
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        if locked then prop.ariaDisabled true
        prop.className $"inline-flex items-center justify-center {TouchTargets.sheetMinHeight} min-w-0 rounded-lg border {Borders.default'} bg-surface-elevated font-mono text-sm tabular-nums {Colors.textPrimary} touch-manipulation {lockClass}"
        prop.onMouseDown (fun e -> e.preventDefault ())
        prop.onClick (fun _ -> if not locked then onClick ())
        prop.text text
    ]

let amountStep (testId: string) (ariaLabel: string) (text: string) (onClick: unit -> unit) =
    amountStepWhen false testId ariaLabel text onClick

/// Zustand von `rowIconAction`.
type RowIconState =
    | RowIconIdle
    /// Der eigene Aufruf läuft: der Bogen dreht, `aria-busy` und `aria-disabled`, der Fokus bleibt.
    | RowIconBusy
    /// Ein anderer Aufruf sperrt: `aria-disabled`, ein Tipp tut nichts, ohne Dämpfung.
    | RowIconLocked
    /// Gesperrt mit Grund: gedämpft und `aria-disabled`, ein Tipp ruft trotzdem `onClick`, damit der Aufrufer den Grund
    /// zeigt (Löschen einer Person mit Steckbriefen in den Einstellungen, factsheets-pqk6h). `describedBy`: die Id des
    /// Hinweises mit dem Grund (`aria-describedby`), solange er steht (`ErrorDisplay.attentionNoteSlot`).
    | RowIconBlocked of describedBy: string option

/// Ein randloses Symbol am Ende einer Listenzeile, das sofort wirkt (Pause-Symbol in der Vorschau Targets anwenden,
/// budgeting-z3we7, Skizze `docs/ux/budget/skizze-pausieren/`). Am Handy 48×48 mit Radius 12, ab md 32×32 mit Radius 8,
/// Symbol in `text-secondary`. Hover nur die Fläche `bg-surface-hover`, der Fokusrand (2 px Akzent) liegt nach innen
/// (`.row-icon-action` in `styles.css`). Busy zeigt `Icons.spinnerArc` statt des Symbols; das Label setzt der Aufrufer
/// je Zustand („<Name> wird pausiert“). Name nur über `ariaLabel`, auch als `title`.
let rowIconAction (testId: string) (ariaLabel: string) (state: RowIconState) (icon: ReactElement) (onClick: unit -> unit) =
    let stateClass =
        match state with
        | RowIconIdle -> "cursor-pointer hover:bg-surface-hover"
        | RowIconBusy -> "cursor-wait"
        | RowIconLocked -> "cursor-not-allowed"
        | RowIconBlocked _ -> "opacity-40 cursor-pointer"
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.title ariaLabel
        match state with
        | RowIconIdle -> ()
        | RowIconBusy ->
            prop.custom ("aria-busy", true)
            prop.ariaDisabled true
        | RowIconLocked -> prop.ariaDisabled true
        | RowIconBlocked describedBy ->
            prop.ariaDisabled true
            // Gesperrt, aber ein Klick zeigt den Grund: deshalb Hand-Cursor. Das Attribut sagt das Invariante 17 des
            // Layout-Sweeps, die Gesperrtes sonst ohne Hand-Cursor verlangt (Roman, 2026-12-17, design-system-mwbje).
            prop.custom ("data-blocked-reason", "")
            match describedBy with
            | Some id -> prop.ariaDescribedBy id
            | None -> ()
        prop.className (
            $"row-icon-action inline-flex shrink-0 items-center justify-center w-12 h-12 {Radius.lg} md:w-8 md:h-8 md:rounded-lg "
            + $"{Colors.textSecondary} touch-manipulation {stateClass}"
        )
        prop.onClick (fun _ ->
            match state with
            | RowIconIdle
            | RowIconBlocked _ -> onClick ()
            | RowIconBusy
            | RowIconLocked -> ())
        prop.children [
            match state with
            | RowIconBusy -> Icons.spinnerArc Icons.Row Icons.Inherit
            | RowIconIdle
            | RowIconLocked
            | RowIconBlocked _ -> icon
        ]
    ]

/// Eine Wahl über die volle Breite: Name links, Pfeil rechts, 56 px hoch, sie gilt mit dem Tipp (infrastructure-hndrc,
/// Skizze „Wer bist du?“). Für zwei bis wenige gleichrangige Antworten auf eine Frage.
let choiceRow (key: string) (testId: string) (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.key key
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.className (
            $"flex w-full min-h-14 items-center justify-between gap-3 rounded-lg border {Borders.strong} {Backgrounds.surface} px-4 py-2 "
            + $"text-left {FontSizes.emphasis} {FontWeights.semibold} {Colors.textPrimary} touch-manipulation hover:bg-surface-hover active:scale-[0.98]"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Truncate.text "" text
            Icons.chevronRight Icons.SM Icons.Default
        ]
    ]

/// Eine umrandete runde Pille neben einem Feld (budgeting-q8m4z, Skizze: „Rest“ im Sheet „Minus ausgleichen“): Rand, keine
/// Fläche, 48 px Trefferfläche am Handy, 44 px ab md. Hält wie `amountStep` den Fokus im Feld daneben, gewirkt wird auf
/// dem `click`. `locked`: gesperrt wie `amountStepWhen`.
let pillWhen (locked: bool) (testId: string) (ariaLabel: string) (text: string) (onClick: unit -> unit) =
    let lockClass = if locked then "opacity-50 cursor-not-allowed" else "cursor-pointer hover:bg-surface-hover"
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        if locked then prop.ariaDisabled true
        prop.className $"inline-flex items-center justify-center {TouchTargets.mobileMinHeight} md:min-h-11 min-w-14 rounded-full border {Borders.strong} px-3 {FontSizes.compact} {Colors.textPrimary} touch-manipulation {lockClass}"
        prop.onMouseDown (fun e -> e.preventDefault ())
        prop.onClick (fun _ -> if not locked then onClick ())
        prop.text text
    ]

let pill (testId: string) (ariaLabel: string) (text: string) (onClick: unit -> unit) = pillWhen false testId ariaLabel text onClick

// ============================================
// Block Zu verteilen (budgeting-xq9zb, Skizze „Auge führen“)
// ============================================

/// Die Form des Blocks Zu verteilen im Kopf der Budget-Seite: am PC Radius 10 px, Innenabstand 8 px oben, unten und
/// rechts, 16 px links; am Handy (`compact`) über die volle Breite, Radius 12 px, 10 px oben, unten und rechts, 16 px
/// links, der Inhalt an den Enden. 16 px zwischen Text und Knopf.
let private figureBlockShape (compact: bool) =
    if compact then "flex w-full items-center justify-between gap-4 rounded-[12px] py-2.5 pr-2.5 pl-4"
    else $"inline-flex items-center gap-4 rounded-[10px] py-2 pr-2 pl-4 {BudgetHead.rowMinHeight}"

/// Der Ton des Blocks ohne Aufforderung: Geld da (`success` 13 % Fläche, Rand `success` 45 %) oder leer (Fläche
/// `surface-elevated`, Rand `border`).
type FigureBlockTone =
    | FigureMoneyLeft
    | FigureEmpty

/// Der Block Zu verteilen ohne eigene Wirkung, Inhalt vom Aufrufer (Betrag, Bezeichnung, bei Geld da „Verteilen“ über
/// `figureAction`). Kein Knopf: die Wirkung trägt `figureAction` darin.
let figureBlock (testId: string) (compact: bool) (tone: FigureBlockTone) (children: ReactElement list) =
    let toneClass =
        match tone with
        | FigureMoneyLeft -> "border border-success/45 bg-success/13"
        | FigureEmpty -> $"border {Borders.default'} bg-surface-elevated"
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className $"{figureBlockShape compact} {toneClass}"
        prop.children children
    ]

/// Die Farbe des Betrags im Block: Grün über 0 (`success`), gedämpft bei 0 (`text-muted`), Rot unter 0 (`error`), Gelb
/// (`attention`) für ein Minus, das erwartete Einnahmen decken (budgeting-wht0m).
type FigureAmountTone =
    | FigurePositive
    | FigureZero
    | FigureNegative
    | FigureWaiting

/// Ein Pfeil „›“ hinter einem Text, der weiterführt: nur Zeichen, kein Teil des Namens (`aria-hidden`).
let private forwardMark () = Html.span [ prop.ariaHidden true; prop.text "›" ]

/// Betrag und Bezeichnung im Block Zu verteilen (budgeting-xq9zb): der Betrag Mono 600 in der Farbe von `tone`,
/// Zeilenhöhe rund 1,1 auf ganze Pixel (am PC 22 px auf 24 px, am Handy (`compact`) 24 px auf 26 px; mit 1,1 genau wäre
/// der haftende Kopf 66,19 px hoch und eine Zeile am unteren Rand stünde nach dem Scrollen um einen Bruchteil eines
/// Pixels aus dem Bild, Tasten-Sweep T7); darunter `label` 12 px in `text-primary`. `amountText` ist schon formatiert
/// (mit €).
let figureAmount (compact: bool) (tone: FigureAmountTone) (amountText: string) (label: string) =
    let size = if compact then "text-2xl leading-[26px]" else $"{FontSizes.drillAmount} leading-6"
    let color =
        match tone with
        | FigurePositive -> Colors.success
        | FigureZero -> Colors.textMuted
        | FigureNegative -> Colors.error
        | FigureWaiting -> Colors.attention
    Html.span [
        prop.className "flex flex-col items-start"
        prop.children [
            Html.span [
                prop.className $"font-mono font-semibold tabular-nums whitespace-nowrap {size} {color}"
                prop.text amountText
            ]
            Html.span [ prop.className $"{FontSizes.xs} {Colors.textPrimary} whitespace-nowrap"; prop.text label ]
        ]
    ]

/// Der Knopf im grünen Block („Verteilen“): getönt wie `SuccessTint` (budgeting-hv4t8), am PC 36 px hoch, 14 px seitlich, Radius
/// 8 px, am Handy (`compact`) 48 px hoch, 18 px seitlich, Radius 10 px. `disabled`: gesperrt (`disabled`, gedämpft, ohne
/// Hover), etwa während eines Monatswechsels.
let figureAction (testId: string) (compact: bool) (text: string) (disabled: bool) (onClick: unit -> unit) =
    let shape = if compact then "h-12 px-[18px] rounded-[10px] text-base" else "h-9 px-3.5 rounded-[8px] text-sm"
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.disabled disabled
        prop.className
            $"inline-flex shrink-0 items-center justify-center font-semibold whitespace-nowrap cursor-pointer touch-manipulation transition-all duration-200 {variantToClass SuccessTint} {shape} disabled:opacity-50 disabled:cursor-not-allowed disabled:hover:translate-y-0 disabled:hover:brightness-100"
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

/// `alertFigure` und `waitingFigure`, `toneClass` sind Kante, Fläche und Hover, `wrapClass` sagt, ob die Aufforderung umbricht.
let private promptFigure
    (toneClass: string)
    (wrapClass: string)
    (testId: string)
    (ariaLabel: string)
    (compact: bool)
    (disabled: bool)
    (onClick: unit -> unit)
    (figure: ReactElement)
    (prompt: string)
    =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.disabled disabled
        prop.className $"{figureBlockShape compact} text-left border transition-colors cursor-pointer touch-manipulation disabled:cursor-default {toneClass}"
        prop.onClick (fun _ -> onClick ())
        prop.children [
            figure
            Html.span [
                prop.className [ $"{FontSizes.xs} {Colors.textPrimary}"; wrapClass ]
                prop.children [ Html.text prompt; forwardMark () ]
            ]
        ]
    ]

/// Eine Kennzahl mit Aufforderung (budgeting-q8m4z, als Block seit budgeting-xq9zb): Zu verteilen im Minus im Kopf der
/// Budget-Seite, der ganze Block ist ein Knopf. Form wie `figureBlock` (`compact` am Handy), rote Kante auf rot getöntem
/// Grund, beim Darüberfahren kräftiger getönt wie `Danger` (`bg-error/20`); gesperrt ohne Wirkung und ohne Hover. Links
/// `figure` (`figureAmount`), rechts die Aufforderung `prompt` 12 px `text-primary` mit „›“ („Ausgleichen ›“); den Namen
/// trägt `ariaLabel` („Zu verteilen -182,90 €, ausgleichen“).
let alertFigure (testId: string) (ariaLabel: string) (compact: bool) (disabled: bool) (onClick: unit -> unit) (figure: ReactElement) (prompt: string) =
    promptFigure $"{Borders.error} {Backgrounds.errorSubtle} enabled:hover:bg-error/20" "whitespace-nowrap" testId ariaLabel compact disabled onClick figure $"{prompt} "

/// Derselbe Block in Gelb (budgeting-wht0m): das Minus decken erwartete Einnahmen. Ruhigere Kante (`attention` 45 %) als
/// `alertFigure`, rechts was noch kommt („560,00 € erwartet ›“, `expected` ist der formatierte Betrag). Fehlt dem Kopf der
/// Platz (fünfstellige Beträge bei 320, 768 und 1440 px), bricht es nach dem Betrag um, sonst liefe der Kopf über.
let waitingFigure (testId: string) (ariaLabel: string) (compact: bool) (disabled: bool) (onClick: unit -> unit) (figure: ReactElement) (expected: string) =
    let unbroken = expected.Replace (" ", "\u00a0")
    promptFigure
        $"border-attention/45 {Backgrounds.attentionSubtle} enabled:hover:bg-attention/20"
        "text-right"
        testId
        ariaLabel
        compact
        disabled
        onClick
        figure
        $"{unbroken} erwartet\u00a0"

/// Die Klassen einer Zeile `von` oder `nach`, wählbar oder fest: Text und Betrag brechen um.
let private sideRowClass =
    $"flex w-full items-center justify-between gap-3 {TouchTargets.sheetMinHeight} rounded-lg border {Borders.default'} bg-surface-card px-3 py-2 text-left"

/// Eine wählbare Zeile `von` oder `nach`: öffnet die Auswahl der Gegenseite.
let sideRow (testId: string) (ariaLabel: string) (expanded: bool) (onClick: unit -> unit) (children: ReactElement list) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.ariaExpanded expanded
        prop.className $"{sideRowClass} cursor-pointer touch-manipulation hover:bg-surface-hover"
        prop.onClick (fun _ -> onClick ())
        prop.children children
    ]

/// Dieselbe Zeile fest, ohne Auswahl.
let sideRowFixed (testId: string) (children: ReactElement list) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className sideRowClass
        prop.children children
    ]

/// Der Name einer Stelle als Knopf zurück nach Hause, etwa der Monat. `away` heißt: gerade woanders,
/// dann trägt er den Akzent (ADR 0087: Navigation). Die feste Breite hält die Pfeile daneben an ihrem Platz.
let private homeLabelIn (width: string) (testId: string) (ariaLabel: string) (away: bool) (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.className $"""inline-flex items-center justify-center {width} {TouchTargets.minHeight} md:min-h-[36px] text-sm font-semibold whitespace-nowrap cursor-pointer touch-manipulation rounded-md hover:bg-surface-hover {if away then Colors.accent else Colors.textPrimary}"""
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

let homeLabel (testId: string) (ariaLabel: string) (away: bool) (text: string) (onClick: unit -> unit) =
    homeLabelIn "w-36" testId ariaLabel away text onClick

/// Schmal für ein kurzes Wort wie "Nov 2026": der Kopf der Budget-Seite am Handy (budgeting-m3x7f, Skizze).
let homeLabelCompact (testId: string) (ariaLabel: string) (away: bool) (text: string) (onClick: unit -> unit) =
    homeLabelIn "w-16" testId ariaLabel away text onClick

// ============================================
// Zeile Monatserster und leiser Textknopf (budgeting-m3x7f, als Zeile seit budgeting-xq9zb)
// ============================================

/// Zustand eines Eintrags, der noch etwas zu tun hat: offen (Gelb, braucht dich) oder aktiv (Filter oder Vorschau
/// gerade offen, Akzent wie der aktive Chip).
type DueState =
    | DueOpen
    | DueActive

/// Das Aussehen eines Eintrags je Zustand und Gerät (siehe `dueEntry`).
let private dueFaceClass (state: DueState) (compact: bool) =
    match state, compact with
    | DueActive, _ -> "h-[30px] rounded-[15px] border px-3 bg-accent/12 border-accent text-accent group-hover:bg-accent/20"
    | DueOpen, false -> "h-[30px] rounded-[15px] border px-3 bg-attention/14 border-attention/50 text-attention group-hover:bg-attention/20"
    // Am Handy kein Hover-Wechsel: nach dem Tippen bliebe `text-primary` stehen, bis woanders getippt wird.
    | DueOpen, true -> "text-attention md:group-hover:text-text-primary"

/// Ein Eintrag der Zeile Monatserster, der etwas zu tun hat („28 Targets prüfen“). Am PC eine Pille 30 px hoch, Radius
/// 15 px, 12 px seitlich, 13 px Schrift: offen Fläche `attention` 14 %, Rand `attention` 50 %, Schrift `attention`;
/// aktiv Fläche `accent` 12 %, Rand und Schrift `accent`. Am Handy (`compact`) offen ein Textknopf 13 px in `attention`
/// ohne Fläche, aktiv dieselbe Pille wie am PC; die Trefferfläche ist dort 48 px hoch. `title`: ein Tooltip, etwa die
/// Meldung, wenn die Zahl nicht lesbar ist; `ariaLabel`: der Name, wenn der sichtbare Text nicht reicht. Endet `text` auf
/// „ ›“ (die Kurzform am Handy), steht der Pfeil als eigenes Zeichen mit `aria-hidden`: der Name bleibt der Text ohne Pfeil.
let dueEntry
    (testId: string)
    (compact: bool)
    (title: string option)
    (ariaLabel: string option)
    (state: DueState)
    (text: string)
    (onClick: unit -> unit)
    =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.custom ("data-state", (match state with DueActive -> "active" | DueOpen -> "open"))
        match title with
        | Some t -> prop.title t
        | None -> ()
        match ariaLabel with
        | Some t -> prop.ariaLabel t
        | None -> ()
        prop.className (
            "group inline-flex shrink-0 items-center cursor-pointer touch-manipulation"
            + (if compact then $" {TouchTargets.mobileMinHeight}" else "")
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [
                prop.className $"inline-flex items-center whitespace-nowrap {FontSizes.compact} transition-colors {dueFaceClass state compact}"
                prop.children [
                    if text.EndsWith " ›" then
                        Html.text (text.Substring(0, text.Length - 2))
                        // In `inline-flex` fiele ein Leerzeichen am Textende weg; der Abstand kommt als Rand.
                        Html.span [ prop.ariaHidden true; prop.className "ml-1"; prop.text "›" ]
                    else
                        Html.text text
                ]
            ]
        ]
    ]

/// Ein erledigter Eintrag der Zeile Monatserster („✓ Targets geprüft“): 13 px in `text-secondary`, kein Knopf, tut
/// nichts. Am Handy (`compact`) so hoch wie ein Eintrag mit Trefferfläche, damit die Zeile nicht springt.
let dueDone (testId: string) (compact: bool) (title: string option) (text: string) =
    Html.span [
        prop.custom ("data-testid", testId)
        prop.custom ("data-state", "done")
        match title with
        | Some t -> prop.title t
        | None -> ()
        prop.className (
            $"inline-flex shrink-0 items-center whitespace-nowrap {FontSizes.compact} {Colors.textSecondary}"
            + (if compact then $" {TouchTargets.mobileMinHeight}" else "")
        )
        prop.text text
    ]

/// Ein randloser Knopf mit ×, der etwas ausblendet (am Handy „Monatserster ausblenden“ statt „Ausblenden“): 48 × 48 px,
/// Symbol in `text-muted`, beim Darüberfahren `text-primary`, Name nur über `ariaLabel` (auch als `title`). Kein
/// Herausnehmen aus einer Liste (dafür `removeIcon`) und kein Löschen.
let hideIcon (testId: string) (ariaLabel: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.title ariaLabel
        prop.className
            $"inline-flex shrink-0 items-center justify-center {TouchTargets.minSize} rounded-md {Colors.textMuted} cursor-pointer touch-manipulation hover:bg-surface-hover hover:text-text-primary"
        prop.onClick (fun _ -> onClick ())
        prop.children [ Icons.x Icons.SM Icons.Inherit ]
    ]

/// Gemeinsamer Kern von `quietText`, `quietTextFor` und `quietToggle`: Textknopf ohne Rand und Fläche, 12 px gedämpft,
/// Trefferfläche 48 × 48 px am Handy (auch ein kurzes Wort wie "Heute", ledger-at63w), 36 px hoch ab md. `nowrap`: der
/// Text bricht nicht um und der Knopf schrumpft nicht in einer Reihe.
/// Die Schrift eines leisen Textknopfs: gedämpft oder noch leiser (`muted`).
let private quietColor (muted: bool) = if muted then Colors.textMuted else Colors.textSecondary

let private textButtonIn (muted: bool) (nowrap: bool) (testId: string) (ariaLabel: string option) (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        match ariaLabel with
        | Some label -> prop.ariaLabel label
        | None -> ()
        prop.className (
            $"inline-flex items-center justify-center min-h-[48px] min-w-[48px] md:min-h-9 md:min-w-0 px-1 -mr-1 text-xs cursor-pointer touch-manipulation {quietColor muted} hover:text-text-primary transition-colors"
            + (if nowrap then " shrink-0 whitespace-nowrap" else "")
        )
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

let private textButton = textButtonIn false

/// Ein leiser Textknopf, 12 px gedämpft, ohne Rand und Fläche ("Heute" am Datum beim Erfassen).
let quietText (testId: string) (text: string) (onClick: unit -> unit) = textButton false testId None text onClick

/// `quietText` als Schalter zwischen zwei Ständen, der in einer Reihe nicht umbricht und nicht schrumpft: „Alle Gruppen
/// aufklappen“ und „Alle Gruppen zuklappen“ im Kopf eines Reports (budgeting-ys1w7). Den Stand sagt allein der Text,
/// den der Aufrufer nach dem Stand setzt, ohne `aria-expanded` und `aria-pressed` (wie `pinToggle`).
let quietToggle (testId: string) (text: string) (onClick: unit -> unit) = textButton true testId None text onClick

/// Ein kurzer Textlink im Akzent in einer Zeile mit fester Höhe („Heute zeigen“ neben dem Stichtag im Report „Vermögen“,
/// ledger-xk67j): 12 px, die Trefferfläche ragt unsichtbar über die Zeile hinaus. Ohne Bedarf (`isShown` falsch) steht er
/// ausgeblendet da und liegt nicht in der Tab-Folge.
let inlineAccentLink (testId: string) (text: string) (isShown: bool) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.className (
            "relative cursor-pointer text-xs text-accent before:absolute before:-inset-x-2 before:-inset-y-3.5 before:content-['']"
            + (if isShown then "" else " hidden")
        )
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

/// `quietText` noch leiser in `text-muted`: „Ausblenden“ der Zeile Monatserster am PC (budgeting-xq9zb, Skizze). Das
/// Paar zu `quietMutedLink`: `quietMutedText` ist ein Knopf am Ende einer Zeile, zentriert, ohne Unterstreichung;
/// `quietMutedLink` ein Link unten in einem Panel, links ausgerichtet und unterstrichen.
let quietMutedText (testId: string) (text: string) (onClick: unit -> unit) =
    textButtonIn true false testId None text onClick

/// Ton von `rowTextButton`.
type RowTextTone =
    /// `text-muted` ohne Rand („Keiner nötig“).
    | RowMuted
    /// `text-secondary` ohne Rand („Zurückholen“: der Akzent bleibt der Hauptaktion, §2).
    | RowSecondary
    /// Rand `border` mit Radius 8 px, Text im Akzent („+ Steckbrief“: legt an, die Hauptaktion der Zeile).
    | RowOutlinedAccent
    /// Halbfett im Akzent ohne Rand, 48 px bis 1023 px wie im Sheet („Umkehren“, „Nur bei 8,99 €“, „Alle in … im
    /// Kassenbuch“, categorization-k57rh).
    | RowAccent

/// Kleiner Textknopf am Ende einer Zeile im Eingangskorb der Steckbriefe (factsheets-rxszj, Skizze `Main.dc.html`:
/// 32 px hoch ab `md`, 12 px, am Handy 48 px). `ariaLabel` nennt, worauf er wirkt, weil derselbe Text je Zeile steht.
/// `busy`: der Aufruf läuft, `aria-busy` und `aria-disabled`, gedämpft, ohne Hover, ein Tipp tut nichts.
let rowTextButton (tone: RowTextTone) (testId: string) (ariaLabel: string) (busy: bool) (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        if busy then prop.ariaBusy true
        if busy then prop.ariaDisabled true
        prop.className (
            (match tone with
             | RowAccent -> $"inline-flex items-center {TouchTargets.sheetMinHeight} px-1 {FontSizes.xs} font-semibold {Colors.accent} whitespace-nowrap touch-manipulation"
             | RowMuted | RowSecondary | RowOutlinedAccent ->
                $"inline-flex {TouchTargets.minHeight} shrink-0 items-center whitespace-nowrap md:h-8 {FontSizes.xs} touch-manipulation ")
            + (match tone with
               | RowAccent -> ""
               | RowMuted -> $"px-2 {Colors.textMuted}"
               | RowSecondary -> $"px-2 {Colors.textSecondary}"
               | RowOutlinedAccent -> $"{Radius.tileSmall} border {Borders.default'} px-2.5 {Colors.accent}")
            + (if busy then " opacity-50 cursor-wait"
               else
                   match tone with
                   | RowAccent -> ""
                   | RowMuted | RowSecondary -> " cursor-pointer hover:text-text-primary"
                   | RowOutlinedAccent -> " cursor-pointer hover:bg-surface-hover")
        )
        prop.onClick (fun _ -> if not busy then onClick ())
        prop.text text
    ]

/// Ein leiser Textknopf im Akzent, 12 px, ohne Rand und Fläche: „Bearbeiten“ im Kopf des Blocks „Angepinnt“
/// (budgeting-w9yt4, Prototyp Version 17 `.xs.c-acc`). Er führt in die Auswahl, ist also Auswahl/Navigation (ADR 0087
/// Punkt 2). Trefferfläche 48 px am Handy; der negative Rand hält den Abschnittskopf so hoch wie ohne Knopf. Normaler
/// Buchstabenabstand, auch im gesperrten Abschnittskopf.
let private quietAccent (placeClass: string) (testId: string) (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.className (
            $"inline-flex items-center justify-center {TouchTargets.minSize} md:min-h-9 md:min-w-0 -my-4 md:-my-2.5 px-1 text-xs tracking-normal cursor-pointer touch-manipulation {Colors.accent} hover:text-text-primary transition-colors"
            + placeClass
        )
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

let quietAccentText (testId: string) (text: string) (onClick: unit -> unit) = quietAccent " -mr-1" testId text onClick

/// `quietAccentText` am Anfang einer eigenen Zeile, ohne den Ausgleich am rechten Rand: die Links zu den erwarteten Einnahmen
/// in „Minus ausgleichen“ (budgeting-wht0m).
let quietAccentTextStart (testId: string) (text: string) (onClick: unit -> unit) = quietAccent "" testId text onClick

/// `quietAccentText` unterstrichen, als Textlink zwischen anderen: „Alle“ und „Keine“ in der Kategorienauswahl eines
/// Reports (Skizze budgeting-jjy6p, Board E).
let quietAccentLink (testId: string) (text: string) (onClick: unit -> unit) = quietAccent " -mr-1 underline" testId text onClick

/// Ein leiser Textlink, 12 px `text-muted`, unterstrichen, ohne Rand und Fläche, links ausgerichtet: „31 gelöschte
/// Buchungen zeigen“ unten in der Übersicht im Panel des Kassenbuchs (Skizze „Kassenbuch am PC“, ledger-rd7gb). Leiser
/// als `quietText`: er führt zu etwas, das man selten braucht. Trefferfläche 48 px am Handy, 36 px ab md.
let quietMutedLink (testId: string) (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.className (
            $"inline-flex self-start items-center min-h-[48px] md:min-h-9 -my-2 text-left text-xs underline cursor-pointer touch-manipulation {Colors.textMuted} hover:text-text-secondary transition-colors"
        )
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

/// `quietText` mit `ariaLabel`, wenn derselbe Text mehrfach auf der Seite steht und erst das Label sagt, worauf er
/// wirkt ("Umbenennen" je Gruppe der Seite Kategorien). Der Akzent bleibt der Hauptaktion (Styleguide §2, §7.14,
/// Entscheidung Roman im Review-Lauf 89db34b6..3122aa3d, Abweichung von Prototyp Version 17).
let quietTextFor (testId: string) (ariaLabel: string) (text: string) (onClick: unit -> unit) =
    textButton false testId (Some ariaLabel) text onClick

// ============================================
// Hero Button
// ============================================

/// Klassen des Hero-Knopfs: Akzent gefüllt, Text dunkel (`bg-app`), Glow der Hauptaktion (ADR 0087).
/// Eine Variante; der frühere `heroTeal` ist hier aufgegangen.
let heroClass =
    $"group relative px-12 py-5 rounded-xl {Backgrounds.accent} {Colors.onAccent} {Colors.onAccentSvg} font-bold text-lg md:text-xl font-display {Glows.accentLg} {Glows.accentHoverLg} hover:scale-105 transition-all duration-300"

/// Large hero button with prominent glow effect for main CTAs
/// Use sparingly - typically one per page for the primary action
let hero (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.className heroClass
        prop.onClick (fun _ -> onClick())
        prop.children [
            Html.span [ prop.text text ]
        ]
    ]

/// Hero button with icon (icon appears before text)
let heroWithIcon (text: string) (icon: ReactElement) (onClick: unit -> unit) =
    Html.button [
        prop.className heroClass
        prop.onClick (fun _ -> onClick())
        prop.children [
            Html.div [
                prop.className "flex items-center gap-3"
                prop.children [
                    icon
                    Html.span [ prop.text text ]
                ]
            ]
        ]
    ]

/// Ein Pfeil für die Reihenfolge an einer Listenzeile (Seite Kategorien, Prototyp Version 17): schlichter Knopf ohne
/// Rand mit Chevron in `text-secondary`, am Handy 48 px Trefferfläche, ab md 40 px wie im Prototyp. Ohne Wirkung
/// (`enabled = false`, erste Zeile nach oben, letzte nach unten) gedämpft (`opacity-40`), `aria-disabled`, ohne
/// Hover; er behält den Fokus.
let orderArrow (testId: string) (ariaLabel: string) (icon: ReactElement) (enabled: bool) (onClick: unit -> unit) =
    let orderArrowState =
        match enabled with
        | true -> "cursor-pointer hover:bg-surface-hover hover:text-text-primary"
        | false -> "opacity-40 cursor-default"
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.title ariaLabel
        if not enabled then prop.ariaDisabled true
        prop.className $"inline-flex shrink-0 items-center justify-center {TouchTargets.minSize} md:min-h-[40px] md:min-w-[40px] rounded-md {Colors.textSecondary} touch-manipulation {orderArrowState}"
        prop.onClick (fun _ -> if enabled then onClick ())
        prop.children [ icon ]
    ]

/// Eine Listenzeile mit Namen und Pfeilen für die Reihenfolge (Seite Kategorien, budgeting-sn2sn): links der Name als
/// Knopf, der das Formular öffnet (mindestens 48 px hoch, gekürzt mit `title`), rechts hoch und runter mit 8 px
/// Abstand (§7.15); `canUp`/`canDown` falsch dämpft den Pfeil ohne Wirkung (`orderArrow`). Am PC
/// verschiebt eine Taste auf dem Namen (`onKeyDown`, etwa Alt+↑/↓). Die Linie zwischen Zeilen fällt an der letzten
/// weg.
let orderNameRow
    (key: string)
    (testId: string)
    (ariaLabel: string)
    (name: string)
    (onClick: unit -> unit)
    (onKeyDown: Browser.Types.KeyboardEvent -> unit)
    (canUp: bool)
    (canDown: bool)
    (onUp: unit -> unit)
    (onDown: unit -> unit)
    =
    Html.div [
        prop.key key
        prop.custom ("data-testid", testId)
        prop.className "flex items-center pr-1 border-b border-border-subtle last:border-b-0 hover:bg-surface-hover"
        prop.children [
            Html.button [
                prop.type' "button"
                prop.custom ("data-testid", $"{testId}-name")
                prop.ariaLabel ariaLabel
                prop.className "flex flex-1 min-w-0 items-center text-left pl-4 pr-2 py-3 min-h-[48px] cursor-pointer touch-manipulation"
                prop.onClick (fun _ -> onClick ())
                prop.onKeyDown onKeyDown
                prop.children [ Truncate.text $"block {ListRoles.primary}" name ]
            ]
            Html.div [
                prop.className "flex shrink-0 items-center gap-2"
                prop.children [
                    orderArrow $"{testId}-up" $"{name} nach oben" (chevronUp SM Default) canUp onUp
                    orderArrow $"{testId}-down" $"{name} nach unten" (chevronDown SM Default) canDown onDown
                ]
            ]
        ]
    ]

// ============================================
// Schwebender Knopf (Prototyp Version 17 `.fab`, ledger-s1weh)
// ============================================

/// Der schwebende Knopf „+ Buchung“ am Handy: rund, 52 px hoch, Symbol 20 px. Gefüllt im Akzent ist er die
/// Hauptaktion der Ansicht. `quiet`: Grund `surface-elevated`, Rand und Schrift im Akzent, ohne Glow, wenn die
/// Ansicht schon eine Hauptaktion hat (Styleguide §7.14). Die Lage (`fixed`) setzt der Aufrufer.
let fab (testId: string) (text: string) (ariaLabel: string) (quiet: bool) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.custom ("data-quiet", (if quiet then "true" else "false"))
        prop.ariaLabel ariaLabel
        prop.className (
            $"inline-flex items-center gap-1.5 h-[52px] px-[18px] rounded-full {FontSizes.body} {FontWeights.semibold} "
            + "touch-manipulation transition-transform active:scale-[0.98] "
            + if quiet then $"{Backgrounds.surface} border {Borders.accent} {Colors.accent}"
              else $"{Backgrounds.accent} {Colors.onAccent} {Colors.onAccentSvg} {Glows.accent}"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            plus SM (if quiet then Accent else Default)
            Html.span [ prop.text text ]
        ]
    ]

/// Der Knopf am Ende einer Tastenleiste, der die übrigen Kürzel in einer zweiten Zeile aufklappt (ledger-dxxj7, Skizze
/// „Kassenbuch am PC“): „<label> ▾“, offen „<label> ▴“, ab `md` 28 px hoch, seitlich 10 px, Radius 6 px
/// (`Radius.keyHint`), Rand `border` ohne Fläche, 12 px in `text-secondary`, Hover `bg-surface-hover`. Der Name ist der
/// sichtbare Text („Alle Kürzel“), das Dreieck ist nur Bild (`aria-hidden`), den Stand sagt `aria-expanded`. Kein
/// Popover, kein Fokusfang.
let keyHintToggle (testId: string) (label: string) (expanded: bool) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaExpanded expanded
        prop.className (
            $"inline-flex shrink-0 items-center gap-1 {TouchTargets.mobileMinHeight} md:min-h-0 md:h-7 px-2.5 {Radius.keyHint} border " +
            $"{Borders.default'} text-xs {Colors.textSecondary} whitespace-nowrap cursor-pointer transition-colors " +
            "touch-manipulation hover:bg-surface-hover hover:text-text-primary"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [ prop.text label ]
            Html.span [ prop.ariaHidden true; prop.text (if expanded then "▴" else "▾") ]
        ]
    ]
