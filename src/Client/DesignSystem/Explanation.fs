/// Die Erklärung zu einer Zahl im Kopf (budgeting-hv4t8, Skizze „Budget-Kopf: Überziehung erklären“): am PC ein Popover
/// unter seinem Knopf, am Handy der Inhalt eines `BottomSheet`. Bausteine: Hülle, Titel, Satz, Ursache als Zeile und die
/// Zeile unter dem Hauptknopf. Den Inhalt setzt der Aufrufer; welche Hülle steht, entscheidet er zur Renderzeit (ADR 0043).
module Client.DesignSystem.Explanation

open Fable.Core.JsInterop
open Feliz
open Client.DesignSystem.Tokens

/// Die Breite des Popovers: 420 px, höchstens die Fensterbreite abzüglich Rand.
let popoverWidthClass = "w-[min(92vw,420px)]"

[<ReactComponent>]
let private PopoverShell (testId: string, title: string, onClose: unit -> unit, onClickOutside: unit -> unit, children: ReactElement list) =
    let containerRef = React.useRef<Browser.Types.HTMLElement option> None
    // Ein Klick daneben schließt (Muster `FilterPopover`), der Fokus bleibt, wo geklickt wurde (`onClickOutside`). Der
    // Knopf, der öffnet, hält seinen `mousedown` selbst zurück.
    React.useEffect (
        (fun () ->
            let handle (e: Browser.Types.Event) =
                match containerRef.current with
                | Some container when not (container.contains (e.target :?> Browser.Types.Node)) -> onClickOutside ()
                | _ -> ()
            Browser.Dom.document.addEventListener ("mousedown", handle)
            { new System.IDisposable with
                member _.Dispose() = Browser.Dom.document.removeEventListener ("mousedown", handle) }),
        [||]
    )
    Html.div [
        prop.ref containerRef
        prop.custom ("data-testid", testId)
        // Markiert die Ebene für den Layout-Sweep (scripts/layout-invariants.mjs).
        prop.custom ("data-layer", "popover")
        prop.role "dialog"
        prop.ariaLabel title
        prop.className
            $"absolute left-0 top-full z-30 mt-2 {popoverWidthClass} max-h-[calc(100vh-12rem)] overflow-y-auto flex flex-col gap-3 {Radius.sm} border {Borders.default'} bg-surface-elevated shadow-2xl px-[18px] pt-[18px] pb-4"
        prop.children [
            // Esc schließt auch, wenn der Fokus noch auf dem Knopf steht, der geöffnet hat (§7.8). Die Tasten der Seite
            // lassen Esc liegen, solange die Erklärung offen ist (`LayerOpen`); eine schon genommene Taste bleibt liegen.
            PageKeys.OnDocument (fun e ->
                if e.key = "Escape" && not e.defaultPrevented then
                    e.preventDefault ()
                    onClose ())
            yield! children
        ]
    ]

/// Das Popover am PC unter seinem Knopf: 420 px breit, Fläche `surface-elevated`, Rand `border`, Schatten, Radius 12 px,
/// Innenabstand 18 px (unten 16 px), 12 px zwischen den Teilen, `role="dialog"` mit dem Titel als Namen. Esc ruft
/// `onClose` (der Aufrufer setzt den Fokus zurück auf den Knopf, ebenso beim ✕ in `popoverHead`), ein Klick daneben
/// ruft `onClickOutside` (schließen ohne Fokuswechsel, der Fokus bleibt, wo geklickt wurde). Höchstens so hoch
/// wie das Fenster abzüglich 12 rem, darüber scrollt der Inhalt (eine Erklärung mit zwei Abschnitten am PC bei 1024 px).
/// Der Aufrufer stellt Knopf und Popover in eine Hülle mit `position:relative`.
let popover (testId: string) (title: string) (onClose: unit -> unit) (onClickOutside: unit -> unit) (children: ReactElement list) =
    PopoverShell(testId, title, onClose, onClickOutside, children)

/// Esc schließt die Erklärung auch im Sheet (unter 1024 px): `BottomSheet.view` hört Esc nicht selbst (nur ein
/// Browser mit `CloseWatcher` schließt es, `CloseRequests`), und die Tasten der Seite lassen Esc liegen, solange die
/// Erklärung offen ist. Wie im Popover nur Esc und nur ungenommen.
let escapeCloses (onClose: unit -> unit) =
    PageKeys.OnDocument (fun e ->
        if e.key = "Escape" && not e.defaultPrevented then
            e.preventDefault ()
            onClose ())

