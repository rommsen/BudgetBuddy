/// Das Panel der Budget-Seite ohne gewählte Kategorie (budgeting-me13q, Skizze „Auge führen“, „Budget am PC, nichts
/// gewählt“): Monat, vier Summen (`Month.monthTotals`) und „Braucht dich“. Reine Regeln: welche Zeilen in „Braucht dich“
/// stehen und was ein Klick auf eine Kategorie-Zeile tut. Die View ruft sie nur auf.
module Components.Budget.PanelOverview

open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.Moves
open Components.Budget.Inspector
open Components.Budget.MonthStart

/// Höchstens so viele Kategorie-Zeilen, sobald Kategorien mit „fehlt“ dazukommen (Festlegung R4): überzogene stehen
/// immer alle da.
[<Literal>]
let MaxCategoryRows = 5

/// Eine Zeile in „Braucht dich“.
type NeedsYouRow =
    /// Überzogen: Verfügbar unter 0, rechts Verfügbar mit Minus in Rot.
    | NeedsOverdrawn of category: BudgetCategory
    /// „<n> Buchung(en) ohne Kategorie“ im laufenden Monat (budgeting-hv4t8, R4): rechts das Minus ohne Kategorie in Rot.
    | NeedsUncategorized of count: int * amount: Money * month: string
    /// Fehlt: Fehlbetrag zum Target ohne Minus (`listStatus`), rechts der Fehlbetrag in Gelb.
    | NeedsMissing of category: BudgetCategory * missing: Money
    /// „Alle <n> mit Fehlbetrag ›“: es bleiben Kategorien mit „fehlt“ übrig; n zählt wie der Filter Fehlt.
    | NeedsAllMissing of count: int
    /// „Targets prüfen“ mit der Zahl der Hinweise.
    | NeedsTargetCheck of count: int

/// Die Zeilen von „Braucht dich“ in der Reihenfolge der Liste: zuerst jede überzogene Kategorie, im laufenden Monat dann
/// die Buchungen ohne Kategorie, wenn ihr Minus die Überziehung mitträgt (budgeting-hv4t8, R4), dann Kategorien mit
/// „fehlt“, bis zusammen `MaxCategoryRows` Kategorie-Zeilen stehen; bleiben Kategorien mit „fehlt“ übrig, folgt
/// „Alle <n> mit Fehlbetrag ›“. Zuletzt „Targets prüfen“, wenn die Zahl der Hinweise bekannt und über 0 ist und der Monat
/// nicht vergangen ist (ohne bekannte Monatsart nicht). Ohne offenen Punkt `[]`.
let needsYou (kind: MonthKind option) (hints: CheckHints) (month: BudgetMonth) : NeedsYouRow list =
    let statuses = month.Groups |> List.collect (fun g -> g.Categories) |> List.map (fun c -> c, listStatus c)
    let overdrawn =
        statuses
        |> List.choose (fun (c, status) ->
            match status with
            | Overdrawn -> Some (NeedsOverdrawn c)
            | Missing _
            | NoStatus -> None)
    let missing =
        statuses
        |> List.choose (fun (c, status) ->
            match status with
            | Missing amount -> Some (NeedsMissing (c, amount))
            | Overdrawn
            | NoStatus -> None)
    let room = max 0 (MaxCategoryRows - overdrawn.Length)
    let shownMissing = missing |> List.truncate room
    let allMissing =
        if missing.Length > shownMissing.Length then [ NeedsAllMissing (filterCount MissingOnly month.Groups) ] else []
    let check =
        match kind, hints with
        | Some kind, HintsKnown n when n > 0 && kind <> PastMonth -> [ NeedsTargetCheck n ]
        | _ -> []
    let uncategorized =
        match kind, month.MonthOverspentParts with
        | Some CurrentMonth, Some parts when parts.Uncategorized.Amount < 0m ->
            [ NeedsUncategorized (parts.UncategorizedCount, parts.Uncategorized, month.Month) ]
        | _ -> []
    overdrawn @ uncategorized @ shownMissing @ allMissing @ check

/// „Braucht dich“ zum Zustand der Seite: geladener Monat, seine Art und die Hinweise der Prüfung, wie die Zeile
/// Monatserster sie liest. Ohne geladenen Monat `[]`.
let needsYouOf (model: Model) : NeedsYouRow list =
    match model.Month with
    | Success month -> needsYou (displayedMonthKind model) (hintsOf model.MonthStartCheck) month
    | _ -> []

/// Klick auf eine Kategorie-Zeile in „Braucht dich“: wählt die Kategorie mit Tab Geld im Modus Zuweisen, wie die erste
/// Zeile bei „Überzogene decken“, ohne den Filter zu ändern, und klappt ihre Gruppe auf. Während eines Monatswechsels
/// tut er nichts: die Zeile stammte aus dem alten Monat.
let selectNeedsYouCategory (categoryId: System.Guid) (model: Model) : Model =
    if monthChanging model then
        model
    else
        selectCategory categoryId { expandGroupOf categoryId model with Tab = MoneyTab }
        |> syncMoneyTab
        |> switchMode AssignMode

/// Was ein Klick auf eine Zeile in „Braucht dich“ schickt: eine Kategorie-Zeile (überzogen oder fehlt) wählt die
/// Kategorie (`selectNeedsYouCategory`), die Buchungen ohne Kategorie öffnen das Kassenbuch mit Chip „Ohne Kategorie“ und
/// dem Monat (wie die Ursache in der Erklärung), „Alle <n> mit Fehlbetrag“ setzt den Filter Fehlt, „Targets prüfen“ öffnet die
/// Seite der Prüfung. Die View ruft nur das auf.
let needsYouRowMsg (row: NeedsYouRow) : Msg =
    match row with
    | NeedsOverdrawn c -> NeedsYouCategoryClicked c.Id
    | NeedsUncategorized (_, _, month) -> CauseClicked (Components.Budget.Overspent.UncategorizedInLedger month)
    | NeedsMissing (c, _) -> NeedsYouCategoryClicked c.Id
    | NeedsAllMissing _ -> SelectFilter MissingOnly
    | NeedsTargetCheck _ -> OpenTargetCheck
