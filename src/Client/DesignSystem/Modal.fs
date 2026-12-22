module Client.DesignSystem.Modal

open Feliz
open Fable.Core
open Fable.Core.JsInterop
open Client.DesignSystem.Tokens
open Client.DesignSystem.Icons

// ============================================
// Portal Helper (renders children to document.body)
// ============================================

[<Import("createPortal", from="react-dom")>]
let private createPortal (element: ReactElement) (container: Browser.Types.Element) : ReactElement = jsNative

let private renderToBody (element: ReactElement) =
    createPortal element Browser.Dom.document.body

// ============================================
// Modal Types
// ============================================

/// Modal size variants
type ModalSize =
    | Small       // max-w-sm
    | Medium      // max-w-md
    | Large       // max-w-lg
    | ExtraLarge  // max-w-xl
    | Full        // Full screen on mobile, large on desktop

/// Die Ids von Titel und Text einer Rückfrage, auf die der Dialog verweist.
type ModalQuestion = {
    TitleId: string
    MessageId: string
}

/// Modal properties
type ModalProps = {
    IsOpen: bool
    OnClose: unit -> unit
    Size: ModalSize
    CloseOnBackdropClick: bool
    CloseOnEscape: bool
    ShowCloseButton: bool
    Title: string option
    Subtitle: string option
    /// `data-testid` an der Karte des Dialogs (`data-layer="dialog"`), `None` ohne.
    TestId: string option
    /// Über einem offenen `BottomSheet` (`z-index` 60): eine Frage, die auch unter 1024 px als Dialog kommt (ledger-p2pgd).
    AboveSheet: bool
    /// Ein Klick neben die Karte schließt. `CloseOnBackdropClick` erreicht das nicht: der zentrierende Behälter liegt über
    /// der Abdunklung und nimmt den Klick. Eigener Schalter, damit Formulare im Dialog keinen Entwurf durch einen Klick
    /// daneben verlieren (ledger-p2pgd).
    CloseOnClickBeside: bool
    /// Eine Rückfrage, deren Knopf beim Öffnen den Fokus nimmt: `role "alertdialog"` mit `aria-modal`, Titel und Text,
    /// sonst liest ein Screenreader nur den Knopf vor (ledger-p2pgd). `None` ohne Rolle.
    Question: ModalQuestion option
}

let defaultProps = {
    IsOpen = false
    OnClose = fun () -> ()
    Size = Medium
    CloseOnBackdropClick = true
    CloseOnEscape = true
    ShowCloseButton = true
    Title = None
    Subtitle = None
    TestId = None
    AboveSheet = false
    CloseOnClickBeside = false
    Question = None
}

// ============================================
// Helper Functions
// ============================================

let private sizeToClass = function
    | Small -> "max-w-sm"
    | Medium -> "max-w-md"
    | Large -> "max-w-lg"
    | ExtraLarge -> "max-w-xl"
    | Full -> "max-w-4xl"

let private sizeToMobileClass = function
    | Full -> "min-h-screen md:min-h-0 md:rounded-xl"
    | _ -> "rounded-xl"

// ============================================
// Modal Components
// ============================================

/// Modal backdrop (dark overlay with blur)
/// Note: No animation on backdrop to prevent flicker - animation is on modal content only
let private backdrop (onClick: unit -> unit) (closeOnClick: bool) =
    Html.div [
        prop.className "fixed inset-0 bg-black/70 backdrop-blur-sm z-40"
        if closeOnClick then
            prop.onClick (fun e ->
                e.stopPropagation()
                onClick()
            )
    ]

let private headerWithId (titleId: string option) (title: string) (subtitle: string option) (showClose: bool) (onClose: unit -> unit) =
    Html.div [
        prop.className "flex items-start justify-between gap-4 p-4 md:p-6 border-b border-border-default"
        prop.children [
            Html.div [
                prop.className "flex-1 min-w-0"
                prop.children [
                    Html.h2 [
                        match titleId with
                        | Some id -> prop.id id
                        | None -> ()
                        prop.className "text-lg md:text-xl font-semibold font-display text-text-primary"
                        prop.text title
                    ]
                    match subtitle with
                    | Some sub ->
                        Html.p [
                            prop.className "text-sm text-text-muted mt-1"
                            prop.text sub
                        ]
                    | None -> ()
                ]
            ]
            if showClose then
                Html.button [
                    prop.className (
                        "flex-shrink-0 p-2 -m-2 rounded-lg transition-colors " +
                        "text-text-muted/70 hover:text-text-primary hover:bg-surface-hover"
                    )
                    prop.onClick (fun _ -> onClose())
                    prop.ariaLabel "Schließen"
                    prop.children [ x MD IconColor.Default ]
                ]
        ]
    ]

