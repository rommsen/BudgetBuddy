module Components.Settings.State

open System
open Elmish
open Client
open Components.Settings.Types
open Types
open Shared.Domain

module Persons = Components.Settings.Persons
module ExpectedIncomes = Components.Settings.ExpectedIncomes
module Users = Components.Settings.Users
module Notifications = Components.Settings.Notifications

module DateField = Client.DesignSystem.DateField
module Viewport = Client.DesignSystem.Viewport

/// Der Vorgang eines Datenbankfehlers als Wort nach „beim“. Unbekannte Vorgänge heißen „Speichern“: die Seite
/// liest und schreibt nur Einstellungen.
let private operationLabel (operation: string) : string =
    match operation with
    | "load" | "read" -> "Lesen"
    | _ -> "Speichern"

/// Ein Fehler der Einstellungen als deutscher Satz, ohne technischen Vorsatz (§8, banking-import-vwhfm).
let settingsErrorToString (error: SettingsError) : string =
    match error with
    | SettingsError.ComdirectCredentialsInvalid (_, reason) -> $"Comdirect-Zugangsdaten ungültig: {reason}"
    | SettingsError.ComdirectConnectionTestFailed reason -> $"Verbindungstest gescheitert: {reason}"
    | SettingsError.ComdirectTanRejected -> comdirectTanRejectedText
    | SettingsError.EncryptionFailed msg -> $"Verschlüsselung gescheitert: {msg}"
    // Eine Ablehnung der Validierung ist schon ein Satz für die Seite.
    | SettingsError.DatabaseError ("validation", msg) -> msg
    | SettingsError.DatabaseError (op, msg) -> $"Datenbankfehler beim {operationLabel op}: {msg}"
    | SettingsError.NotConfigured what -> $"{what} nicht gespeichert"
    | SettingsError.IngLoginRejected block -> ingLoginRejectedText block
    | SettingsError.IngConnectionFailed reason -> reason
    | SettingsError.IngSettingsInvalid errors -> String.concat " " errors
    | SettingsError.ConsorsLoginRejected block -> consorsLoginRejectedText block
    | SettingsError.ConsorsConnectionFailed reason -> reason
    | SettingsError.ConsorsSettingsInvalid errors -> String.concat " " errors

let init () : Model * Cmd<Msg> =
    let model = {
        Settings = NotAsked
        RevealIngCard = false
        RevealConsorsCard = false
        RevealExpectedIncomes = false
        ComdirectClientIdInput = ""
        ComdirectClientSecretInput = ""
        ComdirectUsernameInput = ""
        ComdirectPasswordInput = ""
        ComdirectAccountIdInput = ""
        SyncDaysInput = 30
        AutoFetchEnabledInput = defaultAutoFetchEnabled
        AutoFetchIntervalInput = defaultAutoFetchIntervalMinutes
        SyncSave = None
        Feedback = None
        Flash = None
        BankFlashPending = false
        ComdirectConnectionValid = NotAsked
        ComdirectAuthPending = false
        ComdirectTanConfirm = NotAsked
        ComdirectCredentialsSave = NotAsked
        BankStatus = NotAsked
        BankStatusReadVersion = 0
        ConfirmingBankDisconnect = false
        BankDisconnect = DisconnectReady None
        IngUserIdInput = ""
        IngPinInput = ""
        IngCall = None
        IngPick = None
        IngDepotPick = []
        IngFaults = []
        IngYnabAccounts = NotAsked
        ConsorsUserIdInput = ""
        ConsorsPinInput = ""
        ConsorsTanInput = ""
        ConsorsCall = None
        ConsorsPick = None
        ConsorsFaults = []
        BankViewsRead = 0
        BankViewsOutdated = false
        EditingSection = None
        Persons = Persons.init
        ExpectedIncomes = ExpectedIncomes.init
        Users = Users.initFor (DeviceUser.read ())
        Notifications = Notifications.init
    }
    // Die Nutzer lädt schon der Start der App: „Wer bist du?“ steht vor jeder Seite.
    model, Cmd.batch [ Cmd.ofMsg LoadSettings; Cmd.ofMsg (UsersMsg Users.Load) ]

/// "Bank trennen" schreibt und wird nie wiederholt. `call` ist der Remoting-Aufruf, unter .NET ein
/// Ersatz. Geht die Antwort verloren, ist das `BankDisconnectAnswerLost`: ein eigener Fall, kein Text
/// (`DisconnectFailure.AnswerMissing`, `bankDisconnectNote`).
let disconnectBankCmd (call: unit -> Async<Result<unit, SyncError>>) : Cmd<Msg> =
    Cmd.OfAsync.either
        call
        ()
        BankDisconnectFinished
        (fun _ -> BankDisconnectAnswerLost)

/// Nur am PC und nur, wenn der Fokus noch in der TAN-Eingabe oder nirgends ist: am Handy ginge sonst die Tastatur auf,
/// obwohl Roman erst in die App muss.
let private focusConsorsTan () =
    let active = Browser.Dom.document.activeElement
    let free =
        isNull active
        || active.nodeName = "BODY"
        || (active.closest $"[data-testid='{consorsTanTestId}']").IsSome
    if free && Viewport.isFinePointer () then
        Viewport.focusAndReveal $"#{consorsTanFieldId}" (Client.DesignSystem.Input.fieldErrorId consorsTanFieldId)

/// Die Aufrufe der Karten Comdirect und Sync-Einstellungen als Funktionswerte (Doktrin Punkt 1): `update` schließt
/// `livePorts` an, Tests zählen die Aufrufe. Ein Port wird schon beim Bauen des Cmd aufgerufen; das Async startet erst
/// mit dem Cmd. Die Live-Ports berühren `Client.Api` erst beim Start des Async, unter .NET also nie.
type SettingsPorts = {
    TestComdirectConnection: unit -> Async<SettingsResult<ComdirectConnectionTest>>
    ConfirmComdirectTan: unit -> Async<SettingsResult<unit>>
    SaveComdirectCredentials: ComdirectSettings -> Async<SettingsResult<unit>>
    SaveSyncSettings: SyncSettings -> Async<SettingsResult<unit>>
    DisconnectBank: unit -> Async<Result<unit, SyncError>>
    /// Die Einstellungen lesen: beim Laden der Seite und still für die Karten ING und Consors.
    GetSettings: unit -> Async<AppSettingsView>
    /// Die Konten des Budgets (Karte ING und Karte „Konten“).
    GetBudgetAccounts: unit -> Async<Result<YnabAccount list, string>>
    /// Karte ING: „Zugangsdaten speichern“, „Verbindung testen“ und „Konten speichern“ (banking-import-fw53m).
    SaveIngCredentials: IngCredentials -> Async<SettingsResult<unit>>
    TestIngConnection: unit -> Async<SettingsResult<IngConnectionTest>>
    SaveIngImportAccounts: IngImportSelection -> Async<SettingsResult<unit>>
    /// Karte Consors: „Zugangsdaten speichern“, „Verbindung testen“, „Mit TAN anmelden“ und „Depot speichern“
    /// (banking-import-nqgt0).
    SaveConsorsCredentials: ConsorsCredentials -> Async<SettingsResult<unit>>
    TestConsorsConnection: unit -> Async<SettingsResult<ConsorsConnection>>
    ConnectConsorsWithTan: string -> Async<SettingsResult<ConsorsConnection>>
    SaveConsorsDepot: DepotChoice option -> Async<SettingsResult<unit>>
    /// Fokus aufs TAN-Feld, sein Fehler ins Bild.
    FocusConsorsTan: unit -> unit
    /// Karte „Personen“ (factsheets-pqk6h): Lesen, Anlegen, Umbenennen, Löschen und Fokus.
    Persons: Persons.PersonsPorts
    /// Erwartete Einnahmen (budgeting-sctz7): Lesen, Auswahl, Speichern, Entfernen und Fokus.
    ExpectedIncomes: ExpectedIncomes.ExpectedIncomesPorts
    /// Nutzer (infrastructure-hndrc): Lesen, Anlegen, Umbenennen, Merken und Fokus.
    Users: Users.UsersPorts
    /// Nachrichten auf diesem Gerät (ledger-fkbqw): Lesen, Schalten und Testnachricht.
    Notifications: Notifications.NotificationsPorts
}

