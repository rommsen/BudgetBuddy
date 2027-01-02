module Components.Ledger.EntryRules

// Regeln an der Buchung (ADR 0128, categorization-gkrpn): die Wahl, wenn auf die Karte im Durchgehen mehrere Regeln passen, und
// das Angebot „Auf 9,99 € ändern?“ nach einer Kategorie. Hier stehen Typen, Texte und reine Rechnungen, die Nachrichten in
// `Types.fs`, ihre Verarbeitung in `State.fs`, die Ansicht in `View.fs`.

open System
open Shared.Domain
open Types

// ============================================
// Konflikt: welche Regel gewinnt
// ============================================

/// Ein Konflikt der Schlange. `Subject` ist die Buchung, wie sie beim Lesen war: nach einer Änderung an Payee, Memo oder
/// Betrag stimmt er nicht mehr.
type QueuedConflict = {
    Subject: RuleSubject
    Conflict: EntryRuleConflict
}

/// Der Konflikt der gezeigten Karte. Die Reihenfolge steht beim Zeigen fest, damit kein Knopf unter dem Finger wechselt.
type CardConflict = {
    EntryId: Guid
    Subject: RuleSubject
    Rules: ConflictingRule list
    /// Die Regel, die beim Zeigen schon gegen die anderen gewann („gewinnt zurzeit“).
    Standing: RuleId option
}

/// Wie weit eine Wahl ist. Erst die Kategorie, dann der Vorrang; „Rückgängig“ geht umgekehrt.
type RuleChoiceStep =
    | SettingCategory
    | SavingPrecedence
    | ChoiceDone
    /// Die Kategorie steht, der Vorrang ist nicht gespeichert oder unklar.
    | PrecedenceFailed of FailureLine
    | UndoingPrecedence
    | UndoingCategory
    | ChoiceUndoFailed of FailureLine

/// „Diese Regel gewinnt“ an einer Buchung ohne Kategorie. „Rückgängig“ führt dorthin zurück: was der Server als Kategorie davor
/// meldet, kann von einem eigenen Versuch ohne Antwort stammen.
type RuleChoice = {
    EntryId: Guid
    /// Die Buchung, wie sie bei der Wahl war (wie in `QueuedConflict`).
    Subject: RuleSubject
    /// Alle gezeigten Regeln in ihrer Reihenfolge, damit die Frage nach „Rückgängig“ gleich wieder dasteht.
    Rules: ConflictingRule list
    /// Wer vor der Wahl gewann, für dieselbe Frage nach „Rückgängig“.
    Standing: RuleId option
    Winner: ConflictingRule
    /// Was vor dem ersten Speichern zwischen den Regeln galt. `None`: noch nichts hinausgegangen. Ein zweiter Versuch ändert
    /// das nicht, sonst hielte er die Wirkung des ersten für den Stand davor.
    PrecedenceBefore: RulePrecedence list option
    Step: RuleChoiceStep
}

/// Die Wahl von `winner` unter den gezeigten Regeln.
let choiceOf (conflict: CardConflict) (winner: ConflictingRule) : RuleChoice =
    { EntryId = conflict.EntryId
      Subject = conflict.Subject
      Rules = conflict.Rules
      Standing = conflict.Standing
      Winner = winner
      PrecedenceBefore = None
      Step = SettingCategory }

/// Läuft für diese Wahl ein Aufruf?
let choiceRuns (choice: RuleChoice) : bool =
    match choice.Step with
    | SettingCategory | SavingPrecedence | UndoingPrecedence | UndoingCategory -> true
    | ChoiceDone | PrecedenceFailed _ | ChoiceUndoFailed _ -> false

/// Die anderen gezeigten Regeln.
let losersOf (choice: RuleChoice) : ConflictingRule list =
    choice.Rules |> List.filter (fun rule -> rule.RuleId <> choice.Winner.RuleId)

let loserIds (choice: RuleChoice) : RuleId list = losersOf choice |> List.map (fun rule -> rule.RuleId)

/// Ist das der Vorrang zwischen `winner` und einer der Regeln `losers`, gleich in welcher Richtung?
let private isBetween (winner: RuleId) (losers: RuleId list) (precedence: RulePrecedence) : bool =
    (precedence.Winner = winner && List.contains precedence.Loser losers)
    || (precedence.Loser = winner && List.contains precedence.Winner losers)

/// Was zwischen `winner` und `losers` gilt.
let precedencesBetween (winner: RuleId) (losers: RuleId list) (all: RulePrecedence list) : RulePrecedence list =
    all |> List.filter (isBetween winner losers)

/// Ersetzt, was zwischen `winner` und `losers` gilt, durch `next`.
let replacePrecedences (winner: RuleId) (losers: RuleId list) (next: RulePrecedence list) (known: RulePrecedence list) : RulePrecedence list =
    next @ (known |> List.filter (isBetween winner losers >> not))

