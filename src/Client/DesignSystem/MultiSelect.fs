/// Bausteine für eine Mehrfachauswahl in Listen (ledger-r1d2f, Handoff Ablauf 3):
/// das Kästchen mit seinen drei Zuständen, die Summenzeile im Auswahl-Zustand und die
/// Auswahl-Leiste am unteren Rand (Handy: zwei Reihen, PC: eine Reihe). Die Bausteine
/// kennen weder Zeilen noch Modell, der Aufrufer reicht Zahlen, Texte und Rückrufe herein.
///
/// Die Leiste trägt die Sammelaktionen, die je eine eigene Aufgabe eingeführt hat: "Geprüft"
/// (primär), "Kategorie setzen" und die Rückfrage (beide sekundär).
module Client.DesignSystem.MultiSelect

open Feliz
open Client.DesignSystem.Tokens

/// Zustand eines Kästchens: leer, gesetzt oder Teilauswahl (Akzent-Strich statt Haken).
type CheckState =
    | Unchecked
    | Checked
    | Partial

/// Klassen des Kästchens. `large` ist das Handy-Kästchen (20px), sonst das PC-Kästchen
/// (17px). Leer: Eingabegrund und Rand `border-strong`; gesetzt: Akzent; Teilauswahl: Akzent-Rand
/// auf blassem Akzent-Grund.
let boxClassName (state: CheckState) (large: bool) : string =
    let size = if large then "size-5" else "size-[17px]"
    let look =
        match state with
        // Rand in `border-strong` wie `.chk` und `.cb` im Prototyp Version 17 (ledger-cnaz3).
        | Unchecked -> $"{Backgrounds.elevated} {Borders.strong}"
        | Checked -> "bg-accent border-accent"
        | Partial -> "bg-accent/20 border-accent"
    $"inline-flex shrink-0 items-center justify-center rounded-[5px] border transition-colors {size} {look}"

/// Der Haken im gesetzten Kästchen: dunkel auf Akzent, kräftiger Strich.
let private tick (large: bool) : ReactElement =
    Svg.svg [
        svg.className (if large then "size-[13px] text-surface-app" else "size-[11px] text-surface-app")
        svg.fill "none"
        svg.viewBox (0, 0, 24, 24)
        svg.stroke "currentColor"
        svg.strokeWidth 3.5
        svg.children [
            Svg.path [
                svg.strokeLineCap "round"
                svg.strokeLineJoin "round"
                svg.d "m4.5 12.75 6 6 9-13.5"
            ]
        ]
    ]

/// Das Kästchen als reine Darstellung (ohne Klick): in der Handy-Zeile, deren ganze
/// Fläche die Auswahl schaltet.
let box (state: CheckState) (large: bool) : ReactElement =
    Html.span [
        prop.className (boxClassName state large)
        prop.ariaHidden true
        prop.children [
            match state with
            | Checked -> tick large
            | Partial -> Html.span [ prop.className "block h-[2.5px] w-[9px] rounded-sm bg-accent" ]
            | Unchecked -> ()
        ]
    ]

/// Das Kästchen als Knopf (PC): `role="checkbox"`, bei Teilauswahl `aria-checked="mixed"`.
/// Der Klick erreicht die Zeile dahinter nicht (sie öffnet sonst die Historie). Der Rückruf
/// bekommt mit, ob Shift gehalten wurde.
let boxButton (state: CheckState) (label: string) (onClick: bool -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.role "checkbox"
        prop.ariaLabel label
        prop.custom (
            "aria-checked",
            match state with
            | Checked -> "true"
            | Partial -> "mixed"
            | Unchecked -> "false"
        )
        prop.className "inline-flex items-center justify-center p-1.5 -m-1.5 touch-manipulation"
        prop.onClick (fun e ->
            e.stopPropagation ()
            onClick e.shiftKey)
        prop.children [ box state false ]
    ]

/// Klassen der Summe in Zeile und Leiste: Mono, Ziffern gleich breit; wie in den ruhigen
/// Listen neutral, auch ein Eingang (ADR 0087 Punkt 2).
let amountClassName (_amount: decimal) : string =
    $"font-mono font-semibold tabular-nums whitespace-nowrap {Colors.textPrimary}"

