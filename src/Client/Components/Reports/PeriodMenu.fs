/// Die Auswahl des Zeitraums, gleich in beiden Reports (budgeting-jjy6p, ledger-xk67j): die Vorgaben, „Frei“ mit „Von“ und
/// „Bis“, am PC als Popover unter dem Menüknopf, am Handy als Sheet. Welche Hülle steht, sagt der Aufrufer.
module Components.Reports.PeriodMenu

open Feliz
open Shared.Budgeting
open Client.DesignSystem
open Components.Reports.Types

/// Der Stand der Auswahl und ihre Rückrufe.
type Props = {
    Current: MonthIndex
    FirstBooking: MonthIndex option
    Period: Period
    IsOpen: bool
    OnPreset: PeriodPreset -> unit
    OnCustom: unit -> unit
    OnFrom: MonthIndex -> unit
    OnTo: MonthIndex -> unit
    OnClose: unit -> unit
}

let private body (props: Props) : ReactElement =
    let first, last = periodRange props.Current props.FirstBooking props.Period
    let isCustom =
        match props.Period with
        | Custom _ -> true
        | Preset _ -> false
    let choices = monthChoices props.Current props.FirstBooking props.Period |> List.map (fun m -> monthKeyOf m, shortMonthYear m)
    let onMonth (choose: MonthIndex -> unit) (value: string) = tryMonthIndex value |> Option.iter choose
    Html.div [
        prop.custom ("data-testid", "report-period-menu")
        prop.className "flex flex-col gap-3"
        prop.children [
            // Eine kurze Auswahl (§7.9): am PC steht der Fokus beim Öffnen auf der gewählten Vorgabe, ↑↓ bewegen ihn,
            // Enter wählt; schließt das Menü, geht der Fokus zurück auf den Knopf.
            PickerParts.ShortChoiceFor "report-period-options" (Some $"[data-testid=\"{menuTrigger PeriodMenu}\"]") [
                Report.periodOptions [
                    for preset in presets do
                        Report.periodOption
                            "report-period-option"
                            (periodName (Preset preset))
                            (presetHint props.Current props.FirstBooking preset)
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
