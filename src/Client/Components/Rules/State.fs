module Components.Rules.State

open System
open Elmish
open Client
open Components.Rules.Types
open Components.Rules.ByCategory
open Types
open Shared.Domain

module ListKeys = Client.DesignSystem.ListKeys

let init () : Model * Cmd<Msg> =
    { Rules = NotAsked
      Precedences = []
      Hits = NotAsked
      HitsRequest = 0
      OpenCategories = Set.empty
      Search = ""
      ClosedInSearch = Set.empty
      LoadVersion = 0
      Categories = NotAsked
      CategoriesGeneration = 0
      CategoriesAwaitSettings = false
      Panel = None
      SaveRequests = 0
      Removed = None
      Fault = None
      StaleLoad = None
      Flashed = None },
    Cmd.none

// ============================================
// Reine Hilfen
// ============================================

let private blank (text: string) = String.IsNullOrWhiteSpace text

/// Die Anfrage an `testRule` für die Eingaben im Formular. Ohne Text oder ohne Muster gibt es nichts zu prüfen.
let testRequestOf (draft: RuleDraft) : TestRequest option =
    if blank draft.TestInput || blank draft.Pattern then
        None
    else
        Some { Pattern = draft.Pattern; PatternType = draft.PatternType; TargetField = draft.TargetField; Input = draft.TestInput }

/// Der Betrag aus dem Feld: leer heißt jeder, sonst der Grund, warum er nicht gilt. Ein Komma am Ende zählt nicht, beim
/// Tippen von „8,99“ verschwände sonst zwischendurch das Urteil „Greift auf diese Buchung“.
let ruleAmountOf (draft: RuleDraft) : Result<Money option, string> =
    let text = draft.AmountText.Trim()
    if text = "" then
        Ok None
    else
        match parseAmountInput (text.TrimEnd(',', '.')) with
        | None -> Error amountUnreadableText
        | Some amount ->
            match ruleAmountProblem amount with
            | Some problem -> Error problem
            | None -> Ok (Some { Amount = amount; Currency = "EUR" })

/// Die Anfrage an `testRuleOnEntry` für das Formular aus einer Buchung (categorization-enp54). Auf der Seite „Regeln“, ohne Payee und
/// Memo der Buchung, ohne Muster oder mit einem ungültigen Betrag gibt es nichts zu prüfen.
let entryRequestOf (entry: RuleSubject option) (draft: RuleDraft) : RulePatternCheck option =
    match entry, ruleAmountOf draft with
    | Some subject, Ok amount when not (blank draft.Pattern) ->
        Some
            { Pattern = draft.Pattern
              PatternType = draft.PatternType
              TargetField = draft.TargetField
              RuleAmount = amount
              Entry = subject }
    | _ -> None

/// Die Pflichtfelder als (Label, Wert) für `Form.submitButton`: der Knopf ist gesperrt und nennt, was fehlt.
let requiredFieldPairs (draft: RuleDraft) : (string * string) list =
    [ ("Muster", draft.Pattern)
      ("Kategorie", draft.CategoryId |> Option.map (fun _ -> "gewählt") |> Option.defaultValue "") ]

/// Ein leerer Name wird beim Speichern zum Muster.
let savedName (draft: RuleDraft) : string =
    if blank draft.Name then draft.Pattern.Trim() else draft.Name.Trim()

/// Die neue Regel aus dem Formular, mit dem gelesenen Betrag und den Antworten zum Vorrang.
let buildNewRule (draft: RuleDraft) (categoryId: YnabCategoryId) (amount: Money option) (answers: PrecedenceAnswer list) : NewRule = {
    Name = savedName draft
    Pattern = draft.Pattern
    PatternType = draft.PatternType
    TargetField = draft.TargetField
    CategoryId = categoryId
    PayeeOverride = None
    Amount = amount
    Enabled = draft.Enabled
    Precedence = answers
}

/// Die Änderung aus dem Formular. Alle Felder gehen mit ihrem Wert hinaus, auch der Betrag: nach einer verlorenen Antwort
/// weiß das Formular nicht, was gespeichert ist. Der Payee-Override hat kein Feld in der Oberfläche: wer einen trägt, behält ihn
/// (`Keep`).
let buildRuleChange (rule: Rule) (draft: RuleDraft) (categoryId: YnabCategoryId) (amount: Money option) (answers: PrecedenceAnswer list) : RuleChange = {
    Id = rule.Id
    Name = Some (savedName draft)
    Pattern = Some draft.Pattern
    PatternType = Some draft.PatternType
    TargetField = Some draft.TargetField
    CategoryId = Some categoryId
    PayeeOverride = PayeeOverrideChange.Keep
    Amount = (match amount with Some amount -> RuleAmountChange.Set amount | None -> RuleAmountChange.Remove)
    Enabled = Some draft.Enabled
    Precedence = answers
}

let private panelFor (editor: Editor) : Panel =
    let draft =
        match editor with
        | NewRule -> RuleDraft.empty
        | Editing rule -> RuleDraft.fromRule rule
    { Editor = editor
      Draft = draft
      Save = NotSaving
      Test = NothingToTest
      Entry = None
      EntryCheck = NoEntryCheck
      PickerOpen = false
      Conflicts = []
      Reversed = []
      Origin = FromRulesPage }

/// Das Formular „Regel anlegen“ aus einer Buchung (ledger-hg5m5), vorbelegt aus Payee und Kategorie. Payee, Memo und
/// Betrag der Buchung bleiben für die Zeile „Greift auf diese Buchung“ (categorization-enp54); der Payee getrimmt wie im
/// Entwurf, ohne Payee und Memo gibt es die Zeile nicht.
let private entryPanel (entryId: Guid) (entry: RuleSubject) (categoryId: YnabCategoryId option) : Panel =
    let payee = if isNull entry.Payee then "" else entry.Payee.Trim()
    let memo = if isNull entry.Memo then "" else entry.Memo
    { Editor = NewRule
      Draft = RuleDraft.fromEntry payee categoryId
      Save = NotSaving
      Test = NothingToTest
      Entry = if blank payee && blank memo then None else Some { entry with Payee = payee; Memo = memo }
      EntryCheck = NoEntryCheck
      PickerOpen = false
      Conflicts = []
      Reversed = []
      Origin = FromEntry entryId }

