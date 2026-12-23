module Client.DesignSystem.PageHeader

open Feliz
open Client.DesignSystem.Tokens

// ============================================
// PageHeader Design System Component
// ============================================
//
// A responsive page header with title, optional subtitle,
// and action slots. Stacks on mobile, row on desktop.

/// Title style options
type TitleStyle =
    | Standard
    /// Schlank für Listen-Seiten (ADR 0049): 20px, 600, ohne Verlauf
    | Calm

/// Header configuration
type Props = {
    Title: string
    Subtitle: string option
    /// Der Untertitel steht erst ab `md` (Tab „Regeln“ im Kassenbuch: der Prototyp zeigt ihn nur am PC).
    SubtitleDesktopOnly: bool
    /// Ein Untertitel mit eigenem Aufbau statt `Subtitle` (Kassenbuch am PC, ledger-cnaz3: „Alle Konten · Saldo“ mit
    /// dem Saldo in Mono). Steht in derselben Zeile mit denselben Klassen; gewinnt gegen `Subtitle`.
    SubtitleView: ReactElement option
    Actions: ReactElement list
    TitleStyle: TitleStyle
}

let defaultProps = {
    Title = ""
    Subtitle = None
    SubtitleDesktopOnly = false
    SubtitleView = None
    Actions = []
    TitleStyle = Standard
}

/// Titelklassen je Stil
let titleClass (style: TitleStyle) : string =
    match style with
    | Standard ->
        "text-2xl md:text-4xl font-bold font-display text-text-primary"
    | Calm ->
        "text-xl font-semibold font-display text-text-primary"

/// Untertitelklassen je Stil
let subtitleClass (style: TitleStyle) : string =
    match style with
    | Calm -> "text-text-muted mt-0.5 text-xs"
    | _ -> "text-text-muted mt-1 text-sm md:text-base"

/// Containerklassen je Stil: Calm hält Titel und Aktionen immer in einer Zeile
let containerClass (style: TitleStyle) : string =
    match style with
    | Calm -> "flex flex-row justify-between items-center gap-3 mb-4 animate-fade-in"
    | _ -> "flex flex-col sm:flex-row sm:justify-between sm:items-center gap-4 animate-fade-in"

/// Der Titel nur für den Screenreader: die Seite braucht eine `h1`, die Navigation nennt sie schon.
let screenReaderTitle (title: string) =
    Html.h1 [ prop.className "sr-only"; prop.text title ]

/// Full page header with configurable props
let view (props: Props) =
    let titleClass = titleClass props.TitleStyle

    Html.div [
        prop.className (containerClass props.TitleStyle)
        prop.children [
            // Ein langes Wort im Titel bricht um, statt die Aktionen aus dem Bild zu schieben (infrastructure-nx14s).
            Html.div [
                prop.className "min-w-0"
                prop.children [
                    Html.h1 [
                        prop.className $"{titleClass} hyphens-auto break-words"
                        prop.text props.Title
                    ]
                    match props.SubtitleView, props.Subtitle with
                    | Some view, _ ->
                        Html.p [
                            prop.className (
                                subtitleClass props.TitleStyle + (if props.SubtitleDesktopOnly then " hidden md:block" else "")
                            )
                            prop.children [ view ]
                        ]
                    | None, Some subtitle ->
                        Html.p [
                            prop.className (
                                subtitleClass props.TitleStyle + (if props.SubtitleDesktopOnly then " hidden md:block" else "")
                            )
                            prop.text subtitle
                        ]
                    | None, None -> Html.none
                ]
            ]
            if not props.Actions.IsEmpty then
                Html.div [
                    prop.className "flex shrink-0 gap-2"
                    prop.children props.Actions
                ]
        ]
    ]

/// Simple header with just title
let simple (title: string) =
    view { defaultProps with Title = title }

/// Header with title and subtitle
let withSubtitle (title: string) (subtitle: string) =
    view { defaultProps with Title = title; Subtitle = Some subtitle }

/// Full header with actions
let withActions (title: string) (subtitle: string option) (actions: ReactElement list) =
    view { defaultProps with Title = title; Subtitle = subtitle; Actions = actions }

/// Schlanker Kopf für Listen-Seiten: Titel, gedämpfter Untertitel, Aktionen rechts
let calm (title: string) (subtitle: string option) (actions: ReactElement list) =
    view { defaultProps with Title = title; Subtitle = subtitle; Actions = actions; TitleStyle = Calm }

// ============================================
// Kopf eines Orts und einer Unterseite (Prototyp Version 17 `top`, `.top`, `.back`, design-system-k6kfw)
// ============================================

/// „Zurück“ mit Pfeil nach links im Kopf einer Unterseite (Prototyp `.back`): Text 14 px in `text-secondary`,
/// am Handy 48 px hoch (Styleguide §7.15), am PC 44 px. `ariaLabel` nennt das Ziel, etwa „Zurück zum Budget“.
let private backButtonWith (text: string) (ariaLabel: string option) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", "page-back")
        match ariaLabel with
        | Some label -> prop.ariaLabel label
        | None -> ()
        prop.className (
            $"-ml-1 inline-flex shrink-0 items-center gap-1 pr-2 {FontSizes.sm} {Colors.textSecondary} "
            + $"{TouchTargets.mobileMinHeight} md:min-h-11 hover:text-text-primary"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Client.DesignSystem.Icons.arrowLeft Client.DesignSystem.Icons.SM Client.DesignSystem.Icons.Default
            Html.span [ prop.text text ]
        ]
    ]

