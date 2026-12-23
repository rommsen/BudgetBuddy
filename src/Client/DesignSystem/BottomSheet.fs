module Client.DesignSystem.BottomSheet

open Feliz
open Fable.Core
open Fable.Core.JsInterop
open Client.DesignSystem.Tokens

[<Import("createPortal", from="react-dom")>]
let private createPortal (element: ReactElement) (container: Browser.Types.Element) : ReactElement = jsNative

let private renderToBody (element: ReactElement) =
    createPortal element Browser.Dom.document.body

// ---------------------------------------------------------------------------
// Types
// ---------------------------------------------------------------------------

type BottomSheetProps = {
    IsOpen: bool
    OnClose: unit -> unit
    Title: string
    Subtitle: string option
    Footer: ReactElement list option
}

// Internal props for the React functional component
type private BottomSheetInternalProps = {
    Props: BottomSheetProps
    Children: ReactElement list
    /// Feste Höhe (`.fixed-height`), damit das Sheet beim Wechsel des Inhalts nicht springt.
    FixedHeight: bool
    /// Hält beim Ausfahren den letzten Inhalt (`inspector`, `viewHeld`): zu ist es nicht bedienbar.
    Held: bool
    /// Knöpfe im Kopf, links neben Schließen.
    HeaderActions: ReactElement list
    /// Fester Bereich zwischen Kopf und scrollendem Inhalt.
    Pinned: ReactElement list
    /// Der scrollende Inhalt (`.sheet-body`) für den Aufrufer, etwa um eine Scrollposition zu merken.
    BodyRef: IRefValue<Browser.Types.HTMLElement option> option
    /// Fast ganzer Bildschirm (`.tall`, nur mit `FixedHeight`), der Untertitel bricht um.
    Tall: bool
    /// Klein über dem Titel (`.sheet-overline`), etwa die Gruppe einer Kategorie (budgeting-rp097).
    Overline: string option
    /// Ein eigener Kopf statt Titel und Schließen (`withHead`, factsheets-rxszj): links und rechts je ein Textknopf.
    CustomHead: ReactElement list option
    /// `data-testid` am Sheet (`.bottom-sheet`), `None` ohne.
    TestId: string option
    /// Das Sheet gilt nur unter 1024 px (`lg:hidden` an der Hülle), darüber steht ein Panel oder Dialog an seiner Stelle.
    /// Die Seite sperrt das Scrollen dann nur unter 1024 px.
    BelowLgOnly: bool
    /// Was die Zurücktaste am Handy statt `OnClose` tut (`viewWithBack`), `None`: dasselbe wie Schließen.
    OnBack: (unit -> unit) option
}

/// Eine Rückfrage im Sheet (budgeting-r3wq8): `confirmDanger` als Gegenstück zu `Modal.confirmDanger`,
/// `confirm` als Gegenstück zu `Modal.confirm` (budgeting-xp46a).
type ConfirmDangerProps = {
    Title: string
    Message: string
    /// Der bestätigende Knopf, etwa "Entfernen".
    ConfirmText: string
    OnConfirm: unit -> unit
    OnCancel: unit -> unit
    /// Wohin der Fokus nach dem Schließen geht, als CSS-Selektor (budgeting-g2ty9, F3): der Knopf, der die
    /// Rückfrage geöffnet hat, an ihrer Stelle wieder gezeigt. Nach "Abbrechen" ist er wieder bedienbar, nach
    /// dem Bestätigen trägt er den laufenden Aufruf (`IsBusy`, fokussierbar). `None`: der Fokus bleibt, wo
    /// der Browser ihn lässt.
    ReturnFocus: string option
}

// ---------------------------------------------------------------------------
// Helpers
// ---------------------------------------------------------------------------

/// Renders a section title label (e.g. "Vorgeschlagen", "Zuletzt verwendet")
let sectionTitle (title: string) : ReactElement =
    PickerParts.groupHeader title

