/// Die Seite „Regeln“ `#/ledger/rules`, eine Unterseite des Kassenbuchs (categorization-eap1c, Liste und Formular aus
/// categorization-n3sxw, nach Kategorie seit categorization-k57rh, Skizze `design/skizzen/categorization-k57rh/`): Kopf mit
/// „Zurück“, Suche, je Kategorie eine Zeile zum Aufklappen, am PC das Formular im Panel rechts (ab 1024 px), am Handy im
/// Sheet.
module Components.Rules.View

open Feliz
open Fable.Core
open Fable.Core.JsInterop
open Components.Rules.Types
open Components.Rules.ByCategory
open Components.Rules.State
open Types
open Shared.Domain
open Client.DesignSystem
open Client.DesignSystem.Icons
open Client.DesignSystem.Tokens

// ============================================
// Texte (rein, testbar)
// ============================================

/// Untertitel im Kopf des Kassenbuchs, etwa „5 Regeln, 4 aktiv“; ohne Regeln keiner.
let summaryText (rules: Rule list) =
    match List.length rules with
    | 0 -> ""
    | total ->
        let active = rules |> List.filter (fun r -> r.Enabled) |> List.length
        let noun = if total = 1 then "Regel" else "Regeln"
        $"{total} {noun}, {active} aktiv"

let private hitsLoadingText = "Treffer werden geladen…"

/// Der Satz über der Liste: seit wann die Treffer zählen, in der Suche, was sie gefunden hat. `None`: kein Satz.
let hintText (model: Model) (shown: Overview) : string option =
    if isSearching model then
        let rules = if shown.RuleCount = 1 then "1 Regel" else $"{shown.RuleCount} Regeln"
        let categories = if shown.CategoryCount = 1 then "1 Kategorie" else $"{shown.CategoryCount} Kategorien"
        // Ganz ohne Zeile steht der leere Zustand da. Steht nur die Zeile „gelöscht“, sagt es der Satz.
        if shown.Groups.IsEmpty then None
        elif shown.RuleCount = 0 then Some "Keine Regel passt zur Suche."
        else Some $"{rules} in {categories}"
    else
        match model.Hits with
        | RemoteData.Success { CountedSince = Some day } -> Some $"Treffer zählen ab dem {DateField.formatGermanDate day}."
        | RemoteData.Success { CountedSince = None } -> None
        // Hält den Platz frei, sonst rutschte die Liste, wenn die Treffer kommen.
        | RemoteData.NotAsked
        | RemoteData.Loading -> Some hitsLoadingText
        // Der Grund steht als Hinweis über der Liste.
        | RemoteData.Failure _ -> None

/// „4 Treffer, zuletzt am 12.12. Einer davon geändert.“ oben im Formular einer Regel.
let hitSummaryText (summary: RuleHitSummary option) : string =
    match summary with
    | None -> "Noch kein Treffer."
    | Some summary ->
        let last = DateField.formatDayMonth summary.LastDate
        let changed =
            match summary.ChangedCount, summary.Count with
            | 0, _ -> ""
            | _, 1 -> " Geändert."
            | 1, _ -> " Einer davon geändert."
            | n, _ -> $" {n} davon geändert."
        let when' = if summary.Count = 1 then $"am {last}" else $"zuletzt am {last}"
        $"{Money.formatCount summary.Count} Treffer, {when'}{changed}"

/// Was unter einem geänderten Treffer steht; ein unveränderter hat nichts.
let changedText (hit: RuleHit) : string option =
    match hit.Changed, hit.Category with
    | false, _ -> None
    | true, RuleHitCategory.Category (_, name) -> Some $"geändert auf {name}"
    | true, RuleHitCategory.Split -> Some "geändert, aufgeteilt"
    | true, RuleHitCategory.NoCategory -> Some "geändert, ohne Kategorie"

/// Die Frage zu einem offenen Konflikt: Titel und Sachverhalt.
let conflictTexts (collision: RuleCollision) : string * string =
    let latest =
        (match collision.LatestPayee with Some payee -> $"{payee} " | None -> "") + $"am {DateField.formatDayMonth collision.LatestDate}"
    let shared =
        if collision.SharedEntries = 1 then $"1 Buchung passt auf beide Regeln, {latest}"
        else $"{Money.formatCount collision.SharedEntries} Buchungen passen auf beide Regeln, zuletzt {latest}"
    $"„{collision.RuleName}“ passt auch", $"{shared} Welche Regel gewinnt?"

/// Die beiden Antworten auf „Welche Regel gewinnt?“: zuerst die Regel im Formular (`ownCategory`, `ownRule`), dann die andere.
let conflictAnswers (ownCategory: string) (ownRule: string) (collision: RuleCollision) : (string * string * PrecedenceOutcome) list =
    [ ownCategory, ownRule, PrecedenceOutcome.Wins
      collision.CategoryName, $"„{collision.RuleName}“", PrecedenceOutcome.Loses ]

/// Die Fragen, wie das Formular sie zeigt: mit dem heutigen Namen der Kategorie wie in der Liste, der Server nennt den aus der
/// Regel.
let shownConflicts (model: Model) (panel: Panel) : ConflictQuestion list =
    panel.Conflicts
    |> List.map (fun question ->
        let other = question.Collision
        { question with Collision = { other with CategoryName = categoryNameOf model.Categories other.CategoryId other.CategoryName } })

/// Wie eine Zeile „Vorrang“ beginnt, und warum es nichts umzukehren gibt (`None`: „Umkehren“).
let precedenceTexts (relation: Relation) : string * string option =
    (match relation.Outcome with
     | PrecedenceOutcome.Wins -> "Gewinnt gegen"
     | PrecedenceOutcome.Loses -> "Verliert gegen"),
    (if relation.ByAmount then Some "wegen Betrag" else None)

let emptyPanelText = "Regel wählen oder eine neue anlegen."
let testHintText = "Text eingeben, um das Muster zu prüfen."

/// Die Zeile unter „Muster testen“: Text und Ton.
type TestLine =
    | HintLine of string
    | MatchLine of string
    | NoMatchLine of string
    | FaultLine of string
    /// Ein Treffer, der beim Import nicht wirkt (die Regel ist aus): neutral wie „Passt nicht“, kein Grün.
    | InactiveMatchLine of string

