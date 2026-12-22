/// Die Budget-Achse für Tests der Kassenbuch-Ansicht (ledger-hhgab): die Funktionen der Ansicht fragen je Konto, ob es
/// im Budget steht (`accountOnBudget`).
[<AutoOpen>]
module BudgetAxisFixture

open System

/// Jedes Konto steht im Budget.
let inBudget : Guid -> bool = fun _ -> true

/// Jedes Konto steht außerhalb des Budgets.
let outsideBudget : Guid -> bool = fun _ -> false
