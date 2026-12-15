module Components.Settings.Types

open System
open Shared.Domain
open Types

/// Which settings section is being edited
type SettingsSection = | YnabSection | ComdirectSection | SyncSection | LenaSection | IngSection

/// Der Anzeigename einer YNAB-Flag-Farbe in der Einstellung "Lena fragen" (ADR 0056, Punkt 1).
let lenaFlagColorLabel (color: string) : string =
    match color with
    | "red" -> "Rot"
    | "orange" -> "Orange"
    | "yellow" -> "Gelb"
    | "green" -> "Grün"
    | "blue" -> "Blau"
    | "purple" -> "Violett"
    | other -> other

/// Die Farbe, die das Auswahlfeld beim Laden vorbelegt: die gespeicherte, sonst der Vorschlag
/// (Farbe der jüngsten gespiegelten Buchung mit Flag-Name "Lena"), sonst keine. Ein Vorschlag
/// gilt erst, wenn Roman ihn speichert (ADR 0056, Punkt 1). Rein, testbar ohne Proxy.
let lenaFlagColorPreselection (settings: LenaFlagSettings) : string option =
    settings.SavedColor |> Option.orElse settings.SuggestedColor

/// Welches Element von „Automatisch abrufen“ ein Speichern ausgelöst hat. Dort steht eine Ablehnung (§5).
type AutoFetchControl =
    | AutoFetchSwitch
    | AutoFetchIntervalField

/// Welches Speichern der Karte Sync-Einstellungen läuft. Beide schreiben alle drei Werte (`saveSyncSettings`), deshalb
/// läuft höchstens eines zur Zeit: das spätere überschriebe das frühere mit dem alten Stand (banking-import-bf3v9).
type SyncSaveCall =
    /// „Automatisch abrufen“: Schalter oder Intervall.
    | SavingAutoFetch
    /// „Einstellungen speichern“: die Tage.
    | SavingDays

/// Warum ein Speichern nicht gelang: der Server lehnte ab, oder seine Antwort fehlt (Transportfehler). Fehlt die
/// Antwort, kann gespeichert sein; der Satz sagt das (banking-import-bf3v9).
[<RequireQualifiedAccess>]
type SaveFailure =
    | Refused of SettingsError
    | AnswerMissing of reason: string

/// Ein Feld, das beim Ändern selbst speichert. „✓ Gespeichert“ und Fehler stehen darunter (banking-import-vwhfm).
type SettingsField =
    | DefaultBudgetField
    | DefaultAccountField
    | QuickAddAccountField
    | AutoFetchField of AutoFetchControl

/// Wo eine Rückmeldung der Einstellungen steht (Regel R3, ADR 0098): auf allen Breiten am Ort, nie als Toast.
type FeedbackPlace =
    /// „✓ Gespeichert“ im Kopf der Karte statt der Statusanzeige, nach dem Speichern eines Formulars.
    | CardHead of SettingsSection
    /// Fehler beim Speichern eines Formulars: unter dem Feld (Comdirect: über „Zugangsdaten speichern“).
    | FormField of SettingsSection
    /// Unter einem Feld, das selbst speichert.
    | Field of SettingsField
    /// Unter „Verbindung testen“ der Karte YNAB, in Lesen und Bearbeiten.
    | YnabTestResult
    /// Im Block Bankverbindung, in Lesen und Bearbeiten.
    | BankBlock
    /// Karte ING, Lesen: die Zeile „✓ …“ über „Bearbeiten“ und „Verbindung testen“ (Skizze ING, Board 1).
    | IngLine
    /// Karte ING: ein gescheiterter Verbindungstest, rot im Block der Karte.
    | IngTestBlock

/// Gelungen (Erfolgsrolle), gescheitert (rot) oder mit unsicherem Ausgang (gelb, die Antwort des Servers fehlt,
/// banking-import-gjm4f); der Text steht fertig darin.
[<RequireQualifiedAccess>]
type SettingsNote =
    | Done of string
    | Failed of string
    | Uncertain of string

/// Warum der letzte Lauf des Umschaltens auf „ohne YNAB“ nicht umgeschaltet hat (ynab-sync-f21nv).
[<RequireQualifiedAccess>]
type LeaveFailure =
    /// Die Antwort des Servers (`LastMirrorFailed` oder `NotSwitched`).
    | Refused of LeaveYnabError
    /// Die Antwort ging unterwegs verloren: ob umgeschaltet ist, weiß BB nicht.
    | AnswerMissing

/// Warum das letzte „Trennen“ der Karte Comdirect nicht sicher getrennt hat (banking-import-fw53m), wie `LeaveFailure`.
[<RequireQualifiedAccess>]
type DisconnectFailure =
    /// Der Server lehnte ab; der Satz steht fertig darin (`bankDisconnectErrorText`).
    | Refused of reason: string
    /// Die Antwort ging unterwegs verloren: ob getrennt ist, weiß BB nicht.
    | AnswerMissing

/// „Bank trennen“ der Karte Comdirect: bereit (mit dem Grund des letzten gescheiterten Laufs) oder der Lauf.
type BankDisconnectState =
    | DisconnectReady of failure: DisconnectFailure option
    | DisconnectRunning

/// Umschalten auf „ohne YNAB“ in der Karte YNAB Verbindung (ynab-sync-f21nv), wie „Bank trennen“ der Karte Comdirect:
/// der Knopf, die Rückfrage, der Lauf auf dem Knopf. `failure` ist der Grund des letzten gescheiterten Laufs; nur nach
/// `LastMirrorFailed` heißt der Knopf „Ohne letzten Abgleich umschalten“, und der nächste Lauf geht ohne letzten
/// Spiegel-Lauf.
type LeaveYnabState =
    | LeaveReady of failure: LeaveFailure option
    | LeaveAsking of failure: LeaveFailure option
    | LeaveRunning of withLastMirror: bool
    /// Gerade umgeschaltet: der Zeitpunkt (UTC) und die Kategorien und Gruppen, die aktiv blieben. Steht nur bis zum
    /// nächsten Laden der Seite.
    | LeaveDone of since: DateTime * stayed: StayedActive list

/// Was nach einem Speichern kurz leuchtet.
type FlashTarget =
    /// Die geänderte Zeile im Lesen-Modus der Karte.
    | SectionRow of SettingsSection
    /// Die Zeile „Bankverbindung“ mit der Plakette.
    | BankRow

/// Ein Aufruf der Karte ING. Solange einer läuft, startet keiner der drei (ein Anmeldeversuch zur Zeit, ADR 0102
/// Punkt 6), und „Bearbeiten“ ist gesperrt.
type IngCall =
    | IngSavingCredentials
    | IngTesting
    | IngSavingAccounts

/// Wo ein Fehler beim Speichern der Karte ING steht (§5: am Feld).
type IngFaultPlace =
    /// Unter dem Feld „Benutzername (Zugangsnummer)“.
    | IngUserIdField
    /// Unter dem Feld „Passwort“.
    | IngPinField
    /// Über „Zugangsdaten speichern“: ein Fehler ohne Feld (Schlüssel fehlt, Datenbank).
    | IngCredentialsForm
    /// Im Block des Kontos mit dieser IBAN.
    | IngAccountChoice of iban: string
    /// Über „Konten speichern“: ein Fehler ohne Konto (Höchstzahl, Datenbank).
    | IngAccountsForm

