/// Die eine Entscheidung „YNAB-Ziel aktiv“ (ADR 0112 Punkt 1, ledger-p4n7c). Das Ziel ist aktiv, wenn Token und
/// Standard-Budget in den Einstellungen gesetzt sind und nicht leer oder nur aus Leerzeichen bestehen und BB nicht
/// „ohne YNAB“ läuft (Etappe 4 Punkt 7, ynab-sync-t62zr). Die Entscheidung trifft `explain` (rein, mit Grund), gelesen
/// über `resolveWith` und `readWith`. Ohne Ziel schreiben die Befehle nur in BB, und keine Stelle ruft YNAB.
module Server.YnabTarget

open System
open Shared.Domain

/// Schlüssel der Einstellung mit dem YNAB-Token.
[<Literal>]
let TokenSettingKey = "ynab_token"

/// Schlüssel der Einstellung mit dem Standard-Budget.
[<Literal>]
let BudgetSettingKey = "ynab_default_budget_id"

/// Schlüssel der Einstellung „ohne YNAB seit“ (ynab-sync-t62zr): der Zeitpunkt des Umschaltens in UTC (ISO 8601).
/// Einmal gesetzt, nie zurückgesetzt; jeder Wert, der nicht leer ist, gilt als gesetzt. Gesetzt hat ihn das Umschalten
/// in den Einstellungen (ynab-sync-f21nv), das mit ynab-sync-km6rx entfallen ist; seitdem schreibt ihn keine Stelle
/// mehr, der Server liest ihn bis ynab-sync-h9s8f weiter. Unverschlüsselt gespeichert, der Spiegel liest ihn über
/// `getPlainInTransaction`.
[<Literal>]
let WithoutYnabSettingKey = "without_ynab_since"

/// Der feste Satz, mit dem eine Stelle antwortet, die ohne YNAB nichts zu tun hat (Spiegel, Budget-Liste,
/// Verbindungstest, Befehle nur für YNAB).
[<Literal>]
let WithoutYnabText = "BB läuft ohne YNAB."

/// Das aktive YNAB-Ziel: Token und Budget, an die ein Push geht.
type YnabTarget = { Token: string; Budget: YnabBudgetId }

/// Warum es kein Ziel gibt. `WithoutYnab` geht vor: mit dem Schalter zählen Token und Budget nicht mehr.
[<RequireQualifiedAccess>]
type NoTarget =
    | WithoutYnab
    | TokenMissing
    | BudgetMissing

let private isBlank (value: string option) : bool =
    value |> Option.forall String.IsNullOrWhiteSpace

/// Läuft BB ohne YNAB? Ja, sobald die Einstellung „ohne YNAB seit“ einen Wert hat, der nicht leer ist.
let isWithoutYnab (withoutYnabSince: string option) : bool = not (isBlank withoutYnabSince)

/// Die Entscheidung selbst, rein, mit Grund: mit „ohne YNAB“ nie ein Ziel, sonst beide Werte gesetzt und nicht leer
/// oder nur Leerzeichen. Fehlt beides, nennt sie den Token.
let explain (tokenOpt: string option) (budgetOpt: string option) (withoutYnabSince: string option) : Result<YnabTarget, NoTarget> =
    if isWithoutYnab withoutYnabSince then Error NoTarget.WithoutYnab
    else
        match tokenOpt, budgetOpt with
        | Some token, Some budget when not (String.IsNullOrWhiteSpace token) && not (String.IsNullOrWhiteSpace budget) ->
            Ok { Token = token; Budget = YnabBudgetId budget }
        | token, _ when isBlank token -> Error NoTarget.TokenMissing
        | _ -> Error NoTarget.BudgetMissing

/// Token und Budget roh aus den Einstellungen, nur für die Entscheidung hier. Über ein Ziel entscheidet nur
/// `resolveWith` (ynab-sync-t62zr: keine Stelle außerhalb liest beide Werte roh, um selbst zu entscheiden).
let private settingsWith (setting: string -> Async<string option>) : Async<string option * string option> =
    async {
        let! tokenOpt = setting TokenSettingKey
        let! budgetOpt = setting BudgetSettingKey
        return tokenOpt, budgetOpt
    }

/// Läuft BB ohne YNAB (`isWithoutYnab` auf der Einstellung „ohne YNAB seit“)?
let withoutYnabWith (setting: string -> Async<string option>) : Async<bool> =
    async {
        let! since = setting WithoutYnabSettingKey
        return isWithoutYnab since
    }

/// Der Schalter „ohne YNAB“ aus dem echten Einstellungsspeicher (`withoutYnabWith` auf `Persistence.Settings`). Die
/// Lese-Endpoints und Befehle des Kassenbuchs fragen ihn für die Wörter der Löschgründe (ledger-k2p9w): vor dem
/// Umschalten heißt eine vom Spiegel gesehene Löschung „in YNAB gelöscht“, danach „gelöscht“.
let withoutYnabNow () : Async<bool> = withoutYnabWith Persistence.Settings.getSetting

/// Liest die drei Einstellungen und entscheidet mit Grund (`explain`).
let resolveWith (setting: string -> Async<string option>) : Async<Result<YnabTarget, NoTarget>> =
    async {
        let! tokenOpt, budgetOpt = settingsWith setting
        let! since = setting WithoutYnabSettingKey
        return explain tokenOpt budgetOpt since
    }

/// Liest die Einstellungen und entscheidet (`resolveWith`), ohne Grund.
let readWith (setting: string -> Async<string option>) : Async<YnabTarget option> =
    async {
        let! resolved = resolveWith setting
        return Result.toOption resolved
    }

/// Der Token für Stellen, die kein Budget brauchen (Budget-Liste und Verbindungstest der Einstellungen): mit „ohne
/// YNAB“ `Error WithoutYnab`, ohne Token `Error TokenMissing`. Ein Token, der leer ist oder nur aus Leerzeichen
/// besteht, zählt wie in `explain` als fehlend.
let tokenWith (setting: string -> Async<string option>) : Async<Result<string, NoTarget>> =
    async {
        match! withoutYnabWith setting with
        | true -> return Error NoTarget.WithoutYnab
        | false ->
            match! setting TokenSettingKey with
            | Some token when not (String.IsNullOrWhiteSpace token) -> return Ok token
            | _ -> return Error NoTarget.TokenMissing
    }

/// Ist ein YNAB-Ziel aktiv (`readWith`)? Für Lesesichten, die nur den Fall „mit oder ohne Ziel“ unterscheiden
/// (Historie: fehlendes Ergebnis heißt „geschrieben“, budgeting-h4r7n). Das Kassenbuch liest es über
/// `Api.ynabTargetActive`, dessen Wortlaut der Struktur-Wächter festhält.
let activeWith (setting: string -> Async<string option>) : Async<bool> =
    async {
        let! target = readWith setting
        return target.IsSome
    }