/// Renders a chip button used in suggestion / recent sections.
/// Selection commits on the real `click` — committing on pointerdown lets the
/// browser's synthetic click fall through to whatever sits behind the sheet
/// once it closes (the mobile "ghost click"). preventDefault on mousedown
/// keeps the search input focused so the keyboard doesn't shift the layout
/// between tap and click.
let chipButton (text: string) (isSuggested: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.className (
            if isSuggested then "chip suggested"
            else "chip"
        )
        prop.onMouseDown (fun e -> e.preventDefault())
        prop.onClick (fun e ->
            e.stopPropagation()
            onClick()
        )
        prop.text text
    ]

/// Wie `chipButton`, mit 48 px Trefferfläche am Handy und 36 px ab md (ledger-at63w, Zuletzt-Chips im
/// Formular "Neue Buchung"). Hält wie `chipButton` den Fokus im Eingabefeld, die Tastatur bleibt offen.
let chipButtonTouch (text: string) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.className "chip chip-touch"
        prop.onMouseDown (fun e -> e.preventDefault())
        prop.onClick (fun e ->
            e.stopPropagation()
            onClick()
        )
        prop.text text
    ]

/// Options-Zeile für Sortier- und Auswahl-Sheets (ledger-skpcx, ADR 0049): Beschriftung
/// links, ein Haken rechts bei der gewählten Option, 48 px Trefferfläche am Handy, 44 px ab md. Der Tipp
/// committet auf dem echten `click`, nicht auf `pointerdown` (siehe `chipButton`).
let optionRow (label: string) (isSelected: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.className $"w-full text-left category-item {Tokens.TouchTargets.mobileMinHeight} md:min-h-11 flex items-center justify-between gap-3 min-w-0"
        prop.custom ("aria-pressed", isSelected)
        prop.onClick (fun e ->
            e.stopPropagation()
            onClick ()
        )
        prop.children [
            Truncate.text (if isSelected then "text-sm font-semibold text-accent" else "text-sm") label
            if isSelected then
                Client.DesignSystem.Icons.check Client.DesignSystem.Icons.SM Client.DesignSystem.Icons.Accent
        ]
    ]

/// Locks page scrolling while the sheet is open (restores on close/unmount).
let private useBodyScrollLock (isOpen: bool) =
    React.useEffect (
        (fun () ->
            if isOpen then Viewport.lockBodyScroll ()
            FsReact.createDisposable (fun () -> if isOpen then Viewport.unlockBodyScroll ())),
        [| box isOpen |]
    )

// ---------------------------------------------------------------------------
// Generic BottomSheet view
// ---------------------------------------------------------------------------

