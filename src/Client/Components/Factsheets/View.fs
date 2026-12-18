/// Die Seite der Steckbriefe (factsheets-rxszj, freigegebene Skizze vom 15.12.2026). Ab 1024 px Liste und Panel rechts
/// (`Detail.panelWith`, ADR 0087 Punkt 16), darunter die Liste und Sheets (Korb, Detail, Formular). Die Logik steht in
/// `Components.Factsheets.Types`, die View ruft sie nur auf.
module Components.Factsheets.View

open System
open Feliz
open Fable.Core.JsInterop
open Shared.Factsheets
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Types
open Components.Factsheets.Types

// ============================================
// Bausteine der Seite
// ============================================

/// Kopf eines Abschnitts im Panel („NÄCHSTE TERMINE“): Mono 10 px, gesperrt, Großbuchstaben, `text-muted`.
let private panelHeadClass = $"{Fonts.mono} {FontSizes.micro} tracking-[0.12em] uppercase {Colors.textMuted}"

/// Ein Satz 12 px in `text-secondary` (`.lbl` der Skizze).
let private labelClass = $"{FontSizes.xs} {Colors.textSecondary}"

/// Die Kachel mit dem Anfangsbuchstaben im Detail: 48 px, Radius 12, Display-Schrift 20 px.
let private detailTile (name: string) =
    Html.span [
        prop.ariaHidden true
        prop.className $"grid h-12 w-12 shrink-0 place-items-center {Radius.sm} bg-surface-hover {Fonts.display} {FontWeights.semibold} {FontSizes.placeTitle} {Colors.textPrimary}"
        prop.text (Card.factsheetInitial name)
    ]

/// Eine Meldung: ohne Antwort des Servers ist der Ausgang offen (Gelb, `inlineAttention`), sonst eine Ablehnung (Rot).
let private messageView (message: string) =
    if Components.Factsheets.State.isNoAnswer message then ErrorDisplay.inlineAttention message
    else ErrorDisplay.inline' message

// ============================================
// Karten
// ============================================

let private cardOf (model: Model) (dispatch: Msg -> unit) (view: FactsheetView) =
    let due, days = cardDue model.Today view.Deadline
    Card.factsheet
        { TestId = "factsheet-card"
          Provider = displayName view
          Category = categoryText view
          Kind = kindLabel view.Factsheet.Kind
          Amount = view.Target |> Option.map (fun t -> amountText t.Goal)
          Rhythm = view.Target |> Option.map (fun t -> rhythmText t.Rhythm) |> Option.defaultValue ""
          State = cardState view.Factsheet.State
          Due = due
          DaysUntilDue = days
          Selected = (model.Panel = Reading view.Factsheet.Id)
          OnSelect = fun () -> dispatch (CardClicked view.Factsheet.Id) }

let private potOf (model: Model) (dispatch: Msg -> unit) (members: FactsheetView list) =
    let first = List.head members
    Card.factsheetGroup
        { TestId = "factsheet-pot"
          Category = categoryText first
          Group = groupTitle first
          Amount = first.Target |> Option.map (fun t -> amountText t.Goal) |> Option.defaultValue "–"
          Rhythm = first.Target |> Option.map (fun t -> rhythmText t.Rhythm) |> Option.defaultValue "ohne Target"
          Members =
            members
            |> List.map (fun view ->
                let due, days = cardDue model.Today view.Deadline
                ({ TestId = "factsheet-pot-member"
                   Provider = displayName view
                   Person = personText view
                   State = cardState view.Factsheet.State
                   Due = due
                   DaysUntilDue = days
                   Selected = (model.Panel = Reading view.Factsheet.Id)
                   OnSelect = fun () -> dispatch (CardClicked view.Factsheet.Id) }
                 : Card.FactsheetGroupMember)) }

/// Die Hülle eines Sammeltopfs. Ist er das Ziel eines Sprungs aus dem Budget (factsheets-zpdet), rollt er nach dem
/// Rendern einmal in die Mitte des Bilds und leuchtet kurz (`Feedback.flash`), danach `onRevealed`. Im Effekt, nicht im
/// Rendern (Vorbild `IngCardSection` der Einstellungen). Unter `prefers-reduced-motion` springt er ohne Rollen, sonst
/// erbte `scrollIntoView` das weiche Rollen von `html`.
[<ReactComponent>]
let private PotTarget (categoryId: Guid) (highlighted: bool) (onRevealed: unit -> unit) (pot: ReactElement) =
    let element = React.useElementRef ()
    React.useEffect (
        (fun () ->
            if highlighted then
                element.current
                |> Option.iter (fun el ->
                    let reduced: bool = Browser.Dom.window?matchMedia("(prefers-reduced-motion: reduce)")?matches
                    let behavior = if reduced then "auto" else "smooth"
                    el?scrollIntoView (Fable.Core.JsInterop.createObj [ "block" ==> "center"; "behavior" ==> behavior ]) |> ignore)
                onRevealed ()),
        [| box highlighted |])
    Html.div [
        prop.ref element
        prop.custom ("data-testid", "factsheet-pot-target")
        prop.custom ("data-category", string categoryId)
        prop.custom ("data-highlighted", highlighted)
        prop.className (Radius.sm + (if highlighted then " " + Feedback.flash else ""))
        prop.children [ pot ]
    ]

let private blockView (model: Model) (dispatch: Msg -> unit) (block: CardBlock) =
    match block with
    | SingleCard view ->
        Html.div [ prop.key (string view.Factsheet.Id); prop.children [ cardOf model dispatch view ] ]
    | Pot (categoryId, members) ->
        // Der Sammeltopf über die volle Breite (Skizze, `grid-column: span 2`).
        Html.div [
            prop.key (string categoryId)
            prop.className "lg:col-span-2"
            prop.children [
                PotTarget categoryId (model.HighlightPot = Some categoryId) (fun () -> dispatch PotRevealed) (potOf model dispatch members)
            ]
        ]

let private sectionView (model: Model) (dispatch: Msg -> unit) (section: Section) =
    Html.section [
        prop.key (section.Title |> Option.defaultValue "alle")
        prop.custom ("data-testid", "factsheet-section")
        prop.className "flex flex-col"
        prop.children [
            match section.Title with
            | Some title ->
                Html.h2 [
                    prop.className $"py-2 {FontSizes.compact} {FontWeights.semibold} {Colors.textSecondary}"
                    prop.text title
                ]
            | None -> Html.none
            Html.div [
                prop.className "grid grid-cols-1 gap-2 lg:grid-cols-2 lg:gap-2.5"
                prop.children (section.Blocks |> List.map (blockView model dispatch))
            ]
        ]
    ]