/// Ein Konto der ING in „Konten für den Import“ (nach einem gelungenen Verbindungstest).
type IngAccountDraft = {
    Iban: string
    ProductName: string
    /// Häkchen „importieren“.
    Chosen: bool
    /// Die YNAB-Konto-Id als Text, "" ohne Wahl.
    YnabAccountId: string
    StartDate: DateTime option
    /// Der Stichtag ist ungültig getippt („31.02.2026“): das Feld zeigt den Fehlerzustand, `StartDate` bleibt der letzte
    /// gültige Wert, und „Konten speichern“ ist gesperrt, solange das Konto gewählt ist (`ingAccountsSaveLocked`).
    StartDateInvalid: bool
}

/// Settings-specific model state
type Model = {
    Settings: RemoteData<AppSettingsView>
    /// Die Seite soll die Karte ING ins Bild rollen, sobald sie steht: Ziel des Eintrags „ING-Abruf gesperrt“ in „Zu tun“
    /// (banking-import-kxjj1), und „Bearbeiten“ der Karte ING, damit das Formular samt Knopfpaar im Bild steht
    /// (banking-import-gc66m). Die Karte setzt es nach dem Rollen zurück (`IngCardRevealed`).
    RevealIngCard: bool
    YnabBudgets: RemoteData<YnabBudgetWithAccounts list>

    // Form inputs
    YnabTokenInput: string
    ComdirectClientIdInput: string
    ComdirectClientSecretInput: string
    ComdirectUsernameInput: string
    ComdirectPasswordInput: string
    ComdirectAccountIdInput: string
    SyncDaysInput: int

    // Automatisch abrufen (banking-import-t4raw, ADR 0093 Punkt 9): Schalter und Intervall speichern sofort.
    // Solange gespeichert wird, sind beide gesperrt; eine Ablehnung setzt beide auf den gespeicherten Stand
    // zurück und steht am Element, das gespeichert hat.
    AutoFetchEnabledInput: bool
    AutoFetchIntervalInput: int
    /// Das laufende Speichern der Karte Sync-Einstellungen, „Automatisch abrufen“ oder die Tage.
    SyncSave: SyncSaveCall option

    /// Die eine Rückmeldung der Seite, bis zur nächsten Aktion (`isNextAction`) oder bis man die Seite verlässt.
    Feedback: (FeedbackPlace * SettingsNote) option
    /// Was gerade leuchtet; `FlashEnded` nimmt es ab.
    Flash: FlashTarget option
    /// Ein Verbindungstest, TAN oder Trennen gelang: die Zeile Bankverbindung leuchtet, sobald der neue Stand da ist.
    BankFlashPending: bool

    // Lena fragen (ledger-xfjcp, ADR 0056): die Farbe im Auswahlfeld ("" = keine) und der
    // geladene Stand mit Vorschlag.
    LenaFlagColorInput: string
    LenaFlag: LenaFlagSettings
    /// Die Lena-Farbe ließ sich nicht laden: ein Zustand der Karte, keine Meldung. Bleibt bis zum nächsten Laden.
    LenaFlagLoadError: string option

    // Comdirect connection test state
    ComdirectConnectionValid: RemoteData<unit>
    ComdirectAuthPending: bool
    /// „Ich habe bestätigt“: `confirmComdirectTan` läuft (`Loading`).
    ComdirectTanConfirm: RemoteData<unit>
    /// „Zugangsdaten speichern“ der Karte Comdirect: `saveComdirectCredentials` läuft (`Loading`).
    ComdirectCredentialsSave: RemoteData<unit>

    // Bankverbindung (ADR 0071): "Bank trennen" fragt einmal nach. Scheitert das Löschen, bleibt die
    // Verbindung bestehen und `BankStatus` zeigt das. Die Meldung erklärt nur, warum das Trennen nicht
    // geklappt hat, und darf beim nächsten Versuch verschwinden.
    BankStatus: RemoteData<BankConnectionStatus>
    /// `Retry.reading` hält eine Antwort zurück, nur die zum aktuellen Stand zählt.
    BankStatusReadVersion: int
    ConfirmingBankDisconnect: bool
    BankDisconnect: BankDisconnectState

    /// Umschalten auf „ohne YNAB“ (ynab-sync-f21nv).
    LeaveYnab: LeaveYnabState

    // Karte ING (banking-import-n4z2a). Kennung und PIN stehen nur als Eingabe hier, nie ein gespeicherter Wert.
    IngUserIdInput: string
    IngPinInput: string
    /// Der laufende Aufruf der Karte ING.
    IngCall: IngCall option
    /// „Konten für den Import“ ist offen, mit den Konten der ING aus dem Verbindungstest.
    IngPick: IngAccountDraft list option
    /// Die Fehler des letzten Speicherns der Karte ING, je an ihrem Platz. Wie `Feedback` bis zur nächsten Aktion.
    IngFaults: (IngFaultPlace * string) list
    /// Die YNAB-Konten mit Saldo: Ziel eines Importkontos und Name in der Zeile „nach …“.
    IngYnabAccounts: RemoteData<YnabAccount list>

    // Edit mode: None = read-only, Some X = editing that section
    EditingSection: SettingsSection option

    /// Karte „Personen“ für „läuft auf“ im Steckbrief (factsheets-pqk6h).
    Persons: Components.Settings.Persons.Model
}