let private amountText (amount: Shared.Domain.Money) : string =
    Money.formatAmountText (amount.Amount > 0m) true amount.Amount amount.Currency

/// Die Summenzeile im Auswahl-Zustand: Akzent-Kante links, Akzent-Unterkante, Beschriftung in
/// Akzent ("Auswahl: 12 von 34 Buchungen") und die Summe der Auswahl rechts.
let summaryRow (label: string) (amount: Shared.Domain.Money) : ReactElement =
    Html.div [
        prop.role "status"
        prop.className (
            $"flex items-center justify-between gap-3 px-3 min-h-8 {Backgrounds.dark} " +
            "border-b border-accent/30 shadow-[inset_2px_0_0_0_var(--color-accent)]"
        )
        prop.children [
            Html.span [ prop.className $"{FontSizes.xs} font-semibold {Colors.accent}"; prop.text label ]
            Html.span [
                prop.className $"{FontSizes.sm} {amountClassName amount.Amount}"
                prop.text (amountText amount)
            ]
        ]
    ]

/// Der Textknopf "Auswahl aufheben": ohne Grund und Rand, gedämpft, so breit wie sein Text. `mobile` (die
/// Handy-Leiste) gibt 48 px Trefferfläche; bricht die Reihe um, steht er links in der neuen Zeile.
let private clearButton (label: string) (onClick: unit -> unit) (mobile: bool) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.className (
            (if mobile then $"{TouchTargets.alwaysMinHeight} px-2 whitespace-nowrap " else "py-2.5 px-3.5 ") +
            $"inline-flex items-center justify-center rounded-lg font-semibold {FontSizes.sm} " +
            $"{Colors.textSecondary} hover:text-text-primary hover:bg-surface-hover transition-colors touch-manipulation"
        )
        prop.onClick (fun _ -> onClick ())
        prop.text label
    ]

/// Reihe 1 der Leiste und die Zahlen der PC-Leiste: "n ausgewählt" und die Summe.
let private countAndSum (countText: string) (amount: Shared.Domain.Money) : ReactElement list =
    [ Html.span [ prop.className $"{FontSizes.sm} font-semibold {Colors.textPrimary}"; prop.text countText ]
      Html.span [
          prop.className $"{FontSizes.lg} {amountClassName amount.Amount}"
          prop.text (amountText amount)
      ] ]

/// Die zweite Sammelaktion der Leiste (ledger-w29y6): "Kategorie setzen", sekundär.
/// `IsBusy`: der Aufruf läuft, der Knopf zeigt den Spinner. `IsLocked`: irgendein Sammelaufruf
/// läuft, beide Aktionen der Leiste sind gesperrt. `Popover`: der Picker am PC (steht in einem
/// Wrapper am Knopf und öffnet über der Leiste), `Html.none` am Handy. `Sheet`: der Picker am
/// Handy (portalt in den Body), `Html.none` am PC. `Reason` wie bei `AskAction`: der Grund, aus dem keine der
/// gewählten Buchungen eine Kategorie haben kann.
type CategoryAction = {
    Label: string
    IsBusy: bool
    IsLocked: bool
    Reason: string option
    OnClick: unit -> unit
    Popover: ReactElement
    Sheet: ReactElement
}

/// Eine der beiden Aktionen der Leiste zur Rückfrage (ledger-y54gr, ledger-p2hd0): „<Name> fragen“ bzw. „Fragen“ oder
/// „Frage zurücknehmen“, sekundär. `Label` trägt am Handy die Zahl der gewählten Buchungen. `IsBusy`: der Aufruf läuft, der
/// Knopf zeigt den Spinner. `IsLocked`: irgendein Sammelaufruf läuft. `Reason`: der Grund, aus dem die Aktion nicht wirkt;
/// der Knopf ist dann gesperrt und nennt ihn als Tooltip, am Handy zusätzlich als Zeile unter den Knöpfen. `Menu`: die offene
/// Auswahl „Fragen“ ab drei Nutzern (`Detail.AskMenu`, in der Leiste am PC im Popover darüber), sonst `Html.none`.
/// `MenuOpen`: der Knopf öffnet diese Auswahl, und steht sie offen (`Button.MenuOpen`)?
type AskAction = {
    Label: string
    IsBusy: bool
    IsLocked: bool
    Reason: string option
    OnClick: unit -> unit
    MenuOpen: bool option
    Menu: ReactElement
}