/// Eine ruhige Zeile eines beendeten Steckbriefs: Kachel 32 px gedämpft, Anbieter, „<Kategorie> · <Art> · beendet“.
/// Ein Tipp öffnet ihn wie eine Karte, damit er sich wieder bearbeiten lässt.
let private endedRow (dispatch: Msg -> unit) (view: FactsheetView) =
    let name = displayName view
    Html.button [
        prop.key (string view.Factsheet.Id)
        prop.type'.button
        prop.custom ("data-testid", "factsheet-ended")
        prop.onClick (fun _ -> dispatch (CardClicked view.Factsheet.Id))
        prop.className $"flex w-full min-w-0 items-center gap-3 {Radius.sm} border {Borders.subtle} px-3.5 py-3 text-left {Colors.textMuted} hover:bg-surface-hover"
        prop.children [
            Html.span [
                prop.ariaHidden true
                prop.className $"grid h-8 w-8 shrink-0 place-items-center {Radius.tileSmall} {Backgrounds.surface} {FontWeights.semibold}"
                prop.text (Card.factsheetInitial name)
            ]
            Html.span [
                prop.className "min-w-0 flex-1"
                prop.children [
                    Html.span [ prop.className "block truncate"; prop.title name; prop.text name ]
                    Html.span [
                        prop.className $"block truncate {FontSizes.xs}"
                        prop.text $"{categoryText view} · {kindLabel view.Factsheet.Kind} · beendet"
                    ]
                ]
            ]
        ]
    ]

let private endedView (model: Model) (dispatch: Msg -> unit) (overview: FactsheetOverview) =
    let ended = endedShown model.Filter overview
    if List.isEmpty ended then Html.none
    else
        Html.div [
            prop.className "flex flex-col"
            prop.children [
                Button.disclosureLead
                    Button.LeadToggle
                    "factsheet-ended-toggle"
                    "factsheet-ended-list"
                    $"Beendet ({List.length ended})"
                    None
                    model.EndedOpen
                    (fun () -> dispatch ToggleEnded)
                // Der Block bleibt im DOM und ist zu `hidden` (`aria-controls` zeigt auf ihn).
                Html.div [
                    prop.id "factsheet-ended-list"
                    prop.hidden (not model.EndedOpen)
                    prop.className "grid grid-cols-1 gap-2 pt-1 lg:grid-cols-2 lg:gap-2.5"
                    prop.children (ended |> List.map (endedRow dispatch))
                ]
            ]
        ]

// ============================================
// Filter und Sortierung
// ============================================

let private chipsView (model: Model) (dispatch: Msg -> unit) (overview: FactsheetOverview) =
    ChipBar.compactRow
        "factsheet-chips"
        [ for chip in kindChips overview do
              React.KeyedFragment(
                  chip.Label,
                  [ ChipBar.chipCompact
                        (Some chip.Count)
                        { Label = chip.Label
                          IsActive = (model.Filter = chip.Filter)
                          OnClick = fun () -> dispatch (FilterChanged chip.Filter)
                          OnRemove = None } ]
              ) ]

let private sortView (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "flex shrink-0 items-center gap-2 lg:ml-auto"
        prop.children [
            Html.span [ prop.className labelClass; prop.text "Sortieren" ]
            Segmented.viewCompact
                "factsheet-sort"
                "Sortieren"
                Segmented.Fit
                [ Segmented.segment "nach Kategorie" (model.Sort = ByCategory) (fun () -> dispatch (SortChanged ByCategory))
                  Segmented.segment "nächste Kündigung" (model.Sort = ByDeadline) (fun () -> dispatch (SortChanged ByDeadline)) ]
        ]
    ]

// ============================================
// Eingangskorb
// ============================================

let private inboxCategoryRow (model: Model) (dispatch: Msg -> unit) (category: CategoryWithoutFactsheet) =
    let busy = model.Pending.Contains category.CategoryId
    Html.div [
        prop.key (string category.CategoryId)
        prop.custom ("data-testid", "factsheet-inbox-row")
        prop.className "flex min-w-0 items-center gap-2 py-0.5 pl-[18px]"
        prop.children [
            Html.span [
                prop.className $"min-w-0 flex-1 truncate {FontSizes.compact} {Colors.textPrimary}"
                prop.title category.CategoryName
                prop.text category.CategoryName
            ]
            Button.rowTextButton
                Button.RowMuted
                "factsheet-not-needed"
                $"{category.CategoryName}: keiner nötig"
                busy
                "Keiner nötig"
                (fun () -> dispatch (MarkNotNeeded category.CategoryId))
            Button.rowTextButton
                Button.RowOutlinedAccent
                "factsheet-inbox-create"
                $"{category.CategoryName}: Steckbrief anlegen"
                false
                "+ Steckbrief"
                (fun () -> dispatch (StartNew (Some category.CategoryId)))
        ]
    ]

let private notNeededRow (model: Model) (dispatch: Msg -> unit) (category: CategoryWithoutFactsheet) =
    let busy = model.Pending.Contains category.CategoryId
    Html.div [
        prop.key (string category.CategoryId)
        prop.custom ("data-testid", "factsheet-not-needed-row")
        prop.className "flex min-w-0 items-center gap-2 py-0.5 pl-[18px]"
        prop.children [
            Html.span [
                prop.className $"min-w-0 flex-1 truncate {FontSizes.compact} {Colors.textSecondary}"
                prop.title $"{category.GroupName} · {category.CategoryName}"
                prop.text $"{category.CategoryName} · {category.GroupName}"
            ]
            Button.rowTextButton
                Button.RowSecondary
                "factsheet-unmark"
                $"{category.CategoryName} zurückholen"
                busy
                "Zurückholen"
                (fun () -> dispatch (Unmark category.CategoryId))
        ]
    ]

/// Der Eingangskorb mit Kopf, Satz, Gruppen und „Ausgeblendet (N)“: im Panel und im Sheet am Handy gleich.
let private inboxView (showHead: bool) (model: Model) (dispatch: Msg -> unit) (overview: FactsheetOverview) =
    let inbox = overview.CategoriesWithoutFactsheet
    let notNeeded = overview.NoFactsheetNeeded
    // Ids der aufklappbaren Blöcke, je Ort eigen (Panel ab 1024 px, Sheet darunter).
    let idPrefix = if showHead then "factsheet-panel" else "factsheet-sheet"
    Html.div [
        prop.custom ("data-testid", "factsheet-inbox")
        prop.className "flex flex-col"
        prop.children [
            if showHead then
                Html.div [
                    prop.className "flex items-baseline justify-between pb-1"
                    prop.children [
                        Html.h2 [ prop.className panelHeadClass; prop.text "Kategorien ohne Steckbrief" ]
                        Html.span [ prop.className $"{Fonts.mono} {labelClass}"; prop.text (string (List.length inbox)) ]
                    ]
                ]
            Html.p [
                prop.className $"pb-2 leading-normal {labelClass}"
                prop.text "Aktive Kategorien ohne Steckbrief. „Keiner nötig“ nimmt eine Kategorie aus der Liste (Essen, Friseur haben keinen Vertrag)."
            ]
            match model.ActionError with
            | Some message -> Html.div [ prop.className "pb-2"; prop.children [ messageView message ] ]
            | None -> Html.none
            for index, (group, categories) in List.indexed (byGroup inbox) do
                let isOpen = model.OpenInboxGroups.Contains group
                let blockId = $"{idPrefix}-inbox-group-{index}"
                Html.div [
                    prop.key group
                    prop.className $"border-b {Borders.subtle}"
                    prop.children [
                        Button.disclosureLead
                            Button.LeadGroupRow
                            "factsheet-inbox-group"
                            blockId
                            group
                            (Some (string (List.length categories)))
                            isOpen
                            (fun () -> dispatch (ToggleInboxGroup group))
                        Html.div [
                            prop.id blockId
                            prop.hidden (not isOpen)
                            prop.className "pb-2"
                            prop.children (categories |> List.map (inboxCategoryRow model dispatch))
                        ]
                    ]
                ]
            // Abweichung 1 der Task: ohne „Zurückholen“ wäre „Keiner nötig“ eine Einbahnstraße.
            if not (List.isEmpty notNeeded) then
                Html.div [
                    prop.className "pt-2"
                    prop.children [
                        Button.disclosureLead
                            Button.LeadGroupRow
                            "factsheet-not-needed-toggle"
                            $"{idPrefix}-not-needed-list"
                            $"Ausgeblendet ({List.length notNeeded})"
                            None
                            model.NotNeededOpen
                            (fun () -> dispatch ToggleNotNeeded)
                        Html.div [
                            prop.id $"{idPrefix}-not-needed-list"
                            prop.hidden (not model.NotNeededOpen)
                            prop.className "pb-2"
                            prop.children (notNeeded |> List.map (notNeededRow model dispatch))
                        ]
                    ]
                ]
        ]
    ]

