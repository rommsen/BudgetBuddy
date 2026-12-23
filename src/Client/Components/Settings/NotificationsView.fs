/// Der Inhalt der Karte „Nachrichten an <Name>“ (ledger-fkbqw, Skizze `design/skizzen/ledger-fkbqw/`; der zweite Schalter aus
/// banking-import-r9tfx). Logik steht rein in
/// `Components.Settings.Notifications` und `PushDevice`.
module Components.Settings.NotificationsView

open Feliz
open Types
open Client.DesignSystem
open PushDevice
open Components.Settings.Notifications

/// Ablehnung oder offener Ausgang. Beide melden sich selbst (`role alert`).
let private problemLine (note: Note option) =
    match note with
    | Some { Tone = Refused; Text = text } -> ErrorDisplay.inline' text
    | Some { Tone = Uncertain; Text = text }
    | Some { Tone = Rereading; Text = text } -> ErrorDisplay.inlineAttention text
    | Some { Tone = Done }
    | None -> Html.none

/// Der Platz für Fortschritt und Bestätigung direkt unter `control`. Er steht immer da, sonst läse ein Screenreader den Text
/// nicht vor; ohne Text ist er 0 px hoch. `loose`: 12 statt 6 px Abstand.
let private withStatus (loose: bool) (control: ReactElement) (status: ReactElement option) =
    Html.div [
        control
        Html.div [
            prop.role "status"
            prop.children [
                match status with
                | Some text -> Html.div [ prop.className (if loose then "pt-3" else "pt-1.5"); prop.children [ text ] ]
                | None -> ()
            ]
        ]
    ]

let private doneStatus (note: Note option) =
    match note with
    | Some { Tone = Done; Text = text } -> Some (Feedback.saved text)
    | _ -> None

let private mutedLine (testId: string) (text: string) =
    Html.p [
        prop.custom ("data-testid", testId)
        prop.className $"pt-1 {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
        prop.text text
    ]

/// Die Testnachricht, nur mit eingeschaltetem Gerät.
let private setup (model: Model) (device: Device) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "notify-setup")
        prop.className "space-y-3 pt-3"
        prop.children [
            Html.p [
                prop.className $"{Tokens.FontSizes.sm} {Tokens.Colors.textSecondary}"
                prop.text (tapText device.Notices)
            ]
            withStatus
                true
                (Html.div [
                    prop.className "flex flex-wrap gap-2"
                    prop.children [
                        Button.view {
                            Button.defaultProps with
                                Text = "Testnachricht senden"
                                Variant = Button.Outline
                                IsBusy = (model.Running = Some Testing)
                                IsDisabled = model.Running.IsSome
                                OnClick = fun () -> dispatch SendTest
                                TestId = Some "notify-test"
                        }
                    ]
                ])
                (doneStatus (noteAt AtTest model))
            match noteAt AtTest model, device.Problem with
            | Some note, _ -> problemLine (Some note)
            | None, Some problem -> ErrorDisplay.inline' problem
            | None, None -> ()
        ]
    ]

/// Was der Zustand unter dem Schalter sagt.
let private stateLine (model: Model) (device: Device) =
    match device.State with
    | Unsupported -> mutedLine "notify-unsupported" unsupportedText
    | NotConfigured -> mutedLine "notify-not-configured" notConfiguredText
    | Blocked -> ErrorDisplay.inlineAttention blockedText
    // Während des Umschaltens und neben seiner Rückmeldung wäre „bitte wieder einschalten“ ein zweiter Auftrag.
    | Lost when model.Running.IsNone && model.Note.IsNone -> ErrorDisplay.inlineAttention lostText
    | Lost
    | On
    | Off -> Html.none

/// Der Schalter einer Nachricht mit seiner Rückmeldung darunter.
let private noticeSwitch (model: Model) (device: Device) (dispatch: Msg -> unit) (notice: Notice) (testId: string) (title: string) (description: string) =
    let note = noteAt (AtSwitch notice) model
    Html.div [
        prop.className "space-y-1.5"
        prop.children [
            withStatus
                false
                (Input.switchRow testId title description (isOn notice device.Notices) (switchLocked notice model device) (fun enabled ->
                    dispatch (SetEnabled (notice, enabled))))
                (match switchingText notice model with
                 | Some text -> Some (mutedLine $"{testId}ing" text)
                 | None -> doneStatus note)
            problemLine note
        ]
    ]

/// Der Inhalt der Karte unter ihrem Kopf.
let body (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "p-4 space-y-1.5"
        prop.custom ("data-testid", "settings-notify")
        prop.children [
            match model.Device with
            | NotAsked
            | Loading -> Loading.cardSkeleton ()
            | Failure reason ->
                ErrorDisplay.cardCompact $"Nachrichten konnten nicht geladen werden: {reason}" (Some (fun () -> dispatch Load))
            | Success device ->
                let switch = noticeSwitch model device dispatch
                switch
                    Notice.Questions
                    "notify-switch"
                    "Nachricht, wenn mich jemand fragt"
                    "Gilt nur für dieses Gerät. Mehrere Fragen kommen zusammen, 5 Minuten nach der letzten. In der Nachricht stehen nur Name und Zahl."
                if device.BankLossOffered then
                    switch
                        Notice.BankLoss
                        "notify-bank-switch"
                        "Nachricht, wenn die Bankverbindung verloren geht"
                        "Gilt nur für dieses Gerät. Verbindest du innerhalb von 5 Minuten neu, kommt keine. Von 22 bis 8 Uhr wartet sie bis zum Morgen."
                stateLine model device
                if device.State = On then setup model device dispatch
        ]
    ]
