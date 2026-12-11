/// Die eine Entscheidung „YNAB-Ziel aktiv“ (ADR 0112 Punkt 1, ledger-p4n7c). Bis Etappe 4 Punkt 7 ist das Ziel
/// aktiv, wenn Token und Standard-Budget in den Einstellungen gesetzt sind und nicht leer oder nur aus Leerzeichen
/// bestehen. Ohne Ziel schreiben die Befehle nur in BB. Punkt 7 hängt die Entscheidung an den Schalter „ohne YNAB“.
module Server.YnabTarget

open System
open Shared.Domain

/// Schlüssel der Einstellung mit dem YNAB-Token.
[<Literal>]
let TokenSettingKey = "ynab_token"

/// Schlüssel der Einstellung mit dem Standard-Budget.
[<Literal>]
let BudgetSettingKey = "ynab_default_budget_id"

/// Das aktive YNAB-Ziel: Token und Budget, an die ein Push geht.
type YnabTarget = { Token: string; Budget: YnabBudgetId }

/// Die Entscheidung selbst, rein: beide Werte gesetzt und nicht leer oder nur Leerzeichen, sonst `None`.
let decide (tokenOpt: string option) (budgetOpt: string option) : YnabTarget option =
    match tokenOpt, budgetOpt with
    | Some token, Some budget when not (String.IsNullOrWhiteSpace token) && not (String.IsNullOrWhiteSpace budget) ->
        Some { Token = token; Budget = YnabBudgetId budget }
    | _ -> None

/// Token und Budget roh aus den Einstellungen, für Stellen, die beide Werte selbst brauchen (Einstellungsseite,
/// Übernahme im Hintergrund).
let settingsWith (setting: string -> Async<string option>) : Async<string option * string option> =
    async {
        let! tokenOpt = setting TokenSettingKey
        let! budgetOpt = setting BudgetSettingKey
        return tokenOpt, budgetOpt
    }

/// Liest die Einstellungen und entscheidet (`decide`).
let readWith (setting: string -> Async<string option>) : Async<YnabTarget option> =
    async {
        let! tokenOpt, budgetOpt = settingsWith setting
        return decide tokenOpt budgetOpt
    }

/// Ist ein YNAB-Ziel aktiv (`readWith`)? Für Lesesichten, die nur den Fall „mit oder ohne Ziel“ unterscheiden
/// (Historie: fehlendes Ergebnis heißt „geschrieben“, budgeting-h4r7n). Das Kassenbuch liest es über
/// `Api.ynabTargetActive`, dessen Wortlaut der Struktur-Wächter festhält.
let activeWith (setting: string -> Async<string option>) : Async<bool> =
    async {
        let! target = readWith setting
        return target.IsSome
    }
