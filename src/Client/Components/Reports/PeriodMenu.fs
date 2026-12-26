/// Die Auswahl des Zeitraums, gleich in allen Reports (budgeting-jjy6p, ledger-xk67j, budgeting-s0shb): die Vorgaben,
/// „Frei“ mit „Von“ und „Bis“, am PC als Popover unter dem Menüknopf, am Handy als Sheet. Welche Hülle steht und was zur
/// Wahl steht (`PeriodOptions`), sagt der Aufrufer.
module Components.Reports.PeriodMenu

open Feliz
open Shared.Budgeting
open Client.DesignSystem
open Components.Reports.Types

/// Der Stand der Auswahl und ihre Rückrufe.
type Props = {
    Options: PeriodOptions
    Period: Period
    IsOpen: bool
    OnPreset: PeriodPreset -> unit
    OnCustom: unit -> unit
    OnFrom: MonthIndex -> unit
    OnTo: MonthIndex -> unit
    OnClose: unit -> unit
}

let private body (props: Props) : ReactElement =
    let first, last = props.Options.Range
    let isCustom =
        match props.Period with
        | Custom _ -> true
        | Preset _ -> false
    let choices = props.Options.Choices |> List.map (fun m -> monthKeyOf m, shortMonthYear m)
    let onMonth (choose: MonthIndex -> unit) (value: string) = tryMonthIndex value |> Option.iter choose
    Html.div [
        prop.custom ("data-testid", "report-period-menu")
        prop.className "flex flex-col gap-3"
        prop.children [
            // Eine kurze Auswahl (§7.9): am PC steht der Fokus beim Öffnen auf der gewählten Vorgabe, ↑↓ bewegen ihn,
            // Enter wählt; schließt das Menü, geht der Fokus zurück auf den Knopf.
            PickerParts.ShortChoiceFor "report-period-options" (Some $"[data-testid=\"{menuTrigger PeriodMenu}\"]") [
                Report.periodOptions [
                    for preset, hint in props.Options.Presets do
                        Report.periodOption
                            "report-period-option"
                            (periodName (Preset preset))
                            hint
                            (props.Period = Preset preset)
                            (fun () -> props.OnPreset preset)
                    Report.periodOption "report-period-option" "Frei" "" isCustom props.OnCustom
                ]
            ]
            Html.div [
                prop.className "flex gap-2"
                prop.children [
                    Report.monthSelect "report-period-from" "Von" (monthKeyOf first) choices (onMonth props.OnFrom)
                    Report.monthSelect "report-period-to" "Bis" (monthKeyOf last) choices (onMonth props.OnTo)
                ]
            ]
            match props.Options.Note with
            | Some note -> Html.p [ prop.className "text-xs text-text-muted"; prop.text note ]
            | None -> Html.none
        ]
    ]

/// Am PC ein Popover unter dem Knopf.
let popover (props: Props) : ReactElement =
    FilterPopover.view
        { IsOpen = props.IsOpen
          OnClose = props.OnClose
          WidthClassName = FilterPopover.payeeWidthClass }
        [ body props ]

/// Am Handy ein Sheet von unten (ADR 0043: zur Renderzeit genau eine Hülle).
let sheet (props: Props) : ReactElement =
    BottomSheet.view
        { IsOpen = props.IsOpen
          OnClose = props.OnClose
          Title = "Zeitraum"
          Subtitle = None
          Footer = None }
        [ body props ]

/// Die Zeitraum-Zeile (Reports „Vermögen“ und „Ausgabenentwicklung“): ‹, der Menüknopf mit `Span` und ›.
type RowProps = {
    Desktop: bool
    Span: string
    Menu: Props
    CanEarlier: bool
    CanLater: bool
    OnEarlier: unit -> unit
    OnLater: unit -> unit
    OnOpen: unit -> unit
    OnEscape: unit -> unit
}

/// Am PC hängt das Popover unter dem Menüknopf, am Handy setzt der Aufrufer `sheet` daneben.
let row (props: RowProps) : ReactElement =
    let menu = props.Menu
    Html.div [
        // Esc schließt das offene Menü auch, wenn der Fokus im Popover steht: dort hält `FilterPopover` das Esc an,
        // deshalb hört die Zeile in der Capture-Phase (wie der Kopf von „Einnahmen und Ausgaben“).
        prop.custom (
            "onKeyDownCapture",
            fun (e: Browser.Types.KeyboardEvent) ->
                if e.key = "Escape" && menu.IsOpen then
                    e.preventDefault ()
                    props.OnEscape ()
        )
        prop.className "flex items-center gap-2 md:gap-1"
        prop.children [
            Report.stepButton "report-earlier" "Früherer Zeitraum" Report.Earlier (not props.CanEarlier) props.OnEarlier
            Html.div [
                prop.className "relative flex min-w-0 flex-1 md:flex-none"
                prop.children [
                    Report.menuButtonFluid
                        (menuTrigger PeriodMenu)
                        (periodPhoneName props.Span menu.Period)
                        (periodName menu.Period)
                        props.Span
                        menu.IsOpen
                        (if menu.IsOpen then menu.OnClose else props.OnOpen)
                    if props.Desktop then popover menu
                ]
            ]
            Report.stepButton "report-later" "Späterer Zeitraum" Report.Later (not props.CanLater) props.OnLater
        ]
    ]