/// „NÄCHSTE TERMINE“: die drei nächsten Termine, ein Tipp wählt den Steckbrief.
let private nextDeadlinesView (model: Model) (dispatch: Msg -> unit) (overview: FactsheetOverview) =
    let next = nextDeadlines model.Today overview
    if List.isEmpty next then Html.none
    else
        Html.div [
            prop.custom ("data-testid", "factsheet-next")
            prop.children [
                Html.h2 [ prop.className $"pb-2 {panelHeadClass}"; prop.text "Nächste Termine" ]
                for view, day in next do
                    let soon = isDueSoon model.Today view.Deadline
                    // Gelb nie allein: neben dem nahen Datum steht, wie bald es ist (§2).
                    let whenText = if soon then $"{dayText day} · {daysText (daysUntil model.Today day)}" else dayText day
                    Html.button [
                        prop.key (string view.Factsheet.Id)
                        prop.type'.button
                        prop.onClick (fun _ -> dispatch (CardClicked view.Factsheet.Id))
                        prop.className $"flex w-full items-center justify-between gap-2.5 border-b {Borders.subtle} py-2.5 text-left {Colors.textPrimary} hover:bg-surface-hover"
                        prop.children [
                            Html.span [ prop.className "min-w-0 truncate"; prop.title (displayName view); prop.text (displayName view) ]
                            Html.span [
                                prop.className $"""shrink-0 {FontSizes.compact} {(if soon then Colors.attention else Colors.textSecondary)}"""
                                prop.text whenText
                            ]
                        ]
                    ]
            ]
        ]

// ============================================
// Steckbrief lesen
// ============================================

/// Ein Link nur bei `http`/`https`, im neuen Tab ohne Zugriff auf diese Seite.
type private LinkLook =
    /// Im Text der Felder am PC: Akzent, unterstrichen beim Hover.
    | InlineLink
    /// Am Handy als Knopf 48 px mit Rand.
    | ButtonLink

let private linkTo (url: string) (children: ReactElement list) (look: LinkLook) =
    Html.a [
        prop.href url
        prop.target "_blank"
        prop.rel "noopener noreferrer"
        prop.className (
            match look with
            | InlineLink -> $"break-all {Colors.accent} hover:underline"
            | ButtonLink ->
                $"flex {TouchTargets.alwaysMinHeight} touch-manipulation items-center justify-center {Radius.tile} border {Borders.default'} {FontSizes.body} {Colors.accent}"
        )
        prop.children children
    ]

let private amountLine (overview: FactsheetOverview) (view: FactsheetView) =
    match view.Target with
    | Some target ->
        let shared = activeOnCategory overview view.Factsheet.CategoryId
        let note =
            if shared >= 2 then $"· aus dem Target, gemeinsam für {shared} Steckbriefe" else "· aus dem Target"
        Html.span [
            prop.children [
                Html.span [ prop.className Fonts.mono; prop.text (amountText target.Goal) ]
                Html.text $" {rhythmText target.Rhythm} "
                Html.span [ prop.className labelClass; prop.text note ]
            ]
        ]
    | None ->
        Html.span [
            prop.children [ Html.text "– "; Html.span [ prop.className labelClass; prop.text "· Kategorie ohne Target" ] ]
        ]

type private DetailField = { Label: string; Value: ReactElement }

let private textOrDash (value: string option) (mono: bool) =
    match value with
    | Some text -> Html.span [ prop.className (if mono then $"{Fonts.mono} break-all" else "break-words"); prop.text text ]
    | None -> Html.span [ prop.className Colors.textSecondary; prop.text "–" ]

let private linkField (url: string option) =
    match safeLink url with
    | Some link ->
        linkTo link [ Html.text $"{linkText link} ↗" ] InlineLink
    | None -> textOrDash None false

/// Die Links eines Steckbriefs mit ihrem Label, in der Reihenfolge der Zeilen am PC und der Knöpfe am Handy.
let private linkEntries (factsheet: Factsheet) : (string * string option) list =
    [ "Portal", factsheet.PortalUrl
      "Kündigen", factsheet.CancellationUrl
      "Unterlagen", factsheet.DocumentsUrl ]

let private detailFields (wide: bool) (overview: FactsheetOverview) (view: FactsheetView) : DetailField list =
    let f = view.Factsheet
    [ { Label = "Betrag"; Value = amountLine overview view }
      { Label = "Nummer"; Value = textOrDash f.CustomerNumber true }
      { Label = "läuft bis"; Value = textOrDash (f.RunsUntil |> Option.map dayText) true }
      { Label = "verlängert sich um"; Value = textOrDash (f.RenewsByMonths |> Option.map monthsText) false }
      { Label = "Kündigungsfrist"; Value = textOrDash (f.NoticePeriod |> Option.map noticeText) false }
      { Label = "läuft auf"; Value = textOrDash view.PersonName false }
      // Am Handy stehen die Links als Knöpfe unter den Feldern (Skizze, orange Notiz).
      if wide then
          for label, url in linkEntries f do
              { Label = label; Value = linkField url }
      { Label = "Notiz"; Value = textOrDash f.Note false } ]

let private fieldsView (wide: bool) (fields: DetailField list) =
    if wide then
        Html.dl [
            prop.className $"grid grid-cols-[130px_minmax(0,1fr)] gap-x-2.5 gap-y-[9px] {FontSizes.compact}"
            prop.children [
                for field in fields do
                    React.KeyedFragment(
                        field.Label,
                        [ Html.dt [ prop.className labelClass; prop.text field.Label ]
                          Html.dd [ prop.className "min-w-0"; prop.children [ field.Value ] ] ]
                    )
            ]
        ]
    else
        Html.dl [
            prop.children [
                for field in fields do
                    Html.div [
                        prop.key field.Label
                        prop.className $"flex justify-between gap-3 border-b {Borders.subtle} py-[9px] {FontSizes.sm}"
                        prop.children [
                            Html.dt [ prop.className $"shrink-0 {Colors.textSecondary}"; prop.text field.Label ]
                            Html.dd [ prop.className "min-w-0 text-right"; prop.children [ field.Value ] ]
                        ]
                    ]
            ]
        ]