/// Die primäre Aktion der Leiste (Akzent): setzt "Geprüft" für die Auswahl.
/// Während der Aufruf läuft, zeigt sie den Spinner und ist gesperrt; `locked` sperrt sie auch,
/// wenn die andere Sammelaktion läuft. `className` setzt die Breite (am Handy behält sie ihre
/// Textbreite, "Auswahl aufheben" füllt den Rest der Reihe).
let private reviewedButton
    (label: string)
    (busy: bool)
    (locked: bool)
    (size: Button.ButtonSize)
    (onClick: unit -> unit)
    (className: string)
    : ReactElement =
    Button.view {
        Button.defaultProps with
            Text = label
            Size = size
            OnClick = onClick
            Variant = Button.Primary
            IsBusy = busy
            IsDisabled = locked
            ClassName = Some className
    }

/// Die sekundäre Sammelaktion (Akzent-Rand aus dem Design-System). Ein Grund sperrt sie und steht im Tooltip.
let private categoryButton (action: CategoryAction) (size: Button.ButtonSize) (className: string) : ReactElement =
    Button.view {
        Button.defaultProps with
            Text = action.Label
            Size = size
            OnClick = action.OnClick
            Variant = Button.Secondary
            IsBusy = action.IsBusy
            IsDisabled = action.IsLocked || action.Reason.IsSome
            Title = action.Reason
            ClassName = Some className
    }

/// Ein sekundärer Knopf zur Rückfrage. Ein Grund sperrt ihn und steht im Tooltip. `withFlag`: das Flag-Symbol vor dem Text
/// (Prototyp Version 17 `.flag`, „Lena fragen“ am PC).
let private askButtonWith (withFlag: bool) (action: AskAction) (size: Button.ButtonSize) (className: string) : ReactElement =
    Button.view {
        Button.defaultProps with
            Text = action.Label
            Icon = (if withFlag then Some (Icons.flag Icons.SM Icons.Question) else None)
            MenuOpen = action.MenuOpen
            Size = size
            OnClick = action.OnClick
            Variant = Button.Secondary
            IsBusy = action.IsBusy
            IsDisabled = action.IsLocked || action.Reason.IsSome
            Title = action.Reason
            ClassName = Some className
    }

let private askButton (action: AskAction) (size: Button.ButtonSize) (className: string) : ReactElement =
    askButtonWith false action size className

