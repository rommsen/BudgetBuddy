module Components.Settings.Types

open System
open Shared.Domain
open Types

/// Which settings section is being edited
type SettingsSection = | ComdirectSection | SyncSection | IngSection | ConsorsSection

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
    /// Im Block Bankverbindung, in Lesen und Bearbeiten.
    | BankBlock
    /// Karte ING, Lesen: die Zeile „✓ …“ über „Bearbeiten“ und „Verbindung testen“ (Skizze ING, Board 1).
    | IngLine
    /// Karte ING: ein gescheiterter Verbindungstest, rot im Block der Karte.
    | IngTestBlock
    /// Karte Consors, Lesen: die Zeile „✓ …“ über den Knöpfen.
    | ConsorsLine
    /// Karte Consors, Lesen und TAN: eine gescheiterte Anmeldung oder ein unsicherer Ausgang über den Knöpfen.
    | ConsorsTestBlock

/// Gelungen (Erfolgsrolle), gescheitert (rot) oder mit unsicherem Ausgang (gelb, die Antwort des Servers fehlt,
/// banking-import-gjm4f); der Text steht fertig darin.
[<RequireQualifiedAccess>]
type SettingsNote =
    | Done of string
    | Failed of string
    | Uncertain of string

/// Warum das letzte „Trennen“ der Karte Comdirect nicht sicher getrennt hat (banking-import-fw53m).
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
    /// Im Block des Depots mit diesem Schlüssel (letzte vier Ziffern), unter dem Feld „Name im Kassenbuch“.
    | IngDepotChoice of key: string

/// Ein Aufruf der Karte Consors (banking-import-nqgt0). Solange einer läuft, startet keiner der vier (ein Anmeldeversuch zur
/// Zeit), und „Bearbeiten“ ist gesperrt.
type ConsorsCall =
    | ConsorsSavingCredentials
    | ConsorsTesting
    /// „Mit TAN anmelden“. Die TAN steht nicht hier, sie lebt nur im Feld.
    | ConsorsSendingTan
    | ConsorsSavingDepot

/// Wo ein Fehler der Karte Consors steht (§5: am Feld).
type ConsorsFaultPlace =
    /// Unter dem Feld „Kontonummer mit Berechtigtennummer“.
    | ConsorsUserIdField
    /// Unter dem Feld „Passwort“.
    | ConsorsPinField
    /// Über „Zugangsdaten speichern“: ein Fehler ohne Feld (Schlüssel fehlt, Datenbank).
    | ConsorsCredentialsForm
    /// Unter dem Feld „TAN aus der Consorsbank-App“.
    | ConsorsTanField
    /// Im Block des Depots mit diesem Schlüssel (letzte vier Ziffern), unter dem Feld „Name im Kassenbuch“.
    | ConsorsDepotChoice of key: string
    /// Über „Depot speichern“: ein Fehler ohne Depot (Datenbank).
    | ConsorsDepotForm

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

/// Ein Depot im Block „Depots“ der Karten ING (banking-import-h6qw5) und Consors (banking-import-nqgt0), nach einer
/// gelungenen Anmeldung. Ohne Depotnummer: `Key` sind ihre letzten vier Ziffern.
type DepotDraft = {
    Key: string
    Product: string
    /// Der Name des Kontos im Kassenbuch, falls das Depot dort schon eingerichtet ist; dann gibt es kein Namensfeld.
    LedgerAccountName: string option
    /// Häkchen „Bestand abrufen“.
    Chosen: bool
    /// Das Feld „Name im Kassenbuch“, vorbelegt mit dem Produktnamen, bei Consors mit „Consors-Depot“.
    Name: string
}