/// Portal, Kündigen und Unterlagen am Handy als drei Knöpfe nebeneinander.
let private linkButtons (factsheet: Factsheet) =
    let button (label: string) (url: string option) =
        match safeLink url with
        | Some link ->
            linkTo link [ Html.text $"{label} ↗" ] ButtonLink
        | None ->
            Html.span [
                prop.className $"flex {TouchTargets.alwaysMinHeight} items-center justify-center {Radius.tile} border {Borders.subtle} {FontSizes.body} {Colors.textMuted}"
                prop.text $"{label}: –"
            ]
    Html.div [
        prop.className "grid grid-cols-3 gap-2"
        prop.children [ for label, url in linkEntries factsheet -> button label url ]
    ]

/// Die beiden Sprung-Zeilen: zur Kategorie im Budget (fehlt, wenn die Kategorie nicht in BBs Liste steht) und zu ihren
/// Buchungen im Kassenbuch. Am PC mit Linie darüber wie die Skizze.
let private jumpRows (wide: bool) (view: FactsheetView) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "factsheet-jumps")
        prop.className (if wide then $"flex flex-col border-t {Borders.subtle}" else "flex flex-col")
        prop.children (jumpRowsOf view |> List.map (fun row -> JumpRow.detail wide row.TestId row.Label (fun () -> dispatch row.Msg)))
    ]

/// Der Inhalt des Details: Kopf, Termin-Block, Felder (am Handy dazu die Link-Knöpfe), darunter die Sprung-Zeilen zu
/// Budget und Buchungen (factsheets-zpdet).
let private detailBody (wide: bool) (model: Model) (overview: FactsheetOverview) (view: FactsheetView) (dispatch: Msg -> unit) =
    let f = view.Factsheet
    let block = deadlineBlock model.Today f view.Deadline
    let name = displayName view
    Html.div [
        prop.custom ("data-testid", "factsheet-detail")
        prop.className "flex flex-col gap-4"
        prop.children [
            Html.div [
                prop.className "flex min-w-0 items-center gap-3"
                prop.children [
                    detailTile name
                    Html.div [
                        prop.className "min-w-0"
                        prop.children [
                            Html.h2 [
                                prop.className $"truncate {Fonts.display} {FontSizes.resultTitle} {FontWeights.semibold}"
                                prop.title name
                                prop.text name
                            ]
                            Html.div [
                                prop.className labelClass
                                prop.children [
                                    Html.text $"{categoryText view} · {kindLabel f.Kind} · "
                                    Html.span [
                                        prop.className $"""{(if f.State = Cancelled then Colors.attention else Colors.textSecondary)}"""
                                        prop.text (stateLabel f.State)
                                    ]
                                ]
                            ]
                        ]
                    ]
                ]
            ]
            Html.div [
                prop.custom ("data-testid", "factsheet-deadline")
                prop.className (
                    if block.Soon && not wide then
                        $"flex flex-col gap-1 {Radius.sm} border border-attention/40 {Backgrounds.attentionSubtle} p-3.5"
                    else
                        $"flex flex-col gap-1.5 {Radius.sm} border {Borders.subtle} {Backgrounds.dark} p-3.5"
                )
                prop.children [
                    Html.div [ prop.className labelClass; prop.text block.Head ]
                    Html.div [
                        prop.className $"""{FontWeights.semibold} {(if wide then FontSizes.resultTitle else FontSizes.placeTitle)} {(if block.Soon then Colors.attention else Colors.textPrimary)}"""
                        prop.text block.Big
                    ]
                    if block.Sub <> "" then Html.div [ prop.className labelClass; prop.text block.Sub ]
                ]
            ]
            fieldsView wide (detailFields wide overview view)
            if not wide then linkButtons f
            jumpRows wide view dispatch
        ]
    ]

// ============================================
// Formular
// ============================================

let private errorText (form: FactsheetForm) (field: FormField) : string option =
    match errorsAt field form with
    | [] -> None
    | messages -> Some (String.Join(" ", messages))

let private textField (wide: bool) (form: FactsheetForm) (field: FormField) (label: string) (value: string) (mono: bool) (inputMode: string option) (onChange: string -> unit) =
    let error = errorText form field
    Input.groupForFormLabel
        (formFieldId field)
        label
        error
        (Input.text
            { Input.textInputDefaults with
                Value = value
                OnChange = onChange
                // Am PC kompakt wie die Skizze (`field-compact` am Formular, 38 px, 14 px), am Handy 48 px und 16 px.
                Size = (if wide then Input.Small else Input.Medium)
                Id = Some (formFieldId field)
                InputMode = inputMode
                EnterKeyHint = Some "next"
                // Während Speichern oder Löschen nur lesend (factsheets-grmc9).
                ReadOnly = formBusy form
                ClassName = if mono then Some "input-mono" else None
                State = (match error with Some e -> Input.Error e | None -> Input.Normal)
                AriaInvalid = error.IsSome
                DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId (formFieldId field)) })

let private segmentedField (label: string) (testId: string) (segments: Segmented.Segment list) =
    Html.div [
        prop.className "flex flex-col gap-1"
        prop.children [
            Html.span [ prop.className $"{FontSizes.compact} md:text-xs {Colors.textSecondary}"; prop.text label ]
            Segmented.viewCompact testId label Segmented.Fill segments
        ]
    ]

/// Die Props der Kategorie-Auswahl im Formular: die Kategorien aus `categoryChoices`, ohne „Ohne Kategorie“, ohne Konten.
let private categoryPickerProps (form: FactsheetForm) (categories: CategoryWithoutFactsheet list) (dispatch: Msg -> unit) : CategoryPicker.CategoryPickerProps =
    { Categories =
        categories
        |> List.map (fun c ->
            ({ Id = Shared.Domain.YnabCategoryId c.CategoryId; Name = c.CategoryName; GroupName = c.GroupName; Available = None; Hidden = false }
             : Shared.Domain.YnabCategory))
      Current = form.CategoryId |> Option.map Shared.Domain.YnabCategoryId
      Suggested = []
      Recent = []
      Accounts = []
      AccountsLoad = CategoryPicker.PickerReady
      CurrentAccount = None
      OfferWithout = false
      ToBeBudgeted = None
      StandLabel = None
      LoadState = CategoryPicker.PickerReady
      OnRetry = ignore
      OnSelect =
        fun choice ->
            match choice with
            | CategoryPicker.ChoseCategory (Some (Shared.Domain.YnabCategoryId id)) -> dispatch (CategoryPicked id)
            | _ -> dispatch CloseCategoryPicker
      OnClose = fun () -> dispatch CloseCategoryPicker }

/// Die Rückfrage, bevor ein geändertes Formular ersetzt oder geschlossen wird (factsheets-grmc9). Texte wie
/// „Steckbrief löschen?“ aufgebaut.
let private discardTitle = "Eingaben verwerfen?"
let private discardMessage = "Was du geändert hast, ist danach weg."
let private discardConfirmText = "Verwerfen"