/// Settings-specific messages
type Msg =
    | LoadSettings
    /// Wie `LoadSettings`, aber keine Aktion des Nutzers: BB liest den Stand nach einer fehlenden Antwort auf
    /// „Automatisch abrufen“ neu, der Satz dazu bleibt stehen.
    | RereadSettings
    /// „ING-Abruf gesperrt“ in „Zu tun“: die Seite rollt die Karte ING ins Bild, sobald sie steht.
    | RevealIngCardRequested
    /// Die Karte ING ist ins Bild gerollt.
    | IngCardRevealed
    | SettingsLoaded of Result<AppSettingsView, string>
    | UpdateYnabTokenInput of string
    | SaveYnabToken
    | YnabTokenSaved of Result<unit, SettingsError>
    | TestYnabConnection
    | YnabConnectionTested of Result<YnabBudgetWithAccounts list, SettingsError>
    | UpdateComdirectClientIdInput of string
    | UpdateComdirectClientSecretInput of string
    | UpdateComdirectUsernameInput of string
    | UpdateComdirectPasswordInput of string
    | UpdateComdirectAccountIdInput of string
    | SaveComdirectCredentials
    /// Die Antwort mit den gesendeten Zugangsdaten: die Konto-Id kommt aus ihnen, nicht aus dem Feld beim Eintreffen.
    | ComdirectCredentialsSaved of ComdirectSettings * Result<unit, SaveFailure>
    | UpdateSyncDaysInput of int
    | SaveSyncSettings
    /// Die Antwort mit dem gesendeten Stand: die Tage kommen aus ihm, nicht aus der Eingabe beim Eintreffen.
    | SyncSettingsSaved of SyncSettings * Result<unit, SaveFailure>
    | SetAutoFetchEnabled of bool
    | SetAutoFetchInterval of int
    | AutoFetchSaved of SyncSettings * Result<unit, SaveFailure>
    | LoadLenaFlagSettings
    | LenaFlagSettingsLoaded of Result<LenaFlagSettings, string>
    | UpdateLenaFlagColorInput of string
    | SaveLenaFlagColor
    | LenaFlagColorSaved of string option * Result<unit, SettingsError>
    | SetDefaultBudget of YnabBudgetId
    | DefaultBudgetSet of YnabBudgetId * Result<unit, YnabError>
    | SetDefaultAccount of YnabAccountId
    | DefaultAccountSet of YnabAccountId * Result<unit, YnabError>
    | SetQuickAddAccount of YnabAccountId
    | QuickAddAccountSet of YnabAccountId * Result<unit, YnabError>
    // Comdirect connection test
    | TestComdirectConnection
    | ComdirectAuthStarted of Result<ComdirectConnectionTest, SettingsError>
    /// Die Antwort von `testComdirectConnection` ging verloren. Eine Push-TAN kann unterwegs sein.
    | ComdirectTestAnswerLost of reason: string
    | ConfirmComdirectTan
    | ComdirectTanConfirmed of Result<unit, SettingsError>
    /// Die Antwort von `confirmComdirectTan` ging verloren. Die TAN kann gelungen sein.
    | ComdirectTanAnswerLost of reason: string
    // Bankverbindung
    | LoadBankStatus
    | BankStatusLoaded of version: int * Result<BankConnectionStatus, string>
    | RequestBankDisconnect
    | AbortBankDisconnect
    | ConfirmBankDisconnect
    | BankDisconnectFinished of SyncResult<unit>
    /// Die Antwort auf „Trennen“ ging verloren. Die Verbindung kann getrennt sein.
    | BankDisconnectAnswerLost
    // Umschalten auf „ohne YNAB“ (ynab-sync-f21nv)
    | RequestLeaveYnab
    | AbortLeaveYnab
    | ConfirmLeaveYnab
    | LeaveYnabFinished of Result<LeaveYnabResult, LeaveFailure>
    /// Die Einstellungen nach dem Umschalten, still neu gelesen (die Seite fällt nicht in „wird geladen“ zurück).
    | LeaveYnabSettingsReloaded of Result<AppSettingsView, string>
    // Edit mode toggling
    | StartEditing of SettingsSection
    | CancelEditing
    | FlashEnded of FlashTarget
    // Karte ING
    | UpdateIngUserIdInput of string
    | UpdateIngPinInput of string
    | SaveIngCredentials
    /// Die Antwort mit den gesendeten Zugangsdaten: „PIN eingegeben“ kommt aus ihnen, ein Feld wird nur geleert, wenn
    /// es noch den gesendeten Wert hat.
    | IngCredentialsSaved of IngCredentials * Result<unit, SaveFailure>
    | IngSettingsReloaded of Result<AppSettingsView, string>
    | TestIngConnection
    /// Antwort des Verbindungstests; `today` belegt den Stichtag eines neuen Kontos vor.
    | IngConnectionTested of today: DateTime * Result<IngBankAccount list, SettingsError>
    /// Die Antwort von `testIngConnection` ging verloren. Die ING kann den Anmeldeversuch erhalten haben.
    | IngTestAnswerLost of reason: string
    | IngYnabAccountsLoaded of Result<YnabAccount list, string>
    /// „Erneut versuchen“ unter „Konten für den Import“ nach einem Ladefehler: nur die YNAB-Konten, kein neuer
    /// Verbindungstest (der wäre ein Anmeldeversuch bei der ING).
    | ReloadIngYnabAccounts
    | ToggleIngAccount of iban: string
    | SetIngAccountYnab of iban: string * ynabAccountId: string
    | SetIngAccountStartDate of iban: string * Client.DesignSystem.DateField.DateEntry
    | SaveIngAccounts
    /// Die Antwort auf „Konten speichern“ mit den Entwürfen und der Wahl vom Start: die Liste kann beim Eintreffen schon
    /// zu sein (Abbrechen, „Bearbeiten“ einer anderen Karte), die gespeicherten Konten kommen darum nicht aus dem Modell.
    | IngAccountsSaved of IngAccountDraft list * IngImportAccountChoice list * Result<unit, SaveFailure>
    // Karte „Personen“ (factsheets-pqk6h)
    | PersonsMsg of Components.Settings.Persons.Msg

/// Nachricht an die Wurzel. Die Einstellungen melden alles am Ort (Regel R3, ADR 0098), deshalb gibt es nur `NoOp`.
type ExternalMsg =
    | NoOp

/// Was der Nutzer auf der Seite tut. Jede dieser Nachrichten nimmt die Rückmeldung weg (R3: bis zur nächsten
/// Aktion). Antworten des Servers, Zeitgeber und das Lesen der Bankverbindung sind keine Aktion. `LoadSettings`
/// zählt: der Knopf „Einstellungen aktualisieren“ und das Öffnen der Seite senden es, so ist die Rückmeldung nach
/// dem Verlassen weg.
let isNextAction (msg: Msg) : bool =
    match msg with
    | LoadSettings
    | UpdateYnabTokenInput _
    | SaveYnabToken
    | TestYnabConnection
    | UpdateComdirectClientIdInput _
    | UpdateComdirectClientSecretInput _
    | UpdateComdirectUsernameInput _
    | UpdateComdirectPasswordInput _
    | UpdateComdirectAccountIdInput _
    | SaveComdirectCredentials
    | UpdateSyncDaysInput _
    | SaveSyncSettings
    | SetAutoFetchEnabled _
    | SetAutoFetchInterval _
    | UpdateLenaFlagColorInput _
    | SaveLenaFlagColor
    | SetDefaultBudget _
    | SetDefaultAccount _
    | SetQuickAddAccount _
    | TestComdirectConnection
    | ConfirmComdirectTan
    | RequestBankDisconnect
    | AbortBankDisconnect
    | ConfirmBankDisconnect
    | RequestLeaveYnab
    | AbortLeaveYnab
    | ConfirmLeaveYnab
    | StartEditing _
    | CancelEditing
    | UpdateIngUserIdInput _
    | UpdateIngPinInput _
    | SaveIngCredentials
    | TestIngConnection
    | ReloadIngYnabAccounts
    | ToggleIngAccount _
    | SetIngAccountYnab _
    | SetIngAccountStartDate _
    | SaveIngAccounts -> true
    | PersonsMsg personsMsg -> Components.Settings.Persons.isUserAction personsMsg
    // Rollen ist keine Aktion: eine Rückmeldung bleibt stehen.
    | RevealIngCardRequested
    | RereadSettings
    | IngCardRevealed
    | SettingsLoaded _
    | YnabTokenSaved _
    | YnabConnectionTested _
    | ComdirectCredentialsSaved _
    | SyncSettingsSaved _
    | AutoFetchSaved _
    | LoadLenaFlagSettings
    | LenaFlagSettingsLoaded _
    | LenaFlagColorSaved _
    | DefaultBudgetSet _
    | DefaultAccountSet _
    | QuickAddAccountSet _
    | ComdirectAuthStarted _
    | ComdirectTanConfirmed _
    | ComdirectTanAnswerLost _
    | ComdirectTestAnswerLost _
    | LoadBankStatus
    | BankStatusLoaded _
    | BankDisconnectFinished _
    | BankDisconnectAnswerLost
    | LeaveYnabFinished _
    | LeaveYnabSettingsReloaded _
    | FlashEnded _
    | IngCredentialsSaved _
    | IngSettingsReloaded _
    | IngConnectionTested _
    | IngTestAnswerLost _
    | IngYnabAccountsLoaded _
    | IngAccountsSaved _ -> false