/// Die Auswahl-Leiste am Handy: ersetzt die Tab-Bar. Reihe 1 "n ausgewählt" und Summe,
/// Reihe 2 "Alle" (Akzent, wenn der ganze Treffer gewählt ist), "Geprüft" (primär),
/// "Kategorie setzen" (sekundär) und "Auswahl aufheben", Reihe 3 die beiden Aktionen zur
/// Rückfrage (sekundär), darunter die offene Auswahl „Fragen“ und die Gründe gesperrter Aktionen. `locked`: ein Sammelaufruf
/// läuft.
let barMobile
    (countText: string)
    (amount: Shared.Domain.Money)
    (allLabel: string)
    (allActive: bool)
    (onAll: unit -> unit)
    (reviewedLabel: string)
    (reviewedBusy: bool)
    (locked: bool)
    (onReviewed: unit -> unit)
    (category: CategoryAction)
    (ask: AskAction)
    (withdraw: AskAction)
    (clearLabel: string)
    (onClear: unit -> unit)
    : ReactElement =
    Html.div [
        prop.className (
            $"selection-bar md:hidden fixed bottom-0 left-0 right-0 z-40 flex flex-col gap-2.5 {Backgrounds.surface} " +
            $"border-t {Borders.default'} px-4 pt-3 pb-[22px] safe-area-pb"
        )
        prop.children [
            Html.div [
                prop.className "flex items-center justify-between gap-3"
                prop.children (countAndSum countText amount)
            ]
            Html.div [
                // Die Reihe bricht um, sobald die Elemente nicht in eine Reihe passen, statt aus dem Bild zu ragen.
                prop.className "flex flex-wrap items-center gap-2"
                prop.children [
                    ChipBar.chip { Label = allLabel; IsActive = allActive; OnClick = onAll; OnRemove = None }
                    // Kleine Knöpfe, damit vier Elemente bei 390 px in eine Reihe passen.
                    reviewedButton reviewedLabel reviewedBusy locked Button.Small onReviewed "shrink-0 whitespace-nowrap"
                    categoryButton category Button.Small "shrink-0 whitespace-nowrap"
                    clearButton clearLabel onClear true
                ]
            ]
            Html.div [
                prop.className "flex items-center gap-2"
                prop.children [
                    // Ein langer Name bricht um, statt über den Rand zu laufen.
                    askButton ask Button.Small "flex-1 min-w-0"
                    askButton withdraw Button.Small "flex-1 min-w-0"
                ]
            ]
            ask.Menu
            for testId, reason in [ "selection-category-reason", category.Reason; "selection-ask-reason", ask.Reason ] do
                match reason with
                | Some text ->
                    Html.p [
                        prop.key testId
                        prop.custom ("data-testid", testId)
                        prop.className $"{FontSizes.xs} {Colors.textMuted}"
                        prop.text text
                    ]
                | None -> ()
            category.Sheet
        ]
    ]

/// Die Hülle der Leiste am PC: unten, rechts von Rail und Seitenleiste (design-system-k6kfw), eine Reihe, die bei
/// Bedarf umbricht. Den rechten Rand (`rightInset`) setzt der Aufrufer: neben einem Panel endet sie dort (im
/// Kassenbuch `PanelWidths.fixedRight`, ledger-cnaz3, Prototyp `dselbar`), ohne Panel ist es "".
let private desktopBarClassName =
    $"selection-bar hidden md:flex flex-wrap fixed bottom-0 left-0 {NavWidths.fixedLeft} right-0 z-40 items-center gap-x-4 gap-y-2 {Backgrounds.surface} " +
    $"border-t {Borders.default'} px-5 py-3.5"

/// „Esc aufheben“: die Taste zum Aufheben, gedämpft in Mono neben dem Knopf (ledger-w4vte).
let private clearKeyHintView (clearKeyHint: string) : ReactElement =
    Html.span [
        prop.className $"hidden lg:inline {Fonts.mono} {FontSizes.xs} {Colors.textMuted}"
        prop.text clearKeyHint
    ]

/// Die Auswahl-Leiste am PC bei genau einer gewählten Buchung (ledger-cnaz3, Prototyp Version 17 `dselbar`): links
/// „1 ausgewählt“ und die Summe, rechts „Geprüft“ (primär), „Kategorie setzen“ (mit dem Picker als Popover über der
/// Leiste), „<Name> fragen“ mit Flag (ab drei Nutzern „Fragen“ mit Popover), „Frage zurücknehmen“ und zuletzt „Auswahl aufheben“ mit der Taste daneben.
/// Kein „Alle“, das Kopfzeilen-Kästchen erledigt es.
let barDesktop
    (rightInset: string)
    (countText: string)
    (amount: Shared.Domain.Money)
    (reviewedLabel: string)
    (reviewedBusy: bool)
    (locked: bool)
    (onReviewed: unit -> unit)
    (category: CategoryAction)
    (ask: AskAction)
    (withdraw: AskAction)
    (clearLabel: string)
    (clearKeyHint: string)
    (onClear: unit -> unit)
    : ReactElement =
    Html.div [
        prop.className $"{desktopBarClassName} {rightInset}"
        prop.children [
            yield! countAndSum countText amount
            Html.div [
                prop.className "ml-auto flex flex-wrap items-center justify-end gap-2"
                prop.children [
                    reviewedButton reviewedLabel reviewedBusy locked Button.Medium onReviewed ""
                    // Der Wrapper trägt das Popover; es öffnet über dem Knopf (`bottom-full`).
                    Html.div [
                        prop.className "relative"
                        // Ein Klick auf den Knopf schaltet den Picker um; das Schließen "Klick
                        // außerhalb" des Popovers (mousedown am Dokument) soll ihn nicht vorher
                        // schließen, sonst öffnete derselbe Klick ihn gleich wieder.
                        prop.onMouseDown (fun e -> e.stopPropagation ())
                        prop.children [ categoryButton category Button.Medium ""; category.Popover ]
                    ]
                    Html.div [
                        prop.className "relative"
                        prop.onMouseDown (fun e -> e.stopPropagation ())
                        prop.children [
                            askButtonWith true ask Button.Medium ""
                            ask.Menu
                        ]
                    ]
                    askButton withdraw Button.Medium ""
                    clearKeyHintView clearKeyHint
                    clearButton clearLabel onClear false
                ]
            ]
        ]
    ]