[<ReactComponent>]
let private BottomSheetInternal (input: BottomSheetInternalProps) =
    let props = input.Props
    let children = input.Children

    let activeClass = if props.IsOpen then " active" else ""
    let heightClass = if input.FixedHeight then (if input.Tall then " fixed-height tall" else " fixed-height") else ""

    // Die Zurücktaste am Handy schließt das oberste Sheet (design-system-b4k7r).
    CloseRequests.useLayer CloseRequests.Sheet props.IsOpen (input.OnBack |> Option.defaultValue props.OnClose) |> ignore

    useBodyScrollLock (props.IsOpen && not (input.BelowLgOnly && Viewport.isInspectorPanelViewport ()))

    renderToBody (
        Html.div [
            if input.BelowLgOnly then prop.className "lg:hidden"
            prop.children [
                // Overlay
                Html.div [
                    prop.className ("overlay" + activeClass)
                    prop.onClick (fun e ->
                        e.stopPropagation()
                        props.OnClose()
                    )
                ]

                // Bottom sheet container
                Html.div [
                    prop.className ("bottom-sheet" + heightClass + activeClass)
                    // Die Test-Id nur am offenen Sheet: ein geschlossenes zählt nicht als Ebene.
                    match input.TestId with
                    | Some testId when props.IsOpen -> prop.custom ("data-testid", testId)
                    | _ -> ()
                    // Zu oder beim Ausfahren: nicht bedienbar, für den Screenreader nicht da.
                    if input.Held && not props.IsOpen then
                        prop.inert true
                        prop.custom ("aria-hidden", true)
                    prop.onClick (fun e -> e.stopPropagation())
                    prop.children [
                        // Drag handle
                        Html.div [
                            prop.className "sheet-handle"
                        ]

                        // Header
                        match input.CustomHead with
                        | Some head ->
                            Html.div [
                                prop.className $"flex min-h-14 items-center gap-1 border-b {Borders.subtle} px-1 py-1"
                                prop.children head
                            ]
                        | None ->
                            Html.div [
                                prop.className "sheet-header"
                                prop.children [
                                    Html.div [
                                        prop.children [
                                            match input.Overline with
                                            | Some overline ->
                                                Html.span [
                                                    prop.className "sheet-overline"
                                                    prop.title overline
                                                    prop.text overline
                                                ]
                                            | None -> ()
                                            // Ein langer Titel kürzt im festen Kopf, der title trägt ihn ganz.
                                            Html.h3 [
                                                prop.title props.Title
                                                prop.text props.Title
                                            ]
                                            match props.Subtitle with
                                            | Some sub ->
                                                Html.p [
                                                    prop.title sub
                                                    prop.text sub
                                                ]
                                            | None -> ()
                                        ]
                                    ]
                                    if not (List.isEmpty input.HeaderActions) then
                                        Html.div [
                                            prop.className "sheet-header-actions"
                                            prop.children input.HeaderActions
                                        ]
                                    Html.button [
                                        prop.className "sheet-close"
                                        prop.ariaLabel "Schließen"
                                        prop.onClick (fun _ -> props.OnClose())
                                        prop.children [ Client.DesignSystem.Icons.x Client.DesignSystem.Icons.XS Client.DesignSystem.Icons.Default ]
                                    ]
                                ]
                            ]

                        if not (List.isEmpty input.Pinned) then
                            Html.div [
                                prop.className "sheet-pinned"
                                prop.children input.Pinned
                            ]

                        // Scrollable body
                        Html.div [
                            prop.className "sheet-body"
                            match input.BodyRef with
                            | Some bodyRef -> prop.ref bodyRef
                            | None -> ()
                            prop.children [ CloseRequests.content props.IsOpen children ]
                        ]

                        // Optional footer (outside sheet-body, stays fixed at bottom)
                        match props.Footer with
                        | Some footerChildren ->
                            Html.div [
                                prop.className "rule-sheet-footer"
                                prop.children footerChildren
                            ]
                        | None -> ()
                    ]
                ]
            ]
        ]
    )

/// Renders a bottom sheet with overlay, drag handle, header and scrollable body.
/// The sheet and overlay are always in the DOM; visibility is toggled via the `.active` CSS class.
let view (props: BottomSheetProps) (children: ReactElement list) : ReactElement =
    BottomSheetInternal { Props = props; Children = children; FixedHeight = false; Held = false; HeaderActions = []; Pinned = []; BodyRef = None; Tall = false; Overline = None; CustomHead = None; TestId = None; BelowLgOnly = false; OnBack = None }

/// Wie `view`, `onBack` ist der Weg der Zurücktaste am Handy, solange er gesetzt ist: für ein Sheet, dessen Schließen aus
/// einer Auswahl heraus alles schließt, während „Zurück“ erst ins Sheet zurückführt (Filter im Kassenbuch, §7.15).
let viewWithBack (onBack: (unit -> unit) option) (props: BottomSheetProps) (children: ReactElement list) : ReactElement =
    BottomSheetInternal { Props = props; Children = children; FixedHeight = false; Held = false; HeaderActions = []; Pinned = []; BodyRef = None; Tall = false; Overline = None; CustomHead = None; TestId = None; BelowLgOnly = false; OnBack = onBack }