/// Die Rückmeldung an diesem Platz.
let feedbackAt (place: FeedbackPlace) (model: Model) : SettingsNote option =
    match model.Feedback with
    | Some (at, note) when at = place -> Some note
    | _ -> None

/// Der rote Text an diesem Platz.
let faultAt (place: FeedbackPlace) (model: Model) : string option =
    match feedbackAt place model with
    | Some (SettingsNote.Failed text) -> Some text
    | _ -> None

/// Der gelbe Text an diesem Platz: der Ausgang ist unsicher.
let uncertainAt (place: FeedbackPlace) (model: Model) : string option =
    match feedbackAt place model with
    | Some (SettingsNote.Uncertain text) -> Some text
    | _ -> None

/// Der Text in der Erfolgsrolle an diesem Platz.
let doneAt (place: FeedbackPlace) (model: Model) : string option =
    match feedbackAt place model with
    | Some (SettingsNote.Done text) -> Some text
    | _ -> None

/// Die Bestätigung nach dem Speichern, im Kopf der Karte oder unter dem Feld. Das „✓“ setzt `Feedback.saved`.
let savedText = "Gespeichert"

/// Das Ergebnis von „Verbindung testen“ bei YNAB. Das „✓“ setzt `Feedback.saved`.
let budgetsFoundText (count: int) : string =
    if count = 1 then "Verbunden, 1 Budget gefunden" else $"Verbunden, {count} Budgets gefunden"

/// Der Satz vor dem Grund, wenn ein Speichern scheitert (Skizze: „Nicht gespeichert: YNAB antwortet nicht“).
let notSavedText (reason: string) : string = $"Nicht gespeichert: {reason}"

let private loadedSettings (model: Model) =
    match model.Settings with
    | Success settings -> Some settings
    | _ -> None

/// Die Stufen im Auswahlfeld „Alle“ (Roman, 2026-11-11): am Handy ohne Tastatur bedienbar. Der Server nimmt
/// jeden Wert von 60 bis 1440 Minuten; ein gespeicherter Wert außerhalb der Stufen steht zusätzlich in der
/// Liste, damit das Feld ihn zeigt.
let autoFetchIntervalOptions (current: int) : (int * string) list =
    let steps =
        [ 1; 2; 3; 4; 6; 8; 12; 24 ]
        |> List.map (fun hours -> hours * 60, (if hours = 1 then "1 Stunde" else $"{hours} Stunden"))
    if steps |> List.exists (fun (minutes, _) -> minutes = current) then steps
    else (current, $"{current} Minuten") :: steps |> List.sortBy fst

/// Die Stufen im Auswahlfeld „Transaktionszeitraum“ der Karte Sync-Einstellungen (Roman, 2026-12-03, banking-import-kqj13):
/// 7, 14, 30, 60 und 90 Tage. Der Server nimmt jeden Wert von 1 bis 90; ein gespeicherter Wert außerhalb der Stufen
/// (etwa 45) steht zusätzlich in der Liste, bis eine Stufe gewählt wird.
let syncDaysOptions (current: int) : (int * string) list =
    let label days = if days = 1 then "1 Tag" else $"{days} Tage"
    let steps = [ 7; 14; 30; 60; 90 ] |> List.map (fun days -> days, label days)
    if steps |> List.exists (fun (days, _) -> days = current) then steps
    else (current, label current) :: steps |> List.sortBy fst

/// Der Kopf einer Karte ohne Einrichtung, gelb (braucht dich, kein Fehler, Styleguide §2): Comdirect, ING, YNAB und
/// Lena fragen sagen dasselbe Wort (banking-import-kqj13).
let notSetUpText = "Nicht eingerichtet"

/// Der Satz an einem offenen Formular, wenn die Antwort auf sein Speichern fehlt: es kann gespeichert sein. BB liest
/// den Stand nicht neu, das verwürfe die Eingaben; ein zweites Speichern schreibt dieselben Werte.
let saveAnswerMissingText =
    "Antwort auf das Speichern fehlt. Es kann trotzdem gespeichert sein. Speichere noch einmal, um sicherzugehen."

/// Der Satz am Schalter oder Feld „Automatisch abrufen“, wenn die Antwort auf das Speichern fehlt: BB liest die
/// Einstellungen neu, Schalter und Feld zeigen danach den Stand des Servers.
let autoFetchAnswerMissingText = "Antwort auf das Speichern fehlt. BB liest den gespeicherten Stand neu."

/// Der Satz, wenn die Antwort auf „Ich habe bestätigt“ fehlt: die TAN kann gelungen sein, der Stand wird neu gelesen.
let tanAnswerLostText =
    "Antwort auf „Ich habe bestätigt“ fehlt. Die TAN kann trotzdem bestätigt sein, BB liest den Stand neu."

/// Der Satz im Block Bankverbindung, wenn die Antwort auf „Verbindung testen“ der Karte Comdirect fehlt: der Test kann
/// eine Push-TAN angefordert haben, BB liest den Bankstatus neu (Roman, 2026-12-12).
let comdirectTestAnswerLostText =
    "Antwort auf „Verbindung testen“ fehlt. Eine Push-TAN kann trotzdem unterwegs sein, BB liest den Stand neu."

/// Der Satz am Platz des Testergebnisses der Karte ING, wenn die Antwort auf „Verbindung testen“ fehlt: BB liest die
/// ING-Sicht neu, damit eine Sperre aus diesem Versuch sichtbar wird, und wiederholt den Test nicht (Roman, 2026-12-12).
let ingTestAnswerLostText =
    "Antwort auf „Verbindung testen“ fehlt. Die ING kann den Anmeldeversuch trotzdem erhalten haben, BB liest den Stand neu."

/// Der Satz, wenn die Comdirect die TAN von „Ich habe bestätigt“ ablehnt oder die Anfrage abgelaufen ist
/// (`SettingsError.ComdirectTanRejected`, Roman, 2026-12-12).
let comdirectTanRejectedText = "Die TAN wurde abgelehnt oder ist abgelaufen. Teste die Verbindung neu."

/// Der Satz, wenn die Antwort auf „Trennen“ fehlt: die Verbindung kann gelöscht sein, BB lädt den Bankstatus neu
/// (`LoadBankStatus`). Gleiche Form wie die anderen Sätze bei fehlender Antwort (Roman, 2026-12-03).
let bankDisconnectAnswerMissingText =
    "Antwort auf das Trennen fehlt. Die Verbindung kann trotzdem getrennt sein, BB liest den Stand neu."

/// Ein gescheitertes Speichern als Rückmeldung (Styleguide §2): lehnt der Server ab, ist es ein Fehler (rot, Text aus
/// `refused`); fehlt seine Antwort, kann gespeichert sein, der Ausgang ist unsicher (gelb, `answerMissing`).
let saveFailureNote (refused: SettingsError -> string) (answerMissing: string) (failure: SaveFailure) : SettingsNote =
    match failure with
    | SaveFailure.Refused error -> SettingsNote.Failed (refused error)
    | SaveFailure.AnswerMissing _ -> SettingsNote.Uncertain answerMissing

/// Der Schalter „Automatisch abrufen“ ist gesperrt, solange die Karte Sync-Einstellungen speichert.
let autoFetchSwitchLocked (model: Model) : bool =
    model.SyncSave.IsSome