/// Die Auswahl-Leiste am PC ab zwei gewählten Buchungen (ledger-cnaz3, §7.7): nur „n ausgewählt“, die Summe und
/// „Auswahl aufheben“; die Sammelaktionen stehen dann in der Zusammenfassung im Panel (`summaryPanel`).
let barDesktopCompact
    (rightInset: string)
    (countText: string)
    (amount: Shared.Domain.Money)
    (clearLabel: string)
    (clearKeyHint: string)
    (onClear: unit -> unit)
    : ReactElement =
    Html.div [
        prop.className $"{desktopBarClassName} {rightInset}"
        prop.children [
            yield! countAndSum countText amount
            Html.div [
                prop.className "ml-auto flex items-center gap-2"
                prop.children [ clearKeyHintView clearKeyHint; clearButton clearLabel onClear false ]
            ]
        ]
    ]

// ============================================
// Zusammenfassung der Auswahl im Panel (ledger-cnaz3, §7.7, Prototyp Version 17 `selSummary`)
// ============================================

/// Der Ton des Namens einer Zeile „Nach Kategorie“.
type SummaryTone =
    /// Eine Kategorie, Aufteilung oder ein Übertrag.
    | SummaryPlain
    /// „ohne Kategorie“ in Gelb: braucht dich (ADR 0087 Punkt 3).
    | SummaryNeedsYou
    /// „außerhalb des Budgets“ gedämpft: dort gibt es keine Kategorie (ledger-hhgab).
    | SummaryMuted

/// Die Farbe zum Ton. Rein.
let summaryToneClass (tone: SummaryTone) : string =
    match tone with
    | SummaryPlain -> Colors.textPrimary
    | SummaryNeedsYou -> Colors.attention
    | SummaryMuted -> Colors.textMuted

/// Eine Zeile „Nach Kategorie“: Name in seinem Ton und Summe.
type SummaryLine = {
    Label: string
    Amount: Shared.Domain.Money
    Tone: SummaryTone
}

/// Was die Zusammenfassung zeigt. `Note`: ein Satz unter der Karte, etwa wenn nicht alle gewählten Buchungen
/// geladen sind. `Withdraw`: „Frage zurücknehmen“, nur wenn an einer gewählten Buchung eine Frage offen ist.
type SummaryPanelProps = {
    Title: string
    Hint: string
    SumLabel: string
    Sum: Shared.Domain.Money
    Figures: (string * string) list
    CategoryHeading: string
    Categories: SummaryLine list
    Note: string option
    ReviewedLabel: string
    ReviewedBusy: bool
    Locked: bool
    OnReviewed: unit -> unit
    Category: CategoryAction
    Ask: AskAction
    Withdraw: AskAction option
    ClearLabel: string
    OnClear: unit -> unit
}

/// Eine Zeile einer Karte der Zusammenfassung (Prototyp `.kv`): Wort links, Wert rechts in Mono.
let private summaryRowView (labelClass: string) (label: string) (value: string) : ReactElement =
    Html.div [
        // Die Wörter einer Karte sind eindeutig (Kategorien sind nach ihrem Namen zusammengefasst).
        prop.key label
        prop.className $"flex min-h-10 items-center justify-between gap-2.5 border-b {Borders.subtle} last:border-b-0"
        prop.children [
            Html.span [ prop.className ($"{FontSizes.compact} min-w-0 truncate " + labelClass); prop.text label ]
            Html.span [ prop.className $"{Fonts.mono} {FontSizes.sm} {Colors.textPrimary} tabular-nums whitespace-nowrap"; prop.text value ]
        ]
    ]