/// Wie `view`, mit `data-testid` am offenen Sheet (`.bottom-sheet`), nur unter 1024 px (`lg:hidden` an der Hülle): ab
/// 1024 px steht an seiner Stelle ein Panel oder Dialog. Detail einer Position und „Neues Papier im Depot“ im Kassenbuch
/// (ledger-qj7tk).
let viewBelowLg (testId: string) (props: BottomSheetProps) (children: ReactElement list) : ReactElement =
    BottomSheetInternal { Props = props; Children = children; FixedHeight = false; Held = false; HeaderActions = []; Pinned = []; BodyRef = None; Tall = false; Overline = None; CustomHead = None; TestId = Some testId; BelowLgOnly = true; OnBack = None }

/// Wie `view`, `bodyRef` zeigt auf den scrollenden Inhalt (`.sheet-body`). Für ein Sheet, das seinen Inhalt wechselt
/// und bei der Rückkehr die Stelle wieder setzt (Detail-Sheet im Kassenbuch, ledger-hme9k).
let viewWithBody (bodyRef: IRefValue<Browser.Types.HTMLElement option>) (props: BottomSheetProps) (children: ReactElement list) : ReactElement =
    BottomSheetInternal { Props = props; Children = children; FixedHeight = false; Held = false; HeaderActions = []; Pinned = []; BodyRef = Some bodyRef; Tall = false; Overline = None; CustomHead = None; TestId = None; BelowLgOnly = false; OnBack = None }

type private HeldContent = {
    Overline: string option
    Title: string
    Subtitle: string option
    Footer: ReactElement list option
    HeaderActions: ReactElement list
    Pinned: ReactElement list
    Children: ReactElement list
}

/// Solange das Sheet ausfährt, steht sein letzter Inhalt noch da (`.bottom-sheet`, 450 ms).
[<Literal>]
let private ExitDurationMs = 500

[<ReactComponent>]
let private HeldSheet (props: BottomSheetProps, fixedHeight: bool, overline: string option, headerActions: ReactElement list, pinned: ReactElement list, children: ReactElement list) =
    let held = React.useRef<HeldContent option> None
    let released, setReleased = React.useState 0
    if props.IsOpen then
        held.current <- Some { Overline = overline; Title = props.Title; Subtitle = props.Subtitle; Footer = props.Footer; HeaderActions = headerActions; Pinned = pinned; Children = children }
    React.useEffect (
        (fun () ->
            if props.IsOpen then
                FsReact.createDisposable ignore
            else
                let timer =
                    Fable.Core.JS.setTimeout
                        (fun () ->
                            held.current <- None
                            setReleased (released + 1))
                        ExitDurationMs
                FsReact.createDisposable (fun () -> Fable.Core.JS.clearTimeout timer)),
        [| box props.IsOpen |]
    )
    let shown =
        held.current
        |> Option.defaultValue { Overline = overline; Title = props.Title; Subtitle = props.Subtitle; Footer = props.Footer; HeaderActions = []; Pinned = []; Children = [] }
    BottomSheetInternal
        { Props = { props with Title = shown.Title; Subtitle = shown.Subtitle; Footer = shown.Footer }
          Children = shown.Children
          FixedHeight = fixedHeight
          Held = true
          HeaderActions = shown.HeaderActions
          Pinned = shown.Pinned
          BodyRef = None
          Tall = false
          Overline = shown.Overline
          CustomHead = None; TestId = None; BelowLgOnly = false; OnBack = None }

/// Das Sheet für den Inspektor (budgeting-g8s3w): feste Höhe, `headerActions` stehen im Kopf links
/// neben Schließen, Titel und Unterzeile kürzen statt umzubrechen, `pinned` steht fest zwischen Kopf und
/// Inhalt, nur `children` scrollt. Mit offener Tastatur wird es kleiner (ADR 0005). Bleibt immer
/// gerendert, `IsOpen` fährt es ein und aus, der Inhalt hält sich dabei selbst.
let inspector
    (props: BottomSheetProps)
    (headerActions: ReactElement list)
    (pinned: ReactElement list)
    (children: ReactElement list)
    : ReactElement =
    HeldSheet (props, true, None, headerActions, pinned, children)