/// Das Auswahlfeld ist gesperrt, solange der Schalter aus ist (sein Wert bleibt) oder gespeichert wird.
let autoFetchIntervalLocked (model: Model) : bool =
    not model.AutoFetchEnabledInput || model.SyncSave.IsSome

/// Die Ablehnung, die an diesem Element steht (rot, auch am Feld). Eine fehlende Antwort steht gelb darunter
/// (`uncertainAt`), das Feld bleibt ohne Fehlerrahmen.
let autoFetchErrorAt (control: AutoFetchControl) (model: Model) : string option =
    faultAt (Field (AutoFetchField control)) model

/// „Einstellungen speichern“ der Karte Sync-Einstellungen ist gesperrt, solange „Automatisch abrufen“ oder die Tage
/// speichern: beide schreiben alle drei Werte, das spätere Speichern überschriebe das frühere.
let syncSaveLocked (model: Model) : bool =
    model.SyncSave.IsSome

/// Der Spinner in „Einstellungen speichern“: die Tage werden gespeichert.
let syncDaysSaving (model: Model) : bool =
    model.SyncSave = Some SavingDays

/// Was „Automatisch abrufen“ speichert: Schalter und Intervall aus der Eingabe, die Tage wie gespeichert.
/// `saveSyncSettings` speichert alle drei, die Karte Sync-Einstellungen bleibt so unberührt.
let autoFetchSettingsToSave (model: Model) : SyncSettings =
    let savedDays =
        match model.Settings with
        | Success settings -> settings.Sync.DaysToFetch
        | _ -> model.SyncDaysInput
    { DaysToFetch = savedDays
      AutoFetchEnabled = model.AutoFetchEnabledInput
      AutoFetchIntervalMinutes = model.AutoFetchIntervalInput }

/// Was die Karte Sync-Einstellungen speichert: die Tage aus der Eingabe, Schalter und Intervall wie gespeichert.
let syncDaysSettingsToSave (model: Model) : SyncSettings =
    match model.Settings with
    | Success settings -> { settings.Sync with DaysToFetch = model.SyncDaysInput }
    | _ ->
        { DaysToFetch = model.SyncDaysInput
          AutoFetchEnabled = model.AutoFetchEnabledInput
          AutoFetchIntervalMinutes = model.AutoFetchIntervalInput }

/// Ein gesetzter Token muss nicht neu eingegeben werden: der Server gibt ihn nicht heraus.
let ynabTokenIsSet (model: Model) : bool =
    loadedSettings model
    |> Option.bind (fun s -> s.Ynab)
    |> Option.exists (fun y -> y.HasToken)

let comdirectClientIdIsSet (model: Model) : bool =
    loadedSettings model
    |> Option.bind (fun s -> s.Comdirect)
    |> Option.exists (fun c -> c.HasClientId)

let comdirectClientSecretIsSet (model: Model) : bool =
    loadedSettings model
    |> Option.bind (fun s -> s.Comdirect)
    |> Option.exists (fun c -> c.HasClientSecret)

let comdirectUsernameIsSet (model: Model) : bool =
    loadedSettings model
    |> Option.bind (fun s -> s.Comdirect)
    |> Option.exists (fun c -> c.HasUsername)

let comdirectPasswordIsSet (model: Model) : bool =
    loadedSettings model
    |> Option.bind (fun s -> s.Comdirect)
    |> Option.exists (fun c -> c.HasPassword)

/// Comdirect eingerichtet wie beim Abruf (`BankConnectionBadge.comdirectSetUp`): bestimmt den Ton der Plakette
/// „Nicht verbunden“.
let comdirectSetUp (model: Model) : bool =
    loadedSettings model
    |> Option.bind (fun s -> s.Comdirect)
    |> Option.exists Components.BankConnectionBadge.comdirectSetUp

/// Beginn eines Lesevorgangs. Ältere Antworten verfallen, ein bekannter Stand bleibt sichtbar.
let beginBankStatusRead (model: Model) : Model =
    { model with
        BankStatus = (match model.BankStatus with NotAsked -> Loading | known -> known)
        BankStatusReadVersion = model.BankStatusReadVersion + 1 }

/// Der Text zur Anzeige. Der Server liefert hier nur `DatabaseError` mit fertiger Meldung.
let bankDisconnectErrorText (error: SyncError) : string =
    match error with
    | SyncError.DatabaseError (_, message) -> message
    | _ -> "Bank trennen gescheitert. Stand prüfen oder wiederholen."

/// Die Rückmeldung zu „Bank trennen“: ein Fehler des Servers rot, eine fehlende Antwort gelb (banking-import-gjm4f).
let bankDisconnectNote (model: Model) : SettingsNote option =
    match model.BankDisconnect with
    | DisconnectReady (Some DisconnectFailure.AnswerMissing) -> Some (SettingsNote.Uncertain bankDisconnectAnswerMissingText)
    | DisconnectReady (Some (DisconnectFailure.Refused reason)) -> Some (SettingsNote.Failed reason)
    | DisconnectReady None
    | DisconnectRunning -> None

/// "Bank trennen" fehlt nur, wenn es nichts zu trennen gibt. Auch aus `Disconnected` kann ein Wert
/// liegen, den das Löschen nicht erreicht hat: dann bleibt der Knopf für den zweiten Versuch.
let canDisconnectBank (model: Model) : bool =
    match model.BankStatus, model.BankDisconnect with
    | Success (BankConnected | BankChallengePending), _
    | Failure _, _ -> true
    | _, (DisconnectReady (Some _) | DisconnectRunning) -> true
    | _ -> false

/// Sichtbar ist, was die Bank wirklich erwartet, auch nach einem Neuladen oder aus einem Sync.
let isTanPending (model: Model) : bool =
    model.ComdirectAuthPending || model.BankStatus = Success BankChallengePending

/// Während des Trennens sind Bearbeiten und Verbindung testen gesperrt.
let comdirectActionsLocked (model: Model) : bool =
    model.BankDisconnect = DisconnectRunning

/// Ein Anmeldeaufruf der Karte Comdirect läuft: Verbindungstest oder TAN-Bestätigung. Höchstens einer zur Zeit, ein
/// zweiter entwertete die erste Push-TAN (ADR 0071).
let comdirectAuthCallRunning (model: Model) : bool =
    RemoteData.isLoading model.ComdirectConnectionValid || RemoteData.isLoading model.ComdirectTanConfirm

/// „Verbindung testen“ ist gesperrt beim Trennen, solange ein Anmeldeaufruf läuft, eine TAN offen ist
/// (banking-import-bf3v9), die Zugangsdaten speichern oder die Rückfrage „Bank trennen?“ offen ist: ein Test fordert
/// sonst eine Push-TAN mit den alten Zugangsdaten an, und das Speichern trennt die Verbindung danach. Neben der offenen
/// Rückfrage warten die übrigen Aktionen (Styleguide §5 `confirmDanger`), sonst trennte „Trennen“ während des Tests.
/// View und `update` rufen nur diese Funktion.
let comdirectTestLocked (model: Model) : bool =
    comdirectActionsLocked model
    || comdirectAuthCallRunning model
    || model.ComdirectAuthPending
    || RemoteData.isLoading model.ComdirectCredentialsSave
    || model.ConfirmingBankDisconnect

