/// Der Inhalt der Karte „Nachrichten an <Name>“ (ledger-g47hp, Skizze `design/skizzen/ledger-g47hp/`). Logik steht rein in
/// `Components.Settings.Notifications`.
module Components.Settings.NotificationsView

open Feliz
open Types
open Shared.Api
open Client.DesignSystem
open Components.Settings.Notifications

let private noteLine (note: Note option) =
    match note with
    | Some { Tone = Done; Text = text; Todo = todo } ->
        Html.div [
            Feedback.saved text
            match todo with
            | Some todo -> ErrorDisplay.inlineAttention todo
            | None -> ()
        ]
    | Some { Tone = Refused; Text = text } -> ErrorDisplay.inline' text
    | Some { Tone = Uncertain; Text = text }
    | Some { Tone = Rereading; Text = text } -> ErrorDisplay.inlineAttention text
    | None -> Html.none

/// Der Platz unter dem Feld „Thema“ (Vorbild `Feedback.savedLine`): er steht auch ohne Text da, damit „Kopiert“ die Knöpfe
/// darunter nicht verschiebt und vorgelesen wird.
let private copyNote (model: Model) =
    Html.div [
        prop.custom ("data-testid", "notify-copy-note")
        prop.role "status"
        prop.className "flex min-h-4 items-center"
        prop.children [
            match noteAt AtCopy model with
            | Some { Tone = Done; Text = text } -> Feedback.saved text
            | note -> noteLine note
        ]
    ]

/// Ein Knopf als Text (Skizze). Läuft gerade etwas, ist er blass und tut nichts, behält aber den Fokus. `running`: die
/// eigene Aktion läuft, dann dreht ein Spinner davor.
let private textButton (testId: string) (classes: string) (locked: bool) (running: bool) (text: string) (onClick: unit -> unit) =
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", testId)
        prop.className (if locked then classes + " opacity-50" else classes)
        if locked then prop.ariaDisabled true
        if running then prop.ariaBusy true
        prop.onClick (fun _ -> if not locked then onClick ())
        prop.children [
            if running then Html.span [ prop.className "mr-1.5 inline-flex shrink-0"; prop.children [ Icons.spinnerArc Icons.XS Icons.Inherit ] ]
            Html.text text
        ]
    ]

let private topicBox (topic: string) (locked: bool) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "notify-topic")
        prop.className $"flex items-center justify-between gap-3 rounded-lg border {Tokens.Borders.default'} px-4 py-2 min-h-[52px]"
        prop.children [
            Html.span [
                prop.className "flex min-w-0 flex-col"
                prop.children [
                    Html.span [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"; prop.text "Thema" ]
                    Html.span [
                        prop.className $"min-w-0 truncate {Tokens.Fonts.mono} {Tokens.FontSizes.sm} {Tokens.Colors.textPrimary}"
                        prop.title topic
                        prop.text topic
                    ]
                ]
            ]
            textButton
                "notify-copy"
                $"inline-flex min-h-[48px] md:min-h-0 shrink-0 items-center px-1 {Tokens.FontSizes.xs} {Tokens.FontWeights.semibold} {Tokens.Colors.accent} touch-manipulation hover:underline"
                locked
                false
                "Kopieren"
                (fun () -> dispatch CopyTopic)
        ]
    ]

/// Abonnieren, Thema und Testnachricht, nur mit eingeschalteten Nachrichten.
let private setup (model: Model) (settings: NotificationSettings) (dispatch: Msg -> unit) =
    let busy = model.Running.IsSome
    Html.div [
        prop.custom ("data-testid", "notify-setup")
        prop.className "space-y-3 pt-3"
        prop.children [
            Html.p [
                prop.className $"{Tokens.FontSizes.sm} {Tokens.Colors.textSecondary}"
                prop.text "Einmal je Handy: die App ntfy installieren, dann hier dein Thema abonnieren."
            ]
            match settings.Topic with
            | Some topic -> Html.div [ prop.className "space-y-1.5"; prop.children [ topicBox topic busy dispatch; copyNote model ] ]
            | None -> ()
            textButton
                "notify-new-topic"
                $"inline-flex min-h-[48px] md:min-h-0 items-center px-1 -mx-1 {Tokens.FontSizes.xs} {Tokens.Colors.accent} touch-manipulation hover:underline"
                busy
                (model.Running = Some Renewing)
                "Neues Thema erzeugen"
                (fun () -> dispatch RenewTopic)
            noteLine (noteAt AtTopic model)
            if settings.Topic.IsSome then
                Html.div [
                    prop.className "flex flex-wrap gap-2"
                    prop.children [
                        Button.view {
                            Button.defaultProps with
                                Text = "In ntfy abonnieren"
                                Variant = Button.Outline
                                IsDisabled = busy
                                OnClick = fun () -> dispatch OpenInNtfy
                                TestId = Some "notify-open"
                        }
                        Button.view {
                            Button.defaultProps with
                                Text = "Testnachricht senden"
                                Variant = Button.Outline
                                IsBusy = (model.Running = Some Testing)
                                IsDisabled = busy
                                OnClick = fun () -> dispatch SendTest
                                TestId = Some "notify-test"
                        }
                    ]
                ]
            match noteAt AtTest model, settings.Problem with
            | Some note, _ -> noteLine (Some note)
            | None, Some problem -> ErrorDisplay.inline' problem
            | None, None -> ()
            Html.p [
                prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                prop.text "Wer das Thema kennt, kann mitlesen. Gib es nicht weiter."
            ]
        ]
    ]

/// Der Inhalt der Karte unter ihrem Kopf.
let body (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "p-4 space-y-1.5"
        prop.custom ("data-testid", "settings-notify")
        prop.children [
            match model.Settings with
            | NotAsked
            | Loading -> Loading.cardSkeleton ()
            | Failure reason ->
                ErrorDisplay.cardCompact $"Nachrichten konnten nicht geladen werden: {reason}" (Some (fun () -> dispatch Load))
            | Success settings ->
                Input.switchRow
                    "notify-switch"
                    "Nachricht, wenn mich jemand fragt"
                    "Mehrere Fragen kommen zusammen, 5 Minuten nach der letzten. In der Nachricht stehen nur Name und Zahl."
                    (switchOn model settings)
                    (switchLocked model settings)
                    (SetEnabled >> dispatch)
                noteLine (noteAt AtSwitch model)
                if not settings.Configured then
                    Html.p [
                        prop.custom ("data-testid", "notify-not-configured")
                        prop.className $"pt-1 {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                        prop.text "Auf diesem Server nicht eingerichtet."
                    ]
                if settings.Enabled then setup model settings dispatch
        ]
    ]