/// Wie `inspector`, aber fast über den ganzen Bildschirm, und der Untertitel bricht um (`.tall`, Sheet „Minus
/// ausgleichen“, budgeting-q8m4z): eine lange Liste von Feldern zeigt mehrere Zeilen. Nur offen gerendert.
let tallInspector
    (props: BottomSheetProps)
    (headerActions: ReactElement list)
    (pinned: ReactElement list)
    (children: ReactElement list)
    : ReactElement =
    BottomSheetInternal
        { Props = props
          Children = children
          FixedHeight = true
          Held = false
          HeaderActions = headerActions
          Pinned = pinned
          BodyRef = None
          Tall = true
          Overline = None
          CustomHead = None; TestId = None; BelowLgOnly = false; OnBack = None }

/// Wie `withHead`, `pinned` steht fest zwischen Kopf und scrollendem Inhalt (`.sheet-pinned`), etwa die Meldungen beim
/// „Speichern“ im Kopf (factsheets-n5b2z): sie bleiben sichtbar, wo auch immer der Inhalt gerade steht.
let withHeadPinned (props: BottomSheetProps) (head: ReactElement list) (pinned: ReactElement list) (children: ReactElement list) : ReactElement =
    BottomSheetInternal
        { Props = props
          Children =
            Html.h3 [ prop.className "sr-only"; prop.text props.Title ] :: children
          FixedHeight = true
          Held = false
          HeaderActions = []
          Pinned = pinned
          BodyRef = None
          Tall = true
          Overline = None
          CustomHead = Some head; TestId = None; BelowLgOnly = false; OnBack = None }

/// Sheet mit eigenem Kopf (factsheets-rxszj, Skizze der Steckbriefe am Handy): statt Titel und Schließen steht oben
/// `head`, eine Zeile 56 px mit Linie `border-subtle` darunter, etwa „‹ Übersicht“ links und „Bearbeiten“ rechts oder
/// „Abbrechen“, Titel und „Speichern“ (Bausteine `headAction`, `headTitle`). Fast über den ganzen Bildschirm wie
/// `tallInspector`, der Inhalt scrollt. Nur offen gerendert. `Title` benennt das Sheet nur für den Screenreader.
let withHead (props: BottomSheetProps) (head: ReactElement list) (children: ReactElement list) : ReactElement =
    withHeadPinned props head [] children

/// Der Ton eines Knopfs im Kopf von `withHead` (`headAction`, `headActionLocked`).
type HeadActionTone =
    | Quiet
    | Lead

/// Grundklasse und Ton der Knöpfe im Kopf von `withHead`; `stateClass` ist die Klasse für den beschäftigten oder
/// gesperrten Zustand.
let private headActionClass (stateClass: string) (tone: HeadActionTone) : string =
    $"inline-flex min-h-[48px] shrink-0 items-center gap-1.5 px-3 touch-manipulation {stateClass} "
    + match tone with
      | Quiet -> $"{FontSizes.body} {Colors.textSecondary}"
      | Lead -> $"{FontSizes.body} {Colors.accent} {FontWeights.semibold}"

/// Ein Textknopf im Kopf von `withHead`, 48 px hoch: `Quiet` in `text-secondary` („‹ Übersicht“, „Abbrechen“), `Lead` im
/// Akzent halbfett („Bearbeiten“, „Speichern“). `busy`: der Aufruf läuft, wie `Button.view` mit `IsBusy` (§5): Spinner vor
/// dem Text, `aria-busy` und `aria-disabled`, ein Tipp tut nichts, der Fokus bleibt.
let headAction (testId: string) (tone: HeadActionTone) (label: string) (busy: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", testId)
        if busy then prop.ariaBusy true
        if busy then prop.ariaDisabled true
        prop.className (headActionClass "aria-disabled:cursor-wait" tone)
        prop.onClick (fun _ -> if not busy then onClick ())
        prop.children [
            if busy then Html.span [ prop.className "proto-spinner sm" ]
            Html.span [ prop.text label ]
        ]
    ]