/// Modal header with title, subtitle, and close button
let header (title: string) (subtitle: string option) (showClose: bool) (onClose: unit -> unit) =
    headerWithId None title subtitle showClose onClose

/// Modal body (scrollable content area)
let body (children: ReactElement list) =
    Html.div [
        prop.className "p-4 md:p-6 overflow-y-auto flex-1"
        prop.children children
    ]

/// Modal body with no padding (for custom layouts)
let bodyNoPadding (children: ReactElement list) =
    Html.div [
        prop.className "overflow-y-auto flex-1"
        prop.children children
    ]

/// Modal footer (for action buttons)
let footer (children: ReactElement list) =
    Html.div [
        prop.className "flex flex-col-reverse sm:flex-row sm:justify-end gap-2 sm:gap-3 p-4 md:p-6 border-t border-border-default bg-surface-elevated/50"
        prop.children children
    ]

/// Modal footer with left-aligned content
let footerWithLeft (leftContent: ReactElement) (rightContent: ReactElement list) =
    Html.div [
        prop.className "flex flex-col sm:flex-row sm:justify-between sm:items-center gap-4 p-4 md:p-6 border-t border-border-default bg-surface-elevated/50"
        prop.children [
            Html.div [
                prop.className "order-2 sm:order-1"
                prop.children [ leftContent ]
            ]
            Html.div [
                prop.className "flex flex-col-reverse sm:flex-row gap-2 sm:gap-3 order-1 sm:order-2"
                prop.children rightContent
            ]
        ]
    ]

// ============================================
// Internal Modal Component (with animation tracking)
// ============================================

/// Internal props for the functional component
type private ModalInternalProps = {
    Props: ModalProps
    Children: ReactElement list
}

/// Die Ids der offenen Dialoge. Esc gehört nur dem obersten, dem mit der größten Id (§7.8 Punkt 6): ohne die Liste
/// schlösse der untere zuerst, weil sein Handler früher am Dokument hängt. Die Id kommt beim Rendern als offen, nicht
/// im Effekt: React führt Effekte vom Kind zum Elternteil aus, gehen zwei verschachtelte Dialoge im selben Rendern
/// auf, bekäme sonst der innere die kleinere.
let mutable private openDialogs: int list = []
let mutable private nextDialogId = 0

/// Was Esc am Dokument bei einem offenen Dialog tut (design-system-m4e7q). Hat ein Baustein die Taste schon genommen
/// (Picker im Dialog, `CaptureDialogEscape`, Tasten der Seite: `defaultPrevented`), tut der Dialog nichts, so schließt
/// ein Druck genau eine Stufe. Ein Esc, das eine laufende IME-Eingabe abbricht, gehört der Eingabe. Sonst schließt er
/// nur, wenn er der oberste ist und `CloseOnEscape` gilt.
let private closesOnEscape (key: string) (composing: bool) (handled: bool) (closeOnEscape: bool) (isTopmost: bool) : bool =
    key = "Escape" && not composing && not handled && closeOnEscape && isTopmost