/// Der Knopf, der die Rückfrage am Handy ausgelöst hat, für `ReturnFocus`: „Abbrechen“ im Kopf des Sheets beim
/// Schließen. Die übrigen Wege haben im Sheet keinen eindeutigen Knopf (Esc, Wischen, Sprung aus dem Budget, eine Karte
/// oder „+ Steckbrief“ hinter dem Sheet).
let private discardReturnFocus (way: FormLeave) : string option =
    match way with
    | ToClosed -> Some "[data-testid='factsheet-sheet-cancel']"
    | ToCard _
    | ToNewForm _
    | ToEntry _ -> None

let private discardConfirmSheet (way: FormLeave) (dispatch: Msg -> unit) =
    BottomSheet.confirmDanger
        { Title = discardTitle
          Message = discardMessage
          ConfirmText = discardConfirmText
          OnConfirm = fun () -> dispatch DiscardChanges
          OnCancel = fun () -> dispatch KeepChanges
          ReturnFocus = discardReturnFocus way }

/// Der Satz „Betrag und Rhythmus kommen aus dem Target der Kategorie“; ohne gewählte Kategorie fehlt er
/// (factsheets-n5b2z).
let private targetLine (target: TargetSentence) =
    let line (rest: ReactElement list) =
        Html.p [
            prop.custom ("data-testid", "factsheet-target-line")
            prop.className labelClass
            prop.children (Html.text "Betrag und Rhythmus kommen aus dem Target der Kategorie: " :: rest)
        ]
    match target with
    | NoCategoryChosen -> Html.none
    | CategoryWithoutTarget -> line [ Html.text "Kategorie ohne Target" ]
    | CategoryTarget t ->
        line [
            Html.span [ prop.className $"{Fonts.mono} {Colors.textPrimary}"; prop.text (amountText t.Goal) ]
            Html.text $" {rhythmText t.Rhythm}"
        ]