/// Wie `headAction`, aber gesperrt statt beschäftigt (factsheets-grmc9: „Abbrechen“, solange das Formular speichert oder
/// löscht): `locked` dämpft den Knopf wie `Detail.panelButton` (`disabled`, `opacity-50`), ohne Spinner, ein Tipp tut
/// nichts.
let headActionLocked (testId: string) (tone: HeadActionTone) (label: string) (locked: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", testId)
        prop.disabled locked
        prop.className (headActionClass "disabled:opacity-50" tone)
        prop.onClick (fun _ -> if not locked then onClick ())
        prop.children [ Html.span [ prop.text label ] ]
    ]

/// Der Titel in der Mitte des Kopfs von `withHead`: Display-Schrift halbfett, gekürzt mit `title`.
let headTitle (title: string) : ReactElement =
    Html.div [
        prop.className $"min-w-0 flex-1 truncate text-center {FontSizes.body} {Fonts.display} {FontWeights.semibold}"
        prop.title title
        prop.text title
    ]

/// Leerer Platz im Kopf von `withHead`, der den Titel mittig hält oder die Knöpfe auseinander schiebt.
let headSpacer () : ReactElement = Html.div [ prop.className "flex-1" ]

/// Wie `view`, aber der letzte Inhalt samt Fuß bleibt stehen, solange das Sheet ausfährt, und zu ist es nicht
/// bedienbar: für ein Sheet, dessen Inhalt am Zustand hängt, der beim Schließen wegfällt oder wechselt (Sheet
/// „Angepinnt“, budgeting-w9yt4; Sheet „Abrufen“, banking-import-d0fey). Muss offen wie zu gerendert bleiben,
/// sonst geht der gehaltene Inhalt verloren.
let viewHeld (props: BottomSheetProps) (children: ReactElement list) : ReactElement =
    HeldSheet (props, false, None, [], [], children)

/// Wie `viewHeld`, mit `overline` klein über dem Titel (Sheet einer Zeile im Report, budgeting-rp097, Skizze Board D:
/// oben die Gruppe, darunter der Name).
let viewHeldWithOverline (overline: string) (props: BottomSheetProps) (children: ReactElement list) : ReactElement =
    HeldSheet (props, false, Some overline, [], [], children)

// ---------------------------------------------------------------------------
// Rückfrage im Sheet
// ---------------------------------------------------------------------------

type private ConfirmBlockProps = {
    Props: ConfirmDangerProps
    /// Roter Knopf (`confirmDanger`) oder Akzent (`confirm`).
    Danger: bool
}