let livePorts : SettingsPorts = {
    TestComdirectConnection = fun () -> async { return! Api.settings.testComdirectConnection () }
    ConfirmComdirectTan = fun () -> async { return! Api.settings.confirmComdirectTan () }
    SaveComdirectCredentials = fun credentials -> async { return! Api.settings.saveComdirectCredentials credentials }
    SaveSyncSettings = fun settings -> async { return! Api.settings.saveSyncSettings settings }
    DisconnectBank = fun () -> async { return! Api.sync.disconnectBank () }
    GetSettings = fun () -> async { return! Retry.reading Api.settings.getSettings () }
    GetBudgetAccounts = fun () -> async { return! Retry.reading (fun () -> Api.ledger.getBudgetAccounts ()) () }
    SaveIngCredentials = fun credentials -> async { return! Api.settings.saveIngCredentials credentials }
    TestIngConnection = fun () -> async { return! Api.settings.testIngConnection () }
    SaveIngImportAccounts = fun choices -> async { return! Api.settings.saveIngImportAccounts choices }
    SaveConsorsCredentials = fun credentials -> async { return! Api.settings.saveConsorsCredentials credentials }
    TestConsorsConnection = fun () -> async { return! Api.settings.testConsorsConnection () }
    ConnectConsorsWithTan = fun tan -> async { return! Api.settings.connectConsorsWithTan tan }
    SaveConsorsDepot = fun choice -> async { return! Api.settings.saveConsorsDepot choice }
    FocusConsorsTan = focusConsorsTan
    Persons = Persons.livePorts
    ExpectedIncomes = ExpectedIncomes.livePorts
    Users = Users.livePorts
    Notifications = Notifications.livePorts
}

/// Die Antwort auf ein Speichern: die des Servers, oder `AnswerMissing`, wenn sie unterwegs verloren ging.
let private saveCmd (pending: Async<SettingsResult<unit>>) (answered: Result<unit, SaveFailure> -> Msg) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> pending)
        ()
        (fun result -> answered (Result.mapError SaveFailure.Refused result))
        (fun ex -> answered (Error (SaveFailure.AnswerMissing (Retry.failureText ex))))

/// Speichert die Sync-Einstellungen für „Automatisch abrufen“. `call` ist der Port.
let saveAutoFetchCmd (call: SyncSettings -> Async<SettingsResult<unit>>) (settings: SyncSettings) : Cmd<Msg> =
    saveCmd (call settings) (fun result -> AutoFetchSaved (settings, result))

/// Die Meldung am Schalter oder Auswahlfeld: eine Ablehnung der Validierung steht rot ohne technischen Vorsatz da, eine
/// fehlende Antwort gelb mit eigenem Satz.
let autoFetchNote (failure: SaveFailure) : SettingsNote =
    saveFailureNote settingsErrorToString autoFetchAnswerMissingText failure

/// So lange leuchtet eine Zeile (passend zu `feedbackFlash` in styles.css, wie in den Regeln).
let flashDurationMs = 700

/// Die Zeile leuchtet; nach `flashDurationMs` nimmt `FlashEnded` die Klasse ab (auch ohne Bewegung nötig).
let private startFlash (target: FlashTarget) (model: Model) : Model * Cmd<Msg> =
    { model with Flash = Some target }, Debounce.delayed flashDurationMs (FlashEnded target)

/// Das offene Formular nach dem Speichern von `section`: nur dieses schließt, ein inzwischen geöffnetes bleibt.
let private editingAfterSave (section: SettingsSection) (model: Model) : SettingsSection option =
    model.EditingSection |> Option.filter ((<>) section)

/// Ein Formular ist gespeichert: der Kopf zeigt „✓ Gespeichert“, die geänderte Zeile leuchtet.
let private savedForm (section: SettingsSection) (model: Model) : Model * Cmd<Msg> =
    startFlash (SectionRow section) { model with Feedback = Some (CardHead section, SettingsNote.Done savedText) }

/// Ein Formular ist nicht gespeichert: der Fehler steht am Feld, Abschnitt und Eingaben bleiben.
let private formFault (section: SettingsSection) (error: SettingsError) (model: Model) : Model =
    { model with Feedback = Some (FormField section, SettingsNote.Failed (notSavedText (settingsErrorToString error))) }

/// Wie `formFault`; fehlt die Antwort, steht statt „Nicht gespeichert“ gelb der Satz, dass gespeichert sein kann.
let private saveFault (section: SettingsSection) (failure: SaveFailure) (model: Model) : Model =
    let note = saveFailureNote (settingsErrorToString >> notSavedText) saveAnswerMissingText failure
    { model with Feedback = Some (FormField section, note) }

/// Ein Feld, das selbst speichert: Bestätigung oder Fehler darunter. Das Feld zeigt den gespeicherten Stand.
let private fieldNote (field: SettingsField) (result: Result<unit, YnabError>) (model: Model) : Model =
    let note =
        match result with
        | Ok () -> SettingsNote.Done savedText
        | Error err -> SettingsNote.Failed (notSavedText (ynabErrorText err))
    { model with Feedback = Some (Field field, note) }

/// Ein Fehler im Block Bankverbindung.
let private bankFault (error: SettingsError) (model: Model) : Model =
    { model with Feedback = Some (BankBlock, SettingsNote.Failed (settingsErrorToString error)) }

/// Speichert die Karte Sync-Einstellungen. `call` ist der Port; die Antwort trägt den gesendeten Stand.
let saveSyncDaysCmd (call: SyncSettings -> Async<SettingsResult<unit>>) (settings: SyncSettings) : Cmd<Msg> =
    saveCmd (call settings) (fun result -> SyncSettingsSaved (settings, result))

/// Welches Element ein abgelehntes Speichern ausgelöst hat: gespeichert wird je Mal nur eine Änderung, ein
/// anderer Schalter als gespeichert heißt, der Schalter war es.
let private autoFetchTrigger (model: Model) (sent: SyncSettings) : AutoFetchControl =
    match model.Settings with
    | Success settings when settings.Sync.AutoFetchEnabled <> sent.AutoFetchEnabled -> AutoFetchSwitch
    | _ -> AutoFetchIntervalField

let private startAutoFetchSave (ports: SettingsPorts) (model: Model) : Model * Cmd<Msg> =
    let saving = { model with SyncSave = Some SavingAutoFetch }
    saving, saveAutoFetchCmd ports.SaveSyncSettings (autoFetchSettingsToSave saving)

// ============================================
// Karte ING (banking-import-n4z2a)
// ============================================

/// Ein Fehler der Karten ING und Consors als Satz ohne Vorsatz: die Sätze des Servers sind schon vollständig (Notes der
/// Task: ohne „Nicht gespeichert:“ und ohne „Verschlüsselung gescheitert:“ vor dem fehlenden Schlüssel).
let private bankErrorText (error: SettingsError) : string =
    match error with
    | SettingsError.EncryptionFailed msg -> msg
    | SettingsError.DatabaseError (_, msg) -> msg
    | other -> settingsErrorToString other

/// Der Platz einer Meldung der Validierung zu den Zugangsdaten (rein, Kriterium 3): Benutzerkennung und PIN am Feld,
/// alles andere über „Zugangsdaten speichern“.
let ingCredentialFaultPlace (message: string) : IngFaultPlace =
    if message = ingUserIdMissingText then IngUserIdField
    elif message.StartsWith fintsPinErrorPrefix then IngPinField
    else IngCredentialsForm

/// Die Fehler eines abgelehnten „Zugangsdaten speichern“, je an ihrem Platz.
let ingCredentialFaults (error: SettingsError) : (IngFaultPlace * string) list =
    match error with
    | SettingsError.IngSettingsInvalid messages -> messages |> List.map (fun m -> ingCredentialFaultPlace m, m)
    | other -> [ IngCredentialsForm, bankErrorText other ]

/// Großer Anfang für einen Satz, der nach „Konto 1: “ klein beginnt.
let private sentence (text: string) : string =
    if String.IsNullOrEmpty text then text
    else string (Char.ToUpperInvariant text[0]) + text.Substring 1

/// Nennt die Meldung das Depot mit diesem Schlüssel („Depot …1234: …“), ihr Rest als eigener Satz.
let private depotFaultText (key: string) (message: string) : string option =
    let prefix = depotErrorPrefix key
    if message.StartsWith prefix then Some (sentence (message.Substring prefix.Length)) else None