/// Der Vorrang nach der Wahl.
let chosenPrecedences (choice: RuleChoice) : RulePrecedence list =
    loserIds choice |> List.map (fun loser -> { Winner = choice.Winner.RuleId; Loser = loser })

/// Was „Rückgängig“ am Vorrang wieder herstellt. `None`: es ging nichts hinaus.
let precedenceUndoOf (choice: RuleChoice) : PrecedenceUndo option =
    choice.PrecedenceBefore
    |> Option.map (fun before -> { Winner = choice.Winner.RuleId; Losers = loserIds choice; Previous = before })

/// Der Gewinner eines Konflikts: die Regel, die jede gezeigte mit anderer Kategorie schlägt. `known` sind die Wahlen seit dem
/// Laden der Schlange, sie gehen dem Stand des Servers vor.
let conflictWinner (known: RulePrecedence list) (conflict: EntryRuleConflict) : RuleId option =
    let beats (rule: RuleId) (rival: RuleId) =
        if List.contains { Winner = rule; Loser = rival } known then true
        elif List.contains { Winner = rival; Loser = rule } known then false
        else conflict.Winner = Some rule
    conflict.Rules
    |> List.tryFind (fun rule ->
        conflict.Rules |> List.forall (fun rival -> rival.CategoryId = rule.CategoryId || beats rule.RuleId rival.RuleId))
    |> Option.map (fun rule -> rule.RuleId)

/// Die Regeln eines Konflikts, der Gewinner zuerst.
let conflictRules (known: RulePrecedence list) (conflict: EntryRuleConflict) : ConflictingRule list =
    match conflictWinner known conflict with
    | None -> conflict.Rules
    | Some winner ->
        let first, rest = conflict.Rules |> List.partition (fun rule -> rule.RuleId = winner)
        first @ rest

/// Im Feld „Kategorie“, in Gelb.
let conflictFieldText (rules: ConflictingRule list) : string =
    match rules with
    | [ _; _ ] -> "Zwei Regeln passen"
    | _ -> $"{List.length rules} Regeln passen"

let conflictQuestionText (rules: ConflictingRule list) : string =
    let many = match rules with [ _; _ ] -> "zwei" | _ -> string (List.length rules)
    $"Welche Regel gewinnt? BB merkt es sich für diese {many}."

/// Am Knopf der Regel, die schon gewinnt: ein Tipp auf eine andere dreht den Vorrang um.
let standingText = "gewinnt zurzeit"

let conflictOnlyHereText = "Nur diese Buchung: Kategorie oben wählen."

/// Die Knöpfe der Frage: Kategorie mit heutigem Namen, Regel und die Wahl, die ein Tipp auslöst.
let conflictOptions (categories: YnabCategory list) (conflict: CardConflict) : (string * string * RuleChoice) list =
    conflict.Rules
    |> List.map (fun rule ->
        let category =
            categories
            |> List.tryFind (fun category -> category.Id = rule.CategoryId)
            |> Option.map (fun category -> category.Name)
            |> Option.defaultValue rule.CategoryName
        category, $"Regel „{rule.RuleName}“", choiceOf conflict rule)

/// „„Baumarkt“ gewinnt ab jetzt gegen „Markt“.“
let choiceDoneText (choice: RuleChoice) : string =
    let quoted = losersOf choice |> List.map (fun rule -> $"„{rule.RuleName}“")
    let losers =
        match List.rev quoted with
        | [] -> ""
        | [ only ] -> only
        | last :: others -> String.concat ", " (List.rev others) + " und " + last
    $"„{choice.Winner.RuleName}“ gewinnt ab jetzt gegen {losers}."

let precedenceSavingText = "Vorrang wird gespeichert …"

/// Was der Knopf der Zeile tut: „Rückgängig“ an der ganzen Wahl oder „Erneut“ nur am Vorrang.
type RuleChoiceAct =
    | UndoChoice
    | RetryPrecedence

/// Die Zeile unter dem Feld nach der Wahl: Ton, Satz, Beschriftung und Wirkung des Knopfs, ob gerade etwas läuft. `None`, solange
/// die Kategorie läuft: dann steht die Frage noch da.
type RuleChoiceLine = {
    Tone: FeedbackTone
    Text: string
    Label: string
    Act: RuleChoiceAct
    Running: bool
}