/// Die Zeile „Greift auf diese Buchung“: Text und Ton, `Dimmed` solange eine neue Prüfung läuft und das letzte Urteil
/// stehen bleibt.
type EntryCheckLine = { Line: TestLine; Dimmed: bool }

let private checkingText = "Wird geprüft…"

/// Ein Urteil als Zeile: Treffer und kein Treffer mit eigenem Text, Fehler für beide Zeilen gleich.
let private verdictLine (matched: string) (notMatched: string) (verdict: TestVerdict) : TestLine =
    match verdict with
    | Matches -> MatchLine matched
    | NoMatch -> NoMatchLine notMatched
    | PatternFaulty reason -> FaultLine reason
    | Unreachable -> FaultLine ruleTestLostText
    | TestFailed message -> FaultLine $"Muster konnte nicht geprüft werden: {message}"

let testLine (test: PatternTest) : TestLine =
    match test with
    | NothingToTest -> HintLine testHintText
    | Testing _ -> HintLine checkingText
    | Tested (_, verdict) -> verdictLine "Passt" "Passt nicht" verdict

/// Die Zeile „Greift auf diese Buchung“ im Formular aus einer Buchung (categorization-enp54); ohne Prüfung keine Zeile.
/// `enabled`: der Schalter „Regel aktiv“. Ist die Regel aus, bleibt das Urteil mit dem Zusatz „Regel ist aus“ und
/// ohne Grün stehen, denn beim Import greift sie dann nicht. Während einer neuen Prüfung steht das letzte Urteil
/// gedämpft da, „Wird geprüft…“ nur, wenn es noch keins gibt.
let entryCheckLine (enabled: bool) (check: EntryCheck) : EntryCheckLine option =
    let off = if enabled then "" else ", Regel ist aus"
    let lineOf verdict =
        match verdict with
        | Matches when not enabled -> InactiveMatchLine $"Greift auf diese Buchung{off}"
        | _ -> verdictLine $"Greift auf diese Buchung{off}" $"Greift nicht auf diese Buchung{off}" verdict
    match check with
    | NoEntryCheck -> None
    | CheckingEntry (_, None) -> Some { Line = HintLine checkingText; Dimmed = false }
    | CheckingEntry (_, Some previous) -> Some { Line = lineOf previous; Dimmed = true }
    | EntryChecked (_, verdict) -> Some { Line = lineOf verdict; Dimmed = false }

let editorTitle (editor: Editor) =
    match editor with
    | NewRule -> "Neue Regel"
    | Editing _ -> "Regel bearbeiten"

let submitLabel (editor: Editor) =
    match editor with
    | NewRule -> "Regel anlegen"
    | Editing _ -> "Speichern"

/// Die Auswahl der Kategorie: der gewählte Name wie im Picker, fehlt er in den geladenen Kategorien, der
/// gespeicherte Name der Regel.
let categoryValue (categories: YnabCategory list) (panel: Panel) : string option =
    let known =
        panel.Draft.CategoryId
        |> Option.bind (fun id -> categories |> List.tryFind (fun c -> c.Id = id))
        |> Option.map (fun c -> c.Name)
    let saved =
        match panel.Editor with
        | Editing rule when Some rule.CategoryId = panel.Draft.CategoryId -> Some rule.CategoryName
        | _ -> None
    known |> Option.orElse saved

let private ruleKey (rule: Rule) = let (RuleId id) = rule.Id in string id

let private selectedId (model: Model) =
    match model.Panel with
    | Some { Editor = Editing rule } -> Some rule.Id
    | _ -> None

/// Die geladenen Kategorien; solange sie laden oder fehlen, keine.
let private loadedCategories (model: Model) : YnabCategory list =
    match model.Categories with
    | RemoteData.Success categories -> categories
    | _ -> []

/// Der Ladezustand der Kategorien für die Auswahl: nach einem Fehler der Grund mit „Erneut versuchen“, kein ewiges
/// „Kategorien werden geladen“.
let categoryLoadState (categories: RemoteData<YnabCategory list>) : CategoryPicker.PickerLoadState =
    match categories with
    | RemoteData.Success _ -> CategoryPicker.PickerReady
    | RemoteData.Failure reason -> CategoryPicker.PickerFailed (Some reason)
    | RemoteData.NotAsked
    | RemoteData.Loading -> CategoryPicker.PickerLoading

// ============================================
// Liste
// ============================================

/// Die Zeile „gelöscht“ am Platz der Regel (`Feedback.removedRowIn`): „Rückgängig“ bzw. „Erneut“ holt sie zurück.
let private removedRowView (removed: RemovedRule) (dispatch: Msg -> unit) =
    let restore : Feedback.Act = { Label = "Rückgängig"; OnClick = fun () -> dispatch RestoreRequested }
    let phase =
        match removed.Phase with
        | Removing -> Feedback.RemovedPhase.Removing
        | Removed -> Feedback.RemovedPhase.Removed restore
        | Restoring -> Feedback.RemovedPhase.Restoring
        | RestoreFailed reason -> Feedback.RemovedPhase.RestoreFailed (reason, { restore with Label = "Erneut" })
    Html.div [
        prop.key $"removed-{ruleKey removed.Rule}"
        prop.custom ("data-testid", "rule-deleted-row")
        prop.className $"border-t {Borders.subtle} p-2"
        prop.children [ Feedback.removedRowIn removed.Rule.Name phase ]
    ]

