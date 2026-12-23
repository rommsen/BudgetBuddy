/// Die Filter-Chip-Leiste (ledger-j8xq4, Handoff "Grundlage, die für alle Screens
/// gilt": Kontostände, sticky Chipleiste, Summenzeile, Liste). Ein Chip ist zwei
/// echte Knöpfe in einem Rahmen, kein Knopf-im-Knopf: einer öffnet die Auswahl
/// (oder kippt einen Ein/Aus-Filter wie "Zu prüfen"), der andere entfernt den
/// Filter ("×", nur wenn aktiv und entfernbar). Reihenfolge und Aktivzustand
/// entscheidet der Aufrufer (`Components.Ledger.Types.fixedChipOrder`):
/// diese Datei kennt nur die Darstellung eines einzelnen Chips.
module Client.DesignSystem.ChipBar

open Feliz
open Client.DesignSystem.Tokens

type ChipProps = {
    Label: string
    IsActive: bool
    OnClick: unit -> unit
    /// `Some` macht den Chip entfernbar (das "×"); `None` für Chips ohne eigenen
    /// Filterwert, z. B. "Zu prüfen" (ein Ein/Aus-Schalter, kein eigener Filter).
    OnRemove: (unit -> unit) option
}

let private chipContainerClassName (isActive: bool) : string =
    // Ohne eigenen Innenabstand: die Knöpfe füllen die Pille bis an den Rand, so liegt ihr
    // Fokus-Ring (`.filter-chip`, `styles.css`) auf dem Rand statt mit Abstand daneben
    // (design-system-w7c2h). Den Abstand zum Text tragen die Knöpfe selbst.
    let baseClasses = "filter-chip inline-flex items-center gap-1.5 shrink-0 rounded-full whitespace-nowrap"
    if isActive then
        $"{baseClasses} bg-accent/10 border border-accent"
    else
        $"{baseClasses} {Backgrounds.dark} border {Borders.default'}"

/// Innenabstand des Labels: außen 14 px bis an den Rand der Pille. Folgt ein "×", bleiben rechts
/// 10 px, den Rest bis zum Rand trägt das "×" (`pr-3.5`). So bleiben die Maße wie vor
/// design-system-w7c2h, als die Pille selbst 4 px Innenabstand hatte.
let private chipLabelPadding (hasRemove: bool) : string =
    if hasRemove then "pl-3.5 pr-2.5" else "px-3.5"

let private chipLabelClassName (isActive: bool) (hasRemove: bool) : string =
    // Die Mindesthöhe sitzt hier, am Knopf: nur er nimmt den Klick an. `rounded-full` auch hier,
    // nicht nur am Rahmen: der Fokus-Ring (`*:focus-visible`) folgt der Rundung des fokussierten
    // Knopfs, ohne sie stünde ein eckiger Ring um die Pille (design-system-k4f9t).
    let baseClasses = $"inline-flex items-center rounded-full {TouchTargets.minHeight} {chipLabelPadding hasRemove} md:py-1.5 text-xs font-semibold text-left"
    if isActive then $"{baseClasses} {Colors.accent}" else $"{baseClasses} {Colors.textSecondary}"

/// Ein Chip mit Zusätzen (ledger-cnaz3, Prototyp Version 17 `.fbar .chip`): `count` steht klein in Mono hinter dem
/// Text, gedämpft, im aktiven Chip im Akzent („Zu prüfen 4“); `chevron` setzt einen Pfeil ▾ dahinter, wenn der Chip
/// eine Auswahl öffnet („Kategorie ▾“).
/// `testId` steht an der Pille, `user` als `data-user` daneben, wenn mehrere Chips dieselbe Kennung tragen.
let chipWith (testId: string option) (user: string option) (count: int option) (chevron: bool) (props: ChipProps) : ReactElement =
    Html.div [
        match testId with
        | Some id -> prop.custom ("data-testid", id)
        | None -> ()
        match user with
        | Some id -> prop.custom ("data-user", id)
        | None -> ()
        prop.className (chipContainerClassName props.IsActive)
        prop.children [
            Html.button [
                prop.type' "button"
                prop.className (chipLabelClassName props.IsActive (props.IsActive && props.OnRemove.IsSome) + " gap-1")
                prop.ariaPressed props.IsActive
                prop.onClick (fun _ -> props.OnClick ())
                prop.children [
                    Html.span [ prop.text props.Label ]
                    match count with
                    | Some n ->
                        Html.span [
                            prop.custom ("data-testid", "chip-count")
                            prop.className (
                                $"{Fonts.mono} {FontSizes.microPlus} font-normal "
                                + (if props.IsActive then Colors.accent else Colors.textMuted)
                            )
                            prop.text (string n)
                        ]
                    | None -> ()
                    if chevron then Icons.chevronDown Icons.XS (if props.IsActive then Icons.Accent else Icons.Muted)
                ]
            ]
            match props.OnRemove with
            | Some onRemove when props.IsActive ->
                Html.button [
                    prop.type' "button"
                    prop.ariaLabel $"{props.Label} entfernen"
                    prop.className $"inline-flex items-center self-stretch rounded-full pr-3.5 pl-0.5 {Colors.accent} text-xs font-bold"
                    prop.onClick (fun e ->
                        e.stopPropagation ()
                        onRemove ())
                    prop.text "×"
                ]
            | _ -> ()
        ]
    ]

/// Ein einzelner Chip.
let chip (props: ChipProps) : ReactElement = chipWith None None None false props

/// "Alle Filter löschen": Textknopf am Ende der Leiste (PC: `margin-left:auto`,
/// Handy: letzter Chip in der scrollbaren Leiste, beides über dieselbe Klasse,
/// `md:ml-auto` wirkt nur ab `md`).
let clearAllButton (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.className $"shrink-0 whitespace-nowrap md:ml-auto min-h-[44px] md:min-h-0 px-2 {Colors.accent} text-xs font-semibold"
        prop.onClick (fun _ -> onClick ())
        prop.text "Alle Filter löschen"
    ]