/// Kopf des Popovers: Titel Display 17 px halbfett, rechts ✕ mit 32 px und dem Namen „Schließen“.
let popoverHead (title: string) (onClose: unit -> unit) =
    Html.div [
        prop.className "flex items-start gap-3"
        prop.children [
            Html.h2 [
                prop.className $"flex-1 {Fonts.display} font-semibold {FontSizes.sheetTitle} {Colors.textPrimary}"
                prop.text title
            ]
            Html.button [
                prop.type' "button"
                prop.custom ("data-testid", "explanation-close")
                prop.ariaLabel "Schließen"
                prop.className
                    $"-mr-1.5 -mt-1.5 inline-flex h-8 w-8 shrink-0 items-center justify-center {Radius.tileSmall} {Colors.textSecondary} hover:bg-surface-hover hover:text-text-primary cursor-pointer"
                prop.onClick (fun _ -> onClose ())
                prop.children [ Icons.x Icons.XS Icons.Inherit ]
            ]
        ]
    ]

/// Titel eines weiteren Abschnitts (im laufenden Monat der Abzug aus dem Vormonat unter der offenen Überziehung): wie der
/// Kopf, ohne ✕, mit Linie und Abstand darüber.
let sectionTitle (title: string) =
    Html.h3 [
        prop.className
            $"mt-1 border-t {Borders.default'} pt-3 {Fonts.display} font-semibold {FontSizes.sheetTitle} {Colors.textPrimary}"
        prop.text title
    ]

/// Der Satz unter dem Titel: 13 px am PC, 14 px am Handy (`compact`), Zeilenhöhe 1,5, `text-secondary`.
let sentence (compact: bool) (text: string) =
    let size = if compact then FontSizes.sm else FontSizes.compact
    Html.p [
        prop.className $"{size} leading-normal {Colors.textSecondary}"
        prop.text text
    ]

/// Eine Ursache: Linie oben, Name (14 px, am Handy 15 px), darunter `meta` 12 px `text-secondary`, rechts der Betrag Mono
/// 600 in `error` und „›“, beide so groß wie der Name. Mindestens 52 px hoch, am Handy 56 px. Ohne `onClick` keine Wirkung und kein „›“ (eine
/// gelöschte Kategorie).
let cause (compact: bool) (testId: string) (name: string) (meta: string) (amount: string) (onClick: (unit -> unit) option) =
    let nameSize = if compact then FontSizes.fieldName else FontSizes.sm
    let content (arrow: bool) =
        [ Html.span [
              prop.className "flex min-w-0 flex-1 flex-col"
              prop.children [
                  Html.span [ prop.className $"{nameSize} {Colors.textPrimary}"; prop.text name ]
                  Html.span [ prop.className $"{FontSizes.xs} {Colors.textSecondary}"; prop.text meta ]
              ]
          ]
          // Betrag und „›“ so groß wie der Name (Skizze: `.mono` erbt die Schrift der Zeile).
          Html.span [ prop.className $"{nameSize} font-mono font-semibold tabular-nums whitespace-nowrap {Colors.error}"; prop.text amount ]
          if arrow then Html.span [ prop.ariaHidden true; prop.className $"{nameSize} {Colors.textSecondary}"; prop.text "›" ] ]
    let shape =
        $"flex w-full items-center gap-3 border-t {Borders.default'} text-left "
        + (if compact then "min-h-14 py-1.5" else "min-h-[52px] px-1 py-1.5")
    match onClick with
    | Some act ->
        Html.button [
            prop.type' "button"
            prop.custom ("data-testid", testId)
            prop.className $"{shape} hover:bg-surface-hover cursor-pointer touch-manipulation"
            prop.onClick (fun _ -> act ())
            prop.children (content true)
        ]
    | None ->
        Html.div [ prop.custom ("data-testid", testId); prop.className shape; prop.children (content false) ]

/// Die Zeile unter dem Hauptknopf: 12 px `text-secondary`, mittig, am Ende der Betrag in `amountColor` (im Minus `error`,
/// von erwarteten Einnahmen gedeckt `attention`, mit `covered` auch als Wort für Vorleser), sonst "". Der Text davor bleibt
/// `text-secondary`. Betrag und „€“ brechen nie auseinander.
let afterNote (text: string) (amount: string) (amountColor: string) (covered: bool) =
    Html.p [
        prop.className $"relative {FontSizes.xs} {Colors.textSecondary} text-center"
        prop.children [
            Html.text $"{text} "
            Html.span [
                prop.className [ "whitespace-nowrap"; if amountColor <> "" then amountColor ]
                prop.text amount
            ]
            if covered then Money.coveredWord ()
        ]
    ]

/// Setzt den Fokus nach dem Schließen auf den Knopf, der geöffnet hat (Styleguide §7.8), gefunden über `selector`.
let returnFocus (selector: string) =
    Browser.Dom.window.setTimeout (
        (fun () ->
            let target: obj = Browser.Dom.document.querySelector selector
            if not (isNull target) then target?focus ()),
        0
    )
    |> ignore
