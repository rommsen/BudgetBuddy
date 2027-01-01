module Components.BankConnectionBadge

open Elmish
open Feliz
open Shared.Domain
open Client
open Client.DesignSystem

// Der Stand der Bankverbindung als `Badge`, für Einstellungen und das Sheet „Abrufen“. Persistenter Status
// gehört laut Styleguide in ein Badge, nie in einen Toast. Dazu je Bank die Frage, ob sie eingerichtet ist.

/// Liest den Stand, lesend und deshalb über `Retry.reading`.
let load (toMsg: Result<BankConnectionStatus, string> -> 'msg) : Cmd<'msg> =
    Cmd.OfAsync.either
        (Retry.reading Api.sync.getBankConnectionStatus)
        ()
        (Ok >> toMsg)
        (fun ex -> Error (Retry.failureText ex) |> toMsg)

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

let unreadable () : ReactElement = Badge.neutral "Stand unbekannt"

/// Eingerichtet heißt wie beim Abruf auf dem Server: Client-ID, Secret, Benutzer, PIN und Konto-Id gesetzt. Rein.
let comdirectSetUp (settings: ComdirectSettingsView) : bool =
    settings.HasClientId && settings.HasClientSecret && settings.HasUsername && settings.HasPassword
    && (settings.AccountId |> Option.exists (fun id -> id.Trim() <> ""))

/// Kennung, PIN und mindestens ein Importkonto oder Depot: nur dann ruft BB bei der ING etwas ab. Der Kopf der Karte ING und
/// der Untertitel des Sheets „Abrufen“ fragen hier; den FinTS-Dienst des Servers prüfen beide selbst. Rein.
let ingSetUp (ing: IngSettingsView) : bool =
    ing.HasUser && ing.HasPin && not (ing.Accounts.IsEmpty && ing.Depots.IsEmpty)

/// Wie `ingSetUp` für Consors: Kennung, PIN und das Depot. Rein.
let consorsSetUp (consors: ConsorsSettingsView) : bool =
    consors.HasUser && consors.HasPin && consors.Depot.IsSome

/// Die Farbe der Plakette: verbunden grün, TAN offen gelb. „Nicht verbunden“ ist gelb, wenn Comdirect eingerichtet ist
/// (der nächste Abruf braucht dich), ohne Einrichtung grau, ein Stand ohne Wertung (ADR 0087). Rein.
let tone (status: BankConnectionStatus) (setUp: bool) : Badge.BadgeVariant =
    match status with
    | BankConnected -> Badge.Success
    | BankChallengePending -> Badge.Warning
    | BankDisconnected when setUp -> Badge.Warning
    | BankDisconnected -> Badge.Neutral

/// `setUp`: ist Comdirect eingerichtet (`comdirectSetUp`)?
let view (setUp: bool) (status: BankConnectionStatus) : ReactElement =
    Badge.view { Badge.defaultProps with Text = label status; Variant = tone status setUp }