let backButtonFor (ariaLabel: string option) (onClick: unit -> unit) = backButtonWith "Zurück" ariaLabel onClick

/// „Zurück“ mit dem Namen des Ausgangspunkts statt „Zurück“ („‹ Budget“, „‹ Steckbriefe“), sonst wie `backButtonFor`.
/// Nach einem Sprung zwischen Budget, Steckbriefen und Kassenbuch (factsheets-zpdet); `ariaLabel` nennt das Ziel
/// („Zurück zum Budget“, `Types.backLabel`).
let backButtonNamed (name: string) (ariaLabel: string) (onClick: unit -> unit) = backButtonWith name (Some ariaLabel) onClick

let backButton (onClick: unit -> unit) = backButtonFor None onClick

/// Symbolknopf im Kopf (Prototyp `.icon`): Symbol 22 px, am Handy 48 × 48 px (Styleguide §7.15), am PC 44 × 44 px.
let iconButton (ariaLabel: string) (icon: Client.DesignSystem.Icons.IconSize -> Client.DesignSystem.Icons.IconColor -> ReactElement) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.ariaLabel ariaLabel
        prop.className (
            $"{TouchTargets.mobileSquare} md:h-11 md:w-11 shrink-0 grid place-items-center {Radius.sm} "
            + $"{Colors.textSecondary} hover:bg-surface-hover hover:text-text-primary touch-manipulation"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [ icon Client.DesignSystem.Icons.Tab Client.DesignSystem.Icons.Default ]
    ]

/// Symbolknopf im Kopf mit Laufzustand (ledger-gy77x, „Jetzt spiegeln“ im Kassenbuch): sieht aus wie `iconButton`.
/// Solange `busy` gilt, dreht ein Spinner statt des Symbols, der Knopf trägt `aria-busy` und `aria-disabled` und
/// tut beim Tipp nichts. Er setzt kein `disabled`, damit der Fokus bleibt (wie `Button.IsBusy`).
let iconButtonBusy
    (ariaLabel: string)
    (icon: Client.DesignSystem.Icons.IconSize -> Client.DesignSystem.Icons.IconColor -> ReactElement)
    (busy: bool)
    (onClick: unit -> unit)
    =
    Html.button [
        prop.type' "button"
        prop.ariaLabel ariaLabel
        if busy then prop.ariaBusy true
        if busy then prop.ariaDisabled true
        prop.className (
            $"{TouchTargets.mobileSquare} md:h-11 md:w-11 shrink-0 grid place-items-center {Radius.sm} "
            + $"{Colors.textSecondary} touch-manipulation "
            + (if busy then "cursor-wait" else "hover:bg-surface-hover hover:text-text-primary")
        )
        prop.onClick (fun _ -> if not busy then onClick ())
        prop.children [
            if busy then Html.span [ prop.className "proto-spinner" ]
            else icon Client.DesignSystem.Icons.Tab Client.DesignSystem.Icons.Default
        ]
    ]

/// Der gemeinsame Aufbau von `top` und `topAboveTabs`, `aboveTabs`: ohne Abstand nach unten.
let private topWith (aboveTabs: bool) (titleId: string option) (back: ReactElement option) (title: string) (subtitle: string option) (actions: ReactElement list) =
    Html.div [
        prop.custom ("data-testid", "page-top")
        prop.className (if aboveTabs then "flex items-center gap-2 min-w-0" else "flex items-center gap-2 mb-3 min-w-0")
        prop.children [
            match back with
            | Some b -> b
            | None -> Html.none
            Html.div [
                prop.className "flex-1 min-w-0"
                prop.children [
                    Html.h1 [
                        match titleId with
                        | Some id -> prop.custom ("data-testid", id)
                        | None -> ()
                        prop.className $"{FontSizes.placeTitle} {FontWeights.semibold} {Fonts.display} {Colors.textPrimary} truncate"
                        prop.title title
                        prop.text title
                    ]
                    match subtitle with
                    | Some s -> Html.p [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text s ]
                    | None -> Html.none
                ]
            ]
            if not actions.IsEmpty then
                // 8 px zwischen Zielen (Styleguide §7.15).
                Html.div [ prop.className $"flex shrink-0 items-center {Spacing.sm}"; prop.children actions ]
        ]
    ]

/// Der Kopf eines Orts oder einer Unterseite (Prototyp `.top`): optional „Zurück“, Titel 20 px in der
/// Display-Schrift, darunter optional ein Untertitel 12 px gedämpft, rechts die Aktionen.
let top (back: ReactElement option) (title: string) (subtitle: string option) (actions: ReactElement list) =
    topWith false None back title subtitle actions

/// Wie `top`, der Titel trägt eine `data-testid`.
let topNamed (titleId: string) (back: ReactElement option) (title: string) (actions: ReactElement list) =
    topWith false (Some titleId) back title None actions

/// `top` direkt über einer Tab-Leiste (Seite Reports, ledger-xk67j): nur der Titel, ohne Abstand nach unten, den setzt
/// die Hülle um Titel und Tabs.
let topAboveTabs (title: string) =
    topWith true None None title None []