/// Steht das Formular aus einer Buchung offen? Dann die Id der Buchung.
let entryFormFor (model: Model) : Guid option =
    match model.Panel with
    | Some { Origin = FromEntry entryId } -> Some entryId
    | _ -> None

/// Das Formular aus einer Buchung gehört zu ihr: zeigt das Kassenbuch eine andere Buchung oder keine mehr (Detail
/// zu, andere Buchung, Seite verlassen), schließt es. `shown` ist die Buchung, die das Kassenbuch gerade zeigt.
let followEntry (shown: Guid option) (model: Model) : Model =
    match entryFormFor model with
    | Some entryId when shown <> Some entryId -> { model with Panel = None }
    | _ -> model

/// Das Modell, das die Seite „Regeln“ zeigt: ein Formular aus einer Buchung gehört zur Buchung, nicht auf die Seite
/// (ledger-hg5m5). Ihr eigenes Formular bleibt.
let forPage (model: Model) : Model =
    if (entryFormFor model).IsSome then { model with Panel = None } else model

/// Die nächste Aktion auf der Seite (Regel R3, ADR 0098): Regel wählen, „Neue Regel“, ein weiteres Löschen,
/// „Regel anlegen“ aus einer Buchung, die Seite verlassen. Sie nimmt die Zeile „gelöscht“ und einen Fehler an einer
/// Regel weg; ein Zeitlimit gibt es nicht.
let isNextAction (msg: Msg) : bool =
    match msg with
    | RuleChosen _
    | NewRuleRequested
    | DeleteRequested
    | EntryRuleRequested _
    | RulesLeft -> true
    | _ -> false

/// Der Fehler unter der Regel `ruleId`, falls er zu ihr gehört.
let faultAt (fault: RuleFault option) (ruleId: RuleId) : string option =
    match fault with
    | Some { RuleId = id; Text = text } when id = ruleId -> Some text
    | _ -> None

/// Der Fehler über der Liste: einer, dessen Regel gerade nicht zu sehen ist (fehlt, zugeklappt oder nicht in der Suche).
let faultAboveList (model: Model) : string option =
    match model.Fault with
    | Some { RuleId = id } when visibleRules model |> List.exists (fun r -> r.Id = id) -> None
    | Some { Text = text } -> Some text
    | None -> None

/// Der Vorrang, nachdem diese Antworten zur Regel `ruleId` gelten: je Paar genau eine Richtung.
let private withAnswers (ruleId: RuleId) (answers: PrecedenceAnswer list) (precedences: RulePrecedence list) : RulePrecedence list =
    let answered = answers |> List.map (fun answer -> answer.Against)
    let isReplaced (p: RulePrecedence) =
        (p.Winner = ruleId && answered |> List.contains p.Loser) || (p.Loser = ruleId && answered |> List.contains p.Winner)
    (precedences |> List.filter (isReplaced >> not))
    @ (answers
       |> List.map (fun answer ->
           match answer.Outcome with
           | PrecedenceOutcome.Wins -> { Winner = ruleId; Loser = answer.Against }
           | PrecedenceOutcome.Loses -> { Winner = answer.Against; Loser = ruleId }))

/// Die Regel, wie der Entwurf sie speichern würde, so weit der Vorrang sie braucht. Ein Betrag, der nicht gilt, zählt wie
/// der gespeicherte.
let private draftedRule (rule: Rule) (draft: RuleDraft) : Rule =
    { rule with
        Pattern = draft.Pattern
        PatternType = draft.PatternType
        TargetField = draft.TargetField
        Amount = (match ruleAmountOf draft with Ok amount -> amount | Error _ -> rule.Amount)
        CategoryId = draft.CategoryId |> Option.defaultValue rule.CategoryId }

/// Die Zeilen „Vorrang“ zum Entwurf einer bestehenden Regel: gespeicherter Vorrang samt „Umkehren“, und was der Betrag
/// entscheidet, mit dem heutigen Namen der Kategorie. Eine neue Regel hat noch keinen; offene Paare fragt BB beim Speichern.
let precedenceLines (model: Model) (panel: Panel) : Relation list =
    match panel.Editor, model.Rules with
    | Editing rule, Success rules ->
        relations rules (withAnswers rule.Id panel.Reversed model.Precedences) (draftedRule rule panel.Draft)
        |> List.map (fun relation ->
            let other = relation.Other
            { relation with Other = { other with CategoryName = categoryNameOf model.Categories other.CategoryId other.CategoryName } })
    | _ -> []

/// Nach einer Eingabe gilt der Fehler des letzten Speicherns nicht mehr, er gehörte zum alten Stand.
let private withoutFailure (panel: Panel) : Panel =
    { panel with Save = (match panel.Save with SaveFailed _ -> NotSaving | other -> other) }

/// „Umkehren“: dreht das Paar im Entwurf. Gemerkt wird die gewünschte Richtung, nicht die Abweichung vom gespeicherten Stand:
/// nach einer verlorenen Antwort ist der nicht bekannt.
let private reversePrecedence (model: Model) (against: RuleId) (panel: Panel) : Panel =
    match precedenceLines model panel |> List.tryFind (fun line -> line.Other.Id = against && not line.ByAmount) with
    | None -> panel
    | Some line ->
        let wanted = if line.Outcome = PrecedenceOutcome.Wins then PrecedenceOutcome.Loses else PrecedenceOutcome.Wins
        let others = panel.Reversed |> List.filter (fun answer -> answer.Against <> against)
        { withoutFailure panel with Reversed = others @ [ { Against = against; Outcome = wanted } ] }

/// Ist zu einem gemeldeten Konflikt noch eine Antwort offen? Dann ist das Speichern gesperrt.
let hasOpenConflict (panel: Panel) : bool = panel.Conflicts |> List.exists (fun question -> question.Answer.IsNone)