/// „Ich habe bestätigt“ ist gesperrt, solange ein Anmeldeaufruf läuft, die Bank getrennt wird oder die Rückfrage
/// „Bank trennen?“ offen ist: eine gelungene Bestätigung gäbe während des Trennens die Sperre des Tests frei.
let comdirectTanConfirmLocked (model: Model) : bool =
    comdirectActionsLocked model || comdirectAuthCallRunning model || model.ConfirmingBankDisconnect

/// „Zugangsdaten speichern“ der Karte Comdirect ist gesperrt, solange es speichert, ein Anmeldeaufruf läuft, eine
/// TAN offen ist oder die Rückfrage „Bank trennen?“ offen ist: das Speichern trennt die Bankverbindung, die der Test
/// oder die TAN gerade aufbaut.
let comdirectCredentialsSaveLocked (model: Model) : bool =
    RemoteData.isLoading model.ComdirectCredentialsSave
    || comdirectAuthCallRunning model
    || model.ComdirectAuthPending
    || model.ConfirmingBankDisconnect

/// „Bank trennen“ und „Trennen“ der Rückfrage sind gesperrt, solange die Bank getrennt wird oder ein Anmeldeaufruf
/// läuft: das Trennen löschte sonst die Verbindung, die der Test oder die TAN gerade aufbaut.
let bankDisconnectLocked (model: Model) : bool =
    comdirectActionsLocked model || comdirectAuthCallRunning model

/// Der Abschnitt "Verbindung testen" im Formular. Bei offener TAN steht der Wartezustand schon über
/// dem Formular, ein zweiter TAN-Block entfiele sonst nicht.
let connectionTestVisible (model: Model) : bool =
    let hasCredentials =
        match model.Settings with
        | Success s -> s.Comdirect.IsSome
        | _ -> false
    hasCredentials && not (isTanPending model)

/// Was das Comdirect-Formular an den Server schickt. Rein, testbar ohne Proxy.
let comdirectCredentialsFromForm (model: Model) : ComdirectSettings =
    { ClientId = model.ComdirectClientIdInput
      ClientSecret = model.ComdirectClientSecretInput
      Username = model.ComdirectUsernameInput
      Password = model.ComdirectPasswordInput
      AccountId = if System.String.IsNullOrWhiteSpace model.ComdirectAccountIdInput then None else Some model.ComdirectAccountIdInput }

/// Pflichtfelder des Token-Formulars.
let ynabRequiredFields (model: Model) : (string * string) list =
    [ if not (ynabTokenIsSet model) then
          "Persönlicher Access Token", model.YnabTokenInput ]

/// Pflichtfelder des Comdirect-Formulars. Gesetzte Zugangsdaten dürfen leer bleiben, der Server behält sie.
let comdirectRequiredFields (model: Model) : (string * string) list =
    [ if not (comdirectClientIdIsSet model) then
          "Client-ID", model.ComdirectClientIdInput
      if not (comdirectClientSecretIsSet model) then
          "Client-Secret", model.ComdirectClientSecretInput
      if not (comdirectUsernameIsSet model) then
          "Benutzername", model.ComdirectUsernameInput
      if not (comdirectPasswordIsSet model) then
          "PIN", model.ComdirectPasswordInput
      "Konto-ID", model.ComdirectAccountIdInput ]

// ============================================
// Karte ING (banking-import-n4z2a, Skizze ING)
// ============================================

/// Die ING-Einstellungen, wie der Server sie liefert. `None` vor dem Laden und bei alten Servern.
let ingSettingsView (model: Model) : IngSettingsView option =
    loadedSettings model |> Option.bind (fun s -> s.Ing)

/// Der Status im Kopf der Karte ING.
type IngStatus =
    /// Kennung und PIN gesetzt, keine Sperre: „Eingerichtet“ (grün).
    | IngReady
    /// Kennung oder PIN fehlt: „Nicht eingerichtet“ (gelb, braucht dich, wie die Karte Comdirect).
    | IngNotSetUp
    /// Eine Anmeldeablehnung sperrt den Aufruf: „Gesperrt“ (gelb, braucht dich).
    | IngBlocked

let ingStatus (view: IngSettingsView) : IngStatus =
    match view.LoginBlock with
    | Some _ -> IngBlocked
    | None when view.HasUser && view.HasPin -> IngReady
    | None -> IngNotSetUp

let ingStatusText (status: IngStatus) : string =
    match status with
    | IngReady -> "Eingerichtet"
    | IngNotSetUp -> notSetUpText
    | IngBlocked -> "Gesperrt"

/// Der unlesbare Sperr-Wert des Servers (`unreadableLoginBlock`: Passwort falsch ohne Codes, kleinster Zeitpunkt). Er
/// bekommt einen eigenen Satz, weil `ingLoginRejectedText` sonst „Code 9942“ nennte, obwohl der Code unbekannt ist.
let isUnreadableIngBlock (block: IngLoginBlock) : bool =
    block.Kind = IngWrongPassword && block.Codes.IsEmpty && block.RejectedAt.Year <= 1

/// Der Satz der Sperre in der Karte ING.
let ingBlockText (block: IngLoginBlock) : string =
    if isUnreadableIngBlock block then
        "BB kann die letzte Antwort der ING nicht mehr lesen und fragt die ING deshalb nicht an, damit kein Fehlversuch "
        + "den Zugang sperrt. Trag das Passwort fürs Online-Banking neu ein und speichere es."
    else ingLoginRejectedText block

/// „Verbindung testen“ steht bei einer Sperre Passwort falsch nicht da: der Test schickte dasselbe abgelehnte Passwort
/// noch einmal (ADR 0102, Nachtrag 2026-11-22). Nur „Zugangsdaten speichern“ hebt diese Sperre auf.
let ingTestOffered (view: IngSettingsView) : bool =
    match view.LoginBlock with
    | Some { Kind = IngWrongPassword } -> false
    | _ -> true

/// „Verbindung testen“ ist gesperrt ohne Kennung und PIN und solange ein Aufruf der Karte läuft.
let ingTestLocked (model: Model) : bool =
    model.IngCall.IsSome
    || not (ingSettingsView model |> Option.exists (fun v -> v.HasUser && v.HasPin))

/// Die Fehler an diesem Platz der Karte ING, in der Reihenfolge des Servers.
let ingFaultsAt (place: IngFaultPlace) (model: Model) : string list =
    model.IngFaults |> List.filter (fun (at, _) -> at = place) |> List.map snd

/// IBAN zum Vergleichen: großgeschrieben, ohne Leerraum (wie `Server.Validation.normalizeIban`).
let private ibanKey (iban: string) : string =
    (iban |> Option.ofObj |> Option.defaultValue "")
    |> String.filter (Char.IsWhiteSpace >> not)
    |> fun s -> s.ToUpperInvariant()

/// Ein Konto der ING in einer Zeile: Produkt und die letzten vier Stellen der IBAN („Girokonto …4711“).
let ingAccountLabel (productName: string) (iban: string) : string =
    let key = ibanKey iban
    let tail = if key.Length > 4 then key.Substring(key.Length - 4) else key
    $"{productName} …{tail}"

/// Höchstens zwei Importkonten (Girokonto und Extra-Konto), wie der Server prüft.
let ingMaxImportAccounts = 2

