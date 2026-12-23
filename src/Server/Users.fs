/// Die Nutzer von BudgetBuddy und der Urheber einer Entscheidung (Context `infrastructure`). Nutzer sind Zustand
/// (ADR 0083): Tabelle `users`, ohne Anmeldung, Rechte und Passwort. Ereignisse tragen nur die Id (`events.actor_ref`).
/// Hier stehen die reinen Teile, die Tabelle liegt in `Server.UserStore`.
module Server.Users

open System
open Shared.Domain

/// Romans feste Id. Sie steht in gespeicherten Ereignissen und ändert sich nie. Ereignisse `UserInBb` ohne
/// `actor_ref` (vor infrastructure-dt2ta) lesen sich als Roman.
let romanUserId = UserId (Guid.Parse "b412cbb3-71d9-42f3-b056-27f65f6c3ca5")

/// Lenas feste Id. Sie ändert sich nie.
let lenaUserId = UserId (Guid.Parse "3b47f286-bb2c-4168-9c40-9094c6c9392b")

/// Wer wann entschieden hat. Jeder Befehl, der eine Entscheidung als Ereignis festhält, bekommt sie als Parameter.
type Decision = {
    /// Der Zeitpunkt in UTC.
    At: DateTime
    User: UserId
}

/// Die Nutzer-Id als Text für `users.user_id` und `events.actor_ref` (Format `D`).
let userIdText (UserId id) : string = id.ToString "D"

/// Der Nutzer hinter der Referenz einer Entscheidung `UserInBb`: ohne Referenz Roman, sonst die gespeicherte Id. Gilt in
/// Kassenbuch und Budget.
let userOfReference (reference: string option) : Result<UserId, string> =
    match reference with
    | None -> Ok romanUserId
    | Some id ->
        match Guid.TryParse id with
        | true, guid -> Ok (UserId guid)
        | false, _ -> Error $"Actor 'UserInBb' mit ungültiger Nutzer-Id gespeichert: '{id}'"

/// Der Nutzer aus dem Text des Headers `X-BB-User`, sofern BB ihn kennt. Ohne, mit unlesbarem oder unbekanntem Wert
/// `None`.
let userOfHeader (users: User list) (header: string option) : UserId option =
    header
    |> Option.bind (fun text ->
        match Guid.TryParse text with
        | true, id -> Some (UserId id)
        | false, _ -> None)
    |> Option.filter (fun id -> users |> List.exists (fun user -> user.Id = id))

/// Die heutigen Namen je Nutzer, für Historie und Herkunft.
type UserNames = Map<UserId, string>

let userNames (users: User list) : UserNames =
    users |> List.map (fun user -> user.Id, user.Name) |> Map.ofList

/// Der heutige Name eines Nutzers. Nutzer werden nie gelöscht, „Unbekannt“ steht nur bei einer Id aus einem fremden
/// Datenbankstand.
let nameOrUnknown (names: UserNames) (user: UserId) : string =
    Map.tryFind user names |> Option.defaultValue "Unbekannt"