/// Ein Fehler an einer Regel, rot unter ihr (`ErrorDisplay.inline'`).
let private faultLine (text: string) =
    Html.div [
        prop.custom ("data-testid", "rule-fault")
        prop.className "px-4 pb-2"
        prop.children [ ErrorDisplay.inline' text ]
    ]

/// Die leuchtende Regel kommt ins Bild, falls sie außerhalb liegt. Am Handy schließt gerade das Sheet: gerollt wird, sobald
/// die Seite wieder frei ist.
let private scrollIntoViewIfFlashed (flashed: bool) : IReactProperty =
    prop.ref (fun (element: Browser.Types.Element) ->
        if flashed && not (isNull element) then
            Viewport.whenBodyScrolls (fun () -> element?scrollIntoView (createObj [ "block" ==> "nearest" ])))

/// Datum und Anzahl einer Zeile; ohne gelesene Treffer bleiben beide leer.
let figureTexts (figures: Figures option) : string * string =
    match figures with
    | None -> "", ""
    | Some { Count = count; Last = Some last } -> DateField.formatDayMonth last, Money.formatCount count
    | Some { Count = count; Last = None } -> "keiner", Money.formatCount count

/// Eine Regel in ihrer aufgeklappten Kategorie.
let private ruleRow (model: Model) (selected: RuleId option) (line: RuleLine) (dispatch: Msg -> unit) =
    let rule = line.Rule
    let isSelected = selected = Some rule.Id
    let flashed = model.Flashed = Some rule.Id
    let date, count = figureTexts line.Figures
    let notes = line.Notes |> List.map (fun note -> $"· {note}") |> String.concat " "
    let cellId (cell: string) = $"rule-{ruleKey rule}-{cell}"
    Html.div [
        prop.key (ruleKey rule)
        prop.children [
            Html.button [
                prop.type' "button"
                prop.custom ("data-testid", "rule-row")
                prop.ariaLabel $"Regel bearbeiten: {rule.Name}"
                // Der Name verdeckt die Zellen, für Vorleser stehen sie als Beschreibung da.
                prop.ariaDescribedBy [| cellId "detail"; cellId "date"; cellId "count" |]
                if isSelected then prop.custom ("aria-current", "true")
                scrollIntoViewIfFlashed flashed
                prop.className (
                    $"{DisclosureTable.row} {DisclosureTable.columns} border-t {Borders.subtle} "
                    + (if isSelected then ListRoles.selectedRow else "hover:bg-surface-hover")
                    + (if flashed then " " + Feedback.flash else "")
                )
                prop.onClick (fun _ -> dispatch (RuleChosen rule.Id))
                prop.children [
                    Html.span [
                        prop.className (DisclosureTable.title + " pl-3 " + (if line.IsMuted then Colors.textMuted else Colors.textPrimary))
                        prop.title rule.Name
                        prop.text rule.Name
                    ]
                    Html.span [
                        prop.id (cellId "detail")
                        prop.className (
                            DisclosureTable.detail + " pl-3 @min-[560px]:pl-0 " + (if line.IsMuted then Colors.textMuted else Colors.textSecondary)
                        )
                        prop.title (if notes = "" then rule.Pattern else $"{rule.Pattern} {notes}")
                        prop.children [
                            Html.span [ prop.className Fonts.mono; prop.text rule.Pattern ]
                            if notes <> "" then
                                Html.text " "
                                Html.span [ prop.className Colors.textMuted; prop.text notes ]
                        ]
                    ]
                    Html.span [ prop.id (cellId "date"); prop.className DisclosureTable.date; prop.text date ]
                    Html.span [ prop.id (cellId "count"); prop.className DisclosureTable.count; prop.text count ]
                    Html.span [ prop.className DisclosureTable.trailing ]
                ]
            ]
            match faultAt model.Fault rule.Id with
            | Some text -> faultLine text
            | None -> Html.none
        ]
    ]

/// Ein Treffer als Zeile für `Detail.ruleHits` und `Detail.bookingLine`.
let private hitRow (note: string option) (hit: RuleHit) : Detail.HitRow =
    { Date = DateField.formatDayMonth hit.Date
      Payee = hit.Payee
      Note = note
      Amount = hit.Amount.Amount
      Currency = hit.Amount.Currency }

/// „Letzte Buchungen über diese Regeln“ unter den Regeln einer Kategorie, mit dem Weg ins Kassenbuch.
let private recentBlock (category: CategoryBlock) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "rules-recent")
        prop.className $"border-t {Borders.subtle} pl-7 pr-4 pt-2.5 pb-2"
        prop.children [
            Html.p [ prop.className ListRoles.muted; prop.text "Letzte Buchungen über diese Regeln" ]
            for hit in category.Recent do
                Detail.bookingLine (string hit.EntryId) (hitRow None hit)
            Html.div [
                prop.className "-ml-1"
                prop.children [
                    let text = $"Alle in {category.Name} im Kassenbuch"
                    Button.rowTextButton Button.RowAccent "rules-recent-all" text false text (fun () ->
                        dispatch (CategoryEntriesRequested category.Id))
                ]
            ]
        ]
    ]

let private categoryBlock (model: Model) (selected: RuleId option) (category: CategoryBlock) (dispatch: Msg -> unit) =
    let (YnabCategoryId id) = category.Id
    let blockId = $"rules-category-{id}"
    let date, count = figureTexts category.Figures
    Html.div [
        prop.key (string id)
        prop.custom ("data-testid", "rules-category")
        prop.className $"border-t {Borders.subtle}"
        prop.children [
            Button.disclosureTableRow "rules-category-toggle" blockId category.IsOpen
                { Title = category.Name; Detail = category.Patterns; Date = date; Count = count }
                (fun () -> dispatch (CategoryToggled category.Id))
            Html.div [
                prop.id blockId
                prop.hidden (not category.IsOpen)
                prop.className Backgrounds.void'
                prop.children [
                    // Zu bleibt der Block leer: rund 100 Regeln stünden sonst unsichtbar im DOM.
                    if category.IsOpen then
                        for row in category.Rows do
                            match row with
                            | RemovedRow removed -> removedRowView removed dispatch
                            | RuleRow line -> ruleRow model selected line dispatch
                        if not category.Recent.IsEmpty then recentBlock category dispatch
                ]
            ]
        ]
    ]

/// Die Liste: Spaltenkopf ab 560 px, je Gruppe des Budgets ein Kopf und ihre Kategorien. In der Suche ohne Gruppenköpfe.
let private ruleTable (model: Model) (shown: Overview) (dispatch: Msg -> unit) =
    let selected = selectedId model
    Html.div [
        prop.custom ("data-testid", "rules-table")
        prop.className ($"overflow-hidden rounded-xl border {Borders.default'} {Backgrounds.dark} " + Feedback.flashInside)
        prop.children [
            Html.div [
                prop.custom ("data-testid", "rules-head")
                prop.className $"{DisclosureTable.head} {DisclosureTable.columns}"
                prop.children [
                    Html.span [ prop.text "Kategorie" ]
                    Html.span [ prop.text "Muster" ]
                    Html.span [ prop.className "text-right"; prop.text "Zuletzt" ]
                    Html.span [ prop.className "text-right"; prop.text "Treffer" ]
                    Html.span []
                ]
            ]
            for index, group in List.indexed shown.Groups do
                if not (isSearching model) then
                    Html.div [
                        prop.key $"group-{group.Name}"
                        prop.custom ("data-testid", "rules-group")
                        prop.className (
                            "px-4 pt-3.5 pb-1.5 " + (if index > 0 then $"border-t {Borders.subtle} " else "") + ListRoles.groupHeader
                        )
                        prop.text group.Name
                    ]
                for category in group.Categories do
                    categoryBlock model selected category dispatch
        ]
    ]

