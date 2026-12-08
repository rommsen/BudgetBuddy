module ButtonSizeTests

// design-system-j6dnj: Button.Small ist am Handy mindestens 48 px hoch (Styleguide §4, Touch-Fläche),
// ab md ohne Mindesthöhe. Icon-only-Knöpfe sind mobil auch 48 px breit.
// Die Höhe misst der Layout-Sweep (scripts/layout-states.mjs, Zustand durchgehen-aufteilen-editor); hier steht nur
// die Verzweigung von iconOnlyClass (welche Knöpfe als Icon-only gelten), infrastructure-hdf7j.

open Expecto
open Client.DesignSystem

let private has (needle: string) (cls: string) = cls.Split(' ') |> Array.contains needle

let private tests =
    testList "Button-Größen (j6dnj)" [
        test "Icon-only Small: mobil 48 px Mindestbreite, ab md keine" {
            let cls = Button.iconOnlyClass Button.Small ""
            Expect.isTrue (has "min-w-[48px]" cls) cls
            Expect.isTrue (has "md:min-w-0" cls) cls
        }

        test "Small mit Text oder andere Größen: keine Mindestbreite" {
            Expect.equal (Button.iconOnlyClass Button.Small "Barabhebung") "" "Small mit Text"
            Expect.equal (Button.iconOnlyClass Button.Medium "") "" "Medium ohne Text"
        }
    ]

// budgeting-r3wq8: IsBusy sperrt einen Knopf, der den Fokus haben kann, nur über ARIA. Mit `disabled`
// verlöre er den Fokus, sobald der eigene Aufruf läuft.
let private busyTests =
    testList "Button: IsBusy" [
        // design-system-bh4kx: gesperrt ging vor beschäftigt. Aufrufer, die den eigenen Lauf in ihre Sperre einrechnen
        // (Tab Geld, Split-Editor, Detail), bekamen `disabled` ohne Spinner, der Fokus fiel auf `body` und am Handy
        // schloss die Tastatur. Jetzt geht beschäftigt vor gesperrt, alle vier Kombinationen.
        test "Beschäftigt geht vor gesperrt, in allen vier Kombinationen" {
            let busy : Button.ButtonState = { Disabled = false; AriaDisabled = true; AriaBusy = true; ShowsSpinner = true }
            let free : Button.ButtonState = { Disabled = false; AriaDisabled = false; AriaBusy = false; ShowsSpinner = false }
            let locked : Button.ButtonState = { free with Disabled = true }
            for isBusy, isDisabled, expected in [ false, false, free; false, true, locked; true, false, busy; true, true, busy ] do
                Expect.equal
                    (Button.buttonState { Button.defaultProps with IsBusy = isBusy; IsDisabled = isDisabled })
                    expected
                    $"beschäftigt {isBusy}, gesperrt {isDisabled}"
        }
        // budgeting-c6vn4 (P3): ein beschäftigter Knopf sah beim Überfahren aus, als ließe er sich tippen.
        test "Ein beschäftigter Knopf trägt keine Hover-Klassen, ein freier schon" {
            let hovers (props: Button.ButtonProps) =
                (Button.variantClassFor props).Split(' ') |> Array.exists (fun c -> c.StartsWith "hover:")
            for variant in [ Button.Primary; Button.Secondary; Button.Ghost; Button.Danger; Button.DangerOutline; Button.Outline ] do
                Expect.isFalse (hovers { Button.defaultProps with Variant = variant; IsBusy = true }) $"{variant} beschäftigt"
                Expect.isTrue (hovers { Button.defaultProps with Variant = variant }) $"{variant} frei"
        }
    ]

// budgeting-g2ty9 (F4, X3): der gesperrte Kalender-Knopf reagierte weiter auf Hover und sah bedienbar aus,
// das Segmented kannte keinen gesperrten Zustand.
let private lockedTests =
    let hovers (classes: string) = classes.Split(' ') |> Array.exists (fun c -> c.StartsWith "hover:")
    testList "Gesperrte Knöpfe in Datumsfeld und Segmented" [
        test "Der Kalender-Knopf ist gesperrt und nur lesend gedämpft und ohne Hover, frei mit Hover" {
            let calendar = Client.DesignSystem.DateField.calendarButtonClass
            Expect.isTrue (hovers (calendar false false)) "frei"
            for disabled, readOnly, cursor in [ true, false, "cursor-not-allowed"; false, true, "cursor-default" ] do
                let classes = calendar disabled readOnly
                Expect.isFalse (hovers classes) $"{cursor}: kein Hover"
                Expect.stringContains classes cursor $"{cursor}: Zeiger"
        }
        test "Ein gesperrtes Segment ist gedämpft und ohne Hover, aktiv oder nicht" {
            let segment = Client.DesignSystem.Segmented.segmentClass
            Expect.isTrue (hovers (segment false false)) "frei"
            for active in [ true; false ] do
                Expect.isFalse (hovers (segment active true)) $"aktiv {active}: kein Hover"
                Expect.stringContains (segment active true) "cursor-not-allowed" $"aktiv {active}: gesperrt"
        }
    ]

// Review-Fund zu banking-import-bf3v9 (§5 `IsBusy`): „Zugangsdaten speichern“ setzte während des eigenen Speicherns
// `disabled` und verlor den Fokus. `Form.submitButtonBusy` hält ihn; eine fremde Sperre und fehlende Pflichtfelder
// setzen weiter `disabled`.
let private submitTests =
    let buttonOf (state: Form.SubmitState) =
        Button.buttonState
            { Button.defaultProps with IsBusy = state.IsBusy; IsDisabled = state.IsDisabled }
    testList "Form: Absenden-Knopf" [
        test "läuft der eigene Aufruf, dreht der Spinner ohne disabled, auch wenn ein Pflichtfeld fehlt oder gesperrt ist" {
            for locked in [ false; true ] do
                for missing in [ []; [ "Konto-ID" ] ] do
                    let state = Form.submitState (Form.BusyCall (true, locked)) missing
                    Expect.equal
                        (buttonOf state)
                        { Disabled = false; AriaDisabled = true; AriaBusy = true; ShowsSpinner = true }
                        $"gesperrt {locked}, fehlt {missing}"
                    Expect.isFalse state.ShowsMissing "kein Hinweis, solange gespeichert wird"
        }
        test "ohne eigenen Aufruf setzen eine fremde Sperre und ein fehlendes Pflichtfeld disabled" {
            Expect.isTrue (buttonOf (Form.submitState (Form.BusyCall (false, true)) [])).Disabled "fremde Sperre"
            let missing = Form.submitState (Form.BusyCall (false, false)) [ "Konto-ID" ]
            Expect.isTrue (buttonOf missing).Disabled "Pflichtfeld fehlt"
            Expect.isTrue missing.ShowsMissing "Hinweis"
            Expect.equal
                (buttonOf (Form.submitState (Form.BusyCall (false, false)) []))
                { Disabled = false; AriaDisabled = false; AriaBusy = false; ShowsSpinner = false }
                "frei"
        }
    ]

[<Tests>]
let buttonSizeTests = testList "Button" [ tests; busyTests; lockedTests; submitTests ]