/// Settings-specific model state
type Model = {
    Settings: RemoteData<AppSettingsView>
    /// Die Seite soll die Karte ING ins Bild rollen, sobald sie steht: Ziel des Eintrags „ING-Abruf gesperrt“ in „Zu tun“
    /// (banking-import-kxjj1), und „Bearbeiten“ der Karte ING, damit das Formular samt Knopfpaar im Bild steht
    /// (banking-import-gc66m). Die Karte setzt es nach dem Rollen zurück (`IngCardRevealed`).
    RevealIngCard: bool
    /// Dasselbe für die Karte Consors: Ziel von „TAN eingeben“ im Sheet „Abrufen“ und der Einträge zu Consors in „Zu tun“.
    RevealConsorsCard: bool
    /// Dasselbe für die Karte „Erwartete Einnahmen“: Ziel der Links in „Minus ausgleichen“ (budgeting-wht0m).
    RevealExpectedIncomes: bool

    // Form inputs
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

    // Karte ING (banking-import-n4z2a). Kennung und PIN stehen nur als Eingabe hier, nie ein gespeicherter Wert.
    IngUserIdInput: string
    IngPinInput: string
    /// Der laufende Aufruf der Karte ING.
    IngCall: IngCall option
    /// „Konten für den Import“ ist offen, mit den Konten der ING aus dem Verbindungstest.
    IngPick: IngAccountDraft list option
    /// Die Depots im Block „Depots“, solange `IngPick` offen ist (leer ohne Depot in der Kontenliste).
    IngDepotPick: DepotDraft list
    /// Die Fehler des letzten Speicherns der Karte ING, je an ihrem Platz. Wie `Feedback` bis zur nächsten Aktion.
    IngFaults: (IngFaultPlace * string) list
    /// Die Konten mit Saldo aus dem Kassenbuch: Ziel eines Importkontos, Name in der Zeile „nach …“ und die Karte „Konten“.
    IngYnabAccounts: RemoteData<YnabAccount list>

    // Karte Consors (banking-import-nqgt0). Kennung, PIN und TAN stehen nur als Eingabe hier, nie ein gespeicherter Wert.
    ConsorsUserIdInput: string
    ConsorsPinInput: string
    /// Die TAN, solange sie im Feld steht. Nach jeder Antwort leer.
    ConsorsTanInput: string
    /// Der laufende Aufruf der Karte Consors.
    ConsorsCall: ConsorsCall option
    /// Der Block „Depots“ ist offen, mit den Depots der Consorsbank. Höchstens eines trägt das Häkchen.
    ConsorsPick: DepotDraft list option
    /// Die Fehler des letzten Aufrufs der Karte Consors, je an ihrem Platz. Wie `Feedback` bis zur nächsten Aktion.
    ConsorsFaults: (ConsorsFaultPlace * string) list

    /// Die Nummer des jüngsten stillen Lesens der Sicht von ING und Consors: nur dessen Antwort zählt.
    BankViewsRead: int
    /// Seit dem Beginn des jüngsten Lesens endete ein Aufruf einer der beiden Karten, oder eine Antwort kam, während die
    /// Einstellungen luden. Das Gelesene kann den Stand von davor tragen, BB liest dann noch einmal.
    BankViewsOutdated: bool

    // Edit mode: None = read-only, Some X = editing that section
    EditingSection: SettingsSection option

    /// Karte „Personen“ für „läuft auf“ im Steckbrief (factsheets-pqk6h).
    Persons: Components.Settings.Persons.Model

    /// Karte „Erwartete Einnahmen“ und das Formular „Jeden Monat erwarten“ an einer Buchung (budgeting-sctz7).
    ExpectedIncomes: Components.Settings.ExpectedIncomes.Model

    /// Die Nutzer und wer dieses Gerät ist: Karte „Nutzer“, „Wer bist du?“ und der Name in der Seitenleiste
    /// (infrastructure-hndrc).
    Users: Components.Settings.Users.Model

    /// Karte „Nachrichten an <Name>“ auf diesem Gerät (ledger-fkbqw).
    Notifications: Components.Settings.Notifications.Model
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
    /// „TAN eingeben“ im Sheet „Abrufen“ oder ein Eintrag zu Consors in „Zu tun“: die Seite rollt die Karte Consors ins Bild.
    | RevealConsorsCardRequested
    /// Die Karte Consors ist ins Bild gerollt.
    | ConsorsCardRevealed
    /// Ein Link in „Minus ausgleichen“ (budgeting-wht0m): die Seite rollt die Karte „Erwartete Einnahmen“ ins Bild. Mit `add`
    /// zeigt sie gleich die letzten Eingänge zur Auswahl, sonst die Liste.
    | RevealExpectedIncomesRequested of add: bool
    /// Die Karte „Erwartete Einnahmen“ ist ins Bild gerollt.
    | ExpectedIncomesRevealed
    /// Die Sicht von ING und Consors still nachlesen (nach einem Abruf, bei der Rückkehr in die App). Keine Aktion des
    /// Nutzers: Eingaben, Formulare und die Rückmeldung bleiben stehen.
    | RereadBankViews
    | BankViewsReloaded of read: int * Result<AppSettingsView, string>
    | SettingsLoaded of Result<AppSettingsView, string>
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
    | TestIngConnection
    /// Antwort des Verbindungstests; `today` belegt den Stichtag eines neuen Kontos vor.
    | IngConnectionTested of today: DateTime * Result<IngConnectionTest, SettingsError>
    /// Die Antwort von `testIngConnection` ging verloren. Die ING kann den Anmeldeversuch erhalten haben.
    | IngTestAnswerLost of reason: string
    | IngYnabAccountsLoaded of Result<YnabAccount list, string>
    /// „Erneut versuchen“ unter „Konten für den Import“ nach einem Ladefehler: nur die Konten, kein neuer
    /// Verbindungstest (der wäre ein Anmeldeversuch bei der ING).
    | ReloadIngYnabAccounts
    | ToggleIngAccount of iban: string
    | SetIngAccountYnab of iban: string * ynabAccountId: string
    | SetIngAccountStartDate of iban: string * Client.DesignSystem.DateField.DateEntry
    /// Häkchen „Bestand abrufen“ eines Depots (Schlüssel: letzte vier Ziffern).
    | ToggleIngDepot of key: string
    /// Eingabe im Feld „Name im Kassenbuch“ eines Depots.
    | SetIngDepotName of key: string * name: string
    | SaveIngAccounts
    /// Die Antwort auf „Konten speichern“ mit den Entwürfen und der Wahl vom Start: die Liste kann beim Eintreffen schon
    /// zu sein (Abbrechen, „Bearbeiten“ einer anderen Karte), die gespeicherten Konten kommen darum nicht aus dem Modell.
    | IngAccountsSaved of IngAccountDraft list * DepotDraft list * IngImportSelection * Result<unit, SaveFailure>
    // Karte Consors (banking-import-nqgt0)
    | UpdateConsorsUserIdInput of string
    | UpdateConsorsPinInput of string
    | UpdateConsorsTanInput of string
    | SaveConsorsCredentials
    /// Wie `IngCredentialsSaved`: mit den gesendeten Zugangsdaten.
    | ConsorsCredentialsSaved of ConsorsCredentials * Result<unit, SaveFailure>
    | TestConsorsConnection
    /// „Mit TAN anmelden“. Die Nachricht trägt die TAN nicht.
    | ConnectConsorsWithTan
    /// Die Antwort auf „Verbindung testen“ oder „Mit TAN anmelden“, je nach laufendem Aufruf.
    | ConsorsConnectionAnswered of Result<ConsorsConnection, SettingsError>
    /// Die Antwort ging verloren. Die Bank kann den Anmeldeversuch samt TAN erhalten haben.
    | ConsorsConnectionAnswerLost of reason: string
    /// Häkchen „Bestand abrufen“ eines Depots: genau eines ist wählbar.
    | ToggleConsorsDepot of key: string
    | SetConsorsDepotName of key: string * name: string
    | SaveConsorsDepot
    /// Wie `IngAccountsSaved`: mit den Entwürfen und der Wahl vom Start, die Liste kann inzwischen zu sein.
    | ConsorsDepotSaved of DepotDraft list * DepotChoice option * Result<unit, SaveFailure>
    // Karte „Personen“ (factsheets-pqk6h)
    | PersonsMsg of Components.Settings.Persons.Msg
    // Karte „Erwartete Einnahmen“ (budgeting-sctz7)
    | ExpectedIncomesMsg of Components.Settings.ExpectedIncomes.Msg
    // Karte „Nutzer“ und „Wer bist du?“ (infrastructure-hndrc)
    | UsersMsg of Components.Settings.Users.Msg
    // Karte „Nachrichten an <Name>“ (ledger-g47hp)
    | NotificationsMsg of Components.Settings.Notifications.Msg

/// Was der Nutzer auf der Seite tut. Jede dieser Nachrichten nimmt die Rückmeldung weg (R3: bis zur nächsten
/// Aktion). Antworten des Servers, Zeitgeber und das Lesen der Bankverbindung sind keine Aktion. `LoadSettings`
/// zählt: der Knopf „Einstellungen aktualisieren“ und das Öffnen der Seite senden es, so ist die Rückmeldung nach
/// dem Verlassen weg.
let isNextAction (msg: Msg) : bool =
    match msg with
    | LoadSettings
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
    | SetDefaultAccount _
    | SetQuickAddAccount _
    | TestComdirectConnection
    | ConfirmComdirectTan
    | RequestBankDisconnect
    | AbortBankDisconnect
    | ConfirmBankDisconnect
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
    | ToggleIngDepot _
    | SetIngDepotName _
    | SaveIngAccounts
    | UpdateConsorsUserIdInput _
    | UpdateConsorsPinInput _
    | UpdateConsorsTanInput _
    | SaveConsorsCredentials
    | TestConsorsConnection
    | ConnectConsorsWithTan
    | ToggleConsorsDepot _
    | SetConsorsDepotName _
    | SaveConsorsDepot -> true
    | PersonsMsg personsMsg -> Components.Settings.Persons.isUserAction personsMsg
    | ExpectedIncomesMsg incomesMsg -> Components.Settings.ExpectedIncomes.isUserAction incomesMsg
    | UsersMsg usersMsg -> Components.Settings.Users.isUserAction usersMsg
    | NotificationsMsg notificationsMsg -> Components.Settings.Notifications.isUserAction notificationsMsg
    // Rollen ist keine Aktion: eine Rückmeldung bleibt stehen.
    | RevealIngCardRequested
    | RereadSettings
    | IngCardRevealed
    | RevealConsorsCardRequested
    | ConsorsCardRevealed
    | RevealExpectedIncomesRequested _
    | ExpectedIncomesRevealed
    | RereadBankViews
    | BankViewsReloaded _
    | SettingsLoaded _
    | ComdirectCredentialsSaved _
    | SyncSettingsSaved _
    | AutoFetchSaved _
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
    | FlashEnded _
    | IngCredentialsSaved _
    | IngConnectionTested _
    | IngTestAnswerLost _
    | IngYnabAccountsLoaded _
    | IngAccountsSaved _
    | ConsorsCredentialsSaved _
    | ConsorsConnectionAnswered _
    | ConsorsConnectionAnswerLost _
    | ConsorsDepotSaved _ -> false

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

/// Der Kopf einer Karte ohne Einrichtung, gelb (braucht dich, kein Fehler, Styleguide §2): Comdirect, ING und
/// Consors sagen dasselbe Wort (banking-import-kqj13).
let notSetUpText = "Nicht eingerichtet"

/// Der Kopf der Karten ING und Consors mit Kennung und PIN, aber ohne Auswahl, gelb: BB ruft dann nichts ab
/// (Wort von Roman, banking-import-ckk0h).
let nothingChosenText = "Nichts gewählt"

/// Der Satz an einem offenen Formular, wenn die Antwort auf sein Speichern fehlt: es kann gespeichert sein. Die
/// Karten ING und Consors lesen nur ihre Sicht nach, alle Einstellungen neu zu lesen verwürfe die Eingaben; ein zweites
/// Speichern schreibt dieselben Werte.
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

/// Die Sätze der Karte Consors, wenn die Antwort auf „Verbindung testen“ oder „Mit TAN anmelden“ fehlt: BB liest die Sicht
/// neu und schickt weder Test noch TAN noch einmal.
let consorsTestAnswerLostText =
    "Antwort auf „Verbindung testen“ fehlt. Die Consorsbank kann den Anmeldeversuch trotzdem erhalten haben, BB liest den Stand neu."

let consorsTanAnswerLostText =
    "Antwort auf „Mit TAN anmelden“ fehlt. Die Anmeldung kann trotzdem gelungen sein, BB liest den Stand neu."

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
    /// Kennung und PIN gesetzt, ein Importkonto oder Depot gewählt, keine Sperre: „Eingerichtet“ (grün).
    | IngReady
    /// Kennung und PIN gesetzt, weder Importkonto noch Depot gewählt: „Nichts gewählt“ (gelb).
    | IngNothingChosen
    /// Kennung oder PIN fehlt: „Nicht eingerichtet“ (gelb, braucht dich, wie die Karte Comdirect).
    | IngNotSetUp
    /// Eine Anmeldeablehnung sperrt den Aufruf: „Gesperrt“ (gelb, braucht dich).
    | IngBlocked

let ingStatus (view: IngSettingsView) : IngStatus =
    match view.LoginBlock with
    | Some _ -> IngBlocked
    | None when Components.BankConnectionBadge.ingSetUp view -> IngReady
    | None when view.HasUser && view.HasPin -> IngNothingChosen
    | None -> IngNotSetUp

let ingStatusText (status: IngStatus) : string =
    match status with
    | IngReady -> "Eingerichtet"
    | IngNothingChosen -> nothingChosenText
    | IngNotSetUp -> notSetUpText
    | IngBlocked -> "Gesperrt"

/// Der unlesbare Sperr-Wert des Servers (`unreadableLoginBlock`: Passwort falsch ohne Codes, kleinster Zeitpunkt), bei ING
/// und Consors derselbe. Er bekommt einen eigenen Satz, weil `ingLoginRejectedText` und `consorsLoginRejectedText` sonst
/// „Code 9942“ nennten, obwohl der Code unbekannt ist.
let isUnreadableBlock (block: BankLoginBlock) : bool =
    block.Kind = WrongPassword && block.Codes.IsEmpty && block.RejectedAt.Year <= 1

/// Der Satz der Sperre in den Karten ING und Consors; `rejected` ist der Satz zu einer lesbaren Sperre.
let private bankBlockText (bank: ImportBank) (rejected: BankLoginBlock -> string) (block: BankLoginBlock) : string =
    if isUnreadableBlock block then
        let name = importBankInSentence bank
        $"BB kann die letzte Antwort der {name} nicht mehr lesen und fragt die {name} deshalb nicht an, damit kein Fehlversuch "
        + "den Zugang sperrt. Trag das Passwort fürs Online-Banking neu ein und speichere es."
    else rejected block

let ingBlockText (block: BankLoginBlock) : string = bankBlockText ImportBank.Ing ingLoginRejectedText block

/// „Verbindung testen“ steht in den Karten ING und Consors bei einer Sperre Passwort falsch nicht da: der Test schickte
/// dasselbe abgelehnte Passwort noch einmal (ADR 0102, Nachtrag 2026-11-22). Nur „Zugangsdaten speichern“ hebt sie auf.
let testOffered (block: BankLoginBlock option) : bool =
    match block with
    | Some { Kind = WrongPassword } -> false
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

/// Der Satz über der Kontenliste nach einem gelungenen Verbindungstest, mit den Depots („und 3 Depots“, banking-import-h6qw5).
let ingVerifiedText (count: int) (depotCount: int) : string =
    let accounts = if count = 1 then "1 Konto" else $"{count} Konten"
    let depots =
        match depotCount with
        | 0 -> ""
        | 1 -> " und 1 Depot"
        | n -> $" und {n} Depots"
    $"Verbunden. Die ING liefert {accounts} mit Umsätzen{depots}."

/// Die Depots für den Block „Depots“ nach einem gelungenen Verbindungstest: vorbelegt ohne Häkchen, ein schon gewähltes
/// Depot (`saved`, gleicher Schlüssel) mit Häkchen, damit „Konten speichern“ es nicht abwählt. Das Feld „Name im
/// Kassenbuch“ ist mit dem Produktnamen vorbelegt.
let ingDepotDraftsOf (saved: ChosenDepot list) (offers: DepotOffer list) : DepotDraft list =
    offers
    |> List.map (fun offer ->
        { Key = offer.Key
          Product = offer.Product
          LedgerAccountName = offer.LedgerAccountName
          Chosen = saved |> List.exists (fun s -> s.DepotKey = offer.Key)
          Name = offer.Product })

/// Das Feld „Name im Kassenbuch“ steht nur bei einem Depot mit Häkchen, das noch kein Konto im Kassenbuch hat.
let depotNameShown (draft: DepotDraft) : bool = draft.Chosen && draft.LedgerAccountName.IsNone

/// Die Id des Felds „Name im Kassenbuch“ eines Depots.
let ingDepotNameFieldId (key: string) : string = $"ing-depot-name-{key}"

/// Was „Konten speichern“ schickt: die Konten mit Häkchen und die Depots mit Häkchen, je in ihrer Reihenfolge, ein Aufruf.
let ingSelectionOf (drafts: IngAccountDraft list) (depots: DepotDraft list) : IngImportSelection =
    { ImportAccounts = ingChoicesOf drafts
      ImportDepots =
        depots
        |> List.filter (fun depot -> depot.Chosen)
        |> List.map (fun depot -> { ChoiceKey = depot.Key; ChoiceName = depot.Name }) }

/// Die gewählten Depots nach dem Speichern (ING und Consors), wie der Server sie danach zeigt: Produktname, Schlüssel und der
/// Name des Kontos (vorhanden oder aus dem Feld).
let chosenDepotsOf (depots: DepotDraft list) (sent: DepotChoice list) : ChosenDepot list =
    sent
    |> List.choose (fun choice ->
        depots
        |> List.tryFind (fun d -> d.Key = choice.ChoiceKey)
        |> Option.map (fun d ->
            { DepotLabel = d.Product
              DepotKey = d.Key
              DepotAccountName = d.LedgerAccountName |> Option.defaultValue (choice.ChoiceName.Trim()) }))

/// Die Zeile „✓ …“ nach „Konten speichern“, mit den Depots wie `ingVerifiedText` („1 Konto und 1 Depot gespeichert“);
/// ohne Depot der Satz nur über die Konten.
let ingAccountsSavedText (count: int) (depotCount: int) : string =
    let depots = if depotCount = 1 then "1 Depot" else $"{depotCount} Depots"
    match count, depotCount with
    | 0, 0 -> "Gespeichert: kein Konto"
    | 1, 0 -> "1 Konto gespeichert"
    | n, 0 -> $"{n} Konten gespeichert"
    | 0, _ -> $"Gespeichert: kein Konto und {depots}"
    | 1, _ -> $"1 Konto und {depots} gespeichert"
    | n, _ -> $"{n} Konten und {depots} gespeichert"

/// Die Zeile „✓ …“ nach „Zugangsdaten speichern“ der Karten ING und Consors.
let bankCredentialsSavedText = "Zugangsdaten gespeichert"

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

// ============================================
// Karte Consors (banking-import-nqgt0, ADR 0126)
// ============================================

/// Die Consors-Einstellungen, wie der Server sie liefert. `None` vor dem Laden und bei Fixtures von vor Consors.
let consorsSettingsView (model: Model) : ConsorsSettingsView option =
    loadedSettings model |> Option.bind (fun s -> s.Consors)

/// Der Status im Kopf der Karte Consors und der Grund eines Eintrags in „Zu tun“.
type ConsorsStatus =
    /// Kennung und PIN gesetzt, ein Depot gewählt, nichts hält den Abruf auf: „Eingerichtet“ (grün).
    | ConsorsReady
    /// Kennung und PIN gesetzt, kein Depot gewählt: „Nichts gewählt“ (gelb).
    | ConsorsNothingChosen
    | ConsorsNotSetUp
    /// Eine Anmeldeablehnung sperrt den Abruf: „Gesperrt“ (gelb).
    | ConsorsBlocked of BankLoginBlock
    /// Die Bank verlangt eine TAN: „TAN nötig“ (gelb).
    | ConsorsTanOpen

/// Sperre und „TAN nötig“ stehen nur nach einem Schreibfehler zugleich, dann geht die Sperre vor.
let consorsStatus (view: ConsorsSettingsView) : ConsorsStatus =
    match view.LoginBlock with
    | Some block -> ConsorsBlocked block
    | None when view.TanNeeded -> ConsorsTanOpen
    | None when Components.BankConnectionBadge.consorsSetUp view -> ConsorsReady
    | None when view.HasUser && view.HasPin -> ConsorsNothingChosen
    | None -> ConsorsNotSetUp

let consorsStatusText (status: ConsorsStatus) : string =
    match status with
    | ConsorsReady -> "Eingerichtet"
    | ConsorsNothingChosen -> nothingChosenText
    | ConsorsNotSetUp -> notSetUpText
    | ConsorsBlocked _ -> "Gesperrt"
    | ConsorsTanOpen -> "TAN nötig"

/// Was die Karte Consors zeigt, immer genau eines.
type ConsorsBody =
    /// Bearbeiten der Zugangsdaten.
    | ConsorsCredentialsBody
    /// Depot wählen.
    | ConsorsPickBody of DepotDraft list
    /// Die TAN-Eingabe. Sie hängt an `TanNeeded` des Servers und steht deshalb auch nach einem Neuladen da.
    | ConsorsTanBody
    /// Lesen, bei einer Sperre mit dem gelben Hinweis.
    | ConsorsReadBody

let consorsBody (view: ConsorsSettingsView) (model: Model) : ConsorsBody =
    match model.EditingSection, model.ConsorsPick, consorsStatus view with
    | Some ConsorsSection, _, _ -> ConsorsCredentialsBody
    | _, Some drafts, _ -> ConsorsPickBody drafts
    | _, None, ConsorsTanOpen -> ConsorsTanBody
    | _ -> ConsorsReadBody

let consorsBlockText (block: BankLoginBlock) : string = bankBlockText ImportBank.Consors consorsLoginRejectedInCardText block

/// „Verbindung testen“ ist gesperrt ohne Kennung und PIN und solange ein Aufruf der Karte läuft.
let consorsTestLocked (model: Model) : bool =
    model.ConsorsCall.IsSome
    || not (consorsSettingsView model |> Option.exists (fun v -> v.HasUser && v.HasPin))

/// „Mit TAN anmelden“ ist gesperrt ohne Eingabe und solange ein Aufruf der Karte läuft. View und `update` rufen nur diese
/// Funktion, damit ein Doppeltipp genau einen Aufruf schickt.
let consorsTanLocked (model: Model) : bool =
    model.ConsorsCall.IsSome || String.IsNullOrWhiteSpace model.ConsorsTanInput

/// Die Fehler an diesem Platz der Karte Consors, in der Reihenfolge des Servers.
let consorsFaultsAt (place: ConsorsFaultPlace) (model: Model) : string list =
    model.ConsorsFaults |> List.filter (fun (at, _) -> at = place) |> List.map snd

/// Der Name, mit dem das Feld „Name im Kassenbuch“ vorbelegt ist: die Bank nennt das Depot nur „Depot“.
let consorsDepotDefaultName = "Consors-Depot"

/// Die Depots zur Wahl: das gespeicherte mit Häkchen. Ist noch keins gespeichert und liefert die Bank genau eines, hat es das
/// Häkchen (Skizze Wählen); bei mehreren wählt Roman.
let consorsDepotDraftsOf (saved: ChosenDepot option) (offers: DepotOffer list) : DepotDraft list =
    let isChosen (offer: DepotOffer) =
        match saved with
        | Some depot -> depot.DepotKey = offer.Key
        | None -> offers.Length = 1
    offers
    |> List.map (fun offer ->
        { Key = offer.Key
          Product = offer.Product
          LedgerAccountName = offer.LedgerAccountName
          Chosen = isChosen offer
          Name = consorsDepotDefaultName })

/// Häkchen setzen oder nehmen: der Server nimmt genau ein Depot, ein neues Häkchen nimmt das alte weg.
let toggleConsorsDepot (key: string) (drafts: DepotDraft list) : DepotDraft list =
    drafts |> List.map (fun draft -> { draft with Chosen = draft.Key = key && not draft.Chosen })

/// Was „Depot speichern“ schickt: das Depot mit Häkchen, ohne Häkchen `None`.
let consorsChoiceOf (drafts: DepotDraft list) : DepotChoice option =
    drafts
    |> List.tryFind (fun draft -> draft.Chosen)
    |> Option.map (fun draft -> { ChoiceKey = draft.Key; ChoiceName = draft.Name })

/// Der Satz unter den Depots zur Wahl der Karten ING und Consors.
let depotNoteText =
    "BB holt beim Abrufen den Bestand des Depots. Ohne Häkchen endet nur der Abruf, das Konto bleibt im Kassenbuch."

/// Der Server nimmt nur ein Depot der Consorsbank, Kästchen lassen eine Mehrfachwahl erwarten.
let consorsDepotNoteText (count: int) : string =
    if count > 1 then "BB ruft genau ein Depot ab. " + depotNoteText else depotNoteText

/// `data-testid` der TAN-Eingabe und die Id ihres Felds.
let consorsTanTestId = "settings-consors-tan"
let consorsTanFieldId = "consors-tan"

/// Die Id des Felds „Name im Kassenbuch“ eines Depots.
let consorsDepotNameFieldId (key: string) : string = $"consors-depot-name-{key}"

/// Der Satz nach einer gelungenen Anmeldung mit den gelieferten Depots, mindestens einem.
let consorsVerifiedText (count: int) : string =
    let depots = if count = 1 then "1 Depot" else $"{count} Depots"
    $"Verbunden. Die Consorsbank liefert {depots}."

/// Der Satz nach einer gelungenen Anmeldung ohne Depot. Gelb: ohne Depot ruft BB nichts ab.
let consorsNoDepotText =
    "Verbunden, aber die Consorsbank liefert kein Depot. Prüfe im Online-Banking, ob dieser Zugang ein Depot hat."

/// Der Satz nach „Mit TAN anmelden“, wenn der Aufruf den Bestand holte.
let consorsHoldingsRecordedText = "Angemeldet. Der Depotbestand ist aktuell."

/// Am Feld, wenn die Bank die TAN ablehnt. BB schickt sie nie noch einmal.
let consorsTanRejectedText = "Die Consorsbank hat die TAN abgelehnt. Erzeuge in der App eine neue."

/// Am Feld, wenn die Bank auf die TAN hin wieder eine verlangt.
let consorsTanStillNeededText = "Die Consorsbank verlangt weiter eine TAN. Erzeuge in der App eine neue."

/// Die Zeile „✓ …“ nach „Depot speichern“.
let consorsDepotSavedText (choice: DepotChoice option) : string =
    if choice.IsSome then "Depot gespeichert" else "Gespeichert: kein Depot"

/// Steht in der Karte Consors etwas, das ein Schließen verwürfe: getippte Zugangsdaten oder eine geänderte Depotwahl?
let consorsInputOpen (model: Model) : bool =
    let typedCredentials =
        model.EditingSection = Some ConsorsSection && (model.ConsorsUserIdInput <> "" || model.ConsorsPinInput <> "")
    let changedPick =
        match model.ConsorsPick with
        | Some drafts ->
            let saved = consorsSettingsView model |> Option.bind (fun view -> view.Depot)
            let offers =
                drafts |> List.map (fun d -> { Key = d.Key; Product = d.Product; LedgerAccountName = d.LedgerAccountName } : DepotOffer)
            drafts <> consorsDepotDraftsOf saved offers
        | None -> false
    typedCredentials || changedPick

/// Die Wörter der Karte ING und der Karte „Konten“ für ein Zielkonto. Die Konten kommen aus dem Kassenbuch
/// (`getBudgetAccounts`), die Wahl bleibt über die YNAB-Konto-Id (ADR 0118 Punkt 3).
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

let ingTargetWords : IngTargetWords =
    { Label = "Konto"
      Loading = "Konten werden geladen…"
      NotLoaded = "Konten nicht geladen"
      Choose = "Konto wählen"
      LoadFailed = "Die Konten konnten nicht geladen werden."
      Unknown = "unbekanntes Konto"
      UnknownNotLoaded = "Konto (nicht geladen)" }

/// Der Satz unter den Konten für den Import.
[<Literal>]
let IngStartDateNote = "Buchungen vor dem Stichtag holt BB nicht."

/// Der Name des Zielkontos in der Zeile „nach …“; solange die Konten fehlen, ein Platzhalter.
let ingTargetName (accounts: RemoteData<YnabAccount list>) (YnabAccountId id) : string =
    let words = ingTargetWords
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
// Karte „Konten“ (ynab-sync-hvgyk, ynab-sync-km6rx)
// ============================================

/// Titel und Beschriftungen der Karte „Konten“.
[<Literal>]
let AccountsCardTitle = "Konten"

[<Literal>]
let ImportAccountLabel = "Konto für den Comdirect-Import"

[<Literal>]
let QuickAddAccountLabel = "Konto für Neue Buchung"

/// Der Erklärsatz unter „Konto für Neue Buchung“.
[<Literal>]
let QuickAddAccountHelp = "Vorbelegt bei „+ Buchung“ ohne Kontofilter"