/// Die Konten für „Konten für den Import“ nach einem gelungenen Verbindungstest: nur Konten mit Umsatzabruf (HKCAZ).
/// Gespeicherte Konten kommen mit Häkchen, YNAB-Ziel und Stichtag. Ist noch keins gespeichert, haben die ersten zwei
/// das Häkchen (Skizze: die ING liefert Girokonto und Extra-Konto). Ein neues Konto hat den heutigen Tag als Stichtag.
let ingDraftsOf (today: DateTime) (saved: IngImportAccount list) (accounts: IngBankAccount list) : IngAccountDraft list =
    accounts
    |> List.filter (fun account -> account.StatementsAllowed)
    |> List.mapi (fun index account ->
        match saved |> List.tryFind (fun s -> ibanKey s.Iban = ibanKey account.Iban) with
        | Some stored ->
            let (YnabAccountId ynab) = stored.YnabAccountId
            { Iban = account.Iban
              ProductName = account.ProductName
              Chosen = true
              YnabAccountId = string ynab
              StartDate = Some stored.StartDate
              StartDateInvalid = false }
        | None ->
            { Iban = account.Iban
              ProductName = account.ProductName
              Chosen = saved.IsEmpty && index < ingMaxImportAccounts
              YnabAccountId = ""
              StartDate = Some today.Date
              StartDateInvalid = false })

/// „Konten speichern“ ist gesperrt, solange ein gewähltes Konto einen ungültig getippten Stichtag hat: gespeichert würde
/// sonst still der alte Stichtag. Ein ungültiger Stichtag an einem Konto ohne Häkchen sperrt nicht, es geht nicht mit.
/// View und `update` rufen nur diese Funktion.
let ingAccountsSaveLocked (drafts: IngAccountDraft list) : bool =
    drafts |> List.exists (fun draft -> draft.Chosen && draft.StartDateInvalid)

/// Die Id des Felds „Ab (Stichtag)“ eines Kontos, auf die das Label per `for` zeigt: je IBAN eine, ohne Leerraum
/// (eine IBAN mit Leerzeichen ergäbe sonst keine gültige Id).
let ingStartDateFieldId (iban: string) : string = $"ing-start-{ibanKey iban}"

/// Was „Konten speichern“ schickt: die Konten mit Häkchen, in ihrer Reihenfolge.
let ingChoicesOf (drafts: IngAccountDraft list) : IngImportAccountChoice list =
    drafts
    |> List.filter (fun draft -> draft.Chosen)
    |> List.map (fun draft -> { Iban = draft.Iban; YnabAccountId = draft.YnabAccountId; StartDate = draft.StartDate })

/// Der Satz über der Kontenliste nach einem gelungenen Verbindungstest.
let ingVerifiedText (count: int) : string =
    if count = 1 then "Verbunden. Die ING liefert 1 Konto mit Umsätzen."
    else $"Verbunden. Die ING liefert {count} Konten mit Umsätzen."

/// Die Zeile „✓ …“ nach „Konten speichern“.
let ingAccountsSavedText (count: int) : string =
    match count with
    | 0 -> "Gespeichert: kein Konto"
    | 1 -> "1 Konto gespeichert"
    | n -> $"{n} Konten gespeichert"

/// Die Zeile „✓ …“ nach „Zugangsdaten speichern“.
let ingCredentialsSavedText = "Zugangsdaten gespeichert"

/// Die gespeicherten Importkonten nach „Konten speichern“, so wie der Server sie ablegt (Bezeichnung aus der Kontenliste,
/// Art aus der Bezeichnung, Stichtag als Tag).
let ingImportAccountsOf (drafts: IngAccountDraft list) (sent: IngImportAccountChoice list) : IngImportAccount list =
    sent
    |> List.choose (fun choice ->
        let draft = drafts |> List.tryFind (fun d -> ibanKey d.Iban = ibanKey choice.Iban)
        match draft, Guid.TryParse(choice.YnabAccountId.Trim()), choice.StartDate with
        | Some d, (true, ynab), Some day ->
            Some
                { Iban = ibanKey d.Iban
                  Label = d.ProductName
                  Kind = ingAccountKindOf d.ProductName
                  YnabAccountId = YnabAccountId ynab
                  StartDate = day.Date }
        | _ -> None)

/// Die Wörter der Karte ING für das Zielkonto eines Importkontos. Ohne YNAB (ynab-sync-hvgyk) heißt es „Konto“; die
/// Konten kommen in beiden Fällen aus dem Kassenbuch (`getBudgetAccounts`), die Wahl bleibt über die YNAB-Konto-Id.
type IngTargetWords = {
    /// Die Beschriftung des Feldes.
    Label: string
    /// Der Platzhalter, solange die Konten laden.
    Loading: string
    /// Der Platzhalter nach einem Ladefehler.
    NotLoaded: string
    /// Der Platzhalter ohne Wahl.
    Choose: string
    /// Der Satz über der Liste nach einem Ladefehler.
    LoadFailed: string
    /// Der Name in der Zeile „nach …“, wenn das Konto nicht in der Liste steht.
    Unknown: string
    /// Der Name in der Zeile „nach …“ nach einem Ladefehler.
    UnknownNotLoaded: string
}

let ingTargetWords (withoutYnab: bool) : IngTargetWords =
    if withoutYnab then
        { Label = "Konto"
          Loading = "Konten werden geladen…"
          NotLoaded = "Konten nicht geladen"
          Choose = "Konto wählen"
          LoadFailed = "Die Konten konnten nicht geladen werden."
          Unknown = "unbekanntes Konto"
          UnknownNotLoaded = "Konto (nicht geladen)" }
    else
        { Label = "YNAB-Konto"
          Loading = "YNAB-Konten werden geladen…"
          NotLoaded = "YNAB-Konten nicht geladen"
          Choose = "YNAB-Konto wählen"
          LoadFailed = "Die YNAB-Konten konnten nicht geladen werden."
          Unknown = "unbekanntes YNAB-Konto"
          UnknownNotLoaded = "YNAB-Konto (nicht geladen)" }

/// Der Satz unter den Konten für den Import; ohne YNAB (ynab-sync-hvgyk) ohne „Bis dahin kommen sie über YNAB.“.
let ingStartDateNote (withoutYnab: bool) : string =
    if withoutYnab then "Buchungen vor dem Stichtag holt BB nicht."
    else "Buchungen vor dem Stichtag holt BB nicht. Bis dahin kommen sie über YNAB."

/// Die Beschreibung der Flag-Farbe in der Karte Lena; ohne YNAB (ynab-sync-hvgyk) ohne die YNAB-Flag-Farbe.
let lenaFlagColorDescription (withoutYnab: bool) : string =
    if withoutYnab then "Die Flag-Farbe für „Lena fragen“"
    else "Die YNAB-Flag-Farbe, die Sie in YNAB Lena genannt haben"

/// Der Name des Zielkontos in der Zeile „nach …“; solange die Konten fehlen, ein Platzhalter.
let ingTargetName (withoutYnab: bool) (accounts: RemoteData<YnabAccount list>) (YnabAccountId id) : string =
    let words = ingTargetWords withoutYnab
    match accounts with
    | Success list ->
        list
        |> List.tryFind (fun a -> let (YnabAccountId other) = a.Id in other = id)
        |> Option.map (fun a -> a.Name)
        |> Option.defaultValue words.Unknown
    | Failure _ -> words.UnknownNotLoaded
    | NotAsked
    | Loading -> "…"