/// Internal modal component that tracks animation state
[<ReactComponent>]
let private ModalInternal (input: ModalInternalProps) =
    let props = input.Props
    let children = input.Children

    // Esc am Dokument (§7.8 Punkt 6): auch wenn der Fokus nicht im Dialog steht, etwa nach dem Öffnen per Mausklick.
    // Der Auslöser ist das Element, das beim Öffnen den Fokus hatte; gelesen beim ersten Rendern als offen, bevor ein
    // Feld im Dialog den Fokus nimmt.
    let latestProps = React.useRef props
    latestProps.current <- props
    let wasOpen = React.useRef false
    let returnTo: IRefValue<Browser.Types.HTMLElement option> = React.useRef None
    let dialogId = React.useRef 0
    // Ob das letzte Ereignis am offenen Dialog ein Esc am Dokument war, auch eins, das ein anderer Handler genommen
    // hat (`CaptureDialogEscape` schließt „Neue Buchung“ selbst, §7.8 Punkt 6 verlangt den Auslöser trotzdem). Das Merkmal verfällt bei jeder anderen Taste, bei
    // jedem Zeigerdruck und bei jedem Rendern mit offenem Dialog: ein Esc, das nur einen Picker oder ein Feld schließt
    // oder dessen `OnClose` den Dialog stehen lässt, löst beim späteren Schließen per Knopf keinen Rücksprung aus.
    let escapeSeen = React.useRef false
    if props.IsOpen then
        escapeSeen.current <- false
        if not wasOpen.current then
            let active = Browser.Dom.document.activeElement
            returnTo.current <-
                if isNull active || obj.ReferenceEquals (active, Browser.Dom.document.body) then None
                else Some (active :?> Browser.Types.HTMLElement)
            nextDialogId <- nextDialogId + 1
            dialogId.current <- nextDialogId
    wasOpen.current <- props.IsOpen

    React.useEffect (
        (fun () ->
            if not props.IsOpen then
                FsReact.createDisposable ignore
            else
                let id = dialogId.current
                openDialogs <- id :: openDialogs
                // In der Capture-Phase, vor jedem anderen Handler: `CaptureDialogEscape` schließt „Neue Buchung“ schon
                // in seinem Handler, und React baut den Dialog ab, bevor `onEscape` unten die Taste sieht.
                let noteKey (e: Browser.Types.Event) = escapeSeen.current <- (e :?> Browser.Types.KeyboardEvent).key = "Escape"
                let forgetEscape (_: Browser.Types.Event) = escapeSeen.current <- false
                Browser.Dom.document.addEventListener ("keydown", noteKey, true)
                Browser.Dom.document.addEventListener ("pointerdown", forgetEscape, true)
                FsReact.createDisposable (fun () ->
                    openDialogs <- openDialogs |> List.filter ((<>) id)
                    Browser.Dom.document.removeEventListener ("keydown", noteKey, true)
                    Browser.Dom.document.removeEventListener ("pointerdown", forgetEscape, true)
                    // Zurück zum Auslöser nur nach Esc und nur, wenn der Fokus mit dem Dialog verloren ging (auf `body`):
                    // hat der Aufrufer ihn schon woanders hingesetzt, bleibt er dort.
                    let trigger = returnTo.current
                    returnTo.current <- None
                    if escapeSeen.current then
                        escapeSeen.current <- false
                        let active = Browser.Dom.document.activeElement
                        let lost = isNull active || obj.ReferenceEquals (active, Browser.Dom.document.body)
                        match trigger with
                        | Some trigger when lost && (trigger?isConnected: bool) -> trigger.focus ()
                        | _ -> ())),
        [| box props.IsOpen |]
    )

    // Hängt über `PageKeys.OnDocument` am Dokument, nur solange der Dialog offen ist. Weil er mit dem Dialog erst nach
    // den Handlern der Seite (und nach `CaptureDialogEscape`, das vor dem Dialog steht) eingehängt wird, sieht er ein
    // Esc, das einer von ihnen schon genommen hat, als `defaultPrevented`.
    let onEscape (e: Browser.Types.KeyboardEvent) =
        let current = latestProps.current
        let isTopmost = not openDialogs.IsEmpty && List.max openDialogs = dialogId.current
        if closesOnEscape e.key (e?isComposing: bool) e.defaultPrevented current.CloseOnEscape isTopmost then
            e.preventDefault ()
            current.OnClose ()

    // Track if animation has already played (prevents re-animation on re-renders)
    let hasAnimated = React.useRef false

    // Only set hasAnimated when actually showing the modal
    let shouldAnimate =
        if not props.IsOpen then
            false  // Don't track animation state when closed
        elif hasAnimated.current then
            false
        else
            hasAnimated.current <- true
            true

    if not props.IsOpen then
        Html.none
    else
        renderToBody (
            Html.div [
                prop.className ("fixed inset-0 overflow-hidden " + (if props.AboveSheet then "z-[70]" else "z-50"))
                prop.children [
                    PageKeys.OnDocument onEscape
                    // Backdrop (no animation - prevents flicker)
                    backdrop props.OnClose props.CloseOnBackdropClick

                    // Modal container (centered)
                    Html.div [
                        prop.className "fixed inset-0 z-50 flex items-end sm:items-center justify-center p-4 overflow-y-auto"
                        // Die Karte hält ihre eigenen Klicks an, hier kommt nur der Klick daneben an.
                        if props.CloseOnClickBeside then
                            prop.onClick (fun e ->
                                e.stopPropagation ()
                                props.OnClose ())
                        prop.children [
                            // Modal content
                            Html.div [
                                // Markiert die Ebene für den Layout-Sweep (scripts/layout-invariants.mjs).
                                prop.custom ("data-layer", "dialog")
                                match props.TestId with
                                | Some testId -> prop.custom ("data-testid", testId)
                                | None -> ()
                                match props.Question with
                                | Some question ->
                                    prop.role "alertdialog"
                                    prop.custom ("aria-modal", "true")
                                    prop.ariaLabelledBy question.TitleId
                                    prop.ariaDescribedBy question.MessageId
                                | None -> ()
                                prop.className (
                                    "relative z-50 w-full bg-surface-card border border-border-default shadow-2xl " +
                                    (if shouldAnimate then "animate-scale-in " else "") +
                                    "flex flex-col max-h-[90vh] " +
                                    sizeToClass props.Size + " " +
                                    sizeToMobileClass props.Size
                                )
                                prop.onClick (fun e -> e.stopPropagation())
                                prop.children [
                                    // Header (if title provided)
                                    match props.Title with
                                    | Some title ->
                                        headerWithId (props.Question |> Option.map (fun q -> q.TitleId)) title props.Subtitle props.ShowCloseButton props.OnClose
                                    | None ->
                                        // Just show close button if no title
                                        if props.ShowCloseButton then
                                            Html.div [
                                                prop.className "absolute top-4 right-4 z-10"
                                                prop.children [
                                                    Html.button [
                                                        prop.className (
                                                            "p-2 rounded-lg transition-colors " +
                                                            "text-text-muted/70 hover:text-text-primary hover:bg-surface-hover"
                                                        )
                                                        prop.onClick (fun _ -> props.OnClose())
                                                        prop.ariaLabel "Schließen"
                                                        prop.children [ x MD IconColor.Default ]
                                                    ]
                                                ]
                                            ]

                                    // Content
                                    yield! children
                                ]
                            ]
                        ]
                    ]
                ]
            ]
        )

