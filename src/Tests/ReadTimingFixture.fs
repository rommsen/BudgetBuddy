/// Baustein für die Tests der Ladezeit-Zeile (budgeting-j0n8b): die erlaubte Form eines Paars und das Zerlegen einer
/// Zeile. Genutzt von `BudgetWithoutYnabTests` (Handler mit eigener Datenbank) und `BudgetReadTimingTests` (rein und
/// über `budgetApiWith`).
module Tests.ReadTimingFixture

open System.Text.RegularExpressions

[<Literal>]
let LinePrefix = "Budget-Ladezeit: "

/// Die erlaubte Form eines Paars `schlüssel=wert`: Zahl, Monatsschlüssel oder eines der festen Wörter. Ein Betrag mit
/// Komma, ein Name oder eine Id passt nicht.
let pairShape =
    Regex("^[a-z_]+=([0-9]+|[0-9]{4}-[0-9]{2}-[0-9]{2}|ok|fehler|ausnahme|ja|nein|ungültig|get[A-Za-z]+)$")

/// Die Paare einer Zeile, ohne Präfix.
let pairsOf (line: string) : string list =
    line.Substring(LinePrefix.Length).Split(' ') |> List.ofArray