let private newRuleButton (dispatch: Msg -> unit) =
    Button.view {
        Button.defaultProps with
            Text = "Neue Regel"
            Variant = Button.Outline
            FullWidth = true
            Icon = Some (Icons.plus SM Icons.Default)
            TestId = Some "rule-new-block"
            OnClick = fun () -> dispatch NewRuleRequested
    }

/// Der Platzhalter beim Laden: Tabelle, wo die Liste breit genug ist, sonst die Karte.
let private skeleton () =
    Html.div [
        prop.role "status"
        prop.ariaLabel "Regeln werden geladen…"
        prop.children [
            Html.div [ prop.className "hidden md:block lg:hidden xl:block"; prop.children [ Loading.tableSkeleton 5 5 ] ]
            Html.div [ prop.className "md:hidden lg:block xl:hidden"; prop.children [ Loading.cardListSkeleton 5 2 ] ]
        ]
    ]

// ============================================
// Formular (Panel und Sheet)
// ============================================

let private labelClass = $"mb-1 block {FontSizes.xs} {Colors.textSecondary}"

/// Ein Textfeld mit seiner Bezeichnung: das `label` umschließt das Feld und ist so mit ihm verbunden.
let private labelled (text: string) (field: ReactElement) =
    Html.label [
        prop.className "block"
        prop.children [ Html.span [ prop.className labelClass; prop.text text ]; field ]
    ]

/// Die Bezeichnung über einer Leiste: die Leiste (`role group`) trägt denselben Namen als `aria-label`, ein `label`
/// hätte kein Feld.
let private groupCaption (text: string) =
    Html.span [ prop.ariaHidden true; prop.className labelClass; prop.text text ]