/// Was das nächste Speichern an Vorrang mitschickt: alle Antworten, auch die aus früheren Runden, und was umgekehrt ist. Je
/// Gegenregel eine, die Antwort auf die Frage zählt vor „Umkehren“.
let precedenceAnswers (panel: Panel) : PrecedenceAnswer list =
    let answered =
        panel.Conflicts
        |> List.choose (fun question ->
            question.Answer |> Option.map (fun outcome -> { Against = question.Collision.RuleId; Outcome = outcome }))
    answered @ panel.Reversed |> List.distinctBy (fun answer -> answer.Against)

/// Die Fragen, nachdem der Server diese Paare als offen gemeldet hat: die beantworteten bleiben, die gemeldeten kommen ohne
/// Antwort dazu.
let private askAbout (collisions: RuleCollision list) (asked: ConflictQuestion list) : ConflictQuestion list =
    let isReported (question: ConflictQuestion) = collisions |> List.exists (fun c -> c.RuleId = question.Collision.RuleId)
    (asked |> List.filter (isReported >> not)) @ (collisions |> List.map (fun c -> { Collision = c; Answer = None }))

/// Der Betrag für „Nur bei <Betrag>“: der der Buchung ohne Vorzeichen, solange das Feld leer ist.
let entryAmountOffer (panel: Panel) : Money option =
    match panel.Entry with
    | Some entry when blank panel.Draft.AmountText && entry.Amount.Amount <> 0m -> Some { entry.Amount with Amount = abs entry.Amount.Amount }
    | _ -> None

/// Was eine Taste am PC auf der Seite „Regeln“ auslöst.
type RuleKey =
    | ShowRule of RuleId
    | CloseRulePanel
    | CloseRulePicker
    /// Ein Zeichen ohne Feldfokus geht in die Suche.
    | TypeInSearch

/// Was die Liste der Regeln kann (§7.8): keine Mehrfachauswahl, keine Tabs, eine Suche, in die getippt wird.
let ruleListTraits : ListKeys.Traits = { MultiSelect = false; Tabs = false; Search = true; TypeToSearch = true }

/// Die Tastenlogik am PC über die gemeinsame Regel (`ListKeys.actionFor`, design-system-gcpws): ↓ ohne Auswahl öffnet
/// die erste, ↑ die letzte sichtbare Regel, danach die nächste bzw. vorige; zugeklappte Kategorien zählen nicht, sind alle
/// zu, tun die Pfeile nichts. In einem Textfeld gehören sie dem Cursor, im Suchfeld der Liste. Esc schließt das Panel, auch
/// aus einem Feld. Davor steht die eigene Ebene der Seite: bei offener Auswahl der Kategorie schließt Esc nur sie, und die
/// Pfeile gehören ihr. `command`: Alt, Strg oder Cmd; nach `defaultPrevented` (`handled`) reagiert sie nicht.
let ruleKeyAction (model: Model) (focus: ListKeys.Focus) (command: bool) (shift: bool) (handled: bool) (key: string) : RuleKey option =
    let pickerOpen = model.Panel |> Option.exists (fun p -> p.PickerOpen)
    if pickerOpen && key = "Escape" && not command && not handled then
        Some CloseRulePicker
    else
        let rules = visibleRules model
        let current =
            match model.Panel with
            | Some { Editor = Editing rule } -> rules |> List.tryFindIndex (fun r -> r.Id = rule.Id)
            | _ -> None
        let action =
            ListKeys.actionFor
                ruleListTraits
                { Key = key
                  Focus = focus
                  Command = command
                  Shift = shift
                  Handled = handled
                  LayerOpen = pickerOpen
                  RowSelected = current.IsSome
                  PanelOpen = model.Panel.IsSome
                  SelectionActive = false }
        match action with
        | ListKeys.ClosePanel -> Some CloseRulePanel
        | ListKeys.TypeIntoSearch -> Some TypeInSearch
        | ListKeys.FirstRow
        | ListKeys.LastRow
        | ListKeys.StepRow _ when not rules.IsEmpty ->
            let last = rules.Length - 1
            let target =
                match action, current with
                | ListKeys.FirstRow, _ -> 0
                | ListKeys.LastRow, _ -> last
                | ListKeys.StepRow ListKeys.Forward, Some i -> min last (i + 1)
                | _, Some i -> max 0 (i - 1)
                // Unerreichbar: `StepRow` kommt nur mit gewählter Zeile (`RowSelected = current.IsSome`). Der Fall
                // bleibt, weil der Compiler das nicht sieht und sonst eine unvollständige Prüfung meldet.
                | _, None -> 0
            if Some target = current then None else Some (ShowRule rules.[target].Id)
        | _ -> None

// ============================================
// Aufrufe (hinter Lambdas: unter .NET wirft der Remoting-Proxy im Typinitialisierer)
// ============================================

/// Der Muster-Test. `call` ist der Remoting-Aufruf, im Test ein Ersatz. Die Antwort trägt ihre Anfrage mit;
/// eine Ausnahme ist ein Netzfehler und kein Urteil über das Muster (Bug categorization-f955d).
let testPatternCmd
    (call: string * PatternType * TargetField * string -> Async<Result<bool, RulesError>>)
    (request: TestRequest)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        call
        (request.Pattern, request.PatternType, request.TargetField, request.Input)
        (fun result -> PatternTested (request, result))
        (fun _ -> PatternTestLost request)

/// Die Prüfung an der Buchung (categorization-enp54), gebaut wie `testPatternCmd`: die Antwort trägt ihre Anfrage mit,
/// eine Ausnahme ist ein Netzfehler und kein Urteil.
let testEntryCmd
    (call: RulePatternCheck -> Async<Result<bool, RulesError>>)
    (request: RulePatternCheck)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        call
        request
        (fun result -> EntryTested (request, result))
        (fun _ -> EntryTestLost request)