let ruleChoiceLine (choice: RuleChoice) : RuleChoiceLine option =
    let note text running = Some { Tone = FeedbackInfo; Text = text; Label = "Rückgängig"; Act = UndoChoice; Running = running }
    let failed (line: FailureLine) act = Some { Tone = line.Tone; Text = FailureLine.sentence line; Label = "Erneut"; Act = act; Running = false }
    match choice.Step with
    | SettingCategory -> None
    | SavingPrecedence -> note precedenceSavingText true
    | ChoiceDone -> note (choiceDoneText choice) false
    | UndoingPrecedence | UndoingCategory -> note (choiceDoneText choice) true
    | PrecedenceFailed line -> failed line RetryPrecedence
    | ChoiceUndoFailed line -> failed line UndoChoice

// ============================================
// Neuer Preis: der Betrag einer Regel
// ============================================

/// Ein gescheitertes Ändern am Betrag der Regel. Bei einem offenen Konflikt bliebe ein zweiter Versuch derselbe.
type RuleAmountFailure = {
    Tone: FeedbackTone
    Text: string
    CanRetry: bool
}

type RuleAmountStep =
    | AmountOffered
    | ChangingAmount
    | AmountChangeFailed of RuleAmountFailure
    /// `stamp`: Zähler der Sitzung im Durchgehen (`ReviewSession.Clock`), für Taste Z. Im Kassenbuch 0.
    | RuleAmountChanged of stamp: int
    | UndoingAmount
    | AmountUndoFailed of RuleAmountFailure

/// „„Videoabo“ gilt nur bei 8,99 €. Auf 9,99 € ändern?“ an der Buchung, deren Kategorie gerade gewählt wurde.
type RuleAmountOffer = {
    EntryId: Guid
    CategoryId: YnabCategoryId
    /// Die Buchung, zu der das Urteil gehört: nach einer Änderung an Payee, Memo oder Betrag gilt es nicht mehr.
    Subject: RuleSubject
    RuleId: RuleId
    RuleName: string
    OldAmount: Money
    NewAmount: Money
    Step: RuleAmountStep
}

/// Warum der Server den Betrag nicht geändert hat.
type RuleAmountError =
    /// Ein offener Konflikt (`PrecedenceUndecided`), mit dem Satz des Servers.
    | AmountUndecided of sentence: string
    | AmountCallFailed of Client.CallFailure

/// Was am Betrag der Regel hinausgeht: der neue oder, bei „Rückgängig“, wieder der alte.
type RuleAmountMove =
    | ToNewAmount of Money
    | BackToOldAmount of Money

module RuleAmountMove =
    let amount (move: RuleAmountMove) : Money =
        match move with
        | ToNewAmount amount | BackToOldAmount amount -> amount

let ruleAmountRuns (offer: RuleAmountOffer) : bool =
    match offer.Step with
    | ChangingAmount | UndoingAmount -> true
    | AmountOffered | AmountChangeFailed _ | RuleAmountChanged _ | AmountUndoFailed _ -> false

let private amountText (amount: Money) : string = Client.DesignSystem.Money.formatInSentence amount

let ruleAmountAskText (offer: RuleAmountOffer) : string =
    $"„{offer.RuleName}“ gilt nur bei {amountText offer.OldAmount}. Auf {amountText offer.NewAmount} ändern?"

let ruleAmountDoneText (offer: RuleAmountOffer) : string =
    $"„{offer.RuleName}“ gilt jetzt bei {amountText offer.NewAmount}."

/// Nur der Betrag der Regel, alles andere bleibt. Der gewünschte Betrag geht ganz hinaus, ein zweiter Versuch ist derselbe.
let ruleAmountChange (ruleId: RuleId) (amount: Money) : RuleChange =
    { Id = ruleId
      Name = None
      Pattern = None
      PatternType = None
      TargetField = None
      CategoryId = None
      PayeeOverride = PayeeOverrideChange.Keep
      Amount = RuleAmountChange.Set amount
      Enabled = None
      Precedence = [] }

let ruleAmountLine (move: RuleAmountMove) (error: RuleAmountError) : FailureLine =
    let refused, unclear =
        match move with
        | ToNewAmount _ -> "Betrag nicht geändert", "der Betrag geändert ist"
        | BackToOldAmount _ -> "Betrag nicht zurückgesetzt", "der Betrag zurückgesetzt ist"
    match error with
    | AmountUndecided sentence -> { Tone = FeedbackError; Title = refused; Reason = sentence }
    | AmountCallFailed failure -> FailureLine.ofFailure refused unclear failure

/// Was am Angebot steht. Der Satz des Servers zu einem offenen Konflikt hat selbst einen Doppelpunkt, deshalb trennt dort ein Punkt.
let ruleAmountFailure (move: RuleAmountMove) (error: RuleAmountError) : RuleAmountFailure =
    let line = ruleAmountLine move error
    match error with
    | AmountUndecided sentence -> { Tone = line.Tone; Text = $"{line.Title}. {sentence}"; CanRetry = false }
    | AmountCallFailed _ -> { Tone = line.Tone; Text = FailureLine.sentence line; CanRetry = true }