let private segmentsFor (testId: string) (ariaLabel: string) (options: ('a * string) list) (current: 'a) (onChoose: 'a -> unit) (disabled: bool) =
    Segmented.view
        testId
        ariaLabel
        [ for value, text in options ->
              { Segmented.segment text (value = current) (fun () -> onChoose value) with
                  KeepsFocus = true
                  Disabled = disabled } ]

/// Eine Zeile unter einem Feld (`mt-1.5` wie der Fehler zum Muster). `dimmed`: eine Prüfung läuft, das letzte Urteil
/// steht gedämpft (`opacity-60` wie eine laufende Aktion in `Feedback`).
let private lineView (testId: string) (dimmed: bool) (line: TestLine) =
    let className, text =
        match line with
        | HintLine t -> ListRoles.muted, t
        | MatchLine t -> $"text-xs {Colors.success}", t
        // „Passt nicht“ ist ein Urteil, kein Fehler: neutral (Entscheidung Roman 2026-11-13).
        | NoMatchLine t
        | InactiveMatchLine t -> ListRoles.secondary, t
        | FaultLine t -> $"text-xs {Colors.error}", t
    Html.p [
        prop.custom ("data-testid", testId)
        prop.custom ("aria-live", "polite")
        if dimmed then prop.custom ("aria-busy", true)
        prop.className ([ "mt-1.5"; "px-0.5"; className; (if dimmed then "opacity-60" else "") ] |> List.filter (fun c -> c <> "") |> String.concat " ")
        prop.text text
    ]

let private testLineView (test: PatternTest) = lineView "rule-test-result" false (testLine test)

/// Die Auswahl der Kategorie, im Popover am PC und im Sheet am Handy dieselbe.
let private pickerPropsFor (model: Model) (panel: Panel) (dispatch: Msg -> unit) : CategoryPicker.CategoryPickerProps =
    { Categories = loadedCategories model
      Current = panel.Draft.CategoryId
      Suggested = []
      Recent = []
      Accounts = []
      CurrentAccount = None
      AccountsLoad = CategoryPicker.PickerReady
      OfferWithout = false
      ToBeBudgeted = None
      StandLabel = None
      LoadState = categoryLoadState model.Categories
      OnRetry = fun () -> dispatch LoadCategories
      OnSelect = CategoryPicker.categoryChoice (CategoryChosen >> dispatch)
      OnClose = fun () -> dispatch CategoryPickerClosed }

/// Der Betrag neben dem Muster: ohne Vorzeichen, darunter der Fehler oder „Genau dieser Betrag“, aus einer Buchung das
/// Angebot „Nur bei <Betrag>“, solange das Feld leer ist.
let private amountField (panel: Panel) (saving: bool) (dispatch: Msg -> unit) =
    let draft = panel.Draft
    let error =
        match panel.Save with
        | SaveFailed (AmountRejected reason) -> Some reason
        | _ -> None
    Html.div [
        prop.custom ("data-testid", "rule-amount")
        prop.children [
            labelled "Betrag in €" (
                Input.text {
                    Input.textInputDefaults with
                        Value = draft.AmountText
                        OnChange = AmountEntered >> dispatch
                        Placeholder = "jeder"
                        AriaLabel = Some "Betrag in €"
                        InputMode = Some "decimal"
                        AutoComplete = Some "off"
                        ClassName = Some (Input.amountFieldClass false error.IsSome)
                        Disabled = saving
                        AriaInvalid = error.IsSome
                        DescribedBy = (if error.IsSome then Some "rule-amount-error" else None)
                }
            )
            match error with
            | Some reason ->
                Html.p [
                    prop.id "rule-amount-error"
                    prop.custom ("data-testid", "rule-amount-error")
                    prop.role "alert"
                    prop.className $"mt-1.5 px-0.5 text-xs {Colors.error}"
                    prop.text reason
                ]
            | None ->
                Html.p [
                    prop.custom ("data-testid", "rule-amount-hint")
                    prop.className ($"mt-1.5 px-0.5 {ListRoles.muted}" + (if draft.AmountText.Trim() = "" then " hidden" else ""))
                    prop.text "Genau dieser Betrag"
                ]
            match entryAmountOffer panel with
            | Some amount ->
                let text = $"Nur bei {amountText amount}"
                Html.div [
                    prop.className "-ml-0.5 lg:mt-1.5"
                    // Der Tipp nimmt dem Feld daneben den Fokus nicht, die Tastatur bleibt offen (ADR 0005 Punkt 2).
                    prop.onMouseDown (fun e -> e.preventDefault ())
                    prop.children [
                        Button.rowTextButton Button.RowAccent "rule-amount-take" text saving text (fun () -> dispatch EntryAmountTaken)
                    ]
                ]
            | None -> ()
        ]
    ]

/// Der Abschnitt „Vorrang“; ohne Gegenregel fehlt er.
let private precedenceSection (model: Model) (panel: Panel) (saving: bool) (dispatch: Msg -> unit) =
    match precedenceLines model panel with
    | [] -> Html.none
    | lines ->
        Detail.precedenceRow
            [ for line in lines ->
                  let outcome, fixedReason = precedenceTexts line
                  { Outcome = outcome
                    Key = (let (RuleId id) = line.Other.Id in string id)
                    Name = line.Other.Name
                    Category = line.Other.CategoryName
                    Action =
                        (match fixedReason with
                         | Some reason -> Detail.Fixed reason
                         | None -> Detail.Reversible ((fun () -> dispatch (PrecedenceReversed line.Other.Id)), saving)) } ]

/// Die offenen Fragen zum Vorrang am Ende des Formulars, untereinander. Die erste unbeantwortete rollt ins Bild, der Knopf
/// darunter ist bis zur letzten Antwort gesperrt. Am PC (`shell`) bekommt ihre erste Antwort den Fokus, ohne gewählt zu sein:
/// der gesperrte Knopf verliert ihn, und die nächste Pfeiltaste öffnete sonst eine andere Regel.
[<ReactComponent>]
let private ConflictQuestions (questions: ConflictQuestion list) (ownCategory: string) (ownRule: string) (shell: Shell) (locked: bool) (dispatch: Msg -> unit) =
    let idOf (question: ConflictQuestion) = let (RuleId id) = question.Collision.RuleId in string id
    let asked = questions |> List.map idOf |> String.concat ","
    let firstOpen = questions |> List.tryFind (fun question -> question.Answer.IsNone) |> Option.map idOf |> Option.defaultValue ""
    let openQuestion = "[data-testid='rule-conflict'][data-open='true']"
    React.useEffect ((fun () -> if not locked && firstOpen <> "" then Viewport.revealNearest openQuestion), [| box firstOpen; box locked |])
    React.useEffect ((fun () -> if not locked && shell = InPanel then Viewport.focusField $"{openQuestion} [role='radio']"), [| box asked; box locked |])
    Html.div [
        prop.className "flex flex-col gap-3"
        prop.children [
            for question in questions do
                let other = question.Collision
                let title, text = conflictTexts other
                Form.conflictQuestion
                    { Key = idOf question
                      Title = title
                      Text = text
                      Options =
                        [ for title, detail, outcome in conflictAnswers ownCategory ownRule other ->
                              { Title = title
                                Detail = detail
                                IsChosen = (question.Answer = Some outcome)
                                OnChoose = fun () -> dispatch (ConflictAnswered (other.RuleId, outcome)) } ]
                      Note = "Gilt nur für diese zwei Regeln und neue Importe."
                      Locked = locked }
        ]
    ]

/// Der Satz oben und die letzten Treffer einer bestehenden Regel, sobald die Treffer gelesen sind.
let ruleHitsOf (model: Model) (panel: Panel) : (string * RuleHit list) option =
    match panel.Editor, model.Hits with
    | Editing rule, RemoteData.Success hits ->
        let summary = hits.Rules |> List.tryFind (fun summary -> summary.RuleId = rule.Id)
        Some (hitSummaryText summary, summary |> Option.map (fun s -> s.Latest) |> Option.defaultValue [])
    | _ -> None

let private formFields (model: Model) (panel: Panel) (shell: Shell) (dispatch: Msg -> unit) =
    let draft = panel.Draft
    let saving = SaveState.isSaving panel.Save
    let patternError =
        match panel.Save with
        | SaveFailed (PatternRejected reason) -> Some reason
        | _ -> None
    let pickerProps = pickerPropsFor model panel dispatch
    let hits = ruleHitsOf model panel
    Html.div [
        prop.custom ("data-testid", "rule-form")
        prop.className "flex flex-col gap-3"
        prop.children [
            match hits with
            | Some (summary, _) ->
                Html.p [
                    prop.custom ("data-testid", "rule-summary")
                    prop.className $"{FontSizes.sm} {Colors.textSecondary}"
                    prop.text summary
                ]
            // `Html.none` hält den Platz: kämen die Treffer sonst dazu, baute React die Felder neu und sie verlören den Fokus.
            | None -> Html.none
            labelled "Name" (
                Input.text {
                    Input.textInputDefaults with
                        Value = draft.Name
                        OnChange = NameEntered >> dispatch
                        Placeholder = "z. B. Rewe"
                        AriaLabel = Some "Name"
                        Disabled = saving
                }
            )
            Html.div [
                prop.children [
                    groupCaption "Wenn"
                    segmentsFor "rule-pattern-type" "Wenn"
                        [ Contains, "Enthält"; Exact, "Exakt"; PatternType.Regex, "Regex" ]
                        draft.PatternType (PatternTypeChosen >> dispatch) saving
                ]
            ]
            Html.div [
                prop.children [
                    groupCaption "Suchen in"
                    segmentsFor "rule-target-field" "Suchen in"
                        [ Combined, "Payee & Memo"; Payee, "Payee"; Memo, "Memo" ]
                        draft.TargetField (TargetFieldChosen >> dispatch) saving
                ]
            ]
            Html.div [
                prop.custom ("data-testid", "rule-condition")
                prop.className "flex flex-col gap-3 lg:grid lg:grid-cols-[minmax(0,1fr)_8rem] lg:items-start"
                prop.children [
                    Html.div [
                        prop.children [
                            labelled "Muster" (
                                Input.text {
                                    Input.textInputDefaults with
                                        Value = draft.Pattern
                                        OnChange = PatternEntered >> dispatch
                                        Placeholder = "rewe"
                                        AriaLabel = Some "Muster"
                                        ClassName = Some "input-mono"
                                        Disabled = saving
                                        State = (match patternError with Some reason -> Input.Error reason | None -> Input.Normal)
                                        AriaInvalid = patternError.IsSome
                                        DescribedBy = (if patternError.IsSome then Some "rule-pattern-error" else None)
                                }
                            )
                            // Unter dem Muster der Fehler beim Speichern oder, aus einer Buchung, ob die Regel auf sie greift
                            // (categorization-enp54). Der Fehler hat Vorrang: er nennt, was am Muster zu ändern ist.
                            match patternError, entryCheckLine draft.Enabled panel.EntryCheck with
                            | Some reason, _ ->
                                Html.p [
                                    prop.id "rule-pattern-error"
                                    prop.custom ("data-testid", "rule-pattern-error")
                                    prop.className $"mt-1.5 px-0.5 text-xs {Colors.error}"
                                    prop.text reason
                                ]
                            | None, Some entry -> lineView "rule-entry-check" entry.Dimmed entry.Line
                            | None, None -> ()
                        ]
                    ]
                    amountField panel saving dispatch
                ]
            ]
            Html.div [
                prop.className "relative"
                prop.children [
                    Html.span [
                        // Ohne das wertet das Popover den Mausdruck als Klick außerhalb, und der Klick öffnete es
                        // gleich wieder (Bug budgeting-nfrds).
                        prop.onMouseDown (fun e -> e.stopPropagation ())
                        prop.className "block"
                        prop.children [
                            Input.pickerFieldWith
                                saving
                                "rule-category"
                                "Dann Kategorie"
                                (categoryValue (loadedCategories model) panel)
                                "wählen"
                                None
                                panel.PickerOpen
                                (fun () -> dispatch (if panel.PickerOpen then CategoryPickerClosed else CategoryPickerOpened))
                        ]
                    ]
                    // Am Handy ersetzt die Auswahl den Inhalt des Sheets (`sheet`), hier steht nur das Popover am PC.
                    match shell with
                    | InPanel -> CategoryPicker.popoverInPanelRevealed panel.PickerOpen pickerProps
                    | InSheet -> ()
                ]
            ]
            precedenceSection model panel saving dispatch
            // Ein Schalter mit kurzer Bezeichnung ohne Erklärsatz ist `toggle` (§5 Input).
            Html.div [
                prop.custom ("data-testid", "rule-enabled")
                prop.children [ Input.toggle draft.Enabled (EnabledSwitched >> dispatch) (Some "Regel aktiv") ]
            ]
            match hits with
            | Some (_, (_ :: _ as latest)) -> Detail.ruleHits [ for hit in latest -> hitRow (changedText hit) hit ]
            | _ -> Html.none
            Html.div [
                prop.children [
                    labelled "Muster testen" (
                        Input.text {
                            Input.textInputDefaults with
                                Value = draft.TestInput
                                OnChange = TestInputEntered >> dispatch
                                Placeholder = "Beispiel: REWE Markt 4711"
                                AriaLabel = Some "Muster testen"
                        }
                    )
                    testLineView panel.Test
                ]
            ]
            match panel.Save with
            | SaveFailed (SaveRejected message) ->
                Html.p [
                    prop.custom ("data-testid", "rule-form-error")
                    prop.role "alert"
                    prop.className $"text-sm {Colors.error}"
                    prop.text (ErrorDisplay.sentenceStart message)
                ]
            | _ -> Html.none
            match shownConflicts model panel with
            | [] -> Html.none
            | questions ->
                let ownCategory = categoryValue (loadedCategories model) panel |> Option.defaultValue ""
                let which = match panel.Editor with NewRule -> "die neue Regel" | Editing _ -> "diese Regel"
                ConflictQuestions questions ownCategory $"„{savedName draft}“, {which}" shell saving dispatch
            match panel.Editor with
            | Editing _ ->
                Button.view {
                    Button.defaultProps with
                        Text = "Regel löschen"
                        Variant = Button.Danger
                        Size = Button.Small
                        FullWidth = true
                        IsDisabled = saving
                        OnClick = fun () -> dispatch DeleteRequested
                }
            | NewRule -> ()
        ]
    ]

let private formButtons (panel: Panel) (shell: Shell) (dispatch: Msg -> unit) =
    let submit () =
        match panel.Editor with
        | NewRule -> dispatch (CreateRequested shell)
        | Editing _ -> dispatch (ChangeRequested shell)
    Html.div [
        prop.className "grid w-full grid-cols-2 items-start gap-3"
        prop.children [
            Button.view {
                Button.defaultProps with
                    Text = "Abbrechen"
                    Variant = Button.Outline
                    FullWidth = true
                    IsDisabled = SaveState.isSaving panel.Save
                    OnClick = fun () -> dispatch PanelClosed
            }
            Form.submitButtonBlock
                "rule-submit" (submitLabel panel.Editor) submit (SaveState.isSaving panel.Save) (hasOpenConflict panel) (requiredFieldPairs panel.Draft)
        ]
    ]

let private panelHead (title: string) (dispatch: Msg -> unit) =
    Html.div [
        prop.className $"flex items-center justify-between gap-3 px-4 py-3 border-b {Borders.subtle}"
        prop.children [
            Html.h2 [ prop.className $"{FontSizes.lg} font-semibold {Colors.textPrimary}"; prop.text title ]
            Button.view {
                Button.defaultProps with
                    Icon = Some (Icons.x SM Icons.Default)
                    Variant = Button.Ghost
                    Size = Button.Small
                    AriaLabel = Some "Schließen"
                    Title = Some "Schließen"
                    OnClick = fun () -> dispatch PanelClosed
            }
        ]
    ]

/// PC: das Panel rechts, so breit wie das Panel der Buchungen. Ohne Auswahl der Hinweis.
let private sidePanel (model: Model) (dispatch: Msg -> unit) =
    match model.Panel with
    | Some panel ->
        Detail.panel (editorTitle panel.Editor) [
            panelHead (editorTitle panel.Editor) dispatch
            Detail.scrollBody [
                Html.div [ prop.className "px-4 py-3"; prop.children [ formFields model panel InPanel dispatch ] ]
                Html.div [
                    prop.className $"border-t {Borders.default'} px-4 py-3"
                    prop.children [ formButtons panel InPanel dispatch ]
                ]
            ]
        ]
    | None ->
        Detail.panel "Regel" [
            Html.p [
                prop.custom ("data-testid", "rule-panel-empty")
                prop.className $"m-auto px-6 text-center text-sm {Colors.textMuted}"
                prop.text emptyPanelText
            ]
        ]

/// Handy: das Sheet. Ist die Auswahl der Kategorie offen, ersetzt sie den Inhalt (§7.15) und führt nach der Wahl
/// zurück. Immer gerendert (`viewHeld`): es fährt ein und aus und hält beim Ausfahren den letzten Inhalt, statt leer
/// herauszufahren.
let private sheet (model: Model) (dispatch: Msg -> unit) =
    match model.Panel with
    | Some panel when panel.PickerOpen ->
        BottomSheet.viewHeld
            { IsOpen = true
              OnClose = fun () -> dispatch CategoryPickerClosed
              Title = CategoryPicker.sheetTitle []
              Subtitle = None
              Footer = None }
            [ CategoryPicker.sheetContent (pickerPropsFor model panel dispatch) ]
    | Some panel ->
        BottomSheet.viewHeld
            { IsOpen = true
              OnClose = fun () -> dispatch PanelClosed
              Title = editorTitle panel.Editor
              Subtitle = None
              Footer = Some [ formButtons panel InSheet dispatch ] }
            [ Html.div [ prop.className "py-2"; prop.children [ formFields model panel InSheet dispatch ] ] ]
    | None -> BottomSheet.viewHeld { IsOpen = false; OnClose = ignore; Title = ""; Subtitle = None; Footer = None } []

// ============================================
// Regel aus einer Buchung (ledger-hg5m5)
// ============================================

/// Der Hinweis unter dem Formular aus einer Buchung: Regeln wirken nur auf neue Importe (README categorization).
let entryFormHint = "Gilt für neue Importe."

/// Der Titel des Formulars aus einer Buchung.
let entryFormTitle = "Regel anlegen"

let private entryHint () =
    Html.p [
        prop.custom ("data-testid", "rule-form-hint")
        prop.className $"{FontSizes.xs} {Colors.textMuted}"
        prop.text entryFormHint
    ]

/// Das Formular aus einer Buchung, falls es offen ist. `inSheet`: am Handy im Sheet, sonst im Panel oder Dialog am PC.
let entryForm (model: Model) (dispatch: Msg -> unit) (inSheet: bool) : EntryForm option =
    match model.Panel with
    | Some ({ Origin = FromEntry _ } as panel) ->
        if inSheet && panel.PickerOpen then
            Some
                { Title = CategoryPicker.sheetTitle []
                  Head = BackAndTitle
                  OnBack = fun () -> dispatch CategoryPickerClosed
                  Body = [ CategoryPicker.sheetContent (pickerPropsFor model panel dispatch) ]
                  Footer = None }
        elif inSheet then
            Some
                { Title = entryFormTitle
                  Head = BackAndTitle
                  OnBack = fun () -> dispatch PanelClosed
                  Body =
                    [ Html.div [
                          prop.className "flex flex-col gap-3 py-2"
                          prop.children [ formFields model panel InSheet dispatch; entryHint () ]
                      ] ]
                  Footer = Some [ formButtons panel InSheet dispatch ] }
        else
            Some
                { Title = entryFormTitle
                  Head = BackAndTitle
                  OnBack = fun () -> dispatch PanelClosed
                  Body =
                    [ Html.div [ prop.className "px-4 py-3"; prop.children [ formFields model panel InPanel dispatch ] ]
                      Html.div [
                          prop.className $"flex flex-col gap-3 border-t {Borders.default'} px-4 py-3"
                          prop.children [ formButtons panel InPanel dispatch; entryHint () ]
                      ] ]
                  Footer = None }
    | _ -> None

// ============================================
// Tastatur am PC (§7.8)
// ============================================

let private searchSelector = "[data-testid='rules-search']"

/// Die Tasten der Seite ab 1024 px (`PageKeys.OnDocument`). Ein Zeichen ohne Feldfokus setzt nur den Fokus in die Suche, der
/// Browser schreibt es dorthin.
let private pageKeys (model: Model) (dispatch: Msg -> unit) =
    PageKeys.OnDocument (fun e ->
        let command = e.altKey || e.ctrlKey || e.metaKey
        match ruleKeyAction model (PageKeys.focusOf (Some searchSelector) e.target) command e.shiftKey e.defaultPrevented e.key with
        | None -> ()
        | Some TypeInSearch -> Viewport.focusField $"{searchSelector} input"
        | Some action ->
            e.preventDefault ()
            match action with
            | ShowRule id -> dispatch (RuleChosen id)
            | CloseRulePanel -> dispatch PanelClosed
            | CloseRulePicker -> dispatch CategoryPickerClosed
            | TypeInSearch -> ())

/// Die Tastenleiste unter der Liste (Prototyp `.keys`): „↑ ↓ Regel · Esc schließen“.
let private keyBar () =
    Html.div [
        prop.custom ("data-testid", "rules-keys")
        prop.className $"sticky bottom-0 mt-auto flex flex-wrap gap-4 border-t {Borders.subtle} {Backgrounds.void'} px-1 py-2.5 md:mr-6 {FontSizes.xs} {Colors.textMuted}"
        prop.children [
            Html.span [
                prop.className "inline-flex items-center gap-1.5"
                prop.children [ ReviewCard.kbd "↑"; ReviewCard.kbd "↓"; Html.span [ prop.text "Regel" ] ]
            ]
            Html.span [
                prop.className "inline-flex items-center gap-1.5"
                prop.children [ ReviewCard.kbd "Esc"; Html.span [ prop.text "schließen" ] ]
            ]
        ]
    ]

// ============================================
// Die Seite
// ============================================

/// Untertitel im Kopf, etwa „5 Regeln, 4 aktiv“.
let private subtitle (model: Model) : string option =
    match model.Rules with
    | RemoteData.Success rules when not rules.IsEmpty -> Some (summaryText rules)
    | _ -> None

/// Die Hauptaktion im Kopf am PC: „+ Neue Regel“. Am Handy steht sie unter der Liste.
let private headerActions (dispatch: Msg -> unit) : ReactElement list =
    [ Button.view {
          Button.defaultProps with
              Text = "Neue Regel"
              Variant = Button.Primary
              Icon = Some (Icons.plus SM Icons.IconColor.Primary)
              ClassName = Some "hidden md:inline-flex"
              OnClick = fun () -> dispatch NewRuleRequested
      } ]

/// „Regeln nicht neu geladen“: ein Zustand der Seite, kein Fehler einer Aktion (R3, Muster ledger-pfhdq). Er bleibt,
/// bis ein Laden klappt.
let staleLoadBadge = "Regeln nicht neu geladen"

let staleLoadReason (reason: string) = $"Die Liste kann veraltet sein: {reason}"

/// Nur die Treffer fehlen: die Liste steht ohne Zahlen da, der Grund darüber.
let hitsMissingBadge = "Treffer nicht gelesen"

let private yellowNotice (testId: string) (badge: string) (reason: string) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className $"overflow-hidden rounded-xl border {Borders.subtle}"
        prop.children [
            Detail.notice
                { Tone = Detail.NoticeYellow
                  Badge = badge
                  Reason = reason
                  Action = Some { Label = "Neu laden"; Busy = false; Disabled = false; OnClick = fun () -> dispatch LoadRules } }
        ]
    ]

/// Die Suche, der Satz darunter und die Liste, oder was ohne Treffer der Suche steht. `rules` fehlt, solange die Liste lädt:
/// Suche und Satz stehen dann schon da, damit sie nicht nach unten rutscht.
let private listWithSearch (model: Model) (rules: Rule list option) (dispatch: Msg -> unit) =
    let shown = rules |> Option.map (overview model)
    React.Fragment [
        Input.searchFieldClearable false "rules-search" "Regeln durchsuchen" "Händler oder Kategorie" model.Search
            (SearchEntered >> dispatch) (fun () -> dispatch (SearchEntered ""))
        match model.Hits with
        | RemoteData.Failure reason -> yellowNotice "rules-hits-notice" hitsMissingBadge (ErrorDisplay.sentenceStart reason) dispatch
        | _ -> Html.none
        match shown |> Option.map (hintText model) |> Option.defaultValue (Some hitsLoadingText) with
        | Some text ->
            Html.p [
                prop.custom ("data-testid", "rules-hint")
                prop.custom ("aria-live", "polite")
                prop.className $"{FontSizes.sm} {Colors.textSecondary}"
                prop.text text
            ]
        | None -> Html.none
        match shown with
        | None -> skeleton ()
        | Some shown when shown.Groups.IsEmpty ->
            Card.emptyState
                (Icons.search XL Icons.Default)
                "Kein Treffer"
                "Keine Regel passt zur Suche."
                (Some (
                    Button.view {
                        Button.defaultProps with
                            Text = "Suche leeren"
                            Variant = Button.Secondary
                            OnClick = fun () -> dispatch (SearchEntered "")
                    }
                ))
        | Some shown -> ruleTable model shown dispatch
        if shown.IsSome then Primitives.Responsive.mobileOnly [ newRuleButton dispatch ]
    ]

/// Hinweis, Liste, Panel bzw. Sheet, Tastatur.
let private content (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let model = forPage model
    let isPanel = Viewport.isInspectorPanelViewport ()
    Html.div [
        prop.custom ("data-testid", "rules-page")
        prop.className "relative"
        prop.children [
            if isPanel then sidePanel model dispatch else sheet model dispatch
            if isPanel then pageKeys model dispatch
            Html.div [
                // Mit Panel: die Spalte reicht bis an den Fensterrand, die Tastenleiste steht unten (Prototyp `.keys`).
                prop.className (if isPanel then $"{Tokens.PanelWidths.columnInsetPlain} md:min-h-[calc(100vh-7rem)] flex flex-col" else "")
                prop.children [
                    Html.div [
                        // Container: ein- oder zweizeilig hängt an der Breite neben dem Panel (design-system-gcpws).
                        prop.className "@container flex flex-col gap-3 md:pr-6 lg:pb-6"
                        prop.children [
                            match model.StaleLoad with
                            | Some reason -> yellowNotice "rules-stale-notice" staleLoadBadge (staleLoadReason reason) dispatch
                            | None -> Html.none
                            match model.Rules, model.Fault with
                            | RemoteData.Success _, Some _ ->
                                match faultAboveList model with
                                | Some text ->
                                    Html.div [ prop.custom ("data-testid", "rules-fault"); prop.children [ ErrorDisplay.inline' text ] ]
                                | None -> Html.none
                            | _ -> Html.none
                            match model.Rules with
                            | RemoteData.NotAsked
                            | RemoteData.Loading -> listWithSearch model None dispatch
                            | RemoteData.Failure error ->
                                ErrorDisplay.cardWithTitle "Regeln konnten nicht geladen werden" error (Some (fun () -> dispatch LoadRules))
                            // Wird die Liste durch das Löschen leer, steht die Zeile „gelöscht“ statt „Keine Regeln“.
                            | RemoteData.Success rules when rules.IsEmpty && model.Removed.IsNone ->
                                Card.emptyState
                                    (Icons.rules XL Icons.Default)
                                    "Keine Regeln"
                                    "Eine Regel kategorisiert neue Umsätze beim Abrufen."
                                    (Some (
                                        Button.view {
                                            Button.defaultProps with
                                                Text = "Neue Regel"
                                                Variant = Button.Secondary
                                                Icon = Some (Icons.plus SM Icons.Default)
                                                OnClick = fun () -> dispatch NewRuleRequested
                                        }
                                    ))
                            // Ohne Kategorienliste stünden alle Regeln unter „Ohne Gruppe“ und sprängen danach um.
                            | RemoteData.Success _ when not (categoriesSettled model) -> listWithSearch model None dispatch
                            | RemoteData.Success rules -> listWithSearch model (Some rules) dispatch
                        ]
                    ]
                    if isPanel then keyBar ()
                ]
            ]
        ]
    ]

/// Die ganze Seite. `back` ist „Zurück“ zum Kassenbuch, das Ziel rechnet der Root (`backTarget`). Ab 1024 px steht
/// rechts das Panel: der Kopf endet wie die Liste links davon.
let view (back: ReactElement) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    Primitives.Container.full [
        Html.div [
            prop.className Tokens.PanelWidths.headInset
            prop.children [ PageHeader.top (Some back) "Regeln" (subtitle model) (headerActions dispatch) ]
        ]
        content model dispatch
    ]