// ============================================
// Main Modal Component
// ============================================

/// Complete modal with props and children (renders via portal to body)
/// Animation only plays on first render, not on re-renders
let view (props: ModalProps) (children: ReactElement list) =
    ModalInternal { Props = props; Children = children }

// ============================================
// Convenience Functions
// ============================================

/// Simple modal with title
let simple (isOpen: bool) (title: string) (onClose: unit -> unit) (children: ReactElement list) =
    view {
        defaultProps with
            IsOpen = isOpen
            Title = Some title
            OnClose = onClose
    } children

/// Modal without title (custom header)
let custom (isOpen: bool) (onClose: unit -> unit) (size: ModalSize) (children: ReactElement list) =
    view {
        defaultProps with
            IsOpen = isOpen
            OnClose = onClose
            Size = size
            Title = None
    } children

/// Full-screen modal (for mobile forms)
let fullScreen (isOpen: bool) (title: string) (onClose: unit -> unit) (children: ReactElement list) =
    view {
        defaultProps with
            IsOpen = isOpen
            Title = Some title
            OnClose = onClose
            Size = Full
    } children

/// Confirmation dialog
let confirm
    (isOpen: bool)
    (title: string)
    (message: string)
    (confirmText: string)
    (onConfirm: unit -> unit)
    (onCancel: unit -> unit) =

    view {
        defaultProps with
            IsOpen = isOpen
            Title = Some title
            OnClose = onCancel
            Size = Small
    } [
        body [
            Html.p [
                prop.className "text-text-secondary"
                prop.text message
            ]
        ]
        footer [
            Button.ghost "Abbrechen" onCancel
            Button.primary confirmText onConfirm
        ]
    ]

