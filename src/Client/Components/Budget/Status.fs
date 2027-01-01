/// Der Budgetstatus eines Monats in einem Wort (design-system-de2yr). Buddys Gesicht zeigt den des laufenden Monats.
module Components.Budget.Status

open Shared.Budgeting

type BudgetStatus =
    /// Nichts überzogen, kein Target offen. Auch mit Geld in Zu verteilen.
    | StatusGreen
    /// Etwas ist überzogen, Zu verteilen reicht dafür, oder einem Target fehlt noch Geld. Auch, wenn erst die erwarteten
    /// Einnahmen das Minus decken (budgeting-wht0m).
    | StatusYellow
    /// Zu verteilen ist im Minus oder deckt das Überzogene nicht, auch nicht mit den erwarteten Einnahmen.
    | StatusRed

/// Die Überziehung des Monats, negativ oder 0. Ohne BBs Kette (`MonthOverspent = None`) die Summe der negativen Verfügbar.
let private overspent (month: BudgetMonth) : decimal =
    match month.MonthOverspent with
    | Some sum -> sum.Amount
    | None -> month.Groups |> List.collect (fun g -> g.Categories) |> List.sumBy (fun c -> min 0m c.Available.Amount)

/// Zu verteilen enthält die offene Überziehung des laufenden Monats noch nicht (ADR 0107), beides zählt nicht doppelt.
/// Grenze: eine gekommene Einnahme ohne Kategorie steht in `OpenExpectedIncome` und verdeckt zugleich Ausgaben ohne Kategorie
/// in der Überziehung (dort zählt nur das Netto). Bis sie kategorisiert ist, kann der Status gelb statt rot sein (`budgeting-h9c3w`).
let budgetStatus (month: BudgetMonth) : BudgetStatus =
    let overspent = overspent month
    let targetOpen (c: BudgetCategory) = Month.targetUnderfunded c |> Option.exists (fun missing -> missing.Amount > 0m)
    match minusVerdict month.OpenExpectedIncome (month.ToBeBudgeted.Amount + overspent) with
    | UncoveredMinus -> StatusRed
    | CoveredMinus _ -> StatusYellow
    | NoMinus ->
        if overspent < 0m || month.Groups |> List.exists (fun g -> g.Categories |> List.exists targetOpen) then StatusYellow
        else StatusGreen