/// Die Fehler eines abgelehnten „Konten speichern“: „Konto <n>: …“ steht im Block des n-ten gesendeten Kontos, „Depot
/// …1234: …“ im Block dieses Depots am Feld „Name im Kassenbuch“, je als eigener Satz; alles andere über „Konten
/// speichern“.
let ingAccountFaults (sent: IngImportSelection) (error: SettingsError) : (IngFaultPlace * string) list =
    let place (message: string) =
        let atAccount =
            sent.ImportAccounts
            |> List.indexed
            |> List.tryPick (fun (index, choice) ->
                let prefix = ingAccountErrorPrefix (index + 1)
                if message.StartsWith prefix then Some (IngAccountChoice choice.Iban, sentence (message.Substring prefix.Length))
                else None)
        let atDepot () =
            sent.ImportDepots
            |> List.tryPick (fun choice ->
                depotFaultText choice.ChoiceKey message |> Option.map (fun text -> IngDepotChoice choice.ChoiceKey, text))
        atAccount
        |> Option.orElseWith atDepot
        |> Option.defaultValue (IngAccountsForm, message)
    match error with
    | SettingsError.IngSettingsInvalid messages -> messages |> List.map place
    | other -> [ IngAccountsForm, bankErrorText other ]

/// Die ING-Sicht im geladenen Stand ändern; ohne geladenen Stand bleibt alles.
let private withIngView (change: IngSettingsView -> IngSettingsView) (model: Model) : Model =
    match model.Settings with
    | Success settings ->
        match settings.Ing with
        | Some ing -> { model with Settings = Success { settings with Ing = Some (change ing) } }
        | None -> model
    | _ -> model

/// Beginnt ein stilles Lesen der Sicht von ING und Consors, ohne dass es als Aktion zählt (die Rückmeldung bleibt). Ein
/// früheres ist damit überholt. `GetSettings` liest mit `Retry.reading`.
let private rereadBankViews (ports: SettingsPorts) (model: Model) : Model * Cmd<Msg> =
    let read = model.BankViewsRead + 1
    let pending = ports.GetSettings ()
    { model with BankViewsRead = read; BankViewsOutdated = false },
    Cmd.OfAsync.either
        (fun () -> pending)
        ()
        (fun settings -> BankViewsReloaded (read, Ok settings))
        (fun ex -> BankViewsReloaded (read, Error (Retry.failureText ex)))

/// Ist das Feld noch so, wie es gesendet wurde, wird es geleert; Getipptes nach dem Senden bleibt.
let private clearIfSent (sent: string) (current: string) : string =
    if current = sent then "" else current

/// Eine fehlende Antwort auf ein Speichern der Karte ING: gelb am offenen Formular, Formular und Eingaben bleiben.
/// Gespeichert sein kann es trotzdem, BB liest die Sicht nach.
let private ingSaveAnswerMissing (ports: SettingsPorts) (model: Model) : Model * Cmd<Msg> =
    { model with IngCall = None; Feedback = Some (FormField IngSection, SettingsNote.Uncertain saveAnswerMissingText) }
    |> rereadBankViews ports

/// Die YNAB-Konten mit Saldo laden, einmal je Seite (erneut nur nach einem Fehler).
let private loadIngYnabAccounts (ports: SettingsPorts) (model: Model) : Model * Cmd<Msg> =
    match model.IngYnabAccounts with
    | Success _
    | Loading -> model, Cmd.none
    | NotAsked
    | Failure _ ->
        let pending = ports.GetBudgetAccounts ()
        { model with IngYnabAccounts = Loading },
        Cmd.OfAsync.either
            (fun () -> pending)
            ()
            IngYnabAccountsLoaded
            (fun ex -> Error (Retry.failureText ex) |> IngYnabAccountsLoaded)

/// Ein Konto in „Konten für den Import“ ändern.
let private changeDraft (iban: string) (change: IngAccountDraft -> IngAccountDraft) (model: Model) : Model =
    match model.IngPick with
    | Some drafts ->
        { model with IngPick = Some (drafts |> List.map (fun d -> if d.Iban = iban then change d else d)) }
    | None -> model

/// Ein Depot im Block „Depots“ ändern.
let private changeDepot (key: string) (change: DepotDraft -> DepotDraft) (model: Model) : Model =
    { model with IngDepotPick = model.IngDepotPick |> List.map (fun d -> if d.Key = key then change d else d) }