/// Danger confirmation dialog (for destructive actions)
let confirmDanger
    (isOpen: bool)
    (title: string)
    (message: string)
    (confirmText: string)
    (onConfirm: unit -> unit)
    (onCancel: unit -> unit) =

    view {
        defaultProps with
            IsOpen = isOpen
            Title = Some title
            OnClose = onCancel
            Size = Small
    } [
        body [
            Html.p [
                prop.className "text-text-secondary"
                prop.text message
            ]
        ]
        footer [
            Button.ghost "Abbrechen" onCancel
            Button.danger confirmText onConfirm
        ]
    ]

/// Eine Rückfrage vor dem Verwerfen, deren linker Knopf einen eigenen Text trägt.
type ConfirmDangerProps = {
    IsOpen: bool
    Title: string
    Message: string
    /// Der linke Knopf statt „Abbrechen“, etwa „Weiter eingeben“. Er hat beim Öffnen den Fokus.
    CancelText: string
    ConfirmText: string
    OnConfirm: unit -> unit
    /// Linker Knopf, ✕, Esc und Klick neben den Dialog.
    OnCancel: unit -> unit
    TestId: string option
}

let private confirmCancelTestId = "confirm-danger-cancel"

/// Feste Ids: höchstens eine Rückfrage ist zugleich offen.
let private confirmQuestion = { TitleId = "confirm-danger-title"; MessageId = "confirm-danger-message" }

/// Setzt den Fokus beim Einhängen auf den linken Knopf: ein versehentliches Enter löst nichts aus (wie
/// `BottomSheet.confirmDanger`).
[<ReactComponent>]
let private FocusConfirmCancel () =
    React.useEffect (
        (fun () ->
            let cancel = Browser.Dom.document.querySelector $"[data-testid='{confirmCancelTestId}']"
            if not (isNull cancel) then (cancel :?> Browser.Types.HTMLElement).focus ()),
        [||]
    )
    Html.none

/// Wie `confirmDanger`, mit eigenem Text für den linken Knopf, Fokus darauf und über einem offenen Sheet
/// (ledger-p2pgd, „Angefangene Buchung verwerfen?“), für Screenreader ein `alertdialog` mit Titel und Text.
/// Wohin der Fokus nach dem Schließen geht, setzt der Aufrufer.
let confirmDangerWith (props: ConfirmDangerProps) =
    view {
        defaultProps with
            IsOpen = props.IsOpen
            Title = Some props.Title
            OnClose = props.OnCancel
            Size = Small
            TestId = props.TestId
            AboveSheet = true
            CloseOnClickBeside = true
            Question = Some confirmQuestion
    } [
        body [
            Html.p [
                prop.id confirmQuestion.MessageId
                prop.className "text-text-secondary"
                prop.text props.Message
            ]
        ]
        footer [
            Button.view
                { Button.defaultProps with
                    Text = props.CancelText
                    Variant = Button.Ghost
                    TestId = Some confirmCancelTestId
                    OnClick = props.OnCancel }
            Button.danger props.ConfirmText props.OnConfirm
        ]
        FocusConfirmCancel ()
    ]

/// Alert/info dialog (single button)
let alert
    (isOpen: bool)
    (title: string)
    (message: string)
    (buttonText: string)
    (onClose: unit -> unit) =

    view {
        defaultProps with
            IsOpen = isOpen
            Title = Some title
            OnClose = onClose
            Size = Small
    } [
        body [
            Html.p [
                prop.className "text-text-secondary"
                prop.text message
            ]
        ]
        footer [
            Button.primary buttonText onClose
        ]
    ]

// ============================================
// Loading Modal
// ============================================

/// Loading overlay modal (no close button, renders via portal)
let loading (isOpen: bool) (message: string) =
    if not isOpen then
        Html.none
    else
        renderToBody (
            Html.div [
                prop.className "fixed inset-0 z-50 flex items-center justify-center"
                prop.children [
                    // Backdrop (no click to close)
                    Html.div [
                        prop.className "absolute inset-0 bg-black/70 backdrop-blur-sm"
                    ]
                    // Content
                    Html.div [
                        prop.className "relative z-10 flex flex-col items-center gap-4 p-8 bg-surface-card rounded-xl border border-border-default shadow-2xl animate-scale-in"
                        prop.children [
                            // Spinner
                            Html.div [
                                prop.className "proto-spinner lg text-accent"
                            ]
                            Html.p [
                                prop.className "text-text-secondary text-center"
                                prop.text message
                            ]
                        ]
                    ]
                ]
            ]
        )