/// Die Aufrufe an den Server als Funktionswerte: `update` nimmt die echten (`livePorts`), ein Test einen Ersatz, der
/// die Argumente festhält.
type RulesPorts = {
    GetAll: unit -> Async<Rule list>
    GetPrecedences: unit -> Async<RulePrecedence list>
    GetHits: unit -> Async<RuleHits>
    Test: string * PatternType * TargetField * string -> Async<Result<bool, RulesError>>
    TestOnEntry: RulePatternCheck -> Async<Result<bool, RulesError>>
    Create: NewRule -> Async<Result<Rule, RulesError>>
    Change: RuleChange -> Async<Result<Rule, RulesError>>
    Delete: RuleId -> Async<Result<unit, RulesError>>
    Restore: RuleRestore -> Async<Result<Rule list, RulesError>>
    /// Gibt dem Feld (Selektor) den Fokus und holt seinen Fehler (Id) ins Bild.
    RevealField: string -> string -> unit
}

let livePorts : RulesPorts = {
    GetAll = fun () -> Retry.reading Api.rules.getAllRules ()
    GetPrecedences = fun () -> Retry.reading Api.rules.getRulePrecedences ()
    GetHits = fun () -> Retry.reading Api.rules.getRuleHits ()
    Test = fun args -> Retry.reading Api.rules.testRule args
    TestOnEntry = fun args -> Retry.reading Api.rules.testRuleOnEntry args
    Create = fun rule -> Api.rules.createRule rule
    Change = fun change -> Api.rules.updateRule change
    Delete = fun id -> Api.rules.deleteRule id
    Restore = fun request -> Api.rules.restoreRule request
    RevealField = Client.DesignSystem.Viewport.focusAndReveal
}

/// Regeln und Vorrang in einem Laden: ohne den Vorrang zeigte das Formular keine Gegenregel, obwohl es welche gibt.
/// Scheitern beide, zählt der Grund der Regeln.
let private loadCmd (ports: RulesPorts) (version: int) : Cmd<Msg> =
    let load () =
        async {
            let! precedences = Async.StartChild (ports.GetPrecedences ())
            let! rules = ports.GetAll ()
            let! precedences = precedences
            return rules, precedences
        }
    Cmd.OfAsync.either
        load
        ()
        (fun loaded -> RulesLoaded (version, Ok loaded))
        (fun ex -> RulesLoaded (version, Error (Retry.failureText ex)))

let private loadHitsCmd (ports: RulesPorts) (request: int) : Cmd<Msg> =
    Cmd.OfAsync.either
        ports.GetHits
        ()
        (fun hits -> HitsLoaded (request, Ok hits))
        (fun ex -> HitsLoaded (request, Error (Retry.failureText ex)))

let private unreachable (operation: string) (ex: exn) = RulesError.DatabaseError (operation, Retry.failureText ex)

/// So lange leuchtet eine Regel (`Feedback.flash`, Keyframes `feedbackFlash` in styles.css, 0,7 s). Ohne Bewegung
/// steht der Ring so lange.
[<Literal>]
let flashDurationMs = 700

/// Das Ende des Leuchtens. `Cmd.OfAsync.perform` passt hier: das Warten kann nicht scheitern.
let private flashEndCmd (ruleId: RuleId) : Cmd<Msg> =
    Cmd.OfAsync.perform (fun () -> async { do! Async.Sleep flashDurationMs }) () (fun _ -> FlashEnded ruleId)

/// Klappt die Kategorie auf, damit eine leuchtende Regel, die Zeile „gelöscht“ oder ein Fehler darin zu sehen ist, auch in
/// der Suche.
let private openCategory (categoryId: YnabCategoryId) (model: Model) : Model =
    { model with
        OpenCategories = model.OpenCategories.Add categoryId
        ClosedInSearch = model.ClosedInSearch.Remove categoryId }

/// Die Regel leuchtet kurz, in ihrer offenen Kategorie.
let private flash (rule: Rule) (model: Model) : Model * Cmd<Msg> =
    openCategory rule.CategoryId { model with Flashed = Some rule.Id }, flashEndCmd rule.Id

// ============================================
// update
// ============================================

/// Eine Änderung an der geladenen Liste: sie gilt sofort, eine ältere Ladeantwort danach zählt nicht mehr.
let private withRules (rules: Rule list) (model: Model) : Model =
    { model with Rules = Success rules; LoadVersion = model.LoadVersion + 1 }

let private mapRules (change: Rule list -> Rule list) (model: Model) : Model =
    match model.Rules with
    | Success rules -> withRules (change rules) model
    | _ -> model

/// Nach einer Änderung an Muster, Art, Feld oder Testtext: ein Urteil zu anderen Eingaben gilt nicht mehr.
let private retest (ports: RulesPorts) (panel: Panel) : Panel * Cmd<Msg> =
    match testRequestOf panel.Draft with
    | None -> { panel with Test = NothingToTest }, Cmd.none
    | Some request ->
        match panel.Test with
        | Testing current when current = request -> panel, Cmd.none
        // Ein Urteil über dieselbe Eingabe bleibt. Nach einem Netz- oder Serverfehler gab es keins: dieselbe Eingabe
        // prüft neu.
        | Tested (current, (Matches | NoMatch | PatternFaulty _)) when current = request -> panel, Cmd.none
        | _ -> { panel with Test = Testing request }, testPatternCmd ports.Test request

/// Dasselbe für die Zeile „Greift auf diese Buchung“: nach einer Änderung an Muster, Art oder Feld prüft sie neu, ein
/// Urteil über dieselbe Eingabe bleibt, nach einem Netz- oder Serverfehler prüft dieselbe Eingabe neu.
let private recheckEntry (ports: RulesPorts) (panel: Panel) : Panel * Cmd<Msg> =
    match entryRequestOf panel.Entry panel.Draft with
    | None -> { panel with EntryCheck = NoEntryCheck }, Cmd.none
    | Some request ->
        match panel.EntryCheck with
        | CheckingEntry (current, _) when current = request -> panel, Cmd.none
        | EntryChecked (current, (Matches | NoMatch | PatternFaulty _)) when current = request -> panel, Cmd.none
        | check ->
            // Das letzte Urteil bleibt gedämpft stehen, bis die Antwort kommt; ein Fehler ist keins.
            let previous =
                match check with
                | EntryChecked (_, (Matches | NoMatch as verdict)) -> Some verdict
                | CheckingEntry (_, previous) -> previous
                | _ -> None
            { panel with EntryCheck = CheckingEntry (request, previous) }, testEntryCmd ports.TestOnEntry request