let private summaryCard (rows: ReactElement list) : ReactElement =
    Html.div [
        prop.className $"rounded-xl border {Borders.subtle} {Backgrounds.dark} px-3 py-0.5"
        prop.children rows
    ]

/// Der Inhalt des Panels bei einer Mehrfachauswahl: Kopf mit Anzahl, Hinweis und „Auswahl aufheben“ (×), „Summe“
/// groß in Mono, eine Karte mit Ausgaben, Einnahmen und „Davon zu prüfen“, „Nach Kategorie“ mit je einer Zeile, darunter
/// „Alle geprüft“ als primärer Knopf über die ganze Breite und die übrigen Sammelaktionen neutral. Die Hülle
/// (`Detail.panel`) setzt der Aufrufer. Der Kopf ist derselbe wie im Sheet (`sheet-header`).
let summaryPanel (props: SummaryPanelProps) : ReactElement list =
    [ Html.div [
          prop.className "sheet-header"
          prop.children [
              Html.div [
                  prop.className "min-w-0 flex-1"
                  prop.children [
                      Html.h3 [ prop.custom ("data-testid", "selection-summary-title"); prop.text props.Title ]
                      Html.p [ prop.text props.Hint ]
                  ]
              ]
              Html.button [
                  prop.type'.button
                  prop.className "sheet-close"
                  prop.ariaLabel props.ClearLabel
                  prop.title props.ClearLabel
                  prop.onClick (fun _ -> props.OnClear ())
                  prop.children [ Icons.x Icons.XS Icons.Default ]
              ]
          ]
      ]
      Html.div [
          prop.custom ("data-testid", "selection-summary")
          prop.className "flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto px-4 pb-4 pt-1"
          prop.children [
              Html.div [
                  prop.children [
                      Html.div [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text props.SumLabel ]
                      Html.div [
                          prop.custom ("data-testid", "selection-summary-sum")
                          prop.className $"{Fonts.mono} {FontSizes.summary} font-semibold tabular-nums {Colors.textPrimary}"
                          prop.text (amountText props.Sum)
                      ]
                  ]
              ]
              summaryCard [ for (label, value) in props.Figures -> summaryRowView Colors.textMuted label value ]
              Html.div [ prop.className $"{ListRoles.groupHeader} px-0.5 pt-2"; prop.text props.CategoryHeading ]
              summaryCard [
                  for line in props.Categories ->
                      summaryRowView
                          (summaryToneClass line.Tone)
                          line.Label
                          (Money.formatAmountText false true line.Amount.Amount line.Amount.Currency)
              ]
              match props.Note with
              | Some note -> Html.p [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text note ]
              | None -> ()
              reviewedButton props.ReviewedLabel props.ReviewedBusy props.Locked Button.Medium props.OnReviewed "w-full"
              // Das Popover von „Kategorie setzen“ hängt unter der ganzen Reihe (Breite des Inhalts), nicht im Knopf.
              Html.div [
                  prop.className "relative"
                  prop.children [
                      Html.div [
                          prop.className "flex gap-2"
                          prop.children [
                              Html.div [
                                  prop.className "flex-1"
                                  // Der Klick auf den Knopf schaltet den Picker; das Schließen bei Klick außerhalb
                                  // soll ihn nicht vorher schließen.
                                  prop.onMouseDown (fun e -> e.stopPropagation ())
                                  prop.children [ categoryButton props.Category Button.Small "w-full" ]
                              ]
                              askButtonWith true props.Ask Button.Small "flex-1"
                          ]
                      ]
                      props.Category.Popover
                  ]
              ]
              props.Ask.Menu
              match props.Withdraw with
              | Some withdraw -> askButton withdraw Button.Small "w-full"
              | None -> ()
          ]
      ] ]