let private formBody (wide: bool) (model: Model) (overview: FactsheetOverview) (form: FactsheetForm) (dispatch: Msg -> unit) =
    let change c = dispatch (FormChanged c)
    // Während Speichern oder Löschen sind alle Felder nur lesend, Umschalter und Auswahl gesperrt (factsheets-grmc9).
    let busy = formBusy form
    let lockable (segment: Segmented.Segment) = { segment with Disabled = busy }
    let personField = personFieldState model.Persons
    let categories = categoryChoices overview
    let target = targetSentence categories overview form
    let preview = formPreview model.Today form
    let previewSoon = isDueSoon model.Today preview
    let categoryError = errorText form CategoryField
    let personError = errorText form PersonField
    let renewsError = errorText form RenewsField
    let noticeError = errorText form NoticeField
    let runsUntil = runsUntilInput form
    Html.div [
        prop.custom ("data-testid", "factsheet-form")
        prop.className (if wide then "field-compact flex flex-col gap-3" else "flex flex-col gap-3")
        prop.children [
            segmentedField
                "Art"
                "factsheet-kind"
                [ for kind in allKinds -> lockable (Segmented.segment (kindShortLabel kind) (form.Kind = kind) (fun () -> change (SetKind kind))) ]
            segmentedField
                "Zustand"
                "factsheet-state"
                [ for state in [ Running; Cancelled; Ended ] ->
                      lockable (Segmented.segment (stateLabel state) (form.State = state) (fun () -> change (SetState state))) ]
            Input.groupForFormLabel
                (formFieldId CategoryField)
                "Kategorie"
                categoryError
                (Html.div [
                    prop.className "relative"
                    prop.children [
                        Input.pickerSelect
                            { Id = formFieldId CategoryField
                              TestId = "factsheet-category"
                              Size = (if wide then Input.Small else Input.Medium)
                              Value =
                                form.CategoryId
                                |> Option.bind (fun id -> categories |> List.tryFind (fun c -> c.CategoryId = id))
                                |> Option.map (fun c -> $"{c.GroupName} · {c.CategoryName}")
                              Placeholder = "Kategorie wählen"
                              Invalid = categoryError.IsSome
                              DescribedBy = categoryError |> Option.map (fun _ -> Input.fieldErrorId (formFieldId CategoryField))
                              IsOpen = model.CategoryPickerOpen
                              Locked = formBusy form
                              OnClick = fun () -> dispatch (if model.CategoryPickerOpen then CloseCategoryPicker else OpenCategoryPicker) }
                        // Am PC als Popover unter dem Feld; am Handy ersetzt die Auswahl den Inhalt des Sheets (`sheets`).
                        if wide then CategoryPicker.popoverInPanelRevealed model.CategoryPickerOpen (categoryPickerProps form categories dispatch)
                    ]
                ])
            textField wide form ProviderField "Anbieter" form.Provider false None (SetProvider >> change)
            textField wide form NumberField "Kunden- oder Vertragsnummer" form.CustomerNumber true None (SetCustomerNumber >> change)
            Html.div [
                prop.className "grid grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)] gap-2.5"
                prop.children [
                    // „Datum als TT.MM.JJJJ“ steht im Datumsfeld selbst (Styleguide §2), die Gruppe zeigt nur die übrigen
                    // Meldungen (`runsUntilInput`, factsheets-n5b2z).
                    Input.groupForFormLabel
                        (formFieldId RunsUntilField)
                        "läuft bis"
                        runsUntil.GroupError
                        (Html.div [
                          prop.id runsUntilBoxId
                          // `.field-mono` setzt das Feld in Mono (styles.css), `font-mono` käme gegen `.input-field` nicht an.
                          prop.className "field-mono"
                          prop.children [
                           DateField.view
                            { Value = runsUntil.Value
                              OnChange = SetRunsUntil >> change
                              Invalid = runsUntil.Invalid
                              Disabled = false
                              ReadOnly = busy
                              Label = "läuft bis"
                              Id = Some (formFieldId RunsUntilField)
                              Text = runsUntil.Text
                              Flagged = runsUntil.Flagged
                              DescribedBy = runsUntil.DescribedBy }
                          ]
                        ])
                    Input.groupForFormLabel
                        (formFieldId RenewsField)
                        "verlängert sich um"
                        renewsError
                        (Html.div [
                            prop.className "flex items-center gap-1.5"
                            prop.children [
                                Html.div [
                                    prop.className "w-16 shrink-0"
                                    prop.children [
                                        Input.text
                                            { Input.textInputDefaults with
                                                Value = form.RenewsByMonths
                                                OnChange = SetRenewsByMonths >> change
                                                Id = Some (formFieldId RenewsField)
                                                Size = (if wide then Input.Small else Input.Medium)
                                                InputMode = Some "numeric"
                                                EnterKeyHint = Some "next"
                                                ReadOnly = busy
                                                ClassName = Some "input-mono"
                                                State = (match renewsError with Some e -> Input.Error e | None -> Input.Normal)
                                                AriaInvalid = renewsError.IsSome
                                                DescribedBy = renewsError |> Option.map (fun _ -> Input.fieldErrorId (formFieldId RenewsField)) }
                                    ]
                                ]
                                // Wie in der Skizze: am PC so klein wie das Label (12 px), am Handy 13 px hell.
                                Html.span [
                                    prop.className (if wide then labelClass else $"{FontSizes.compact} {Colors.textPrimary}")
                                    prop.text "Monate"
                                ]
                            ]
                        ])
                ]
            ]
            Input.groupForFormLabel
                (formFieldId NoticeField)
                "Kündigungsfrist"
                noticeError
                (Html.div [
                    prop.className "flex items-center gap-2"
                    prop.children [
                        Html.div [
                            prop.className "w-16 shrink-0"
                            prop.children [
                                Input.text
                                    { Input.textInputDefaults with
                                        Value = form.NoticeCount
                                        OnChange = SetNoticeCount >> change
                                        Id = Some (formFieldId NoticeField)
                                        Size = (if wide then Input.Small else Input.Medium)
                                        InputMode = Some "numeric"
                                        EnterKeyHint = Some "next"
                                        ReadOnly = busy
                                        ClassName = Some "input-mono"
                                        State = (match noticeError with Some e -> Input.Error e | None -> Input.Normal)
                                        AriaInvalid = noticeError.IsSome
                                        DescribedBy = noticeError |> Option.map (fun _ -> Input.fieldErrorId (formFieldId NoticeField)) }
                            ]
                        ]
                        Html.div [
                            prop.className "min-w-0 flex-1"
                            prop.children [
                                Segmented.viewCompact
                                    "factsheet-notice-unit"
                                    "Einheit der Frist"
                                    Segmented.Fill
                                    [ for unit in [ NoticeDays; NoticeWeeks; NoticeMonths ] ->
                                          { lockable (Segmented.segment (noticeUnitLabel unit) (form.NoticeUnit = unit) (fun () -> change (SetNoticeUnit unit))) with
                                              KeepsFocus = true } ]
                            ]
                        ]
                    ]
                ])
            Html.div [
                prop.custom ("data-testid", "factsheet-preview")
                prop.className (
                    if wide then $"{Radius.tileSmall} {Backgrounds.surface} px-3 py-2.5 {FontSizes.xs} {Colors.textSecondary}"
                    else $"{Radius.tile} {Backgrounds.dark} px-3 py-2.5 {FontSizes.compact} {Colors.textSecondary}"
                )
                prop.children [
                    Html.text "Ergibt: "
                    Html.span [
                        // Am PC hell wie die PC-Skizze, am Handy bei nahem Termin gelb wie die Handy-Skizze.
                        prop.className $"""{(if previewSoon && not wide then Colors.attention else Colors.textPrimary)}"""
                        prop.text (previewText preview)
                    ]
                ]
            ]
            textField wide form PortalField "Portal-Link" form.PortalUrl false (Some "url") (SetPortalUrl >> change)
            textField wide form CancellationField "Kündigungslink" form.CancellationUrl false (Some "url") (SetCancellationUrl >> change)
            textField wide form DocumentsField "Unterlagen-Link" form.DocumentsUrl false (Some "url") (SetDocumentsUrl >> change)
            Input.groupForFormLabel
                (formFieldId NoteField)
                "Notiz"
                (errorText form NoteField)
                (Input.textarea
                    { Input.textareaDefaults with
                        Value = form.Note
                        OnChange = SetNote >> change
                        Rows = 2
                        ReadOnly = busy
                        Id = Some (formFieldId NoteField)
                        Size = (if wide then Input.Small else Input.Medium)
                        DescribedBy = errorText form NoteField |> Option.map (fun _ -> Input.fieldErrorId (formFieldId NoteField))
                        State = (match errorText form NoteField with Some e -> Input.Error e | None -> Input.Normal)
                        ClassName = Some "w-full" })
            // „läuft auf“: ohne geladene Personen gesperrt, ein Ladefehler steht am Feld mit „Nochmal laden“.
            let personMessage =
                match personError, personField with
                | Some e, _ -> Some e
                | None, PersonsFailed message -> Some message
                | None, _ -> None
            Input.groupForFormLabel
                (formFieldId PersonField)
                "läuft auf"
                personMessage
                (Input.select
                    { Input.selectDefaults with
                        Size = (if wide then Input.Small else Input.Medium)
                        Id = Some (formFieldId PersonField)
                        TestId = Some "factsheet-person"
                        Value = form.PersonId |> Option.map string |> Option.defaultValue ""
                        Disabled = busy || (match personField with PersonsReady _ -> false | _ -> true)
                        State = (match personMessage with Some e -> Input.Error e | None -> Input.Normal)
                        DescribedBy = personMessage |> Option.map (fun _ -> Input.fieldErrorId (formFieldId PersonField))
                        OnChange = fun v -> change (SetPerson (match Guid.TryParse v with | true, id -> Some id | _ -> None))
                        Options =
                          ({ Value = ""; Label = "niemand"; Disabled = false } : Input.SelectOption)
                          :: [ match personField with
                               | PersonsReady persons ->
                                   for p in persons -> ({ Value = string p.Id; Label = p.Name; Disabled = false } : Input.SelectOption)
                               | _ -> () ] })
            match personField with
            | PersonsFailed _ ->
                Html.div [
                    prop.className "-mt-2 flex"
                    prop.children [ Button.quietText "factsheet-persons-reload" "Nochmal laden" (fun () -> dispatch ReloadPersons) ]
                ]
            | _ -> Html.none
            targetLine target
            if not wide && (existingId form).IsSome then
                if form.Status = ConfirmingDelete then
                    BottomSheet.confirmDanger
                        { Title = "Steckbrief löschen?"
                          Message = "Der Steckbrief ist danach weg. Die Kategorie bleibt."
                          ConfirmText = "Löschen"
                          OnConfirm = fun () -> dispatch ConfirmDelete
                          OnCancel = fun () -> dispatch CancelDelete
                          ReturnFocus = None }
                else
                    Html.div [
                        prop.custom ("data-testid", "factsheet-delete")
                        prop.className "flex"
                        prop.children [
                            Detail.panelButton Detail.SheetDanger "Steckbrief löschen" (form.Status = Deleting) (form.Status = Saving) (fun () -> dispatch AskDelete)
                        ]
                    ]
            // Am Handy steht die Rückfrage am Ende des scrollenden Inhalts wie „Steckbrief löschen?“ (Styleguide,
            // BottomSheet); beim Öffnen fokussiert sie „Abbrechen“ und rollt so ins Bild, wo auch immer das Formular
            // gerade steht. Am PC steht sie als Dialog (`panelContent`).
            match model.Leaving with
            | Some way when not wide -> discardConfirmSheet way dispatch
            | _ -> Html.none
        ]
    ]

/// Meldungen ohne Feld (keine Antwort, gescheitertes Löschen, ein unbekannter Satz des Servers) stehen beim Speichern-Knopf
/// (Styleguide §7.13 Platz 2), außerhalb des rollenden Inhalts und damit immer sichtbar: am Handy als erste Zeile unter
/// dem Kopf des Sheets (dort steht „Speichern“), am PC über der Knopfleiste (factsheets-n5b2z).
/// Leer ohne Meldung, damit Panel und Sheet die Hülle nur mit Inhalt zeigen.
let private generalMessages (wide: bool) (form: FactsheetForm) : ReactElement list =
    if List.isEmpty form.GeneralErrors then []
    else
        [ ErrorDisplay.pinnedMessages
              (if wide then ErrorDisplay.AboveButtonBar else ErrorDisplay.UnderSheetHead)
              "factsheet-general-errors"
              [ for message in form.GeneralErrors -> messageView message ] ]