/// Das Urteil des Servers über ein Muster, für „Muster testen“ und die Zeile an der Buchung gleich.
let private verdictOf (result: Result<bool, RulesError>) : TestVerdict =
    match result with
    | Ok true -> Matches
    | Ok false -> NoMatch
    | Error (RulesError.InvalidPattern _ as err) -> PatternFaulty (rulesErrorToString err)
    | Error err -> TestFailed (rulesErrorToString err)

let private withPanel (model: Model) (change: Panel -> Panel * Cmd<Msg>) : Model * Cmd<Msg> * ExternalMsg =
    match model.Panel with
    | Some panel ->
        let panel', cmd = change panel
        { model with Panel = Some panel' }, cmd, NoOp
    | None -> model, Cmd.none, NoOp

/// Was entscheidet, auf welche Buchungen die Regel passt und was sie ihnen gibt. Ändert es sich, passen die Fragen zum
/// Vorrang nicht mehr.
let private reachOf (draft: RuleDraft) =
    draft.Pattern, draft.PatternType, draft.TargetField, draft.AmountText.Trim(), draft.CategoryId

/// Eine Eingabe im Formular. Solange es speichert, ist es gesperrt, auch hier: eine Frage zum Vorrang, die danach kommt,
/// gilt für den gesendeten Stand.
let private editDraft (ports: RulesPorts) (model: Model) (change: RuleDraft -> RuleDraft) (affectsTest: bool) =
    withPanel model (fun panel ->
        let draft = change panel.Draft
        // Der Text unter „Muster testen“ wird nicht gespeichert und bleibt auch währenddessen frei.
        if SaveState.isSaving panel.Save && { draft with TestInput = panel.Draft.TestInput } <> panel.Draft then panel, Cmd.none
        else
        // Eine inaktive Regel greift nirgends, auch dann gibt es nichts zu fragen.
        let conflicts = if reachOf draft = reachOf panel.Draft && (draft.Enabled || not panel.Draft.Enabled) then panel.Conflicts else []
        let panel' =
            { withoutFailure panel with Draft = draft; Conflicts = conflicts }
        if affectsTest then
            let tested, testCmd = retest ports panel'
            let checked, checkCmd = recheckEntry ports tested
            checked, Cmd.batch [ testCmd; checkCmd ]
        else
            panel', Cmd.none)

/// Eine Änderung am Formular außerhalb des Entwurfs, ebenso gesperrt, solange es speichert.
let private changePanel (model: Model) (change: Panel -> Panel) =
    withPanel model (fun panel -> (if SaveState.isSaving panel.Save then panel else change panel), Cmd.none)

/// Was das Speichern aus dem Formular braucht, oder warum es nicht hinausgeht. `None`: der Knopf ist gesperrt (ein Pflichtfeld
/// oder eine Antwort fehlt, es speichert schon).
let private saveInput (panel: Panel) : Result<YnabCategoryId * Money option, SaveFailure> option =
    match panel.Save, panel.Draft.CategoryId with
    | (NotSaving | SaveFailed _), Some categoryId when not (blank panel.Draft.Pattern) && not (hasOpenConflict panel) ->
        ruleAmountOf panel.Draft
        |> Result.map (fun amount -> categoryId, amount)
        |> Result.mapError AmountRejected
        |> Some
    | _ -> None

/// „Umkehren“ geht nur mit, solange die Zeile im Formular steht: entscheidet inzwischen der Betrag oder ist die Kategorie
/// gleich, speicherte es sonst etwas, das niemand mehr sieht.
let private withShownReversals (model: Model) (panel: Panel) : Panel =
    let reversible = precedenceLines model panel |> List.filter (fun line -> not line.ByAmount) |> List.map (fun line -> line.Other.Id)
    { panel with Reversed = panel.Reversed |> List.filter (fun answer -> reversible |> List.contains answer.Against) }

/// Holt ein abgelehntes Feld ins Bild: der Knopf liegt am Handy fest im Fuß, das Feld kann weit oben liegen.
let private revealRejected (ports: RulesPorts) (failure: SaveFailure) : Cmd<Msg> =
    match failure with
    | AmountRejected _ -> Cmd.ofEffect (fun _ -> ports.RevealField "[data-testid='rule-amount'] input" "rule-amount-error")
    | PatternRejected _ -> Cmd.ofEffect (fun _ -> ports.RevealField "[data-testid='rule-condition'] input" "rule-pattern-error")
    | SaveRejected _ -> Cmd.none

/// Startet das Speichern: `send` bekommt Nummer, Kategorie, Betrag und die Antworten zum Vorrang.
let private startSave (ports: RulesPorts) (model: Model) (panel: Panel) (send: int -> YnabCategoryId -> Money option -> PrecedenceAnswer list -> Cmd<Msg>) =
    match saveInput panel with
    | None -> model, Cmd.none, NoOp
    | Some (Error failure) -> { model with Panel = Some { panel with Save = SaveFailed failure } }, revealRejected ports failure, NoOp
    | Some (Ok (categoryId, amount)) ->
        let request = model.SaveRequests + 1
        { model with Panel = Some { panel with Save = Saving request }; SaveRequests = request },
        send request categoryId amount (precedenceAnswers (withShownReversals model panel)),
        NoOp

let private saveFailure (error: RulesError) : SaveFailure =
    match error with
    | RulesError.InvalidPattern (_, reason) -> PatternRejected reason
    | other -> SaveRejected (rulesErrorToString other)

/// Nach dem Speichern zeigt das Panel die Regel (§7.6), das Sheet schließt. Aus einer Buchung geht es zurück zu
/// ihr: das Formular schließt (ledger-hg5m5).
let private afterSave (shell: Shell) (origin: PanelOrigin) (rule: Rule) : Panel option =
    match shell, origin with
    | _, FromEntry _ -> None
    | InPanel, FromRulesPage -> Some (panelFor (Editing rule))
    | InSheet, FromRulesPage -> None

/// Trägt das offene Formular noch die Anfrage `request`? Nur dann gilt ihre Antwort für das Formular. Ist es
/// geschlossen oder ein anderes (Regel gewechselt, neue Regel, Seite verlassen), zieht sie nur die Liste nach.
let private savingPanel (model: Model) (request: int) : Panel option =
    model.Panel |> Option.filter (fun panel -> panel.Save = Saving request)

/// Zeigt die Suche diese Regel nicht, leert sie sich: wer gerade gespeichert hat, sieht das Ergebnis in der Liste.
/// Ihre Kategorie ist dann schon offen (`flash`).
let private showInSearch (rule: Rule) (model: Model) : Model =
    if not (isSearching model) || visibleRules model |> List.exists (fun r -> r.Id = rule.Id) then model
    else { model with Search = ""; ClosedInSearch = Set.empty }

/// Die Antwort auf ein Speichern. `place` setzt die gespeicherte Regel in die Liste, die mitgeschickten `answers` gelten damit.
/// Gelungen leuchtet die Regel in der Liste kurz (aus einer Buchung meldet es die Seite, dort ist die Regel nicht zu sehen).
/// Gescheitert steht der Fehler im Formular, solange es offen ist, sonst an `failedElsewhere`; ein offener Konflikt wird im
/// Formular zur Frage.
let private saveAnswered
    (ports: RulesPorts)
    (model: Model)
    (shell: Shell)
    (origin: PanelOrigin)
    (request: int)
    (answers: PrecedenceAnswer list)
    (result: Result<Rule, RulesError>)
    (place: Rule -> Rule list -> Rule list)
    (failedElsewhere: string -> Model * ExternalMsg)
    =
    let bound = savingPanel model request
    match result, bound with
    | Ok rule, _ ->
        let model' = mapRules (place rule) { model with Precedences = withAnswers rule.Id answers model.Precedences }
        let panel =
            match bound with
            | Some saving -> afterSave shell saving.Origin rule
            | None -> model.Panel
        match origin with
        | FromEntry _ -> { model' with Panel = panel }, Cmd.none, ShowFeedback (FeedbackOk, "Regel angelegt", Some rule.Name)
        | FromRulesPage ->
            let flashed, cmd = flash rule { model' with Panel = panel }
            (if bound.IsSome then showInSearch rule flashed else flashed), cmd, NoOp
    | Error (RulesError.PrecedenceUndecided collisions), Some panel ->
        { model with Panel = Some { panel with Save = NotSaving; Conflicts = askAbout collisions panel.Conflicts } }, Cmd.none, NoOp
    | Error err, Some panel ->
        let failure = saveFailure err
        { model with Panel = Some { panel with Save = SaveFailed failure } }, revealRejected ports failure, NoOp
    | Error err, None ->
        let model', ext = failedElsewhere (rulesErrorToString err)
        model', Cmd.none, ext

/// Ein Fehler unter einer Regel, in ihrer offenen Kategorie.
let private withFault (ruleId: RuleId) (text: string) (model: Model) : Model =
    let faulted = { model with Fault = Some { RuleId = ruleId; Text = text } }
    match model.Rules with
    | Success rules ->
        rules
        |> List.tryFind (fun rule -> rule.Id = ruleId)
        |> Option.map (fun rule -> openCategory rule.CategoryId faulted)
        |> Option.defaultValue faulted
    | _ -> faulted

/// Startet das Laden der Liste und der Treffer. Was geladen ist, bleibt stehen, bis das Neue da ist: wer auf die Seite
/// zurückkommt, sieht kein Skeleton und keine leeren Zahlen.
let private startLoad (ports: RulesPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.LoadVersion + 1
    let request = model.HitsRequest + 1
    { model with
        Rules = (if RemoteData.isSuccess model.Rules then model.Rules else Loading)
        LoadVersion = version
        Hits = (if RemoteData.isSuccess model.Hits then model.Hits else Loading)
        HitsRequest = request },
    Cmd.batch [ loadCmd ports version; loadHitsCmd ports request ]

/// Der geladene Vorrang, dazu der bekannte der gerade gelöschten Regel: der Server nennt ihn nicht, solange sie fehlt, nach
/// „Rückgängig“ gilt er wieder (ADR 0128 Punkt 5).
let private withPrecedenceOfRemoved (model: Model) (loaded: RulePrecedence list) : RulePrecedence list =
    match model.Removed with
    | Some { Rule = rule } ->
        loaded @ (model.Precedences |> List.filter (fun p -> p.Winner = rule.Id || p.Loser = rule.Id)) |> List.distinct
    | None -> loaded

let updateWith (ports: RulesPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let editDraft = editDraft ports
    // Die nächste Aktion nimmt die Zeile „gelöscht“ und einen Fehler an einer Regel weg (ein Löschen setzt danach
    // seine eigene Zeile).
    let model = if isNextAction msg then { model with Removed = None; Fault = None } else model
    match msg with
    | RulesEntered ->
        let model', cmd = startLoad ports { model with OpenCategories = Set.empty; Search = ""; ClosedInSearch = Set.empty }
        model', cmd, NoOp

    | LoadRules ->
        let model', cmd = startLoad ports model
        model', cmd, NoOp

    | RulesLoaded (version, _) when version <> model.LoadVersion -> model, Cmd.none, NoOp

    | RulesLoaded (_, Ok (rules, precedences)) ->
        // Ein Laden, das noch vor dem Löschen las, nennt die Regel der Zeile „gelöscht“ noch.
        let rules =
            match model.Removed with
            | Some { Rule = gone; Phase = (Removing | Removed) } -> rules |> List.filter (fun rule -> rule.Id <> gone.Id)
            | _ -> rules
        { model with Rules = Success rules; Precedences = withPrecedenceOfRemoved model precedences; StaleLoad = None }, Cmd.none, NoOp

    // Ein Zustand der Seite, keine Meldung (R3): der Hinweis über der Liste bleibt, bis ein Laden klappt.
    | RulesLoaded (_, Error err) when RemoteData.isSuccess model.Rules -> { model with StaleLoad = Some err }, Cmd.none, NoOp

    | RulesLoaded (_, Error err) -> { model with Rules = Failure err }, Cmd.none, NoOp

    | HitsLoaded (request, _) when request <> model.HitsRequest -> model, Cmd.none, NoOp

    // Gescheitert gilt der Grund, auch über früheren Zahlen: sie könnten veraltet sein.
    | HitsLoaded (_, Ok hits) -> { model with Hits = Success hits }, Cmd.none, NoOp
    | HitsLoaded (_, Error err) -> { model with Hits = Failure err }, Cmd.none, NoOp

    | CategoryToggled categoryId ->
        let toggled (set: Set<YnabCategoryId>) = if set.Contains categoryId then set.Remove categoryId else set.Add categoryId
        if isSearching model then { model with ClosedInSearch = toggled model.ClosedInSearch }, Cmd.none, NoOp
        else { model with OpenCategories = toggled model.OpenCategories }, Cmd.none, NoOp

    | SearchEntered text -> { model with Search = text; ClosedInSearch = Set.empty }, Cmd.none, NoOp

    | CategoryEntriesRequested categoryId -> model, Cmd.none, ShowCategoryEntries categoryId

    // Die Kategorien holt der Root (`State.fs`) mit dem konfigurierten Budget, er setzt auch `Loading`.
    | LoadCategories -> model, Cmd.none, NoOp

    // Antwort auf einen inzwischen ersetzten Abruf: der neuere zählt.
    | CategoriesLoaded (generation, _) when generation <> model.CategoriesGeneration -> model, Cmd.none, NoOp

    | CategoriesLoaded (_, Ok categories) -> { model with Categories = Success categories }, Cmd.none, NoOp

    // Ein gescheitertes Neu-Lesen lässt einen vorhandenen Stand ohne Meldung stehen (`lateFailure`).
    | CategoriesLoaded (_, Error err) ->
        // Den Grund zeigt die Auswahl der Kategorie mit „Erneut versuchen“ (`categoryLoadState`), ohne Meldung.
        { model with Categories = RemoteData.lateFailure (ynabErrorText err) model.Categories }, Cmd.none, NoOp

    // Ein zweiter Klick auf „Neue Regel“ lässt den Entwurf stehen, wie dieselbe Regel noch einmal.
    | NewRuleRequested when (model.Panel |> Option.exists (fun p -> p.Editor = NewRule)) -> model, Cmd.none, NoOp

    | NewRuleRequested -> { model with Panel = Some (panelFor NewRule) }, Cmd.none, NoOp

    // Dieselbe Buchung noch einmal: der Entwurf bleibt, wie bei „Neue Regel“. Stand an der Buchung ein Netz- oder
    // Serverfehler, prüft die Zeile neu; ein Urteil über dieselbe Eingabe bleibt (`recheckEntry`).
    | EntryRuleRequested (entryId, _, _) when entryFormFor model = Some entryId -> withPanel model (recheckEntry ports)

    // Die Zeile „Greift auf diese Buchung“ prüft gleich beim Öffnen (categorization-enp54).
    | EntryRuleRequested (entryId, entry, categoryId) ->
        let panel, cmd = recheckEntry ports (entryPanel entryId entry categoryId)
        { model with Panel = Some panel }, cmd, NoOp

    | RuleChosen ruleId ->
        match model.Panel, model.Rules with
        // Dieselbe Regel noch einmal: die Eingaben bleiben.
        | Some { Editor = Editing open' }, _ when open'.Id = ruleId -> model, Cmd.none, NoOp
        | _, Success rules ->
            match rules |> List.tryFind (fun r -> r.Id = ruleId) with
            | Some rule -> { model with Panel = Some (panelFor (Editing rule)) }, Cmd.none, NoOp
            | None -> model, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | PanelClosed
    | RulesLeft -> { model with Panel = None }, Cmd.none, NoOp

    | NameEntered value -> editDraft model (fun d -> { d with Name = value }) false
    | PatternEntered value -> editDraft model (fun d -> { d with Pattern = value }) true
    | PatternTypeChosen value -> editDraft model (fun d -> { d with PatternType = value }) true
    | TargetFieldChosen value -> editDraft model (fun d -> { d with TargetField = value }) true
    // Ein Vorzeichen nimmt das Feld nicht an: BB vergleicht ohne (ADR 0128 Punkt 4).
    | AmountEntered value -> editDraft model (fun d -> { d with AmountText = value.Replace("-", "").Replace("+", "") }) true
    | EntryAmountTaken ->
        match model.Panel |> Option.bind entryAmountOffer with
        | Some amount -> editDraft model (fun d -> { d with AmountText = formatAmountForInput amount.Amount }) true
        | None -> model, Cmd.none, NoOp
    | TestInputEntered value -> editDraft model (fun d -> { d with TestInput = value }) true
    | EnabledSwitched value -> editDraft model (fun d -> { d with Enabled = value }) false

    | CategoryPickerOpened -> changePanel model (fun p -> { p with PickerOpen = true })
    | CategoryPickerClosed -> withPanel model (fun p -> { p with PickerOpen = false }, Cmd.none)

    | CategoryChosen categoryId ->
        let model', cmd, ext = editDraft model (fun d -> { d with CategoryId = categoryId }) false
        match model'.Panel with
        | Some panel -> { model' with Panel = Some { panel with PickerOpen = false } }, cmd, ext
        | None -> model', cmd, ext

    | ConflictAnswered (ruleId, outcome) ->
        changePanel model (fun panel ->
            { withoutFailure panel with
                Conflicts =
                    panel.Conflicts
                    |> List.map (fun question ->
                        if question.Collision.RuleId = ruleId then { question with Answer = Some outcome } else question) })

    | PrecedenceReversed ruleId -> changePanel model (reversePrecedence model ruleId)

    | PatternTested (request, result) ->
        withPanel model (fun panel ->
            match panel.Test with
            | Testing current when current = request -> { panel with Test = Tested (request, verdictOf result) }, Cmd.none
            | _ -> panel, Cmd.none)

    | PatternTestLost request ->
        withPanel model (fun panel ->
            match panel.Test with
            | Testing current when current = request -> { panel with Test = Tested (request, Unreachable) }, Cmd.none
            | _ -> panel, Cmd.none)

    | EntryTested (request, result) ->
        withPanel model (fun panel ->
            match panel.EntryCheck with
            | CheckingEntry (current, _) when current = request -> { panel with EntryCheck = EntryChecked (request, verdictOf result) }, Cmd.none
            | _ -> panel, Cmd.none)

    | EntryTestLost request ->
        withPanel model (fun panel ->
            match panel.EntryCheck with
            | CheckingEntry (current, _) when current = request -> { panel with EntryCheck = EntryChecked (request, Unreachable) }, Cmd.none
            | _ -> panel, Cmd.none)

    | CreateRequested shell ->
        match model.Panel with
        | Some ({ Editor = NewRule } as panel) ->
            startSave ports model panel (fun request categoryId amount answers ->
                Cmd.OfAsync.either
                    ports.Create
                    (buildNewRule panel.Draft categoryId amount answers)
                    (fun result -> RuleCreated (shell, panel.Origin, request, answers, result))
                    (fun ex -> RuleCreated (shell, panel.Origin, request, answers, Error (unreachable "create" ex))))
        | _ -> model, Cmd.none, NoOp

    | RuleCreated (shell, origin, request, answers, result) ->
        // Genau einmal: kam eine Ladeantwort nach dem Speichern auf dem Server, steht die Regel schon in der Liste.
        // Eine neue Regel ohne offenes Formular hat keinen Platz in der Liste: der Fehler geht an die Seite.
        saveAnswered
            ports model shell origin request answers result
            (fun rule rules -> (rules |> List.filter (fun r -> r.Id <> rule.Id)) @ [ rule ])
            (fun reason -> model, ShowFeedback (FeedbackError, "Regel nicht angelegt", Some reason))

    | ChangeRequested shell ->
        match model.Panel with
        | Some ({ Editor = Editing rule } as panel) ->
            startSave ports model panel (fun request categoryId amount answers ->
                Cmd.OfAsync.either
                    ports.Change
                    (buildRuleChange rule panel.Draft categoryId amount answers)
                    (fun result -> RuleChanged (shell, rule.Id, request, answers, result))
                    (fun ex -> RuleChanged (shell, rule.Id, request, answers, Error (unreachable "update" ex))))
        | _ -> model, Cmd.none, NoOp

    | RuleChanged (shell, ruleId, request, answers, result) ->
        saveAnswered
            ports model shell FromRulesPage request answers result
            (fun rule rules -> rules |> List.map (fun r -> if r.Id = rule.Id then rule else r))
            (fun reason -> withFault ruleId $"Nicht gespeichert: {reason}" model, NoOp)

    | FlashEnded ruleId when model.Flashed = Some ruleId -> { model with Flashed = None }, Cmd.none, NoOp
    | FlashEnded _ -> model, Cmd.none, NoOp

    | DeleteRequested ->
        match model.Panel, model.Rules with
        | Some { Editor = Editing rule; Save = (NotSaving | SaveFailed _) }, Success rules ->
            if rules |> List.exists (fun r -> r.Id = rule.Id) then
                let cmd =
                    Cmd.OfAsync.either
                        ports.Delete
                        rule.Id
                        (fun result -> RuleDeleted (rule, result))
                        (fun ex -> RuleDeleted (rule, Error (unreachable "delete" ex)))
                let model' = withRules (rules |> List.filter (fun r -> r.Id <> rule.Id)) model
                openCategory rule.CategoryId { model' with Panel = None; Removed = Some { Rule = rule; Phase = Removing } }, cmd, NoOp
            else
                model, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | RuleDeleted (rule, Ok ()) ->
        match model.Removed with
        | Some ({ Phase = Removing } as removed) when removed.Rule.Id = rule.Id ->
            { model with Removed = Some { removed with Phase = Removed } }, Cmd.none, NoOp
        // Die Zeile ist schon weg, etwa nach „Zurück“ und wieder „Regeln“: ein Laden von vorher kann die Regel noch nennen.
        | _ ->
            let model', cmd = startLoad ports model
            model', cmd, NoOp

    | RuleDeleted (rule, Error err) ->
        // Die Regel steht noch auf dem Server: sie kommt in die Liste zurück, darunter der Grund.
        let model' =
            mapRules
                (fun rules ->
                    if rules |> List.exists (fun r -> r.Id = rule.Id) then rules
                    else rule :: rules)
                model
        let removed = model.Removed |> Option.filter (fun r -> r.Rule.Id <> rule.Id)
        withFault rule.Id $"Nicht gelöscht: {rulesErrorToString err}" { model' with Removed = removed }, Cmd.none, NoOp

    | RestoreRequested ->
        match model.Removed with
        | Some ({ Phase = (Removed | RestoreFailed _) } as removed) ->
            let rule = removed.Rule
            let cmd =
                Cmd.OfAsync.either
                    ports.Restore
                    { Rule = rule }
                    (fun result -> RuleRestored (rule, result))
                    (fun ex -> RuleRestored (rule, Error (unreachable "restore" ex)))
            { model with Removed = Some { removed with Phase = Restoring } }, cmd, NoOp
        | _ -> model, Cmd.none, NoOp

    // Die Antwort ist die ganze Liste. Die Regel steht wieder an ihrem Platz und leuchtet kurz.
    | RuleRestored (rule, Ok rules) ->
        let removed = model.Removed |> Option.filter (fun r -> r.Rule.Id <> rule.Id)
        let model', cmd = flash rule { withRules rules model with Removed = removed }
        model', cmd, NoOp

    | RuleRestored (rule, Error err) ->
        let reason = rulesErrorToString err
        match model.Removed with
        | Some removed when removed.Rule.Id = rule.Id ->
            openCategory rule.CategoryId { model with Removed = Some { removed with Phase = RestoreFailed reason } }, Cmd.none, NoOp
        // Die Zeile ist schon weg (nächste Aktion während des Wiederherstellens): der Fehler geht an die Seite.
        | _ -> model, Cmd.none, ShowFeedback (FeedbackError, "Regel nicht wiederhergestellt", Some reason)

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg = updateWith livePorts msg model