/// Die Nachrichten der Karte ING. Ein Aufruf zur Zeit (`IngCall`): Speichern, Verbindungstest und „Konten speichern“
/// starten nicht, solange einer läuft, und „Bearbeiten“ öffnet dann nicht.
let private ingStep (ports: SettingsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | UpdateIngUserIdInput value -> { model with IngUserIdInput = value }, Cmd.none
    | UpdateIngPinInput value -> { model with IngPinInput = value }, Cmd.none

    | SaveIngCredentials when model.IngCall.IsSome -> model, Cmd.none
    | SaveIngCredentials ->
        let credentials : IngCredentials = { UserId = model.IngUserIdInput; Pin = model.IngPinInput }
        { model with IngCall = Some IngSavingCredentials },
        saveCmd (ports.SaveIngCredentials credentials) (fun result -> IngCredentialsSaved (credentials, result))

    | IngCredentialsSaved (sent, Ok ()) ->
        // Eine neue PIN hebt die Sperre auf; ob eine neue Kennung es tut, weiß nur der Server, darum neu lesen. „PIN
        // eingegeben“ kommt aus dem Gesendeten: eine PIN, die erst während des Speicherns getippt wurde, ist nicht
        // gespeichert.
        let pinEntered = not (String.IsNullOrWhiteSpace sent.Pin)
        let userIdLeft = clearIfSent sent.UserId model.IngUserIdInput
        let pinLeft = clearIfSent sent.Pin model.IngPinInput
        // Steht nach dem Leeren noch Getipptes in einem Feld, bleibt das Formular offen: geschlossen läge der Text
        // unsichtbar im Feld und ginge beim nächsten „Zugangsdaten speichern“ ungefragt mit.
        let typedLeft = userIdLeft <> "" || pinLeft <> ""
        let saved =
            { model with
                IngCall = None
                IngUserIdInput = userIdLeft
                IngPinInput = pinLeft
                IngFaults = []
                EditingSection =
                    (if model.EditingSection = Some IngSection && not typedLeft then None else model.EditingSection)
                Feedback = Some (IngLine, SettingsNote.Done bankCredentialsSavedText) }
            |> withIngView (fun ing ->
                { ing with HasUser = true; HasPin = true; LoginBlock = (if pinEntered then None else ing.LoginBlock) })
        rereadBankViews ports saved

    | IngCredentialsSaved (_, Error (SaveFailure.Refused error)) ->
        { model with IngCall = None; IngFaults = ingCredentialFaults error }, Cmd.none

    | IngCredentialsSaved (_, Error (SaveFailure.AnswerMissing _)) -> ingSaveAnswerMissing ports model

    | TestIngConnection when ingTestLocked model || model.EditingSection = Some IngSection -> model, Cmd.none
    | TestIngConnection ->
        let pending = ports.TestIngConnection ()
        { model with IngCall = Some IngTesting; IngPick = None; IngDepotPick = [] },
        Cmd.OfAsync.either
            (fun () -> pending)
            ()
            (fun result -> IngConnectionTested (DateTime.Today, result))
            (fun ex -> IngTestAnswerLost (Retry.failureText ex))

    | IngConnectionTested (today, Ok answer) ->
        let saved = ingSettingsView model |> Option.map (fun v -> v.Accounts) |> Option.defaultValue []
        let savedDepots = ingSettingsView model |> Option.map (fun v -> v.Depots) |> Option.defaultValue []
        let opened =
            { model with
                IngCall = None
                IngPick = Some (ingDraftsOf today saved answer.BankAccounts)
                IngDepotPick = ingDepotDraftsOf savedDepots answer.OfferedDepots }
            |> withIngView (fun ing -> { ing with LoginBlock = None })
        loadIngYnabAccounts ports opened

    // Die Sperre ist ein Zustand der Karte (gelber Hinweis), keine Meldung (§7.13).
    | IngConnectionTested (_, Error (SettingsError.IngLoginRejected block)) ->
        { model with IngCall = None } |> withIngView (fun ing -> { ing with LoginBlock = Some block }), Cmd.none

    | IngConnectionTested (_, Error error) ->
        { model with IngCall = None; Feedback = Some (IngTestBlock, SettingsNote.Failed (settingsErrorToString error)) },
        Cmd.none

    // Früher rot mit technischem Text, obwohl die ING den Anmeldeversuch erhalten haben kann. BB liest die ING-Sicht neu,
    // damit eine Sperre aus diesem Versuch sichtbar wird, und testet nicht von selbst noch einmal (README,
    // **Verbindungstest ING**).
    | IngTestAnswerLost _ ->
        { model with IngCall = None; Feedback = Some (IngTestBlock, SettingsNote.Uncertain ingTestAnswerLostText) }
        |> rereadBankViews ports

    | IngYnabAccountsLoaded (Ok accounts) -> { model with IngYnabAccounts = Success accounts }, Cmd.none
    | IngYnabAccountsLoaded (Error reason) -> { model with IngYnabAccounts = Failure reason }, Cmd.none
    | ReloadIngYnabAccounts -> loadIngYnabAccounts ports model

    | ToggleIngAccount iban -> changeDraft iban (fun d -> { d with Chosen = not d.Chosen }) model, Cmd.none
    | SetIngAccountYnab (iban, ynab) -> changeDraft iban (fun d -> { d with YnabAccountId = ynab }) model, Cmd.none
    | SetIngAccountStartDate (iban, entry) ->
        // Ungültig getippt: der letzte gültige Stichtag bleibt, der Entwurf trägt die Markierung (wie `DateDraftFromInvalid`
        // im Kassenbuch).
        let change (draft: IngAccountDraft) =
            match entry with
            | DateField.ValidDate day -> { draft with StartDate = Some day; StartDateInvalid = false }
            | DateField.EmptyDate -> { draft with StartDate = None; StartDateInvalid = false }
            | DateField.InvalidDate _ -> { draft with StartDateInvalid = true }
        changeDraft iban change model, Cmd.none

    // Wie bei Consors: ein Häkchen während des Speicherns ginge verloren.
    | ToggleIngDepot _ when model.IngCall.IsSome -> model, Cmd.none
    | ToggleIngDepot key -> changeDepot key (fun d -> { d with Chosen = not d.Chosen }) model, Cmd.none
    | SetIngDepotName (key, name) -> changeDepot key (fun d -> { d with Name = name }) model, Cmd.none

    | SaveIngAccounts when model.IngCall.IsSome || model.IngPick |> Option.forall ingAccountsSaveLocked -> model, Cmd.none
    | SaveIngAccounts ->
        let drafts = model.IngPick |> Option.defaultValue []
        let depots = model.IngDepotPick
        let selection = ingSelectionOf drafts depots
        { model with IngCall = Some IngSavingAccounts },
        saveCmd (ports.SaveIngImportAccounts selection) (fun result -> IngAccountsSaved (drafts, depots, selection, result))

    // Konten und Depots aus der Nachricht, nicht aus `IngPick`: die Liste kann inzwischen zu sein.
    | IngAccountsSaved (drafts, depots, sent, Ok ()) ->
        let accounts = ingImportAccountsOf drafts sent.ImportAccounts
        let chosenDepots = chosenDepotsOf depots sent.ImportDepots
        { model with
            IngCall = None
            IngPick = None
            IngDepotPick = []
            IngFaults = []
            Feedback = Some (IngLine, SettingsNote.Done (ingAccountsSavedText sent.ImportAccounts.Length sent.ImportDepots.Length)) }
        |> withIngView (fun ing -> { ing with Accounts = accounts; Depots = chosenDepots }),
        Cmd.none

    | IngAccountsSaved (_, _, sent, Error (SaveFailure.Refused error)) ->
        { model with IngCall = None; IngFaults = ingAccountFaults sent error }, Cmd.none

    | IngAccountsSaved (_, _, _, Error (SaveFailure.AnswerMissing _)) -> ingSaveAnswerMissing ports model

    | _ -> model, Cmd.none

// ============================================
// Karte Consors (banking-import-nqgt0)
// ============================================

/// Die Fehler eines abgelehnten „Zugangsdaten speichern“ der Karte Consors: Kennung und PIN am Feld, alles andere über dem
/// Knopf.
let private consorsCredentialFaults (error: SettingsError) : (ConsorsFaultPlace * string) list =
    let place (message: string) =
        if message = consorsUserIdMissingText || message = consorsUserIdInvalidText then ConsorsUserIdField
        elif message.StartsWith fintsPinErrorPrefix then ConsorsPinField
        else ConsorsCredentialsForm
    match error with
    | SettingsError.ConsorsSettingsInvalid messages -> messages |> List.map (fun m -> place m, m)
    | other -> [ ConsorsCredentialsForm, bankErrorText other ]

/// Die Fehler eines abgelehnten „Depot speichern“: am Depot, das der Satz nennt, sonst über dem Knopf.
let private consorsDepotFaults (sent: DepotChoice option) (error: SettingsError) : (ConsorsFaultPlace * string) list =
    let place (message: string) =
        sent
        |> Option.bind (fun choice ->
            depotFaultText choice.ChoiceKey message |> Option.map (fun text -> ConsorsDepotChoice choice.ChoiceKey, text))
        |> Option.defaultValue (ConsorsDepotForm, message)
    match error with
    | SettingsError.ConsorsSettingsInvalid messages -> messages |> List.map place
    | other -> [ ConsorsDepotForm, bankErrorText other ]

/// Eine TAN bleibt nur stehen, solange ihr Feld dasteht: verlangt die Bank keine mehr, fällt die getippte weg.
let private dropClosedTan (model: Model) : Model =
    match consorsSettingsView model |> Option.map consorsStatus with
    | Some ConsorsTanOpen -> model
    | _ -> { model with ConsorsTanInput = "" }

/// Die Consors-Sicht im geladenen Stand ändern; ohne geladenen Stand bleibt alles.
let private withConsorsView (change: ConsorsSettingsView -> ConsorsSettingsView) (model: Model) : Model =
    match model.Settings with
    | Success ({ Consors = Some consors } as settings) ->
        { model with Settings = Success { settings with Consors = Some (change consors) } } |> dropClosedTan
    | _ -> model

/// Was der Server nach einer Antwort der Bank führt: höchstens eines von Sperre und „TAN nötig“.
let private withConsorsLogin (block: BankLoginBlock option) (tanNeeded: bool) (model: Model) : Model =
    model |> withConsorsView (fun consors -> { consors with LoginBlock = block; TanNeeded = tanNeeded })

/// Eine fehlende Antwort auf ein Speichern der Karte Consors: gelb am offenen Formular, Formular und Eingaben bleiben.
/// Gespeichert sein kann es trotzdem, BB liest die Sicht nach.
let private consorsSaveAnswerMissing (ports: SettingsPorts) (model: Model) : Model * Cmd<Msg> =
    { model with ConsorsCall = None; Feedback = Some (FormField ConsorsSection, SettingsNote.Uncertain saveAnswerMissingText) }
    |> rereadBankViews ports

/// Die Antwort auf „Verbindung testen“ oder „Mit TAN anmelden“; `withTan` sagt, welches von beiden lief. `model` hat schon
/// keinen Aufruf und keine TAN mehr. Was eine Antwort über Sperre und „TAN nötig“ nicht sicher sagt, liest BB nach.
let private consorsAnswered
    (ports: SettingsPorts)
    (withTan: bool)
    (answer: Result<ConsorsConnection, SettingsError>)
    (model: Model)
    : Model * Cmd<Msg> =
    let failed (text: string) (model: Model) =
        { model with Feedback = Some (ConsorsTestBlock, SettingsNote.Failed text) } |> rereadBankViews ports
    match answer with
    | Ok (ConsorsConnected (offers, HoldingsNotAsked)) ->
        let ready = withConsorsLogin None false model
        match consorsSettingsView ready with
        // Ohne Depot nichts zu wählen.
        | _ when offers.IsEmpty -> { ready with Feedback = Some (ConsorsTestBlock, SettingsNote.Uncertain consorsNoDepotText) }, Cmd.none
        | Some view -> { ready with ConsorsPick = Some (consorsDepotDraftsOf view.Depot offers) }, Cmd.none
        // Lädt die Seite gerade, kennt BB das gespeicherte Depot nicht, und eine Wahl ohne sein Häkchen wählte es beim
        // Speichern ab.
        | None -> { ready with Feedback = Some (ConsorsLine, SettingsNote.Done (consorsVerifiedText offers.Length)) }, Cmd.none
    | Ok (ConsorsConnected (_, HoldingsRecorded)) ->
        { withConsorsLogin None false model with Feedback = Some (ConsorsLine, SettingsNote.Done consorsHoldingsRecordedText) }
        |> rereadBankViews ports
    | Ok (ConsorsConnected (_, HoldingsFailed problem)) -> withConsorsLogin None false model |> failed problem
    | Ok ConsorsTanNeeded ->
        { withConsorsLogin None true model with
            ConsorsFaults = (if withTan then [ ConsorsTanField, consorsTanStillNeededText ] else []) },
        Cmd.none
    | Ok ConsorsTanRejected ->
        { withConsorsLogin None true model with ConsorsFaults = [ ConsorsTanField, consorsTanRejectedText ] }, Cmd.none
    // Die Sperre ist ein Zustand der Karte (gelber Hinweis), keine Meldung (§7.13).
    | Error (SettingsError.ConsorsLoginRejected block) -> withConsorsLogin (Some block) false model, Cmd.none
    | Error (SettingsError.ConsorsSettingsInvalid messages) when withTan ->
        { model with ConsorsFaults = messages |> List.map (fun m -> ConsorsTanField, m) }, Cmd.none
    | Error error -> model |> failed (bankErrorText error)

/// Die Nachrichten der Karte Consors, nach dem Vorbild der Karte ING. Ein Aufruf zur Zeit (`ConsorsCall`). Die TAN steht nur
/// im Feld: sie geht mit genau einem Aufruf hinaus und ist nach jeder Antwort weg.
let private consorsStep (ports: SettingsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | UpdateConsorsUserIdInput value -> { model with ConsorsUserIdInput = value }, Cmd.none
    | UpdateConsorsPinInput value -> { model with ConsorsPinInput = value }, Cmd.none
    // Das Feld ist währenddessen schreibgeschützt: die Antwort leert es.
    | UpdateConsorsTanInput _ when model.ConsorsCall.IsSome -> model, Cmd.none
    | UpdateConsorsTanInput value -> { model with ConsorsTanInput = value }, Cmd.none

    | SaveConsorsCredentials when model.ConsorsCall.IsSome -> model, Cmd.none
    | SaveConsorsCredentials ->
        let credentials : ConsorsCredentials = { UserId = model.ConsorsUserIdInput; Pin = model.ConsorsPinInput }
        { model with ConsorsCall = Some ConsorsSavingCredentials },
        saveCmd (ports.SaveConsorsCredentials credentials) (fun result -> ConsorsCredentialsSaved (credentials, result))

    // Wie `IngCredentialsSaved`: eine neue PIN hebt Sperre und „TAN nötig“ auf, ob eine neue Kennung es tut, weiß nur der
    // Server. Mit Getipptem bleibt das Formular offen.
    | ConsorsCredentialsSaved (sent, Ok ()) ->
        let pinEntered = not (String.IsNullOrWhiteSpace sent.Pin)
        let userIdLeft = clearIfSent sent.UserId model.ConsorsUserIdInput
        let pinLeft = clearIfSent sent.Pin model.ConsorsPinInput
        let typedLeft = userIdLeft <> "" || pinLeft <> ""
        { model with
            ConsorsCall = None
            ConsorsUserIdInput = userIdLeft
            ConsorsPinInput = pinLeft
            ConsorsFaults = []
            EditingSection =
                (if model.EditingSection = Some ConsorsSection && not typedLeft then None else model.EditingSection)
            Feedback = Some (ConsorsLine, SettingsNote.Done bankCredentialsSavedText) }
        |> withConsorsView (fun consors ->
            { consors with
                HasUser = true
                HasPin = true
                LoginBlock = (if pinEntered then None else consors.LoginBlock)
                TanNeeded = consors.TanNeeded && not pinEntered })
        |> rereadBankViews ports

    | ConsorsCredentialsSaved (_, Error (SaveFailure.Refused error)) ->
        { model with ConsorsCall = None; ConsorsFaults = consorsCredentialFaults error }, Cmd.none
    | ConsorsCredentialsSaved (_, Error (SaveFailure.AnswerMissing _)) -> consorsSaveAnswerMissing ports model

    | TestConsorsConnection when consorsTestLocked model || model.EditingSection = Some ConsorsSection -> model, Cmd.none
    | TestConsorsConnection ->
        let pending = ports.TestConsorsConnection ()
        { model with ConsorsCall = Some ConsorsTesting; ConsorsPick = None },
        Cmd.OfAsync.either (fun () -> pending) () ConsorsConnectionAnswered (fun ex -> ConsorsConnectionAnswerLost (Retry.failureText ex))

    // Ohne Feld gibt es keine Eingabe: verschwindet es, fällt die TAN weg (`dropClosedTan`, `StartEditing`).
    | ConnectConsorsWithTan when consorsTanLocked model -> model, Cmd.none
    | ConnectConsorsWithTan ->
        let pending = ports.ConnectConsorsWithTan model.ConsorsTanInput
        { model with ConsorsCall = Some ConsorsSendingTan },
        Cmd.OfAsync.either (fun () -> pending) () ConsorsConnectionAnswered (fun ex -> ConsorsConnectionAnswerLost (Retry.failureText ex))

    | ConsorsConnectionAnswered answer ->
        let answered, cmd =
            consorsAnswered ports (model.ConsorsCall = Some ConsorsSendingTan) answer { model with ConsorsCall = None; ConsorsTanInput = "" }
        // Das geleerte Feld sperrt den Knopf, der eben den Fokus hatte. Mit einem Fehler am Feld geht er dorthin.
        if (consorsFaultsAt ConsorsTanField answered).IsEmpty then answered, cmd
        else answered, Cmd.batch [ cmd; Cmd.ofEffect (fun _ -> ports.FocusConsorsTan ()) ]

    | ConsorsConnectionAnswerLost _ ->
        let text = if model.ConsorsCall = Some ConsorsSendingTan then consorsTanAnswerLostText else consorsTestAnswerLostText
        { model with
            ConsorsCall = None
            ConsorsTanInput = ""
            Feedback = Some (ConsorsTestBlock, SettingsNote.Uncertain text) }
        |> rereadBankViews ports

    // Gespeichert wird die Wahl vom Start, ein Häkchen währenddessen ginge mit dem Schließen der Wahl verloren.
    | ToggleConsorsDepot _ when model.ConsorsCall.IsSome -> model, Cmd.none
    | ToggleConsorsDepot key -> { model with ConsorsPick = model.ConsorsPick |> Option.map (toggleConsorsDepot key) }, Cmd.none
    | SetConsorsDepotName (key, name) ->
        let rename (draft: DepotDraft) = if draft.Key = key then { draft with Name = name } else draft
        { model with ConsorsPick = model.ConsorsPick |> Option.map (List.map rename) }, Cmd.none

    | SaveConsorsDepot when model.ConsorsCall.IsSome -> model, Cmd.none
    | SaveConsorsDepot ->
        match model.ConsorsPick with
        | None -> model, Cmd.none
        | Some drafts ->
            let choice = consorsChoiceOf drafts
            { model with ConsorsCall = Some ConsorsSavingDepot },
            saveCmd (ports.SaveConsorsDepot choice) (fun result -> ConsorsDepotSaved (drafts, choice, result))

    // Das Depot aus der Nachricht, nicht aus `ConsorsPick`: die Wahl kann inzwischen zu sein.
    | ConsorsDepotSaved (drafts, choice, Ok ()) ->
        { model with
            ConsorsCall = None
            ConsorsPick = None
            ConsorsFaults = []
            Feedback = Some (ConsorsLine, SettingsNote.Done (consorsDepotSavedText choice)) }
        |> withConsorsView (fun consors -> { consors with Depot = chosenDepotsOf drafts (Option.toList choice) |> List.tryHead }),
        Cmd.none
    | ConsorsDepotSaved (_, choice, Error (SaveFailure.Refused error)) ->
        { model with ConsorsCall = None; ConsorsFaults = consorsDepotFaults choice error }, Cmd.none
    | ConsorsDepotSaved (_, _, Error (SaveFailure.AnswerMissing _)) -> consorsSaveAnswerMissing ports model

    | _ -> model, Cmd.none

/// Endet mit dieser Nachricht ein Aufruf der Karte ING oder Consors? Ein Lesen, das vorher begann, kann den Stand von davor
/// tragen (`BankViewsOutdated`), und „Zu tun“ kann eine Sperre oder „TAN nötig“ zeigen, die es nicht mehr gibt.
let endsBankCall (msg: Msg) : bool =
    match msg with
    | IngCredentialsSaved _
    | IngConnectionTested _
    | IngTestAnswerLost _
    | IngAccountsSaved _
    | ConsorsCredentialsSaved _
    | ConsorsConnectionAnswered _
    | ConsorsConnectionAnswerLost _
    | ConsorsDepotSaved _ -> true
    | _ -> false

/// Kann diese Antwort Konten im Kassenbuch angelegt oder ihren Stand geändert haben?
let changesLedgerAccounts (msg: Msg) : bool =
    match msg with
    | IngAccountsSaved (_, _, _, Ok ())
    | ConsorsDepotSaved (_, _, Ok ())
    | ConsorsConnectionAnswered (Ok (ConsorsConnected (_, HoldingsRecorded))) -> true
    | _ -> false

/// Eine gespeicherte Wahl von Import- oder Quick-Add-Konto im geladenen Stand nachziehen, damit die Karte „Konten“ den
/// neuen Stand zeigt.
let private withAccountChoice
    (change: AppSettingsView -> AppSettingsView)
    (settings: RemoteData<AppSettingsView>)
    : RemoteData<AppSettingsView> =
    match settings with
    | Success loaded -> Success (change loaded)
    | other -> other

let private step (ports: SettingsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | LoadSettings
    | RereadSettings ->
        let pending = ports.GetSettings ()
        let cmd =
            Cmd.OfAsync.either
                (fun () -> pending)
                ()
                (Ok >> SettingsLoaded)
                (fun ex -> Error (Retry.failureText ex) |> SettingsLoaded)
        // Ein stilles Lesen von vorher ist damit überholt.
        { model with Settings = Loading; BankViewsRead = model.BankViewsRead + 1; BankViewsOutdated = false },
        Cmd.batch [ cmd; Cmd.ofMsg LoadBankStatus ]

    | RevealIngCardRequested -> { model with RevealIngCard = true }, Cmd.none

    | IngCardRevealed -> { model with RevealIngCard = false }, Cmd.none

    // Ein Formular oder eine Depotwahl ohne Eingabe weicht dem TAN-Feld, eine offene Eingabe bleibt stehen.
    | RevealConsorsCardRequested when model.ConsorsCall.IsSome || consorsInputOpen model ->
        { model with RevealConsorsCard = true }, Cmd.none
    | RevealConsorsCardRequested ->
        { model with
            RevealConsorsCard = true
            ConsorsPick = None
            EditingSection = (if model.EditingSection = Some ConsorsSection then None else model.EditingSection) },
        Cmd.none

    | ConsorsCardRevealed -> { model with RevealConsorsCard = false }, Cmd.none

    // Ein angefangenes Formular in der Karte bleibt stehen, eine offene Auswahl von einem früheren Besuch weicht der Liste.
    | RevealExpectedIncomesRequested add ->
        { model with
            RevealExpectedIncomes = true
            ExpectedIncomes = { model.ExpectedIncomes with Choice = None } },
        // Hinter einem angefangenen Formular lüde die Auswahl mit und stünde nach dem Speichern statt der Liste da.
        (if add && model.ExpectedIncomes.Form.IsNone then Cmd.ofMsg (ExpectedIncomesMsg ExpectedIncomes.AddRequested) else Cmd.none)

    | ExpectedIncomesRevealed -> { model with RevealExpectedIncomes = false }, Cmd.none

    | RereadBankViews -> rereadBankViews ports model

    | BankViewsReloaded (read, _) when read <> model.BankViewsRead -> model, Cmd.none
    | BankViewsReloaded (_, Error _) -> model, Cmd.none
    // Seit dem Beginn des Lesens endete ein Aufruf: das Gelesene kann älter sein als seine Antwort.
    | BankViewsReloaded (_, Ok _) when model.BankViewsOutdated -> rereadBankViews ports model
    | BankViewsReloaded (_, Ok settings) ->
        match model.Settings with
        | Success current ->
            { model with Settings = Success { current with Ing = settings.Ing; Consors = settings.Consors } } |> dropClosedTan, Cmd.none
        // Die Einstellungen laden gerade: ihre Antwort kann älter sein als diese.
        | _ -> { model with BankViewsOutdated = true }, Cmd.none

    | SettingsLoaded (Ok settings) ->
        // Ein offenes Formular behält seine Eingabe: neu gelesen wird auch nach einer fehlenden Antwort auf
        // „Automatisch abrufen“, während die Tage im Formular stehen können.
        let updatedModel = {
            model with
                Settings = Success settings
                ComdirectAccountIdInput =
                    if model.EditingSection = Some ComdirectSection then model.ComdirectAccountIdInput
                    else settings.Comdirect |> Option.bind (fun c -> c.AccountId) |> Option.defaultValue ""
                SyncDaysInput = if model.EditingSection = Some SyncSection then model.SyncDaysInput else settings.Sync.DaysToFetch
                AutoFetchEnabledInput = settings.Sync.AutoFetchEnabled
                AutoFetchIntervalInput = settings.Sync.AutoFetchIntervalMinutes
        }
        // Die Karte „Konten“ braucht die Konten für ihre Auswahl, die Zeile „nach <Konto>“ der Karte ING ihre Namen.
        let withAccounts, accountsCmd = loadIngYnabAccounts ports (dropClosedTan updatedModel)
        // Endete währenddessen ein Aufruf der Karte ING oder Consors, kann das Geladene älter sein als seine Antwort.
        if withAccounts.BankViewsOutdated then
            let rereading, rereadCmd = rereadBankViews ports withAccounts
            rereading, Cmd.batch [ accountsCmd; rereadCmd ]
        else
            withAccounts, accountsCmd

    | SettingsLoaded (Error err) ->
        // Kein Toast: die Seite zeigt „Einstellungen konnten nicht geladen werden“ mit „Erneut versuchen“.
        { model with Settings = Failure err }, Cmd.none

    | UpdateComdirectClientIdInput value ->
        { model with ComdirectClientIdInput = value }, Cmd.none

    | UpdateComdirectClientSecretInput value ->
        { model with ComdirectClientSecretInput = value }, Cmd.none

    | UpdateComdirectUsernameInput value ->
        { model with ComdirectUsernameInput = value }, Cmd.none

    | UpdateComdirectPasswordInput value ->
        { model with ComdirectPasswordInput = value }, Cmd.none

    | UpdateComdirectAccountIdInput value ->
        { model with ComdirectAccountIdInput = value }, Cmd.none

    // Ein Doppeltipp speicherte zweimal und trennte die Bankverbindung zweimal (banking-import-bf3v9).
    | SaveComdirectCredentials when comdirectCredentialsSaveLocked model ->
        model, Cmd.none

    | SaveComdirectCredentials ->
        let sent = comdirectCredentialsFromForm model
        { model with ComdirectCredentialsSave = Loading },
        saveCmd (ports.SaveComdirectCredentials sent) (fun result -> ComdirectCredentialsSaved (sent, result))

    | ComdirectCredentialsSaved (sent, Ok _) ->
        // Der lokale Stand merkt sich nur, dass die Zugangsdaten gesetzt sind; die Eingaben werden geleert.
        let updatedSettings =
            match model.Settings with
            | Success settings ->
                let newComdirect: ComdirectSettingsView = {
                    HasClientId = true
                    HasClientSecret = true
                    HasUsername = true
                    HasPassword = true
                    // Aus den gesendeten Zugangsdaten: das Feld kann sich seit dem Speichern geändert haben.
                    AccountId = sent.AccountId
                }
                Success { settings with Comdirect = Some newComdirect }
            | other -> other
        let saved, cmd =
            savedForm
                ComdirectSection
                { model with
                    Settings = updatedSettings
                    ComdirectCredentialsSave = NotAsked
                    ComdirectClientIdInput = ""
                    ComdirectClientSecretInput = ""
                    ComdirectUsernameInput = ""
                    ComdirectPasswordInput = ""
                    EditingSection = editingAfterSave ComdirectSection model }
        // Der Server trennt die Bankverbindung beim Speichern: die Plakette liest den neuen Stand gleich, nicht erst,
        // wenn die Seite wieder in den Vordergrund kommt (banking-import-fw53m).
        saved, Cmd.batch [ cmd; Cmd.ofMsg LoadBankStatus ]

    // Fehlt die Antwort, kann das Speichern angekommen sein und die Verbindung getrennt haben: die Plakette liest den
    // Stand neu, Formular und Eingaben bleiben. Eine Ablehnung hat nichts gespeichert.
    | ComdirectCredentialsSaved (_, Error (SaveFailure.AnswerMissing _ as failure)) ->
        saveFault ComdirectSection failure { model with ComdirectCredentialsSave = NotAsked }, Cmd.ofMsg LoadBankStatus

    | ComdirectCredentialsSaved (_, Error failure) ->
        saveFault ComdirectSection failure { model with ComdirectCredentialsSave = NotAsked }, Cmd.none

    | UpdateSyncDaysInput value ->
        { model with SyncDaysInput = value }, Cmd.none

    // Läuft das Speichern von „Automatisch abrufen“, überschriebe dieses Speichern es mit dem alten Stand.
    | SaveSyncSettings when syncSaveLocked model ->
        model, Cmd.none

    | SaveSyncSettings ->
        { model with SyncSave = Some SavingDays }, saveSyncDaysCmd ports.SaveSyncSettings (syncDaysSettingsToSave model)

    | SyncSettingsSaved (sent, Ok _) ->
        // Die Tage aus dem gesendeten Stand: die Eingabe kann sich seit dem Speichern geändert haben.
        let updatedSettings =
            match model.Settings with
            | Success settings ->
                Success { settings with Sync = { settings.Sync with DaysToFetch = sent.DaysToFetch } }
            | other -> other
        savedForm SyncSection { model with Settings = updatedSettings; SyncSave = None; EditingSection = editingAfterSave SyncSection model }

    | SyncSettingsSaved (_, Error failure) ->
        saveFault SyncSection failure { model with SyncSave = None }, Cmd.none

    | SetAutoFetchEnabled _
    | SetAutoFetchInterval _ when autoFetchSwitchLocked model -> model, Cmd.none

    | SetAutoFetchEnabled enabled ->
        startAutoFetchSave ports { model with AutoFetchEnabledInput = enabled }

    | SetAutoFetchInterval minutes ->
        startAutoFetchSave ports { model with AutoFetchIntervalInput = minutes }

    | AutoFetchSaved (saved, Ok ()) ->
        let trigger = autoFetchTrigger model saved
        let updatedSettings =
            match model.Settings with
            | Success settings ->
                Success
                    { settings with
                        Sync =
                            { settings.Sync with
                                AutoFetchEnabled = saved.AutoFetchEnabled
                                AutoFetchIntervalMinutes = saved.AutoFetchIntervalMinutes } }
            | other -> other
        { model with
            Settings = updatedSettings
            SyncSave = None
            Feedback = Some (Field (AutoFetchField trigger), SettingsNote.Done savedText) },
        Cmd.none

    // Abgelehnt: Schalter und Feld zeigen wieder, was gespeichert ist und gilt, die Meldung steht am Element,
    // das gespeichert hat (Review-Fund zu banking-import-t4raw: der Schalter blieb auf Aus, BB rief weiter ab).
    // Fehlt die Antwort, kann der Server gespeichert haben: der geladene Stand gilt dann womöglich nicht mehr, BB liest
    // die Einstellungen neu, damit Schalter und Feld den Stand des Servers zeigen (Review-Fund zu banking-import-bf3v9).
    | AutoFetchSaved (sent, Error err) ->
        let enabled, interval =
            match model.Settings with
            | Success settings -> settings.Sync.AutoFetchEnabled, settings.Sync.AutoFetchIntervalMinutes
            | _ -> model.AutoFetchEnabledInput, model.AutoFetchIntervalInput
        let reread =
            match err with
            | SaveFailure.AnswerMissing _ -> Cmd.ofMsg RereadSettings
            | SaveFailure.Refused _ -> Cmd.none
        { model with
            AutoFetchEnabledInput = enabled
            AutoFetchIntervalInput = interval
            SyncSave = None
            Feedback = Some (Field (AutoFetchField (autoFetchTrigger model sent)), autoFetchNote err) },
        reread

    | SetDefaultAccount accountId ->
        let cmd =
            Cmd.OfAsync.either
                Api.bookingSettings.setDefaultAccount
                accountId
                (fun result -> DefaultAccountSet (accountId, result))
                (fun ex -> DefaultAccountSet (accountId, Error (YnabError.NetworkError (Retry.failureText ex))))
        model, cmd

    | DefaultAccountSet (accountId, Ok _) ->
        // Update local state with the new default account
        let updatedSettings = withAccountChoice (fun loaded -> { loaded with DefaultAccountId = Some accountId }) model.Settings
        fieldNote DefaultAccountField (Ok ()) { model with Settings = updatedSettings }, Cmd.none

    | DefaultAccountSet (_, Error err) ->
        fieldNote DefaultAccountField (Error err) model, Cmd.none

    | SetQuickAddAccount accountId ->
        let cmd =
            Cmd.OfAsync.either
                Api.bookingSettings.setQuickAddAccount
                accountId
                (fun result -> QuickAddAccountSet (accountId, result))
                (fun ex -> QuickAddAccountSet (accountId, Error (YnabError.NetworkError (Retry.failureText ex))))
        model, cmd

    | QuickAddAccountSet (accountId, Ok _) ->
        let updatedSettings = withAccountChoice (fun loaded -> { loaded with QuickAddAccountId = Some accountId }) model.Settings
        fieldNote QuickAddAccountField (Ok ()) { model with Settings = updatedSettings }, Cmd.none

    | QuickAddAccountSet (_, Error err) ->
        fieldNote QuickAddAccountField (Error err) model, Cmd.none

    // Comdirect connection test
    // Ein zweiter Test während des ersten oder bei offener TAN entwertete die erste Push-TAN (banking-import-bf3v9).
    | TestComdirectConnection when comdirectTestLocked model ->
        model, Cmd.none

    | TestComdirectConnection ->
        let pending = ports.TestComdirectConnection ()
        let cmd =
            Cmd.OfAsync.either
                (fun () -> pending)
                ()
                ComdirectAuthStarted
                (fun ex -> ComdirectTestAnswerLost (Retry.failureText ex))
        { model with ComdirectConnectionValid = Loading }, cmd

    | ComdirectAuthStarted (Ok BankConnectionActive) ->
        // Die Verbindung lebt, es gibt nichts zu bestätigen.
        // Die Plakette zeigt „Verbunden“, die Zeile leuchtet, sobald der Stand gelesen ist; kein Text.
        { model with ComdirectConnectionValid = Success (); ComdirectAuthPending = false; BankDisconnect = DisconnectReady None; BankFlashPending = true },
        Cmd.ofMsg LoadBankStatus

    | ComdirectAuthStarted (Ok (TanChallengeStarted _)) ->
        // Der gelbe Hinweis mit „Ich habe bestätigt“ steht im Abschnitt, mehr braucht es nicht.
        { model with ComdirectAuthPending = true; ComdirectConnectionValid = NotAsked }, Cmd.ofMsg LoadBankStatus

    // Früher rot „Verbindungstest gescheitert“ mit technischem Text, obwohl der Test eine Push-TAN angefordert haben
    // kann. Der neu gelesene Stand zeigt eine offene TAN mit „Ich habe bestätigt“.
    | ComdirectTestAnswerLost _ ->
        { model with
            ComdirectConnectionValid = NotAsked
            ComdirectAuthPending = false
            Feedback = Some (BankBlock, SettingsNote.Uncertain comdirectTestAnswerLostText) },
        Cmd.ofMsg LoadBankStatus

    | ComdirectAuthStarted (Error err) ->
        bankFault err { model with ComdirectConnectionValid = Failure (settingsErrorToString err); ComdirectAuthPending = false },
        Cmd.ofMsg LoadBankStatus

    | ConfirmComdirectTan when comdirectTanConfirmLocked model ->
        model, Cmd.none

    | ConfirmComdirectTan ->
        let pending = ports.ConfirmComdirectTan ()
        let cmd =
            Cmd.OfAsync.either
                (fun () -> pending)
                ()
                ComdirectTanConfirmed
                (fun ex -> ComdirectTanAnswerLost (Retry.failureText ex))
        { model with ComdirectTanConfirm = Loading }, cmd

    | ComdirectTanConfirmed (Ok _) ->
        { model with
            ComdirectTanConfirm = NotAsked
            ComdirectConnectionValid = Success ()
            ComdirectAuthPending = false
            BankDisconnect = DisconnectReady None
            BankFlashPending = true
        }, Cmd.ofMsg LoadBankStatus

    | ComdirectTanConfirmed (Error err) ->
        bankFault
            err
            { model with
                ComdirectTanConfirm = NotAsked
                ComdirectConnectionValid = Failure (settingsErrorToString err)
                ComdirectAuthPending = false },
        Cmd.ofMsg LoadBankStatus

    // Früher „Comdirect-Zugangsdaten ungültig“, obwohl die TAN gelungen sein kann. Der neu gelesene Stand zeigt, ob die
    // Verbindung steht oder die TAN noch offen ist (dann wieder mit „Ich habe bestätigt“).
    | ComdirectTanAnswerLost _ ->
        { model with
            ComdirectTanConfirm = NotAsked
            ComdirectAuthPending = false
            Feedback = Some (BankBlock, SettingsNote.Uncertain tanAnswerLostText) },
        Cmd.ofMsg LoadBankStatus

    | LoadBankStatus ->
        let reading = beginBankStatusRead model
        let version = reading.BankStatusReadVersion
        reading, Components.BankConnectionBadge.load (fun answer -> BankStatusLoaded (version, answer))

    | BankStatusLoaded (version, _) when version <> model.BankStatusReadVersion ->
        model, Cmd.none

    // Nach Verbindungstest, TAN oder Trennen leuchtet die Zeile mit der neuen Plakette.
    | BankStatusLoaded (_, Ok status) when model.BankFlashPending ->
        startFlash BankRow { model with BankStatus = Success status; BankFlashPending = false }

    | BankStatusLoaded (_, Ok status) ->
        { model with BankStatus = Success status }, Cmd.none

    // Kein Toast: die Seite zeigt den unbekannten Stand selbst.
    | BankStatusLoaded (_, Error reason) ->
        { model with BankStatus = Failure reason; BankFlashPending = false }, Cmd.none

    // Die Rückfrage hat kein Zeitlimit (Styleguide §5 `confirmDanger`): sie schließt über Abbrechen, Escape,
    // „Bearbeiten“ oder „Trennen“. Früher fiel sie nach 3 s von selbst zurück. Während ein Anmeldeaufruf läuft, öffnet
    // sie nicht und „Trennen“ wird abgewiesen: das Trennen löschte die Verbindung, die der Aufruf gerade aufbaut.
    | RequestBankDisconnect when bankDisconnectLocked model ->
        model, Cmd.none

    | RequestBankDisconnect ->
        { model with ConfirmingBankDisconnect = true }, Cmd.none

    | AbortBankDisconnect ->
        { model with ConfirmingBankDisconnect = false }, Cmd.none

    | ConfirmBankDisconnect when bankDisconnectLocked model ->
        model, Cmd.none

    | ConfirmBankDisconnect ->
        let pending = ports.DisconnectBank ()
        { model with ConfirmingBankDisconnect = false; BankDisconnect = DisconnectRunning },
        disconnectBankCmd (fun () -> pending)

    | BankDisconnectFinished (Ok ()) ->
        { model with
            BankDisconnect = DisconnectReady None
            ComdirectAuthPending = false
            ComdirectConnectionValid = NotAsked
            BankFlashPending = true
        }, Cmd.ofMsg LoadBankStatus

    // Der Grund steht im Block Bankverbindung (`BankDisconnect`), kein Toast.
    | BankDisconnectFinished (Error error) ->
        let reason = bankDisconnectErrorText error
        { model with BankDisconnect = DisconnectReady (Some (DisconnectFailure.Refused reason)) },
        Cmd.ofMsg LoadBankStatus

    | BankDisconnectAnswerLost ->
        { model with BankDisconnect = DisconnectReady (Some DisconnectFailure.AnswerMissing) },
        Cmd.ofMsg LoadBankStatus

    // Edit mode toggling
    // Läuft ein Aufruf der Karte ING, öffnet ihr Formular nicht: seine Antwort öffnete sonst die Kontenliste daneben. Bei
    // Consors ebenso.
    | StartEditing IngSection when model.IngCall.IsSome ->
        model, Cmd.none
    | StartEditing ConsorsSection when model.ConsorsCall.IsSome ->
        model, Cmd.none

    | StartEditing section ->
        // „Bearbeiten“ der Karte ING rollt die Karte ins Bild wie der Sprung aus „Zu tun“ (`RevealIngCard`): mit den
        // Hilfetexten unter beiden Feldern läge das Knopfpaar am PC sonst unter dem Rand (banking-import-gc66m).
        { model with
            EditingSection = Some section
            ConfirmingBankDisconnect = false
            IngPick = None
            IngDepotPick = []
            ConsorsPick = None
            // Das Formular ersetzt das TAN-Feld; eine getippte TAN bliebe sonst unsichtbar im Modell.
            ConsorsTanInput = (if section = ConsorsSection then "" else model.ConsorsTanInput)
            RevealIngCard = model.RevealIngCard || section = IngSection
            RevealConsorsCard = model.RevealConsorsCard || section = ConsorsSection },
        Cmd.none

    | CancelEditing ->
        // Verworfene Zugangsdaten verschwinden ganz: blieben sie stehen, gingen sie beim nächsten Speichern mit.
        { model with
            EditingSection = None
            ComdirectClientIdInput = ""
            ComdirectClientSecretInput = ""
            ComdirectUsernameInput = ""
            ComdirectPasswordInput = ""
            IngUserIdInput = ""
            IngPinInput = ""
            IngPick = None
            IngDepotPick = []
            ConsorsUserIdInput = ""
            ConsorsPinInput = ""
            ConsorsPick = None },
        Cmd.none

    | FlashEnded target when model.Flash = Some target ->
        { model with Flash = None }, Cmd.none

    | FlashEnded _ ->
        model, Cmd.none

    | UpdateIngUserIdInput _
    | UpdateIngPinInput _
    | SaveIngCredentials
    | IngCredentialsSaved _
    | TestIngConnection
    | IngConnectionTested _
    | IngTestAnswerLost _
    | IngYnabAccountsLoaded _
    | ReloadIngYnabAccounts
    | ToggleIngAccount _
    | ToggleIngDepot _
    | SetIngDepotName _
    | SetIngAccountYnab _
    | SetIngAccountStartDate _
    | SaveIngAccounts
    | IngAccountsSaved _ ->
        ingStep ports msg model

    | UpdateConsorsUserIdInput _
    | UpdateConsorsPinInput _
    | UpdateConsorsTanInput _
    | SaveConsorsCredentials
    | ConsorsCredentialsSaved _
    | TestConsorsConnection
    | ConnectConsorsWithTan
    | ConsorsConnectionAnswered _
    | ConsorsConnectionAnswerLost _
    | ToggleConsorsDepot _
    | SetConsorsDepotName _
    | SaveConsorsDepot
    | ConsorsDepotSaved _ ->
        consorsStep ports msg model

    | PersonsMsg personsMsg ->
        let persons, cmd = Persons.updateWith ports.Persons personsMsg model.Persons
        { model with Persons = persons }, Cmd.map PersonsMsg cmd

    | ExpectedIncomesMsg incomesMsg ->
        let incomes, cmd = ExpectedIncomes.updateWith ports.ExpectedIncomes incomesMsg model.ExpectedIncomes
        { model with ExpectedIncomes = incomes }, Cmd.map ExpectedIncomesMsg cmd

    | UsersMsg usersMsg ->
        let users, cmd = Users.updateWith ports.Users usersMsg model.Users
        { model with Users = users }, Cmd.map UsersMsg cmd

    | NotificationsMsg notificationsMsg ->
        let notifications, cmd = Notifications.updateWith ports.Notifications notificationsMsg model.Notifications
        { model with Notifications = notifications }, Cmd.map NotificationsMsg cmd

/// Jede Aktion des Nutzers nimmt die Rückmeldung weg (R3), dann gilt die Nachricht. Das Ende eines Bankaufrufs macht ein
/// laufendes Lesen alt, bevor die Nachricht selbst ein neues beginnt.
let updateWith (ports: SettingsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    let model = if isNextAction msg then { model with Feedback = None; IngFaults = []; ConsorsFaults = [] } else model
    let model = if endsBankCall msg then { model with BankViewsOutdated = true } else model
    step ports msg model

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    updateWith livePorts msg model
