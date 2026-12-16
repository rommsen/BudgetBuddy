/// Umschalter zwischen Ansichten derselben Sache (budgeting-c5w2n, erster Nutzer: der Tab Geld).
/// Knöpfe mit `aria-pressed`, aktiv im Akzent (ADR 0087), 48 px. Anders als `Tabs` nimmt er keine
/// Pfeiltasten: zwei Tab-Leisten übereinander stören sich.
module Client.DesignSystem.Segmented

open Feliz
open Client.DesignSystem.Tokens

type Segment = {
    Label: string
    IsActive: bool
    /// Gesperrt (budgeting-g2ty9, X3): `disabled`, gedämpft wie ein gesperrtes Feld, kein Hover. Erster
    /// Nutzer: der Rhythmus im Tab Target, solange das Speichern läuft.
    Disabled: bool
    /// Hält den Fokus im Feld daneben (design-system-ak97z, wie `Button.KeepsFocus`): `preventDefault` auf
    /// `mousedown`, am Handy bleibt die Tastatur offen. Erste Nutzer: Ausgabe oder Einnahme im Sheet "Betrag"
    /// und in "Neue Buchung".
    KeepsFocus: bool
    OnClick: unit -> unit
}

/// Ein Segment mit den Grundwerten: frei und ohne `KeepsFocus`. Abweichungen per `{ segment ... with ... }`.
let segment (label: string) (isActive: bool) (onClick: unit -> unit) : Segment =
    { Label = label; IsActive = isActive; Disabled = false; KeepsFocus = false; OnClick = onClick }

let segmentClass (isActive: bool) (disabled: bool) : string =
    let baseClasses =
        $"inline-flex items-center justify-center {TouchTargets.alwaysMinHeight} px-2 rounded-md text-sm font-semibold touch-manipulation transition-colors"
    let color =
        if isActive then $"{Backgrounds.accentSubtle} {Colors.accent}"
        elif disabled then Colors.textSecondary
        else $"{Colors.textSecondary} hover:text-text-primary"
    let cursor = if disabled then "opacity-50 cursor-not-allowed" else "cursor-pointer"
    $"{baseClasses} {color} {cursor}"

let private segmentButton (testId: string) (segment: Segment) : ReactElement =
    Html.button [
        prop.key segment.Label
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.custom ("aria-pressed", segment.IsActive)
        prop.disabled segment.Disabled
        prop.className (segmentClass segment.IsActive segment.Disabled)
        if segment.KeepsFocus then prop.onMouseDown (fun e -> e.preventDefault ())
        prop.onClick (fun _ -> segment.OnClick ())
        prop.text segment.Label
    ]

/// Die gleich breite Leiste. `testId` steht auf jedem Knopf, `ariaLabel` benennt die Gruppe.
let view (testId: string) (ariaLabel: string) (segments: Segment list) : ReactElement =
    Html.div [
        prop.role "group"
        prop.ariaLabel ariaLabel
        prop.className $"grid grid-flow-col auto-cols-fr gap-1 rounded-lg border {Borders.default'} p-0.5"
        prop.children (segments |> List.map (segmentButton testId))
    ]

/// Spaltenzahl der mehrreihigen Leiste (`viewColumns`).
type Columns =
    | TwoColumns
    | ThreeColumns

let private columnsClass (columns: Columns) : string =
    match columns with
    | TwoColumns -> "grid-cols-2"
    | ThreeColumns -> "grid-cols-3"

/// Wie `view`, aber in fester Spaltenzahl über mehrere Reihen (ledger-dn4vy): vier Optionen in zwei Reihen,
/// wenn ihre Texte nebeneinander bei 320 px nicht sicher passen. Erster Nutzer: die Schnellwahl Zeitraum im
/// Filter des Kassenbuchs.
let viewColumns (testId: string) (ariaLabel: string) (columns: Columns) (segments: Segment list) : ReactElement =
    Html.div [
        prop.role "group"
        prop.ariaLabel ariaLabel
        prop.className $"grid {columnsClass columns} gap-1 rounded-lg border {Borders.default'} p-0.5"
        prop.children (segments |> List.map (segmentButton testId))
    ]

/// Breite der kompakten Leiste: so breit wie ihre Texte (`Fit`, „Sortieren“ der Steckbriefe) oder gleich breite
/// Spalten über die volle Breite (`Fill`, Art, Zustand und Fristeinheit im Formular eines Steckbriefs).
type CompactWidth =
    | Fit
    | Fill

/// Klassen eines Knopfs der kompakten Leiste (`viewCompact`): am PC 32 px hoch, normal, `Fit` 13 px, `Fill` 12 px
/// (Formular der Skizze), am Handy 13 px mit 48 px Trefferfläche. Aktiv auf `bg-input` im Akzent, sonst
/// `text-secondary`.
let compactSegmentClass (width: CompactWidth) (isActive: bool) (disabled: bool) : string =
    let size =
        match width with
        | Fit -> $"px-3 {FontSizes.compact}"
        | Fill -> $"px-1 {FontSizes.compact} md:text-xs"
    let baseClasses =
        $"inline-flex items-center justify-center min-h-[48px] md:min-h-0 md:h-8 whitespace-nowrap {FontWeights.regular} touch-manipulation transition-colors"
    let color =
        if isActive then $"{Backgrounds.elevated} {Colors.accent}"
        elif disabled then Colors.textSecondary
        else $"{Colors.textSecondary} hover:text-text-primary"
    let cursor = if disabled then "opacity-50 cursor-not-allowed" else "cursor-pointer"
    $"{baseClasses} {size} {color} {cursor}"

let private compactSegmentButton (width: CompactWidth) (testId: string) (segment: Segment) : ReactElement =
    Html.button [
        prop.key segment.Label
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.custom ("aria-pressed", segment.IsActive)
        prop.disabled segment.Disabled
        prop.className (compactSegmentClass width segment.IsActive segment.Disabled)
        if segment.KeepsFocus then prop.onMouseDown (fun e -> e.preventDefault ())
        prop.onClick (fun _ -> segment.OnClick ())
        prop.text segment.Label
    ]

/// Kompakte Leiste nach der Skizze der Steckbriefe (factsheets-rxszj): Rand `border` ohne Innenabstand, Radius 8 px am
/// PC und 10 px am Handy, Knöpfe am PC 32 px hoch und normal, am Handy 48 px. `Fit` mit Trennlinie zwischen den Knöpfen
/// und 13 px („Sortieren“), `Fill` ohne Trennlinie und mit 12 px am PC (Art, Zustand, Fristeinheit im Formular). Für eine
/// Wahl neben Chips oder in einem dichten Formular, wo die 48 px hohe Leiste (`view`) zu laut wäre. Die Leiste schneidet
/// über `overflow-hidden` ab, deshalb liegt der Fokusring ihrer Knöpfe nach innen (`.segmented-compact`, `styles.css`).
let viewCompact (testId: string) (ariaLabel: string) (width: CompactWidth) (segments: Segment list) : ReactElement =
    Html.div [
        prop.role "group"
        prop.ariaLabel ariaLabel
        prop.className (
            match width with
            | Fit -> $"segmented-compact inline-flex overflow-hidden rounded-[10px] md:rounded-[8px] border {Borders.default'} divide-x divide-border-default"
            | Fill -> $"segmented-compact grid grid-flow-col auto-cols-fr overflow-hidden rounded-[10px] md:rounded-[8px] border {Borders.default'}"
        )
        prop.children (segments |> List.map (compactSegmentButton width testId))
    ]