let private formTitle (form: FactsheetForm) =
    if (existingId form).IsSome then "Steckbrief bearbeiten" else "Neuer Steckbrief"

// ============================================
// Panel (ab 1024 px)
// ============================================

let private panelContent (model: Model) (overview: FactsheetOverview) (dispatch: Msg -> unit) =
    match model.Panel with
    | Reading _ ->
        match selectedView model with
        | Some view ->
            [ Detail.quietBackRow "Übersicht" "Panel schließen" (fun () -> dispatch CloseDetail)
              Html.div [
                  prop.className $"min-h-0 flex-1 overflow-y-auto px-5 pt-2 pb-5 {FontSizes.sm}"
                  prop.children [ detailBody true model overview view dispatch ]
              ]
              Html.div [
                  prop.className $"flex gap-2 border-t {Borders.subtle} px-5 py-3"
                  prop.children [
                      Detail.panelButton Detail.PanelPlain "Bearbeiten" false false (fun () -> dispatch StartEdit)
                  ]
              ] ]
        | None -> []
    | Form form ->
        [ Detail.panelFormHead (formTitle form) "Formular schließen" (formBusy form) (fun () -> dispatch CancelForm)
          Html.div [
              prop.className $"min-h-0 flex-1 overflow-y-auto px-5 pt-1.5 pb-4 {FontSizes.sm}"
              prop.children [ formBody true model overview form dispatch ]
          ]
          yield! generalMessages true form
          Html.div [
              prop.className $"flex items-center gap-2 border-t {Borders.subtle} px-5 py-3"
              prop.children [
                  Detail.panelButton Detail.PanelLead "Speichern" (form.Status = Saving) (form.Status = Deleting) (fun () -> dispatch Save)
                  Detail.panelButton
                      Detail.PanelPlain
                      "Abbrechen"
                      false
                      (form.Status = Saving || form.Status = Deleting)
                      (fun () -> dispatch CancelForm)
                  Html.div [ prop.className "flex-1" ]
                  if (existingId form).IsSome then
                      // Wie in der Skizze: ohne Rand und Fläche, Text in `error` (eine Rückfrage folgt).
                      Html.div [
                          prop.custom ("data-testid", "factsheet-delete")
                          prop.className "flex"
                          prop.children [
                              Detail.panelButton Detail.PanelDanger "Löschen" (form.Status = Deleting) (form.Status = Saving) (fun () -> dispatch AskDelete)
                          ]
                      ]
              ]
          ]
          Modal.confirmDanger
              (form.Status = ConfirmingDelete)
              "Steckbrief löschen?"
              "Der Steckbrief ist danach weg. Die Kategorie bleibt."
              "Löschen"
              (fun () -> dispatch ConfirmDelete)
              (fun () -> dispatch CancelDelete)
          Modal.confirmDanger
              model.Leaving.IsSome
              discardTitle
              discardMessage
              discardConfirmText
              (fun () -> dispatch DiscardChanges)
              (fun () -> dispatch KeepChanges) ]
    | Idle ->
        [ Html.div [
              prop.custom ("data-testid", "factsheet-panel-idle")
              prop.className $"flex min-h-0 flex-1 flex-col gap-[22px] overflow-y-auto p-5 {FontSizes.sm}"
              prop.children [
                  if not (List.isEmpty overview.Factsheets) then nextDeadlinesView model dispatch overview
                  inboxView true model dispatch overview
              ]
          ] ]

// ============================================
// Sheets (unter 1024 px)
// ============================================

let private sheets (model: Model) (overview: FactsheetOverview) (dispatch: Msg -> unit) =
    React.Fragment [
        if model.InboxSheetOpen then
            BottomSheet.view
                { IsOpen = true
                  OnClose = fun () -> dispatch CloseInboxSheet
                  Title = "Kategorien ohne Steckbrief"
                  Subtitle = None
                  Footer = None }
                [ inboxView false model dispatch overview ]
        match model.Panel with
        | Reading _ ->
            match selectedView model with
            | Some view ->
                BottomSheet.withHead
                    { IsOpen = true
                      OnClose = fun () -> dispatch CloseDetail
                      Title = displayName view
                      Subtitle = None
                      Footer = None }
                    [ BottomSheet.headAction "factsheet-sheet-back" BottomSheet.Quiet "‹ Übersicht" false (fun () -> dispatch CloseDetail)
                      BottomSheet.headSpacer ()
                      BottomSheet.headAction "factsheet-sheet-edit" BottomSheet.Lead "Bearbeiten" false (fun () -> dispatch StartEdit) ]
                    [ detailBody false model overview view dispatch ]
            | None -> Html.none
        | Form form when model.CategoryPickerOpen ->
            // Die Kategorie-Auswahl ersetzt den Inhalt des Formular-Sheets (§7.15, Sheets werden nicht gestapelt).
            BottomSheet.withHead
                { IsOpen = true
                  OnClose = fun () -> dispatch CloseCategoryPicker
                  Title = "Kategorie wählen"
                  Subtitle = None
                  Footer = None }
                [ BottomSheet.headAction "factsheet-sheet-picker-back" BottomSheet.Quiet "‹ Zurück" false (fun () -> dispatch CloseCategoryPicker)
                  BottomSheet.headTitle "Kategorie wählen"
                  BottomSheet.headSpacer () ]
                [ CategoryPicker.sheetContent (categoryPickerProps form (categoryChoices overview) dispatch) ]
        | Form form ->
            BottomSheet.withHeadPinned
                { IsOpen = true
                  OnClose = fun () -> dispatch CancelForm
                  Title = formTitle form
                  Subtitle = None
                  Footer = None }
                // „Abbrechen“ ist gedämpft, solange Speichern oder Löschen läuft (factsheets-grmc9).
                [ BottomSheet.headActionLocked "factsheet-sheet-cancel" BottomSheet.Quiet "Abbrechen" (formBusy form) (fun () -> dispatch CancelForm)
                  BottomSheet.headTitle (formTitle form)
                  // Beim Speichern dreht der Spinner, beim Löschen ist „Speichern“ gesperrt wie „Abbrechen“.
                  if form.Status = Deleting then
                      BottomSheet.headActionLocked "factsheet-sheet-save" BottomSheet.Lead "Speichern" true (fun () -> dispatch Save)
                  else
                      BottomSheet.headAction "factsheet-sheet-save" BottomSheet.Lead "Speichern" (form.Status = Saving) (fun () -> dispatch Save) ]
                (generalMessages false form)
                [ formBody false model overview form dispatch ]
        | Idle -> Html.none
    ]

// ============================================
// Seite
// ============================================

let private emptyState (wide: bool) =
    let sentence =
        if wide then
            "Ein Steckbrief hält fest, was du über einen Vertrag wissen musst: Anbieter, Nummer, Laufzeit, Kündigungsfrist. Fang rechts bei einer Kategorie an, die einen Vertrag hat."
        else
            "Ein Steckbrief hält Anbieter, Nummer, Laufzeit und Kündigungsfrist fest. Fang bei einer Kategorie an, die einen Vertrag hat."
    Html.div [
        prop.custom ("data-testid", "factsheet-empty")
        prop.className (
            if wide then "mx-auto flex max-w-[440px] flex-col items-center gap-3 py-16 text-center"
            else $"flex flex-col gap-2 {Radius.sm} border border-dashed {Borders.strong} px-4 py-5 text-center"
        )
        prop.children [
            if wide then Icons.idCard Icons.XL Icons.Muted
            Html.div [
                prop.className $"""{FontWeights.semibold} {(if wide then FontSizes.sheetTitle else "")}"""
                prop.text "Noch kein Steckbrief"
            ]
            Html.div [
                prop.className $"""leading-normal {Colors.textSecondary} {(if wide then "" else FontSizes.compact)}"""
                prop.text sentence
            ]
        ]
    ]

