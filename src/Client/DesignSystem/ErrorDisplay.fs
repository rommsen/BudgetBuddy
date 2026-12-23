namespace Client.DesignSystem

open Feliz
open Client.DesignSystem.Tokens
open Client.DesignSystem.Icons
open Client.DesignSystem.Button

/// Standardized error display components for consistent error handling across the application.
/// Provides card, inline, and full-page variants with optional retry functionality.
module ErrorDisplay =

    /// Ein Grund, der allein steht, beginnt groß: „keine Verbindung zum Server“ steht sonst hinter „…: “
    /// (`Retry.failureText`, infrastructure-wk8wp). Wer hier einen solchen Grund allein zeigt, nimmt diese Funktion.
    let sentenceStart (text: string) : string =
        if text = "" then text else text.Substring(0, 1).ToUpper() + text.Substring 1

    // ============================================================================
    // INLINE ERROR - For form fields and small contexts
    // ============================================================================

    /// Inline error message for form validation feedback
    /// Compact, red text with icon
    let inline' (message: string) =
        Html.div [
            prop.className "flex items-center gap-2 text-error text-sm mt-1"
            prop.role "alert"
            prop.children [
                Icons.xCircle SM Error
                Html.span [ prop.text (sentenceStart message) ]
            ]
        ]

    /// Gelb am Ort wie `inline'`: der Ausgang ist unsicher, etwa weil die Antwort des Servers fehlt (braucht dich, kein
    /// Fehler, Styleguide §2). „Antwort auf das Speichern fehlt. …“ in den Karten Comdirect und Sync-Einstellungen
    /// (banking-import-gjm4f). Ton und Symbol wie `Form.missingFieldsHint`.
    let inlineAttention (message: string) =
        Html.div [
            prop.className "flex items-center gap-2 text-attention text-sm mt-1"
            prop.role "alert"
            prop.children [
                Icons.warning SM Warning
                Html.span [ prop.text (sentenceStart message) ]
            ]
        ]

    /// Wo `pinnedMessages` steht.
    type PinnedPlace =
        /// Am Handy im festen Bereich unter dem Kopf eines Sheets (`BottomSheet.withHeadPinned`, `.sheet-pinned` gibt den
        /// Rand links und rechts): 12 px oben, 4 px unten.
        | UnderSheetHead
        /// Am PC zwischen rollendem Inhalt und Knopfleiste eines Panels: 20 px Rand wie das Panel, 12 px oben und unten.
        | AboveButtonBar

    /// Die Hülle der Meldungen ohne Feld beim Hauptknopf (Styleguide §7.13 Platz 2, factsheets-n5b2z): außerhalb des
    /// rollenden Inhalts und damit immer sichtbar, je Meldung ein `inline'` (Ablehnung) oder `inlineAttention` (Antwort
    /// fehlt), 8 px dazwischen. Formular eines Steckbriefs. Gibt es keine Meldung, ruft der Aufrufer sie nicht.
    let pinnedMessages (place: PinnedPlace) (testId: string) (messages: ReactElement list) =
        Html.div [
            prop.custom ("data-testid", testId)
            prop.className (
                match place with
                | UnderSheetHead -> "flex flex-col gap-2 pt-3 pb-1"
                | AboveButtonBar -> "flex flex-col gap-2 px-5 py-3"
            )
            prop.children messages
        ]

    /// Inline error with custom icon
    let inlineWithIcon (icon: ReactElement) (message: string) =
        Html.div [
            prop.className "flex items-center gap-2 text-error text-sm mt-1"
            prop.role "alert"
            prop.children [
                icon
                Html.span [ prop.text message ]
            ]
        ]

    // ============================================================================
    // CARD ERROR - Standard error card with optional retry
    // ============================================================================

    /// Standard error card with icon, message, and optional retry button
    let card (message: string) (onRetry: (unit -> unit) option) =
        Html.div [
            prop.className "rounded-xl bg-surface-card border border-error/20 overflow-hidden"
            prop.role "alert"
            prop.children [
                // Error header with gradient
                Html.div [
                    prop.className "bg-gradient-to-r from-error/10 to-error/5 px-6 py-4 flex items-center gap-3"
                    prop.children [
                        Html.div [
                            prop.className "w-10 h-10 rounded-full bg-error/20 flex items-center justify-center flex-shrink-0"
                            prop.children [ Icons.xCircle MD Error ]
                        ]
                        Html.span [
                            prop.className "font-semibold text-error"
                            prop.text "Fehler"
                        ]
                    ]
                ]
                // Message body
                Html.div [
                    prop.className "px-6 py-4"
                    prop.children [
                        Html.p [
                            prop.className "text-text-secondary"
                            prop.text (sentenceStart message)
                        ]
                        match onRetry with
                        | Some retry ->
                            Html.div [
                                prop.className "mt-4"
                                prop.children [
                                    Button.secondary "Erneut versuchen" retry
                                ]
                            ]
                        | None -> ()
                    ]
                ]
            ]
        ]

    /// Error card with custom title
    let cardWithTitle (title: string) (message: string) (onRetry: (unit -> unit) option) =
        Html.div [
            prop.className "rounded-xl bg-surface-card border border-error/20 overflow-hidden"
            prop.role "alert"
            prop.children [
                // Error header with gradient
                Html.div [
                    prop.className "bg-gradient-to-r from-error/10 to-error/5 px-6 py-4 flex items-center gap-3"
                    prop.children [
                        Html.div [
                            prop.className "w-10 h-10 rounded-full bg-error/20 flex items-center justify-center flex-shrink-0"
                            prop.children [ Icons.xCircle MD Error ]
                        ]
                        Html.span [
                            prop.className "font-semibold text-error"
                            prop.text title
                        ]
                    ]
                ]
                // Message body
                Html.div [
                    prop.className "px-6 py-4"
                    prop.children [
                        Html.p [
                            prop.className "text-text-secondary"
                            prop.text (sentenceStart message)
                        ]
                        match onRetry with
                        | Some retry ->
                            Html.div [
                                prop.className "mt-4"
                                prop.children [
                                    Button.secondary "Erneut versuchen" retry
                                ]
                            ]
                        | None -> ()
                    ]
                ]
            ]
        ]

    /// Compact error card without header, just icon + message, mit eigener Beschriftung des
    /// Knopfs (etwa "Erneut laden" über der Kontostände-Leiste, ledger-vq2g8)
    let cardCompactWith (retryLabel: string) (message: string) (onRetry: (unit -> unit) option) =
        Html.div [
            prop.className "rounded-lg bg-error/5 border border-error/20 px-4 py-3 flex items-start gap-3"
            prop.role "alert"
            prop.children [
                Icons.xCircle MD Error
                Html.div [
                    prop.className "flex-1"
                    prop.children [
                        Html.p [
                            prop.className "text-text-secondary text-sm"
                            prop.text (sentenceStart message)
                        ]
                        match onRetry with
                        | Some retry ->
                            // 48 px Trefferfläche (Styleguide §4) wie bei `Button.listName`: `-my-3`
                            // hält die Karte so hoch wie mit dem schmalen Text-Link.
                            Html.button [
                                prop.type' "button"
                                prop.className $"inline-flex items-center {TouchTargets.minSize} relative -my-3 cursor-pointer touch-manipulation text-error hover:text-error/80 text-sm font-medium mt-2 underline"
                                prop.onClick (fun _ -> retry())
                                prop.text retryLabel
                            ]
                        | None -> ()
                    ]
                ]
            ]
        ]

    /// Compact error card without header, just icon + message
    let cardCompact (message: string) (onRetry: (unit -> unit) option) =
        cardCompactWith "Erneut versuchen" message onRetry

    // ============================================================================
    // HERO ERROR - For SyncFlow and major operations
    // ============================================================================

    /// Hero-style error display with large icon and gradient header
    /// Suitable for major operation failures like sync errors
    let hero (title: string) (message: string) (retryText: string) (retryIcon: ReactElement) (onRetry: unit -> unit) =
        Html.div [
            prop.className "max-w-md mx-auto animate-fade-in"
            prop.children [
                Html.div [
                    prop.className "rounded-xl bg-surface-card border border-border-subtle overflow-hidden"
                    prop.role "alert"
                    prop.children [
                        // Kopf in Rot: Fehler (ADR 0087 Punkt 4)
                        Html.div [
                            prop.className "bg-error/10 border-b border-error/30 p-6 text-center"
                            prop.children [
                                Html.div [
                                    prop.className "w-16 h-16 rounded-full bg-error/15 flex items-center justify-center mx-auto mb-3"
                                    prop.children [ Icons.xCircle XL IconColor.Error ]
                                ]
                                Html.h2 [
                                    prop.className "text-xl font-bold font-display text-text-primary"
                                    prop.text title
                                ]
                            ]
                        ]
                        Html.div [
                            prop.className "p-6 text-center"
                            prop.children [
                                Html.p [
                                    prop.className "text-text-secondary mb-4"
                                    prop.text message
                                ]
                                Button.primaryWithIcon retryText retryIcon onRetry
                            ]
                        ]
                    ]
                ]
            ]
        ]

    /// Hero error with simple retry button (no icon)
    let heroSimple (title: string) (message: string) (onRetry: unit -> unit) =
        Html.div [
            prop.className "max-w-md mx-auto animate-fade-in"
            prop.children [
                Html.div [
                    prop.className "rounded-xl bg-surface-card border border-border-subtle overflow-hidden"
                    prop.role "alert"
                    prop.children [
                        // Kopf in Rot: Fehler (ADR 0087 Punkt 4)
                        Html.div [
                            prop.className "bg-error/10 border-b border-error/30 p-6 text-center"
                            prop.children [
                                Html.div [
                                    prop.className "w-16 h-16 rounded-full bg-error/15 flex items-center justify-center mx-auto mb-3"
                                    prop.children [ Icons.xCircle XL IconColor.Error ]
                                ]
                                Html.h2 [
                                    prop.className "text-xl font-bold font-display text-text-primary"
                                    prop.text title
                                ]
                            ]
                        ]
                        Html.div [
                            prop.className "p-6 text-center"
                            prop.children [
                                Html.p [
                                    prop.className "text-text-secondary mb-4"
                                    prop.text message
                                ]
                                Button.primary "Erneut versuchen" onRetry
                            ]
                        ]
                    ]
                ]
            ]
        ]

    // ============================================================================
    // FULL PAGE ERROR - For critical failures
    // ============================================================================

    /// Full-page error state for critical failures
    /// Centers content and takes up available space
    let fullPage (title: string) (message: string) (onRetry: (unit -> unit) option) =
        Html.div [
            prop.className "flex items-center justify-center min-h-[50vh] p-4"
            prop.children [
                Html.div [
                    prop.className "text-center max-w-md"
                    prop.role "alert"
                    prop.children [
                        // Large error icon
                        Html.div [
                            prop.className "w-20 h-20 rounded-full bg-error/10 flex items-center justify-center mx-auto mb-6"
                            prop.children [ Icons.xCircle XL Error ]
                        ]
                        Html.h1 [
                            prop.className "text-2xl font-bold font-display text-text-primary mb-3"
                            prop.text title
                        ]
                        Html.p [
                            prop.className "text-text-muted mb-6"
                            prop.text message
                        ]
                        match onRetry with
                        | Some retry ->
                            Button.primary "Erneut versuchen" retry
                        | None -> ()
                    ]
                ]
            ]
        ]

    /// Full-page error with custom action button
    let fullPageWithAction (title: string) (message: string) (actionButton: ReactElement) =
        Html.div [
            prop.className "flex items-center justify-center min-h-[50vh] p-4"
            prop.children [
                Html.div [
                    prop.className "text-center max-w-md"
                    prop.role "alert"
                    prop.children [
                        // Large error icon
                        Html.div [
                            prop.className "w-20 h-20 rounded-full bg-error/10 flex items-center justify-center mx-auto mb-6"
                            prop.children [ Icons.xCircle XL Error ]
                        ]
                        Html.h1 [
                            prop.className "text-2xl font-bold font-display text-text-primary mb-3"
                            prop.text title
                        ]
                        Html.p [
                            prop.className "text-text-muted mb-6"
                            prop.text message
                        ]
                        actionButton
                    ]
                ]
            ]
        ]

    // ============================================================================
    // CONVENIENCE FUNCTIONS
    // ============================================================================

    /// Error display for RemoteData.Failure scenarios
    /// Uses card layout with retry button
    let forRemoteData (error: string) (onRetry: unit -> unit) =
        card error (Some onRetry)

    /// Simple error message without retry (for read-only contexts)
    let simple (message: string) =
        card message None

    /// Fläche und Rand der gelben Hinweise `notice` und `warning` (braucht dich, ADR 0087 Punkt 3).
    let attentionBoxClass = "rounded-lg bg-attention/5 border border-attention/20 px-4 py-3 flex items-start gap-3"

    /// Die Symbolfarbe der gelben Hinweise.
    let attentionIconColor = Warning

    /// Hinweis in Gelb: braucht dich, kein Fehler (ADR 0087 Punkt 3), ohne Aktion.
    let notice (message: string) =
        Html.div [
            prop.className attentionBoxClass
            prop.role "alert"
            prop.children [
                Icons.warning MD attentionIconColor
                Html.p [
                    prop.className "flex-1 text-text-secondary text-sm"
                    prop.text message
                ]
            ]
        ]

    /// Fläche, Rand und Schrift von `attentionNote`.
    let private attentionNoteClass =
        $"{Radius.tile} bg-attention/10 border border-attention/40 px-3 py-2.5 {FontSizes.compact} text-attention"

    /// Wie `attentionNoteClass`, Text in 12 px (`attentionNoteSlotXs`).
    let private attentionNoteClassXs =
        $"{Radius.tile} bg-attention/10 border border-attention/40 px-3 py-2.5 {FontSizes.xs} text-attention"

    /// Hinweis in Gelb ohne Symbol, Text in `attention` 13 px auf getönter Fläche mit kräftigerem Rand: der Grund, warum
    /// eine Aktion an einer Zeile gesperrt ist, unter der Liste (Skizze „Personen in den Einstellungen“, factsheets-pqk6h:
    /// „Lena steht an 3 Steckbriefen. …“). Braucht dich, kein Fehler (ADR 0087 Punkt 3).
    let attentionNote (message: string) =
        Html.p [
            prop.role "status"
            prop.className attentionNoteClass
            prop.text message
        ]

    /// Der feste Platz für `attentionNote`: immer gerendert als leere Live-Region (`aria-live="polite"`) mit der Id
    /// `slotId`, gefüllt erst beim Tipp auf die gesperrte Aktion (wie `Feedback.sheetLineSlot`). So hört auch der
    /// Screenreader den Grund; ein erst eingefügter Hinweis wird oft nicht angesagt. Der gesperrte Knopf zeigt per
    /// `aria-describedby` auf `slotId`, solange der Hinweis steht (`Button.RowIconBlocked`). Leer nimmt der Platz in einem
    /// Stapel (`space-y-*`) keinen Abstand ein (Karte Personen, factsheets-pqk6h).
    let private attentionNoteSlotWith (small: bool) (slotId: string) (message: string option) =
        Html.div [
            prop.id slotId
            prop.custom ("data-testid", slotId)
            prop.custom ("aria-live", "polite")
            prop.className "empty:mb-0 empty:mt-0"
            prop.children [
                match message with
                | Some text when small -> Html.p [ prop.className attentionNoteClassXs; prop.text text ]
                | Some text -> Html.p [ prop.className attentionNoteClass; prop.text text ]
                | None -> Html.none
            ]
        ]

    let attentionNoteSlot (slotId: string) (message: string option) =
        attentionNoteSlotWith false slotId message

    /// `attentionNoteSlot` mit Text in 12 px (`FontSizes.xs`); Fläche, Rand, Farbe, Live-Region und Ziel von
    /// `aria-describedby` bleiben gleich. Für eine Karte, die sonst über die drei Schriftgrößen je Ansicht käme (§7.14):
    /// Karte Personen in den Einstellungen (factsheets-f5rb3).
    let attentionNoteSlotXs (slotId: string) (message: string option) =
        attentionNoteSlotWith true slotId message

    /// Hinweis in Gelb wie `notice`, mit fettem Anfang (Prototyp Version 17, Sheet „Abrufen“: „**Push-TAN
    /// bestätigen.** Öffne die Comdirect-App …“, banking-import-d0fey).
    let noticeWithLead (lead: string) (message: string) =
        Html.div [
            prop.className attentionBoxClass
            prop.role "alert"
            prop.children [
                Icons.warning MD attentionIconColor
                Html.p [
                    prop.className "flex-1 text-text-secondary text-sm"
                    prop.children [
                        Html.strong [ prop.className "font-semibold text-text-primary"; prop.text lead ]
                        Html.text (" " + message)
                    ]
                ]
            ]
        ]

    /// Hinweis in Gelb wie `notice`, mit Aktion: braucht dich, kein Fehler (ADR 0087 Punkt 3).
    /// Vorher `bg-warning`/`border-warning`/`text-warning`, ohne `--color-warning` in styles.css
    /// definiert und damit wirkungslos (ADR 0031, design-system-thtpp).
    let warning (message: string) (onAction: (unit -> unit) option) =
        Html.div [
            prop.className attentionBoxClass
            prop.role "alert"
            prop.children [
                Icons.warning MD attentionIconColor
                Html.div [
                    prop.className "flex-1"
                    prop.children [
                        Html.p [
                            prop.className "text-text-secondary text-sm"
                            prop.text message
                        ]
                        match onAction with
                        | Some action ->
                            Html.button [
                                prop.className "text-attention hover:text-attention/80 text-sm font-medium mt-2 underline"
                                prop.onClick (fun _ -> action())
                                prop.text "Dismiss"
                            ]
                        | None -> ()
                    ]
                ]
            ]
        ]

    /// Fläche, Rand und Aufbau der blauen Hinweise `infoWithLead` und `hintWithLink` (Hinweis, ADR 0087 Punkt 4), ohne
    /// Innenabstand: `infoWithLead` hat den von `noticeWithLead`, `hintWithLink` seinen eigenen.
    let private infoSurfaceClass = "rounded-lg bg-info/5 border border-info/20 flex items-start gap-3"

    /// Hinweis in Blau mit fettem Anfang, Aufbau wie `noticeWithLead`: nichts zu tun, nur zu wissen. „**Der Abruf läuft
    /// noch.** Er dauert länger als 2 Minuten. …“ im Sheet „Abrufen“ (banking-import-gjm4f).
    let infoWithLead (lead: string) (message: string) =
        Html.div [
            prop.className $"{infoSurfaceClass} px-4 py-3"
            prop.role "status"
            prop.children [
                Icons.info MD Icons.Info
                Html.p [
                    prop.className "flex-1 text-text-secondary text-sm"
                    prop.children [
                        Html.strong [ prop.className "font-semibold text-text-primary"; prop.text lead ]
                        Html.text (" " + message)
                    ]
                ]
            ]
        ]

    /// Hinweis in Blau (ADR 0087 Punkt 4) mit einem Link nach außen im Satz: „Du benötigst Zugang zur Comdirect API.
    /// Besuche **Comdirect API** ↗, um Zugang zu beantragen.“ (Karte Comdirect, banking-import-kqj13). Der Link steht
    /// im Akzent mit `Icons.externalLink` und hat am Handy 48 px Trefferfläche (`TouchTargets.minHeight`).
    let hintWithLink (before: string) (linkText: string) (href: string) (after: string) =
        Html.div [
            prop.className $"{infoSurfaceClass} p-3"
            prop.children [
                Icons.info MD Icons.Info
                Html.p [
                    prop.className "text-xs md:text-sm text-text-muted"
                    prop.children [
                        Html.text before
                        Html.a [
                            prop.href href
                            prop.target "_blank"
                            prop.rel "noopener noreferrer"
                            prop.className $"text-accent hover:underline inline-flex items-center gap-1 align-middle {TouchTargets.minHeight} -my-4 md:my-0"
                            prop.children [
                                Html.span [ prop.text linkText ]
                                Icons.externalLink XS Icons.Accent
                            ]
                        ]
                        Html.text after
                    ]
                ]
            ]
        ]

    /// Rückmeldung in Grün: etwas ist gelungen (ADR 0087 Punkt 4), etwa eine geprüfte Verbindung.
    let success (message: string) =
        Html.div [
            prop.className "rounded-lg bg-success/10 border border-success/30 px-4 py-3 flex items-start gap-3"
            prop.role "status"
            prop.children [
                Icons.checkCircle SM Success
                Html.p [
                    prop.className "flex-1 text-success text-sm"
                    prop.text message
                ]
            ]
        ]