// ============================================
// Umschalten auf „ohne YNAB“ (ynab-sync-f21nv)
// ============================================

/// Der Knopf der Karte YNAB Verbindung vor dem ersten Lauf.
[<Literal>]
let LeaveYnabButtonText = "Ohne YNAB weiter"

/// Der Knopf nach einem gescheiterten letzten Spiegel-Lauf: der nächste Lauf geht ohne letzten Abgleich mit YNAB.
[<Literal>]
let LeaveWithoutMirrorButtonText = "Ohne letzten Abgleich umschalten"

/// Der Satz, wenn die Antwort auf das Umschalten unterwegs verloren ging (gelb). Die Seite liest den Stand danach still
/// neu.
[<Literal>]
let LeaveYnabAnswerMissingText = "Die Antwort des Servers fehlt. Lade die Seite neu, um zu sehen, ob umgeschaltet ist."

/// Geht der nächste Lauf mit letztem Spiegel-Lauf? Nur nach einem gescheiterten letzten Spiegel-Lauf nicht.
let leaveWithLastMirror (failure: LeaveFailure option) : bool =
    match failure with
    | Some (LeaveFailure.Refused (LastMirrorFailed _)) -> false
    | _ -> true

/// Der Grund des letzten Fehlschlags in der Karte: eine Antwort des Servers rot, eine fehlende Antwort gelb.
let leaveFailureNote (failure: LeaveFailure) : SettingsNote =
    match failure with
    | LeaveFailure.Refused (LastMirrorFailed message)
    | LeaveFailure.Refused (NotSwitched message) -> SettingsNote.Failed message
    | LeaveFailure.AnswerMissing -> SettingsNote.Uncertain LeaveYnabAnswerMissingText

/// Läuft das Umschalten gerade? Dann sind „Bearbeiten“ und „Verbindung testen“ der Karte gesperrt.
let leaveYnabRunning (model: Model) : bool =
    match model.LeaveYnab with
    | LeaveRunning _ -> true
    | _ -> false

/// Läuft BB ohne YNAB (ynab-sync-hvgyk)? Nur mit geladenen Einstellungen und gesetztem `WithoutYnabSince`; solange sie
/// laden, fehlen oder nicht lesbar sind, gilt „mit YNAB“ (das Verhalten vor dem Schalter).
let withoutYnabOf (settings: RemoteData<AppSettingsView>) : bool =
    match settings with
    | Success loaded -> loaded.WithoutYnabSince.IsSome
    | NotAsked
    | Loading
    | Failure _ -> false

/// Weiß der Client, ob BB mit oder ohne YNAB läuft? Nur mit geladenen Einstellungen. Die Texte gelten vorher als „mit
/// YNAB“, ein Spiegel-Lauf im Hintergrund wartet dagegen, bis der Stand bekannt ist (Review zu ynab-sync-hvgyk).
let ynabModeKnownOf (settings: RemoteData<AppSettingsView>) : bool =
    match settings with
    | Success _ -> true
    | NotAsked
    | Loading
    | Failure _ -> false

/// Läuft BB laut den geladenen Einstellungen der Seite ohne YNAB? Dann heißt die Karte „Konten“ (ynab-sync-hvgyk).
let settingsWithoutYnab (model: Model) : bool = withoutYnabOf model.Settings

/// Welche Karte oben in den Einstellungen steht (ynab-sync-hvgyk, Entscheidung Roman): mit YNAB „YNAB Verbindung“ mit
/// Token, Budget, Konten, „Bearbeiten“ und „Verbindung testen“; ohne YNAB „Konten“ mit Import-Konto, Konto für Neue
/// Buchung und „Ohne YNAB seit …“.
type TopCard =
    | YnabConnectionCard
    | AccountsCard

let topCardOf (model: Model) : TopCard =
    if settingsWithoutYnab model then AccountsCard else YnabConnectionCard

/// Titel und Beschriftungen der Karte „Konten“.
[<Literal>]
let AccountsCardTitle = "Konten"

[<Literal>]
let ImportAccountLabel = "Konto für den Comdirect-Import"

[<Literal>]
let QuickAddAccountLabel = "Konto für Neue Buchung"

/// Der Erklärsatz unter „Konto für Neue Buchung“, wie unter „Quick-Add-Konto“ der Karte YNAB Verbindung.
[<Literal>]
let QuickAddAccountHelp = "Vorbelegt bei „+ Buchung“ ohne Kontofilter"

/// „Ohne YNAB seit 10.01.2027“: der Tag nach Berliner Kalender.
let withoutYnabSinceText (since: DateTime) : string =
    let t = Shared.Budgeting.berlinTime since
    let two (n: int) = (string n).PadLeft(2, '0')
    $"Ohne YNAB seit {two t.Day}.{two t.Month}.{t.Year}"

/// „<Name>: <Grund>“ für eine Kategorie oder Gruppe, die beim Umschalten aktiv blieb.
let stayedActiveLine (stayed: StayedActive) : string = $"{stayed.Name}: {stayed.Reason}"

/// Der Knopf zum Umschalten, solange BB mit YNAB läuft.
type LeaveOffer = {
    ButtonText: string
    /// Der Lauf dreht auf dem Knopf.
    Busy: bool
    /// Der Grund des letzten Fehlschlags.
    Note: SettingsNote option
    /// Die Rückfrage ist offen.
    Asking: bool
    /// Der nächste Lauf geht mit letztem Spiegel-Lauf (welche Rückfrage).
    WithLastMirror: bool
}

/// Was die Karte YNAB Verbindung zum Umschalten zeigt (rein, die View ruft es nur auf).
type LeaveYnabCard =
    /// BB läuft ohne YNAB: der Stand, ohne Knopf; direkt nach dem Umschalten die Kategorien, die aktiv blieben.
    | ShowSwitched of since: DateTime * stayed: StayedActive list
    /// Der Knopf mit Text, Laufzustand, dem Grund des letzten Fehlschlags und der offenen Rückfrage.
    | ShowOffer of LeaveOffer

let private leaveButtonText (withLastMirror: bool) : string =
    if withLastMirror then LeaveYnabButtonText else LeaveWithoutMirrorButtonText

let private offerAfter (failure: LeaveFailure option) (asking: bool) : LeaveOffer =
    let withLastMirror = leaveWithLastMirror failure
    { ButtonText = leaveButtonText withLastMirror
      Busy = false
      Note = failure |> Option.map leaveFailureNote
      Asking = asking
      WithLastMirror = withLastMirror }

let leaveYnabCard (model: Model) : LeaveYnabCard option =
    match model.Settings with
    | Success settings ->
        match model.LeaveYnab, settings.WithoutYnabSince with
        | LeaveDone (since, stayed), _ -> Some (ShowSwitched (since, stayed))
        | _, Some since -> Some (ShowSwitched (since, []))
        | LeaveReady failure, None -> Some (ShowOffer (offerAfter failure false))
        | LeaveAsking failure, None -> Some (ShowOffer (offerAfter failure true))
        | LeaveRunning withLastMirror, None ->
            Some (
                ShowOffer
                    { ButtonText = leaveButtonText withLastMirror
                      Busy = true
                      Note = None
                      Asking = false
                      WithLastMirror = withLastMirror }
            )
    | _ -> None