/// Die Rückfrage als Block im Sheet: Titel, Text, "Abbrechen" und der Knopf. `role "alertdialog"` mit
/// `aria-labelledby` auf den Titel und `aria-describedby` auf den Text, ohne `aria-modal`: sie steht im
/// Fluss des Sheets, nicht darüber, und fängt den Fokus nicht (Styleguide §5). Beim Öffnen hat "Abbrechen"
/// den Fokus, ein versehentliches Enter löst nichts aus. Escape bricht ab wie "Abbrechen". Nach dem
/// Schließen geht der Fokus auf `ReturnFocus`, sonst läge er auf `body` (budgeting-g2ty9, F3). Das nur, wenn
/// er beim Aushängen noch in der Rückfrage lag oder auf `body` gefallen ist: wer im Feld darüber tippt und
/// sie damit schließt, behält den Fokus im Feld (budgeting-f4k9n, M1).
[<ReactComponent>]
let private ConfirmBlock (input: ConfirmBlockProps) =
    let props = input.Props
    let container = React.useRef<Browser.Types.HTMLElement option> None
    // Die Id entsteht einmal je Rückfrage, nicht je Render.
    let id = React.useMemo ((fun () -> string (System.Guid.NewGuid())), [||])
    let titleId = $"confirm-title-{id}"
    let messageId = $"confirm-message-{id}"
    let returnFocus = props.ReturnFocus
    // Eine eigene Ebene über dem Sheet: die Zurücktaste am Handy bricht zuerst die Rückfrage ab (design-system-b4k7r).
    CloseRequests.useQuestionLayer props.OnCancel
    React.useEffect (
        (fun () ->
            // Beim Aushängen ist die Ref schon geleert: das Element hier festhalten.
            let mounted = container.current
            match mounted with
            | Some el ->
                match el.querySelector "[data-confirm-cancel] button" with
                | null -> ()
                | cancel -> (cancel :?> Browser.Types.HTMLElement).focus ()
            | None -> ()
            FsReact.createDisposable (fun () ->
                // Zurück nur, wenn der Fokus beim Aushängen noch in der Rückfrage lag oder mit ihr auf `body`
                // gefallen ist (Abbrechen, Escape, Bestätigen). Schließt sie, weil im Betrags- oder Datumsfeld
                // getippt wurde, bleibt der Fokus dort (budgeting-f4k9n, M1).
                let active = Browser.Dom.document.activeElement
                let focusLost =
                    isNull active
                    || obj.ReferenceEquals (active, Browser.Dom.document.body)
                    || mounted |> Option.exists (fun el -> el.contains active)
                match returnFocus with
                | Some selector when focusLost ->
                    // Erst nach dem Render, der den auslösenden Knopf wieder zeigt.
                    Browser.Dom.window.setTimeout (
                        (fun () ->
                            match Browser.Dom.document.querySelector selector with
                            | null -> ()
                            | target -> (target :?> Browser.Types.HTMLElement).focus ()),
                        0
                    )
                    |> ignore
                | _ -> ())),
        [||]
    )
    let border = if input.Danger then "border-error/20" else Tokens.Borders.default'
    Html.div [
        prop.ref container
        prop.onKeyDown (fun e ->
            if e.key = "Escape" then
                e.preventDefault ()
                e.stopPropagation ()
                props.OnCancel ())
        prop.role "alertdialog"
        prop.ariaLabelledBy titleId
        prop.ariaDescribedBy messageId
        prop.custom ("data-testid", (if input.Danger then "confirm-danger" else "confirm-sheet"))
        prop.className $"flex flex-col gap-2 rounded-xl border {border} bg-surface-card p-4"
        prop.children [
            Html.h3 [ prop.id titleId; prop.className Tokens.ListRoles.primary; prop.text props.Title ]
            Html.p [ prop.id messageId; prop.className Tokens.ListRoles.secondary; prop.text props.Message ]
            Html.div [
                prop.className "grid grid-cols-2 gap-2"
                prop.children [
                    Html.div [
                        prop.custom ("data-confirm-cancel", "true")
                        prop.children [
                            Button.view
                                { Button.defaultProps with
                                    Text = "Abbrechen"
                                    Variant = Button.Secondary
                                    ClassName = Some $"w-full {Tokens.TouchTargets.sheetMinHeight}"
                                    OnClick = props.OnCancel }
                        ]
                    ]
                    Button.view
                        { Button.defaultProps with
                            Text = props.ConfirmText
                            Variant = (if input.Danger then Button.Danger else Button.Primary)
                            ClassName = Some $"w-full {Tokens.TouchTargets.sheetMinHeight}"
                            OnClick = props.OnConfirm }
                ]
            ]
        ]
    ]

/// Rückfrage vor einer zerstörenden Aktion im Sheet, der Knopf rot (budgeting-r3wq8). Gegenstück zu
/// `Modal.confirmDanger`.
let confirmDanger (props: ConfirmDangerProps) = ConfirmBlock { Props = props; Danger = true }

/// Rückfrage vor einer Aktion mit Folgen im Sheet, der Knopf im Akzent (budgeting-xp46a, erster Nutzer: der
/// Wechsel der Art eines Targets). Gegenstück zu `Modal.confirm`. Dieselben Felder wie `confirmDanger`.
let confirm (props: ConfirmDangerProps) = ConfirmBlock { Props = props; Danger = false }
