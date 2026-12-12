module Components.BankConnectionBadge

open Elmish
open Feliz
open Shared.Domain
open Client
open Client.DesignSystem

// Der Stand der Bankverbindung als `Badge`, für Einstellungen und das Sheet „Abrufen“. Persistenter Status
// gehört laut Styleguide in ein Badge, nie in einen Toast.

/// Liest den Stand, lesend und deshalb über `Retry.reading`.
let load (toMsg: Result<BankConnectionStatus, string> -> 'msg) : Cmd<'msg> =
    Cmd.OfAsync.either
        (Retry.reading Api.sync.getBankConnectionStatus)
        ()
        (Ok >> toMsg)
        (fun ex -> Error ex.Message |> toMsg)

let label (status: BankConnectionStatus) : string =
    match status with
    | BankConnected -> "Verbunden"
    | BankChallengePending -> "TAN offen"
    | BankDisconnected -> "Nicht verbunden"

/// Was der Stand für den nächsten Sync bedeutet.
let nextSyncHint (status: BankConnectionStatus) : string =
    match status with
    | BankConnected -> "Nächster Abruf ohne TAN"
    | BankChallengePending -> "Push-TAN wartet auf Bestätigung"
    | BankDisconnected -> "Nächster Abruf braucht eine TAN"

/// Die Push-TAN steht in der Karte Comdirect und im Sheet „Abrufen“ mit demselben Text und demselben Knopf
/// (`ErrorDisplay.noticeWithLead`, Styleguide §8, banking-import-kqj13).
let tanLead = "Push-TAN bestätigen."

let tanText = "Öffne die Comdirect-App und gib den Zugriff frei."

let tanConfirmText = "Ich habe bestätigt"

/// Für einen Stand, den der Client nicht lesen konnte: das ist eine eigene Aussage, keine leere Stelle.
let unreadableHint = "Stand der Bankverbindung nicht lesbar"

/// Der Hinweis zum Stand neben dem Badge: der nächste Sync, "nicht lesbar" bei einem Lesefehler,
/// nichts solange der Stand lädt.
let hintFor (status: Types.RemoteData<BankConnectionStatus>) : string option =
    match status with
    | Types.Success current -> Some (nextSyncHint current)
    | Types.Failure _ -> Some unreadableHint
    | Types.NotAsked
    | Types.Loading -> None

let unreadable () : ReactElement = Badge.neutral "Stand unbekannt"

let view (status: BankConnectionStatus) : ReactElement =
    match status with
    | BankConnected -> Badge.success (label status)
    | BankChallengePending -> Badge.warning (label status)
    | BankDisconnected -> Badge.neutral (label status)