/// Am Handy: „Kategorien ohne Steckbrief <N> ›“ öffnet den Korb als Sheet.
let private inboxEntry (overview: FactsheetOverview) (dispatch: Msg -> unit) =
    let count = List.length overview.CategoriesWithoutFactsheet
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", "factsheet-inbox-entry")
        prop.onClick (fun _ -> dispatch OpenInboxSheet)
        prop.className $"flex {TouchTargets.alwaysMinHeight} w-full items-center gap-2.5 {Radius.tile} border {Borders.subtle} {Backgrounds.dark} px-3.5 text-left {Colors.textPrimary}"
        prop.children [
            Html.span [ prop.className "min-w-0 flex-1"; prop.text "Kategorien ohne Steckbrief" ]
            Html.span [ prop.className $"""{Fonts.mono} {(if count > 0 then Colors.attention else Colors.textSecondary)}"""; prop.text (string count) ]
            Html.span [ prop.ariaHidden true; prop.className Colors.textSecondary; prop.text "›" ]
        ]
    ]

let private header (wide: bool) (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className (
            if wide then $"flex min-h-16 items-center gap-4 border-b {Borders.subtle} py-3.5"
            else "flex min-h-14 items-center"
        )
        prop.children [
            Html.h1 [
                prop.className $"{FontSizes.placeTitle} {FontWeights.semibold} {Fonts.display} {Colors.textPrimary}"
                prop.text "Steckbriefe"
            ]
            match wide, model.Overview with
            | true, Success overview when not (List.isEmpty overview.Factsheets) ->
                Html.span [ prop.custom ("data-testid", "factsheet-count-line"); prop.className labelClass; prop.text (countLine overview) ]
            | _ -> Html.none
            Html.div [ prop.className "flex-1" ]
            if wide then
                Detail.panelButton Detail.PageHeadLead "+ Steckbrief" false false (fun () -> dispatch (StartNew None))
            else
                Html.button [
                    prop.type'.button
                    prop.ariaLabel "Neuer Steckbrief"
                    prop.onClick (fun _ -> dispatch (StartNew None))
                    prop.className $"-mr-2 grid {TouchTargets.mobileSquare} place-items-center {Colors.accent}"
                    prop.children [ Icons.plus Icons.MD Icons.Accent ]
                ]
        ]
    ]

let private listContent (wide: bool) (model: Model) (overview: FactsheetOverview) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "factsheet-list")
        prop.className "flex flex-col gap-2.5"
        prop.children [
            if not wide then inboxEntry overview dispatch
            if List.isEmpty overview.Factsheets then
                emptyState wide
            else
                Html.div [
                    prop.className (
                        if wide then "flex flex-wrap items-center gap-x-4 gap-y-2 pt-3.5"
                        else "flex flex-col gap-2"
                    )
                    prop.children [
                        // Die Chips stehen in einer Zeile (Skizze); fehlt Platz, bricht nur der Umschalter um (Abweichung 3).
                        Html.div [ prop.className "min-w-0 max-w-full"; prop.children [ chipsView model dispatch overview ] ]
                        sortView model dispatch
                    ]
                ]
                Html.div [
                    prop.className "flex flex-col gap-3.5"
                    prop.children (sectionsOf model.Sort model.Filter overview |> List.map (sectionView model dispatch))
                ]
                endedView model dispatch overview
        ]
    ]

let view (model: Model) (dispatch: Msg -> unit) : ReactElement =
    // ADR 0043: zur Renderzeit genau eine Hülle, Panel ab 1024 px, darunter Sheets.
    let wide = Viewport.isInspectorPanelViewport ()
    Primitives.Container.full [
        Html.div [
            prop.custom ("data-testid", "factsheets-page")
            prop.className "flex flex-col gap-2 pb-6"
            prop.children [
                // Esc wählt ab wie in Budget und Kassenbuch (§7.8), nur mit gewähltem Steckbrief oder offenem Formular; ein
                // offener Dialog nimmt Esc zuerst. Der Platz bleibt sonst leer belegt, damit die Liste nicht neu entsteht.
                if model.Panel <> Idle then
                    PageKeys.OnDocument (fun e ->
                        if e.key = "Escape" && not e.defaultPrevented then
                            e.preventDefault ()
                            dispatch CloseDetail)
                else
                    Html.none
                header wide model dispatch
                // Ein gescheitertes stilles Nachlesen steht seitenweit, der zuletzt gelesene Stand bleibt darunter.
                match model.RereadError with
                | Some message ->
                    Html.div [
                        prop.custom ("data-testid", "factsheet-reread-error")
                        prop.children [ ErrorDisplay.cardCompact message (Some (fun () -> dispatch Reload)) ]
                    ]
                | None -> Html.none
                match model.Overview with
                | NotAsked
                | Loading -> Loading.cardListSkeleton 4 2
                | Failure message -> ErrorDisplay.card message (Some (fun () -> dispatch Reload))
                | Success overview ->
                    if wide then
                        Html.div [
                            prop.className "relative"
                            prop.children [
                                Detail.panelWith "factsheet-panel" "Steckbrief" (panelContent model overview dispatch)
                                Html.div [
                                    prop.className $"{PanelWidths.columnInsetWide} min-h-[calc(100vh-7rem)]"
                                    prop.children [ listContent wide model overview dispatch ]
                                ]
                            ]
                        ]
                    else
                        listContent wide model overview dispatch
                        sheets model overview dispatch
            ]
        ]
    ]

// ============================================
// Zeile im Kategorie-Detail des Budgets (factsheets-zpdet)
// ============================================

/// Die Zeile zwischen Kopf und Tabs im Kategorie-Detail des Budgets (`JumpRow.inspector`). Während das Lesemodell lädt,
/// hält ein Platzhalter derselben Höhe den Platz frei, ohne Zeile steht nichts. Wohin ein Tipp führt, sagt
/// `inspectorRowTarget`; die Wurzel schließt den Sprung über `onJump` an.
let inspectorRowView (categoryId: Guid) (row: InspectorRow) (onJump: EntryTarget -> unit) : ReactElement =
    let onClick () = inspectorRowTarget categoryId row |> Option.iter onJump
    match row with
    | NoRow -> Html.none
    | RowLoading -> JumpRow.inspector JumpRow.Pending onClick
    | OneFactsheet (_, name, due) ->
        JumpRow.inspector (JumpRow.Single (name, due |> Option.map (fun d -> d.Text, d.Soon))) onClick
    | SeveralFactsheets text -> JumpRow.inspector (JumpRow.Several text) onClick
    | CreateFactsheet -> JumpRow.inspector JumpRow.Create onClick
