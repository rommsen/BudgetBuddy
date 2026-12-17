/// Zeilen, die an einen anderen Ort springen (factsheets-zpdet): die Zeile zum Steckbrief zwischen Kopf und Tabs im
/// Kategorie-Detail des Budgets (Skizze „Budget-Inspektor“) und die Sprung-Zeilen „… ›“ unter den Feldern eines
/// Steckbriefs. Was in ihnen steht und wohin sie führen, entscheidet der Aufrufer.
module Client.DesignSystem.JumpRow

open Feliz
open Client.DesignSystem.Tokens

/// Hover wie die Zeilen in „Braucht dich“ (`Detail.overviewRowButton`): Fläche `surface-hover`, Übergang wie in der
/// Budget-Übersicht dort, `touch-manipulation` wie beim Vorbild (Styleguide §4). Tailwinds `hover:` gilt nur unter
/// `(hover: hover)`, am Handy also nie (design-system-mwbje).
let private rowHover = "touch-manipulation hover:bg-surface-hover transition-colors"

/// Der Inhalt der Zeile im Kategorie-Detail.
type Inspector =
    /// Das Lesemodell lädt: ein Platzhalter in der Höhe der Zeile hält den Platz frei.
    | Pending
    /// Genau ein Steckbrief: Ausweis-Symbol, Name, rechts der kurze Termin (Text, in Gelb wenn bald) und „›“.
    | Single of name: string * due: (string * bool) option
    /// Mehrere: der Satz „N Steckbriefe: A, B“ und „›“.
    | Several of text: string
    /// Keiner: „+ Steckbrief anlegen“ mit gestricheltem Rand im Akzent.
    | Create

/// Die Zeile im Kategorie-Detail: 40 px am PC, 48 px am Handy, Radius 8, 13 px. Die Fläche hebt sich von ihrem Grund ab
/// wie `#111128` auf `#0c0c20` der Skizze: im Sheet (`bg-elevated`) `bg-card`, im Panel (selbst `bg-card`) eine Stufe
/// heller, wie die Zeile „Ergibt“ der Seite Steckbriefe (factsheets-rxszj). Am PC hebt sich die Fläche beim Darüberfahren
/// wie eine Zeile in „Braucht dich“ (`rowHover`, design-system-mwbje).
let inspector (row: Inspector) (onClick: unit -> unit) : ReactElement =
    // Der Abstand liegt auf einer Hülle: ein Knopf nimmt sonst die Breite seines Inhalts an, ein langer Name ragte hinaus.
    let place (child: ReactElement) = Html.div [ prop.className "mb-2.5 lg:mx-4"; prop.children [ child ] ]
    let box = $"flex w-full min-w-0 {TouchTargets.alwaysMinHeight} lg:min-h-10 items-center gap-2.5 px-2.5 {Radius.tileSmall} {FontSizes.compact}"
    let surface = $"{Backgrounds.dark} {Backgrounds.surfaceFromLg}"
    let chevron = Html.span [ prop.ariaHidden true; prop.className $"shrink-0 {Colors.textSecondary}"; prop.text "›" ]
    let button (testId: string) (className: string) (children: ReactElement list) =
        place (
            Html.button [
                prop.type'.button
                prop.custom ("data-testid", testId)
                prop.onClick (fun _ -> onClick ())
                prop.className $"{box} text-left {rowHover} {className}"
                prop.children children
            ]
        )
    match row with
    | Pending ->
        place (
            Html.div [
                prop.custom ("data-testid", "inspector-factsheet-pending")
                prop.ariaHidden true
                prop.className $"{box} {surface} animate-pulse"
            ]
        )
    | Single (name, due) ->
        button "inspector-factsheet" $"{surface} {Colors.textPrimary}" [
            Icons.idCard Icons.XS Icons.Default
            Html.span [
                prop.className "min-w-0 flex-1 truncate"
                prop.title name
                prop.children [
                    // Vorgelesen „Steckbrief: <Name>“, das Symbol allein sagt es nicht.
                    Html.span [ prop.className "sr-only"; prop.text "Steckbrief: " ]
                    Html.text name
                ]
            ]
            match due with
            | Some (text, soon) ->
                Html.span [
                    prop.custom ("data-testid", "inspector-factsheet-due")
                    prop.className $"""shrink-0 {(if soon then Colors.attention else Colors.textSecondary)}"""
                    prop.text text
                ]
            | None -> Html.none
            chevron
        ]
    | Several text ->
        button "inspector-factsheets" $"{surface} {Colors.textPrimary}" [
            Html.span [ prop.className "min-w-0 flex-1 truncate"; prop.title text; prop.text text ]
            chevron
        ]
    | Create ->
        button "inspector-factsheet-create" $"border border-dashed {Borders.strong} {Colors.accent}" [
            Html.text "+ Steckbrief anlegen"
        ]

/// Eine Sprung-Zeile unter den Feldern eines Steckbriefs (Skizze `Main.dc.html` und `HandyDetail.dc.html`): Text in
/// `text-primary`, rechts „›“, Linie darunter. `wide` im Panel am PC mit 12 px Innenabstand oben und unten, sonst
/// (Sheet) 48 px hoch in 15 px. Am PC Hover wie in „Braucht dich“ (`rowHover`).
let detail (wide: bool) (testId: string) (label: string) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", testId)
        prop.onClick (fun _ -> onClick ())
        prop.className (
            $"flex w-full items-center justify-between gap-3 border-b {Borders.subtle} text-left {Colors.textPrimary} {rowHover} "
            + (if wide then "py-3" else $"{TouchTargets.alwaysMinHeight} {FontSizes.body}")
        )
        prop.children [
            Html.span [ prop.className "min-w-0"; prop.text label ]
            Html.span [ prop.ariaHidden true; prop.className $"shrink-0 {Colors.textSecondary}"; prop.text "›" ]
        ]
    ]