/// Ein kompakter Filter-Chip nach der Skizze der Steckbriefe (factsheets-rxszj): eine Pille mit Rand, 14 px normal am
/// PC (13 px am Handy), 32 px hoch am PC und 48 px Trefferfläche am Handy, `count` in Mono dahinter in derselben Farbe.
/// Aktiv mit Rand und Text im Akzent auf 10 % Akzent, sonst Rand `border` und Text `text-primary`. Ohne Entfernen.
/// `filter-chip` legt den Fokusring ohne Abstand auf den Rand wie bei `chip` (`styles.css`).
let chipCompact (count: int option) (props: ChipProps) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.ariaPressed props.IsActive
        prop.onClick (fun _ -> props.OnClick ())
        prop.className (
            if props.IsActive then
                $"filter-chip inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-full border min-h-[48px] md:min-h-0 md:h-8 px-3.5 {FontSizes.compact} md:text-sm {FontWeights.regular} {Backgrounds.accentSubtle} {Borders.accent} {Colors.accent}"
            else
                $"filter-chip inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-full border min-h-[48px] md:min-h-0 md:h-8 px-3.5 {FontSizes.compact} md:text-sm {FontWeights.regular} bg-transparent {Borders.default'} {Colors.textPrimary} hover:bg-surface-hover"
        )
        prop.children [
            Html.span [ prop.text props.Label ]
            match count with
            | Some n ->
                Html.span [
                    prop.custom ("data-testid", "chip-count")
                    prop.className $"{Fonts.mono} opacity-80"
                    prop.text (string n)
                ]
            | None -> ()
        ]
    ]

/// Eine Zeile kompakter Chips (`chipCompact`) ohne Umbruch: am Handy waagrecht scrollbar, am PC in einer Zeile. Nicht
/// sticky, anders als `bar`.
let compactRow (testId: string) (children: ReactElement list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "flex items-center gap-2 overflow-x-auto py-1 -mx-1 px-1"
        prop.children children
    ]

let private barClassName =
    "ledger-filter-bar flex items-center gap-2 overflow-x-auto md:flex-wrap md:overflow-visible py-1 -mx-1 px-1"

/// Die Leiste selbst: sticky auf beiden Geräten (Styleguide 7.3, Aufgaben-
/// `## What`: "auf beiden Geräten"), am Handy waagerecht scrollbar, am PC
/// umbrechend. `ledger-filter-bar` (`styles.css`) hält sie unter der fixen
/// Navbar fest, wie `.table-sticky-thead` es für den Tabellenkopf tut.
///
/// `elementRef` (dritte Iteration, ledger-j8xq4): optionaler Anker für den
/// Aufrufer (`Components.Ledger.View.FilterBarColumn`), der die tatsächlich
/// gerenderte Höhe der Leiste per `ResizeObserver` misst und als CSS-Variable
/// an den sticky Tabellenkopf weiterreicht, statt einer festen Schätzung: die
/// Leiste kann bei aktivem Filter und schmalerer Breite zweizeilig umbrechen
/// (`md:flex-wrap`), eine feste Höhe passte dann nicht mehr zur echten.
///
/// Bewusst ein **Callback-Ref** (`Element -> unit`), kein Objekt-Ref (vierte
/// Iteration, Verifier-Fund): der Aufrufer beobachtet damit den Knoten, den
/// React GERADE hier hinsetzt, bei jedem Wechsel neu, statt sich einmalig auf
/// den Knoten vom allerersten Mount zu verlassen. React ruft einen
/// Objekt-Ref beim Knotenwechsel zwar auch korrekt mit dem neuen Knoten auf,
/// aber ein bereits laufender Effekt bemerkt diese Änderung nicht von selbst;
/// ein Callback-Ref dagegen wird bei jedem Wechsel erneut aufgerufen.
let bar (elementRef: (Browser.Types.Element -> unit) option) (children: ReactElement list) : ReactElement =
    Html.div [
        prop.className barClassName
        match elementRef with
        | Some r -> prop.ref r
        | None -> ()
        prop.children children
    ]

/// Die Leiste mit einer Test-Kennung direkt am Element. Ein Wrapper darum wäre genau so hoch wie
/// sie, `position:sticky` hätte keinen Laufweg, und die Leiste liefe nicht mit.
let barWithTestId (testId: string) (children: ReactElement list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className barClassName
        prop.children children
    ]

/// Ein Chip mit einem `position:relative`-Wrapper darum, für ein Popover, das
/// direkt darunter hängen soll (`FilterPopover.view`, Handoff: "Popover ... also
/// unter seinem Chip"). Am Handy hängt am selben Chip stattdessen ein
/// BottomSheet: der Aufrufer (`Components.Ledger.View.filterChrome`)
/// entscheidet zur Renderzeit über `Viewport.isDesktopViewport()`, welche der
/// beiden Chrome-Varianten tatsächlich gerendert wird, nie beide gleichzeitig
/// (ADR 0043). Ein `BottomSheet` portalt seinen Inhalt immer nach
/// `document.body`, unabhängig vom Aufruf-Ort: ein CSS-Doppel-Render wie bei
/// `entryListMobile`/`entryListDesktop` würde deshalb zwei echte Overlays für
/// denselben Zustand erzeugen, statt nur eines sichtbar zu machen.
let chipWithPopover (chipElement: ReactElement) (popover: ReactElement) : ReactElement =
    Html.div [
        prop.className "relative shrink-0"
        prop.children [ chipElement; popover ]
    ]
