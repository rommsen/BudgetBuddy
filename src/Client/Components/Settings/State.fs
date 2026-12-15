module Components.Settings.State

open System
open Elmish
open Client
open Components.Settings.Types
open Types
open Shared.Domain

module Persons = Components.Settings.Persons

module DateField = Client.DesignSystem.DateField

/// Der Vorgang eines Datenbankfehlers als Wort nach „beim“. Unbekannte Vorgänge heißen „Speichern“: die Seite
/// liest und schreibt nur Einstellungen.
let private operationLabel (operation: string) : string =
    match operation with
    | "load" | "read" -> "Lesen"
    | _ -> "Speichern"

/// Ein Fehler der Einstellungen als deutscher Satz, ohne technischen Vorsatz (§8, banking-import-vwhfm).
let settingsErrorToString (error: SettingsError) : string =
    match error with
    | SettingsError.YnabTokenInvalid msg -> $"YNAB-Token ungültig: {msg}"
    // Ohne Status hat YNAB nicht geantwortet oder abgelehnt; der Grund sagt, was davon.
    | SettingsError.YnabConnectionFailed (0, msg) -> $"YNAB-Verbindung gescheitert: {msg}"
    | SettingsError.YnabConnectionFailed (status, msg) -> $"YNAB antwortet nicht (HTTP {status}): {msg}"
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

let init () : Model * Cmd<Msg> =
    let model = {
        Settings = NotAsked
        RevealIngCard = false
        YnabBudgets = NotAsked
        YnabTokenInput = ""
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
        LenaFlagColorInput = ""
        LenaFlag = { SavedColor = None; SuggestedColor = None }
        LenaFlagLoadError = None
        ComdirectConnectionValid = NotAsked
        ComdirectAuthPending = false
        ComdirectTanConfirm = NotAsked
        ComdirectCredentialsSave = NotAsked
        BankStatus = NotAsked
        BankStatusReadVersion = 0
        ConfirmingBankDisconnect = false
        BankDisconnect = DisconnectReady None
        LeaveYnab = LeaveReady None
        IngUserIdInput = ""
        IngPinInput = ""
        IngCall = None
        IngPick = None
        IngFaults = []
        IngYnabAccounts = NotAsked
        EditingSection = None
        Persons = Persons.init
    }
    model, Cmd.batch [ Cmd.ofMsg LoadSettings; Cmd.ofMsg LoadLenaFlagSettings ]

/// "Bank trennen" schreibt und wird nie wiederholt. `call` ist der Remoting-Aufruf, unter .NET ein
/// Ersatz. Geht die Antwort verloren, ist das `BankDisconnectAnswerLost`: ein eigener Fall, kein Text
/// (`DisconnectFailure.AnswerMissing`, `bankDisconnectNote`).
let disconnectBankCmd (call: unit -> Async<Result<unit, SyncError>>) : Cmd<Msg> =
    Cmd.OfAsync.either
        call
        ()
        BankDisconnectFinished
        (fun _ -> BankDisconnectAnswerLost)

/// Die Aufrufe der Karten Comdirect und Sync-Einstellungen als Funktionswerte (Doktrin Punkt 1): `update` schließt
/// `livePorts` an, Tests zählen die Aufrufe. Ein Port wird schon beim Bauen des Cmd aufgerufen; das Async startet erst
/// mit dem Cmd. Die Live-Ports berühren `Client.Api` erst beim Start des Async, unter .NET also nie.
type SettingsPorts = {
    TestComdirectConnection: unit -> Async<SettingsResult<ComdirectConnectionTest>>
    ConfirmComdirectTan: unit -> Async<SettingsResult<unit>>
    SaveComdirectCredentials: ComdirectSettings -> Async<SettingsResult<unit>>
    SaveSyncSettings: SyncSettings -> Async<SettingsResult<unit>>
    DisconnectBank: unit -> Async<Result<unit, SyncError>>
    /// Umschalten auf „ohne YNAB“, `true` mit letztem Abgleich mit YNAB (ynab-sync-f21nv).
    LeaveYnab: bool -> Async<Result<LeaveYnabResult, LeaveYnabError>>
    /// Die Einstellungen still neu lesen (nach dem Umschalten).
    GetSettings: unit -> Async<AppSettingsView>
    /// Die Konten des Budgets (Karte ING und Karte „Konten“ ohne YNAB).
    GetBudgetAccounts: unit -> Async<Result<YnabAccount list, string>>
    /// Karte ING: „Zugangsdaten speichern“, „Verbindung testen“ und „Konten speichern“ (banking-import-fw53m).
    SaveIngCredentials: IngCredentials -> Async<SettingsResult<unit>>
    TestIngConnection: unit -> Async<SettingsResult<IngBankAccount list>>
    SaveIngImportAccounts: IngImportAccountChoice list -> Async<SettingsResult<unit>>
    /// Karte „Personen“ (factsheets-pqk6h): Lesen, Anlegen, Umbenennen, Löschen und Fokus.
    Persons: Persons.PersonsPorts
}

let livePorts : SettingsPorts = {
    TestComdirectConnection = fun () -> async { return! Api.settings.testComdirectConnection () }
    ConfirmComdirectTan = fun () -> async { return! Api.settings.confirmComdirectTan () }
    SaveComdirectCredentials = fun credentials -> async { return! Api.settings.saveComdirectCredentials credentials }
    SaveSyncSettings = fun settings -> async { return! Api.settings.saveSyncSettings settings }
    DisconnectBank = fun () -> async { return! Api.sync.disconnectBank () }
    LeaveYnab = fun withLastMirror -> async { return! Api.settings.leaveYnab withLastMirror }
    GetSettings = fun () -> async { return! Retry.reading (fun () -> Api.settings.getSettings ()) () }
    GetBudgetAccounts = fun () -> async { return! Retry.reading (fun () -> Api.ledger.getBudgetAccounts ()) () }
    SaveIngCredentials = fun credentials -> async { return! Api.settings.saveIngCredentials credentials }
    TestIngConnection = fun () -> async { return! Api.settings.testIngConnection () }
    SaveIngImportAccounts = fun choices -> async { return! Api.settings.saveIngImportAccounts choices }
    Persons = Persons.livePorts
}

/// Das Umschalten schreibt und wird nie wiederholt. Geht die Antwort verloren, ist das `LeaveFailure.AnswerMissing`:
/// die Karte zeigt den Satz gelb (`LeaveYnabAnswerMissingText`), und die Seite liest den Stand neu.
let leaveYnabCmd (pending: Async<Result<LeaveYnabResult, LeaveYnabError>>) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> pending)
        ()
        (Result.mapError LeaveFailure.Refused >> LeaveYnabFinished)
        (fun _ -> LeaveYnabFinished (Error LeaveFailure.AnswerMissing))

/// Liest die Einstellungen still neu (`GetSettings`), ohne die Seite in „wird geladen“ zu setzen.
let reloadSettingsQuietlyCmd (pending: Async<AppSettingsView>) : Cmd<Msg> =
    Cmd.OfAsync.either (fun () -> pending) () (Ok >> LeaveYnabSettingsReloaded) (fun ex -> LeaveYnabSettingsReloaded (Error ex.Message))

/// Die Antwort auf ein Speichern: die des Servers, oder `AnswerMissing`, wenn sie unterwegs verloren ging.
let private saveCmd (pending: Async<SettingsResult<unit>>) (answered: Result<unit, SaveFailure> -> Msg) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> pending)
        ()
        (fun result -> answered (Result.mapError SaveFailure.Refused result))
        (fun ex -> answered (Error (SaveFailure.AnswerMissing ex.Message)))

/// Speichert die Sync-Einstellungen für „Automatisch abrufen“. `call` ist der Port.
let saveAutoFetchCmd (call: SyncSettings -> Async<SettingsResult<unit>>) (settings: SyncSettings) : Cmd<Msg> =
    saveCmd (call settings) (fun result -> AutoFetchSaved (settings, result))

/// Die Meldung am Schalter oder Auswahlfeld: eine Ablehnung der Validierung steht rot ohne technischen Vorsatz da, eine
/// fehlende Antwort gelb mit eigenem Satz.
let autoFetchNote (failure: SaveFailure) : SettingsNote =
    saveFailureNote settingsErrorToString autoFetchAnswerMissingText failure

/// So lange leuchtet eine Zeile (passend zu `feedbackFlash` in styles.css, wie im Tab Regeln).
let flashDurationMs = 700

/// Die Zeile leuchtet; nach `flashDurationMs` nimmt `FlashEnded` die Klasse ab (auch ohne Bewegung nötig).
let private startFlash (target: FlashTarget) (model: Model) : Model * Cmd<Msg> =
    { model with Flash = Some target }, Debounce.delayed flashDurationMs (FlashEnded target)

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

let private startAutoFetchSave (ports: SettingsPorts) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let saving = { model with SyncSave = Some SavingAutoFetch }
    saving, saveAutoFetchCmd ports.SaveSyncSettings (autoFetchSettingsToSave saving), NoOp

// ============================================
// Karte ING (banking-import-n4z2a)
// ============================================

/// Ein Fehler der Karte ING als Satz ohne Vorsatz: die Sätze des Servers sind schon vollständig (Notes der Task: ohne
/// „Nicht gespeichert:“ und ohne „Verschlüsselung gescheitert:“ vor dem fehlenden Schlüssel).
let private ingErrorText (error: SettingsError) : string =
    match error with
    | SettingsError.EncryptionFailed msg -> msg
    | SettingsError.DatabaseError (_, msg) -> msg
    | other -> settingsErrorToString other

/// Der Platz einer Meldung der Validierung zu den Zugangsdaten (rein, Kriterium 3): Benutzerkennung und PIN am Feld,
/// alles andere über „Zugangsdaten speichern“.
let ingCredentialFaultPlace (message: string) : IngFaultPlace =
    if message = ingUserIdMissingText then IngUserIdField
    elif message.StartsWith ingPinErrorPrefix then IngPinField
    else IngCredentialsForm

/// Die Fehler eines abgelehnten „Zugangsdaten speichern“, je an ihrem Platz.
let ingCredentialFaults (error: SettingsError) : (IngFaultPlace * string) list =
    match error with
    | SettingsError.IngSettingsInvalid messages -> messages |> List.map (fun m -> ingCredentialFaultPlace m, m)
    | other -> [ IngCredentialsForm, ingErrorText other ]

/// Großer Anfang für einen Satz, der nach „Konto 1: “ klein beginnt.
let private sentence (text: string) : string =
    if String.IsNullOrEmpty text then text
    else string (Char.ToUpperInvariant text[0]) + text.Substring 1

/// Die Fehler eines abgelehnten „Konten speichern“: „Konto <n>: …“ steht im Block des n-ten gesendeten Kontos, als
/// eigener Satz; alles andere über „Konten speichern“.
let ingAccountFaults (sent: IngImportAccountChoice list) (error: SettingsError) : (IngFaultPlace * string) list =
    let place (message: string) =
        sent
        |> List.indexed
        |> List.tryPick (fun (index, choice) ->
            let prefix = ingAccountErrorPrefix (index + 1)
            if message.StartsWith prefix then Some (IngAccountChoice choice.Iban, sentence (message.Substring prefix.Length))
            else None)
        |> Option.defaultValue (IngAccountsForm, message)
    match error with
    | SettingsError.IngSettingsInvalid messages -> messages |> List.map place
    | other -> [ IngAccountsForm, ingErrorText other ]

/// Die ING-Sicht im geladenen Stand ändern; ohne geladenen Stand bleibt alles.
let private withIngView (change: IngSettingsView -> IngSettingsView) (model: Model) : Model =
    match model.Settings with
    | Success settings ->
        match settings.Ing with
        | Some ing -> { model with Settings = Success { settings with Ing = Some (change ing) } }
        | None -> model
    | _ -> model

/// Die ING-Einstellungen neu lesen, ohne dass es als Aktion zählt (die Rückmeldung bleibt). `GetSettings` liest mit
/// `Retry.reading`.
let private reloadIngCmd (ports: SettingsPorts) : Cmd<Msg> =
    let pending = ports.GetSettings ()
    Cmd.OfAsync.either
        (fun () -> pending)
        ()
        (Ok >> IngSettingsReloaded)
        (fun ex -> Error ex.Message |> IngSettingsReloaded)

/// Ist das Feld noch so, wie es gesendet wurde, wird es geleert; Getipptes nach dem Senden bleibt.
let private clearIfSent (sent: string) (current: string) : string =
    if current = sent then "" else current

/// Eine fehlende Antwort auf ein Speichern der Karte ING: gelb am offenen Formular, Formular und Eingaben bleiben.
let private ingSaveAnswerMissing (model: Model) : Model =
    { model with IngCall = None; Feedback = Some (FormField IngSection, SettingsNote.Uncertain saveAnswerMissingText) }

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
            (fun ex -> Error ex.Message |> IngYnabAccountsLoaded)

/// Ein Konto in „Konten für den Import“ ändern.
let private changeDraft (iban: string) (change: IngAccountDraft -> IngAccountDraft) (model: Model) : Model =
    match model.IngPick with
    | Some drafts ->
        { model with IngPick = Some (drafts |> List.map (fun d -> if d.Iban = iban then change d else d)) }
    | None -> model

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
                Feedback = Some (IngLine, SettingsNote.Done ingCredentialsSavedText) }
            |> withIngView (fun ing ->
                { ing with HasUser = true; HasPin = true; LoginBlock = (if pinEntered then None else ing.LoginBlock) })
        saved, reloadIngCmd ports

    | IngCredentialsSaved (_, Error (SaveFailure.Refused error)) ->
        { model with IngCall = None; IngFaults = ingCredentialFaults error }, Cmd.none

    | IngCredentialsSaved (_, Error (SaveFailure.AnswerMissing _)) -> ingSaveAnswerMissing model, Cmd.none

    | IngSettingsReloaded (Ok settings) ->
        (match model.Settings with
         | Success current -> { model with Settings = Success { current with Ing = settings.Ing } }
         | _ -> model),
        Cmd.none
    | IngSettingsReloaded (Error _) -> model, Cmd.none

    | TestIngConnection when ingTestLocked model || model.EditingSection = Some IngSection -> model, Cmd.none
    | TestIngConnection ->
        let pending = ports.TestIngConnection ()
        { model with IngCall = Some IngTesting; IngPick = None },
        Cmd.OfAsync.either
            (fun () -> pending)
            ()
            (fun result -> IngConnectionTested (DateTime.Today, result))
            (fun ex -> IngTestAnswerLost ex.Message)

    | IngConnectionTested (today, Ok accounts) ->
        let saved = ingSettingsView model |> Option.map (fun v -> v.Accounts) |> Option.defaultValue []
        let opened =
            { model with IngCall = None; IngPick = Some (ingDraftsOf today saved accounts) }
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
        { model with IngCall = None; Feedback = Some (IngTestBlock, SettingsNote.Uncertain ingTestAnswerLostText) },
        reloadIngCmd ports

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

    | SaveIngAccounts when model.IngCall.IsSome || model.IngPick |> Option.forall ingAccountsSaveLocked -> model, Cmd.none
    | SaveIngAccounts ->
        let drafts = model.IngPick |> Option.defaultValue []
        let choices = ingChoicesOf drafts
        { model with IngCall = Some IngSavingAccounts },
        saveCmd (ports.SaveIngImportAccounts choices) (fun result -> IngAccountsSaved (drafts, choices, result))

    // Die Konten aus der Nachricht, nicht aus `IngPick`: die Liste kann inzwischen zu sein.
    | IngAccountsSaved (drafts, sent, Ok ()) ->
        let accounts = ingImportAccountsOf drafts sent
        { model with
            IngCall = None
            IngPick = None
            IngFaults = []
            Feedback = Some (IngLine, SettingsNote.Done (ingAccountsSavedText sent.Length)) }
        |> withIngView (fun ing -> { ing with Accounts = accounts }),
        Cmd.none

    | IngAccountsSaved (_, sent, Error (SaveFailure.Refused error)) ->
        { model with IngCall = None; IngFaults = ingAccountFaults sent error }, Cmd.none

    | IngAccountsSaved (_, _, Error (SaveFailure.AnswerMissing _)) -> ingSaveAnswerMissing model, Cmd.none

    | _ -> model, Cmd.none

/// Eine gespeicherte Wahl von Import- oder Quick-Add-Konto im geladenen Stand nachziehen. Ohne YNAB-Token fehlt
/// `Ynab`; ohne YNAB (ynab-sync-hvgyk) legt die Wahl ihn dann an, damit die Karte „Konten“ den neuen Stand zeigt.
let private withAccountChoice
    (change: YnabSettingsView -> YnabSettingsView)
    (settings: RemoteData<AppSettingsView>)
    : RemoteData<AppSettingsView> =
    match settings with
    | Success loaded ->
        match loaded.Ynab, loaded.WithoutYnabSince with
        | Some ynab, _ -> Success { loaded with Ynab = Some (change ynab) }
        | None, Some _ ->
            let empty = { HasToken = false; DefaultBudgetId = None; DefaultAccountId = None; QuickAddAccountId = None }
            Success { loaded with Ynab = Some (change empty) }
        | None, None -> Success loaded
    | other -> other

let private step (ports: SettingsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match msg with
    | LoadSettings
    | RereadSettings ->
        let cmd =
            Cmd.OfAsync.either
                (Retry.reading Api.settings.getSettings)
                ()
                (Ok >> SettingsLoaded)
                (fun ex -> Error ex.Message |> SettingsLoaded)
        { model with Settings = Loading }, Cmd.batch [ cmd; Cmd.ofMsg LoadBankStatus ], NoOp

    | RevealIngCardRequested -> { model with RevealIngCard = true }, Cmd.none, NoOp

    | IngCardRevealed -> { model with RevealIngCard = false }, Cmd.none, NoOp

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
        // Die Zeile „nach <YNAB-Konto>“ der Karte ING braucht die Namen der YNAB-Konten, die Karte „Konten“ ohne YNAB
        // (ynab-sync-hvgyk) ihre Auswahl.
        if settings.Ing |> Option.exists (fun ing -> not ing.Accounts.IsEmpty) || settings.WithoutYnabSince.IsSome then
            let loading, cmd = loadIngYnabAccounts ports updatedModel
            loading, cmd, NoOp
        else
            updatedModel, Cmd.none, NoOp

    | SettingsLoaded (Error err) ->
        // Kein Toast: die Seite zeigt „Einstellungen konnten nicht geladen werden“ mit „Erneut versuchen“.
        { model with Settings = Failure err }, Cmd.none, NoOp

    | UpdateYnabTokenInput value ->
        { model with YnabTokenInput = value }, Cmd.none, NoOp

    // Ohne Eingabe bleibt der gesetzte Token, ein Aufruf hätte nichts zu speichern.
    | SaveYnabToken when String.IsNullOrWhiteSpace model.YnabTokenInput && ynabTokenIsSet model ->
        { model with EditingSection = None }, Cmd.none, NoOp

    | SaveYnabToken ->
        let cmd =
            Cmd.OfAsync.either
                Api.settings.saveYnabToken
                model.YnabTokenInput
                YnabTokenSaved
                (fun ex -> Error (SettingsError.DatabaseError ("save", ex.Message)) |> YnabTokenSaved)
        model, cmd, NoOp

    | YnabTokenSaved (Ok _) ->
        // Der lokale Stand merkt sich nur, dass ein Token gesetzt ist; die Eingabe wird geleert.
        let updatedSettings =
            match model.Settings with
            | Success settings ->
                let newYnab: YnabSettingsView = {
                    HasToken = true
                    DefaultBudgetId = settings.Ynab |> Option.bind (fun y -> y.DefaultBudgetId)
                    DefaultAccountId = settings.Ynab |> Option.bind (fun y -> y.DefaultAccountId)
                    QuickAddAccountId = settings.Ynab |> Option.bind (fun y -> y.QuickAddAccountId)
                }
                Success { settings with Ynab = Some newYnab }
            | other -> other
        let saved, cmd = savedForm YnabSection { model with Settings = updatedSettings; YnabTokenInput = ""; EditingSection = None }
        saved, cmd, NoOp

    | YnabTokenSaved (Error err) ->
        formFault YnabSection err model, Cmd.none, NoOp

    | TestYnabConnection ->
        let cmd =
            Cmd.OfAsync.either
                Api.settings.testYnabConnection
                ()
                YnabConnectionTested
                (fun ex -> Error (SettingsError.YnabConnectionFailed (0, ex.Message)) |> YnabConnectionTested)
        { model with YnabBudgets = Loading }, cmd, NoOp

    | YnabConnectionTested (Ok budgets) ->
        { model with
            YnabBudgets = Success budgets
            Feedback = Some (YnabTestResult, SettingsNote.Done (budgetsFoundText budgets.Length)) },
        Cmd.none,
        NoOp

    | YnabConnectionTested (Error err) ->
        { model with
            YnabBudgets = Failure (settingsErrorToString err)
            Feedback = Some (YnabTestResult, SettingsNote.Failed (settingsErrorToString err)) },
        Cmd.none,
        NoOp

    | UpdateComdirectClientIdInput value ->
        { model with ComdirectClientIdInput = value }, Cmd.none, NoOp

    | UpdateComdirectClientSecretInput value ->
        { model with ComdirectClientSecretInput = value }, Cmd.none, NoOp

    | UpdateComdirectUsernameInput value ->
        { model with ComdirectUsernameInput = value }, Cmd.none, NoOp

    | UpdateComdirectPasswordInput value ->
        { model with ComdirectPasswordInput = value }, Cmd.none, NoOp

    | UpdateComdirectAccountIdInput value ->
        { model with ComdirectAccountIdInput = value }, Cmd.none, NoOp

    // Ein Doppeltipp speicherte zweimal und trennte die Bankverbindung zweimal (banking-import-bf3v9).
    | SaveComdirectCredentials when comdirectCredentialsSaveLocked model ->
        model, Cmd.none, NoOp

    | SaveComdirectCredentials ->
        let sent = comdirectCredentialsFromForm model
        { model with ComdirectCredentialsSave = Loading },
        saveCmd (ports.SaveComdirectCredentials sent) (fun result -> ComdirectCredentialsSaved (sent, result)),
        NoOp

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
                    EditingSection = None }
        // Der Server trennt die Bankverbindung beim Speichern: die Plakette liest den neuen Stand gleich, nicht erst,
        // wenn die Seite wieder in den Vordergrund kommt (banking-import-fw53m).
        saved, Cmd.batch [ cmd; Cmd.ofMsg LoadBankStatus ], NoOp

    // Fehlt die Antwort, kann das Speichern angekommen sein und die Verbindung getrennt haben: die Plakette liest den
    // Stand neu, Formular und Eingaben bleiben. Eine Ablehnung hat nichts gespeichert.
    | ComdirectCredentialsSaved (_, Error (SaveFailure.AnswerMissing _ as failure)) ->
        saveFault ComdirectSection failure { model with ComdirectCredentialsSave = NotAsked }, Cmd.ofMsg LoadBankStatus, NoOp

    | ComdirectCredentialsSaved (_, Error failure) ->
        saveFault ComdirectSection failure { model with ComdirectCredentialsSave = NotAsked }, Cmd.none, NoOp

    | UpdateSyncDaysInput value ->
        { model with SyncDaysInput = value }, Cmd.none, NoOp

    // Läuft das Speichern von „Automatisch abrufen“, überschriebe dieses Speichern es mit dem alten Stand.
    | SaveSyncSettings when syncSaveLocked model ->
        model, Cmd.none, NoOp

    | SaveSyncSettings ->
        { model with SyncSave = Some SavingDays }, saveSyncDaysCmd ports.SaveSyncSettings (syncDaysSettingsToSave model), NoOp

    | SyncSettingsSaved (sent, Ok _) ->
        // Die Tage aus dem gesendeten Stand: die Eingabe kann sich seit dem Speichern geändert haben.
        let updatedSettings =
            match model.Settings with
            | Success settings ->
                Success { settings with Sync = { settings.Sync with DaysToFetch = sent.DaysToFetch } }
            | other -> other
        let saved, cmd = savedForm SyncSection { model with Settings = updatedSettings; SyncSave = None; EditingSection = None }
        saved, cmd, NoOp

    | SyncSettingsSaved (_, Error failure) ->
        saveFault SyncSection failure { model with SyncSave = None }, Cmd.none, NoOp

    | SetAutoFetchEnabled _
    | SetAutoFetchInterval _ when autoFetchSwitchLocked model -> model, Cmd.none, NoOp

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
        Cmd.none,
        NoOp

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
        reread,
        NoOp

    | LoadLenaFlagSettings ->
        let cmd =
            Cmd.OfAsync.either
                (Retry.reading Api.settings.getLenaFlagSettings)
                ()
                (Ok >> LenaFlagSettingsLoaded)
                (fun ex -> Error ex.Message |> LenaFlagSettingsLoaded)
        { model with LenaFlagLoadError = None }, cmd, NoOp

    | LenaFlagSettingsLoaded (Ok settings) ->
        { model with
            LenaFlagLoadError = None
            LenaFlag = settings
            LenaFlagColorInput = lenaFlagColorPreselection settings |> Option.defaultValue "" },
        Cmd.none,
        NoOp

    | LenaFlagSettingsLoaded (Error err) ->
        // Ein Zustand der Karte (Kann-Sammlung ledger Punkt 152): rot in der Karte mit „Erneut versuchen“.
        { model with LenaFlagLoadError = Some $"Lena-Farbe nicht geladen: {err}" }, Cmd.none, NoOp

    | UpdateLenaFlagColorInput value ->
        { model with LenaFlagColorInput = value }, Cmd.none, NoOp

    | SaveLenaFlagColor ->
        let color = if String.IsNullOrWhiteSpace model.LenaFlagColorInput then None else Some model.LenaFlagColorInput
        let cmd =
            Cmd.OfAsync.either
                Api.settings.saveLenaFlagColor
                color
                (fun result -> LenaFlagColorSaved (color, result))
                (fun ex -> LenaFlagColorSaved (color, Error (SettingsError.DatabaseError ("save", ex.Message))))
        model, cmd, NoOp

    | LenaFlagColorSaved (color, Ok _) ->
        let saved, cmd =
            savedForm
                LenaSection
                { model with
                    LenaFlag = { model.LenaFlag with SavedColor = color }
                    EditingSection = None }
        saved, cmd, NoOp

    | LenaFlagColorSaved (_, Error err) ->
        formFault LenaSection err model, Cmd.none, NoOp

    | SetDefaultBudget budgetId ->
        let cmd =
            Cmd.OfAsync.either
                Api.ynab.setDefaultBudget
                budgetId
                (fun result -> DefaultBudgetSet (budgetId, result))
                (fun ex -> DefaultBudgetSet (budgetId, Error (YnabError.NetworkError ex.Message)))
        model, cmd, NoOp

    | DefaultBudgetSet (budgetId, Ok _) ->
        // Update local state with the new default budget
        let updatedSettings =
            match model.Settings with
            | Success settings ->
                match settings.Ynab with
                | Some ynab ->
                    Success { settings with Ynab = Some { ynab with DefaultBudgetId = Some budgetId } }
                | None -> Success settings
            | other -> other
        fieldNote DefaultBudgetField (Ok ()) { model with Settings = updatedSettings }, Cmd.none, NoOp

    | DefaultBudgetSet (_, Error err) ->
        fieldNote DefaultBudgetField (Error err) model, Cmd.none, NoOp

    | SetDefaultAccount accountId ->
        let cmd =
            Cmd.OfAsync.either
                Api.ynab.setDefaultAccount
                accountId
                (fun result -> DefaultAccountSet (accountId, result))
                (fun ex -> DefaultAccountSet (accountId, Error (YnabError.NetworkError ex.Message)))
        model, cmd, NoOp

    | DefaultAccountSet (accountId, Ok _) ->
        // Update local state with the new default account
        let updatedSettings = withAccountChoice (fun ynab -> { ynab with DefaultAccountId = Some accountId }) model.Settings
        fieldNote DefaultAccountField (Ok ()) { model with Settings = updatedSettings }, Cmd.none, NoOp

    | DefaultAccountSet (_, Error err) ->
        fieldNote DefaultAccountField (Error err) model, Cmd.none, NoOp

    | SetQuickAddAccount accountId ->
        let cmd =
            Cmd.OfAsync.either
                Api.ynab.setQuickAddAccount
                accountId
                (fun result -> QuickAddAccountSet (accountId, result))
                (fun ex -> QuickAddAccountSet (accountId, Error (YnabError.NetworkError ex.Message)))
        model, cmd, NoOp

    | QuickAddAccountSet (accountId, Ok _) ->
        let updatedSettings = withAccountChoice (fun ynab -> { ynab with QuickAddAccountId = Some accountId }) model.Settings
        fieldNote QuickAddAccountField (Ok ()) { model with Settings = updatedSettings }, Cmd.none, NoOp

    | QuickAddAccountSet (_, Error err) ->
        fieldNote QuickAddAccountField (Error err) model, Cmd.none, NoOp

    // Comdirect connection test
    // Ein zweiter Test während des ersten oder bei offener TAN entwertete die erste Push-TAN (banking-import-bf3v9).
    | TestComdirectConnection when comdirectTestLocked model ->
        model, Cmd.none, NoOp

    | TestComdirectConnection ->
        let pending = ports.TestComdirectConnection ()
        let cmd =
            Cmd.OfAsync.either
                (fun () -> pending)
                ()
                ComdirectAuthStarted
                (fun ex -> ComdirectTestAnswerLost ex.Message)
        { model with ComdirectConnectionValid = Loading }, cmd, NoOp

    | ComdirectAuthStarted (Ok BankConnectionActive) ->
        // Die Verbindung lebt, es gibt nichts zu bestätigen.
        // Die Plakette zeigt „Verbunden“, die Zeile leuchtet, sobald der Stand gelesen ist; kein Text.
        { model with ComdirectConnectionValid = Success (); ComdirectAuthPending = false; BankDisconnect = DisconnectReady None; BankFlashPending = true },
        Cmd.ofMsg LoadBankStatus,
        NoOp

    | ComdirectAuthStarted (Ok (TanChallengeStarted _)) ->
        // Der gelbe Hinweis mit „Ich habe bestätigt“ steht im Abschnitt, mehr braucht es nicht.
        { model with ComdirectAuthPending = true; ComdirectConnectionValid = NotAsked }, Cmd.ofMsg LoadBankStatus, NoOp

    // Früher rot „Verbindungstest gescheitert“ mit technischem Text, obwohl der Test eine Push-TAN angefordert haben
    // kann. Der neu gelesene Stand zeigt eine offene TAN mit „Ich habe bestätigt“.
    | ComdirectTestAnswerLost _ ->
        { model with
            ComdirectConnectionValid = NotAsked
            ComdirectAuthPending = false
            Feedback = Some (BankBlock, SettingsNote.Uncertain comdirectTestAnswerLostText) },
        Cmd.ofMsg LoadBankStatus,
        NoOp

    | ComdirectAuthStarted (Error err) ->
        bankFault err { model with ComdirectConnectionValid = Failure (settingsErrorToString err); ComdirectAuthPending = false },
        Cmd.ofMsg LoadBankStatus,
        NoOp

    | ConfirmComdirectTan when comdirectTanConfirmLocked model ->
        model, Cmd.none, NoOp

    | ConfirmComdirectTan ->
        let pending = ports.ConfirmComdirectTan ()
        let cmd =
            Cmd.OfAsync.either
                (fun () -> pending)
                ()
                ComdirectTanConfirmed
                (fun ex -> ComdirectTanAnswerLost ex.Message)
        { model with ComdirectTanConfirm = Loading }, cmd, NoOp

    | ComdirectTanConfirmed (Ok _) ->
        { model with
            ComdirectTanConfirm = NotAsked
            ComdirectConnectionValid = Success ()
            ComdirectAuthPending = false
            BankDisconnect = DisconnectReady None
            BankFlashPending = true
        }, Cmd.ofMsg LoadBankStatus, NoOp

    | ComdirectTanConfirmed (Error err) ->
        bankFault
            err
            { model with
                ComdirectTanConfirm = NotAsked
                ComdirectConnectionValid = Failure (settingsErrorToString err)
                ComdirectAuthPending = false },
        Cmd.ofMsg LoadBankStatus,
        NoOp

    // Früher „Comdirect-Zugangsdaten ungültig“, obwohl die TAN gelungen sein kann. Der neu gelesene Stand zeigt, ob die
    // Verbindung steht oder die TAN noch offen ist (dann wieder mit „Ich habe bestätigt“).
    | ComdirectTanAnswerLost _ ->
        { model with
            ComdirectTanConfirm = NotAsked
            ComdirectAuthPending = false
            Feedback = Some (BankBlock, SettingsNote.Uncertain tanAnswerLostText) },
        Cmd.ofMsg LoadBankStatus,
        NoOp

    | LoadBankStatus ->
        let reading = beginBankStatusRead model
        let version = reading.BankStatusReadVersion
        reading, Components.BankConnectionBadge.load (fun answer -> BankStatusLoaded (version, answer)), NoOp

    | BankStatusLoaded (version, _) when version <> model.BankStatusReadVersion ->
        model, Cmd.none, NoOp

    // Nach Verbindungstest, TAN oder Trennen leuchtet die Zeile mit der neuen Plakette.
    | BankStatusLoaded (_, Ok status) when model.BankFlashPending ->
        let flashed, cmd = startFlash BankRow { model with BankStatus = Success status; BankFlashPending = false }
        flashed, cmd, NoOp

    | BankStatusLoaded (_, Ok status) ->
        { model with BankStatus = Success status }, Cmd.none, NoOp

    // Kein Toast: die Seite zeigt den unbekannten Stand selbst.
    | BankStatusLoaded (_, Error reason) ->
        { model with BankStatus = Failure reason; BankFlashPending = false }, Cmd.none, NoOp

    // Die Rückfrage hat kein Zeitlimit (Styleguide §5 `confirmDanger`): sie schließt über Abbrechen, Escape,
    // „Bearbeiten“ oder „Trennen“. Früher fiel sie nach 3 s von selbst zurück. Während ein Anmeldeaufruf läuft, öffnet
    // sie nicht und „Trennen“ wird abgewiesen: das Trennen löschte die Verbindung, die der Aufruf gerade aufbaut.
    | RequestBankDisconnect when bankDisconnectLocked model ->
        model, Cmd.none, NoOp

    | RequestBankDisconnect ->
        { model with ConfirmingBankDisconnect = true }, Cmd.none, NoOp

    | AbortBankDisconnect ->
        { model with ConfirmingBankDisconnect = false }, Cmd.none, NoOp

    | ConfirmBankDisconnect when bankDisconnectLocked model ->
        model, Cmd.none, NoOp

    | ConfirmBankDisconnect ->
        let pending = ports.DisconnectBank ()
        { model with ConfirmingBankDisconnect = false; BankDisconnect = DisconnectRunning },
        disconnectBankCmd (fun () -> pending),
        NoOp

    | BankDisconnectFinished (Ok ()) ->
        { model with
            BankDisconnect = DisconnectReady None
            ComdirectAuthPending = false
            ComdirectConnectionValid = NotAsked
            BankFlashPending = true
        }, Cmd.ofMsg LoadBankStatus, NoOp

    // Der Grund steht im Block Bankverbindung (`BankDisconnect`), kein Toast.
    | BankDisconnectFinished (Error error) ->
        let reason = bankDisconnectErrorText error
        { model with BankDisconnect = DisconnectReady (Some (DisconnectFailure.Refused reason)) },
        Cmd.ofMsg LoadBankStatus,
        NoOp

    | BankDisconnectAnswerLost ->
        { model with BankDisconnect = DisconnectReady (Some DisconnectFailure.AnswerMissing) },
        Cmd.ofMsg LoadBankStatus,
        NoOp

    // Umschalten auf „ohne YNAB“ (ynab-sync-f21nv), wie „Bank trennen“: die Rückfrage öffnet nur am stehenden Knopf,
    // Bestätigen schließt sie und der Knopf trägt den Lauf. Während eines Laufs schickt kein Klick etwas.
    | RequestLeaveYnab ->
        match model.LeaveYnab with
        | LeaveReady failure -> { model with LeaveYnab = LeaveAsking failure }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | AbortLeaveYnab ->
        match model.LeaveYnab with
        | LeaveAsking failure -> { model with LeaveYnab = LeaveReady failure }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | ConfirmLeaveYnab ->
        match model.LeaveYnab with
        | LeaveAsking failure ->
            // Nach einem gescheiterten letzten Spiegel-Lauf geht der nächste ohne letzten Abgleich mit YNAB.
            let withLastMirror = leaveWithLastMirror failure
            let pending = ports.LeaveYnab withLastMirror
            { model with LeaveYnab = LeaveRunning withLastMirror }, leaveYnabCmd pending, NoOp
        | _ -> model, Cmd.none, NoOp

    | LeaveYnabFinished (Ok result) ->
        let pending = ports.GetSettings ()
        let since, stayed =
            match result with
            | SwitchedToWithoutYnab (since, stayed) -> since, stayed
            | AlreadyWithoutYnab since -> since, []
        let settings =
            match model.Settings with
            | Success current -> Success { current with WithoutYnabSince = Some since }
            | other -> other
        // Die Karte „Konten“ ersetzt jetzt die Karte YNAB und braucht die Konten für ihre Auswahl; ohne sie stand sie
        // bis zum Neuladen bei „Konten werden geladen…“ (Review zu ynab-sync-hvgyk).
        let withAccounts, loadAccounts =
            loadIngYnabAccounts ports { model with LeaveYnab = LeaveDone (since, stayed); Settings = settings }
        withAccounts,
        Cmd.batch [ reloadSettingsQuietlyCmd pending; loadAccounts ],
        NoOp

    // Der Grund steht in der Karte (`leaveFailureNote`: rot vom Server, gelb bei fehlender Antwort), kein Toast. Fehlt
    // die Antwort, liest die Seite den Stand still neu: vielleicht ist schon umgeschaltet, dann zeigt die Karte den
    // Stand. Scheitert auch das Neulesen, ändert sich nichts Sichtbares; der gelbe Satz sagt schon, dass Neuladen klärt.
    | LeaveYnabFinished (Error failure) ->
        match model.LeaveYnab with
        | LeaveRunning _ ->
            let reload =
                match failure with
                | LeaveFailure.AnswerMissing -> reloadSettingsQuietlyCmd (ports.GetSettings ())
                | LeaveFailure.Refused _ -> Cmd.none
            { model with LeaveYnab = LeaveReady (Some failure) }, reload, NoOp
        | _ -> model, Cmd.none, NoOp

    // Nur „ohne YNAB seit“ übernehmen (wie `IngSettingsReloaded`): ein Entwurf oder ein anderer Stand der Seite bleibt.
    | LeaveYnabSettingsReloaded (Ok settings) ->
        (match model.Settings with
         | Success current ->
             { model with
                 Settings = Success { current with WithoutYnabSince = settings.WithoutYnabSince |> Option.orElse current.WithoutYnabSince } }
         | _ -> model),
        Cmd.none,
        NoOp

    | LeaveYnabSettingsReloaded (Error _) -> model, Cmd.none, NoOp

    // Edit mode toggling
    // Läuft ein Aufruf der Karte ING, öffnet ihr Formular nicht: seine Antwort öffnete sonst die Kontenliste daneben.
    | StartEditing IngSection when model.IngCall.IsSome ->
        model, Cmd.none, NoOp

    | StartEditing section ->
        let leave =
            match model.LeaveYnab with
            | LeaveAsking failure -> LeaveReady failure
            | other -> other
        // „Bearbeiten“ der Karte ING rollt die Karte ins Bild wie der Sprung aus „Zu tun“ (`RevealIngCard`): mit den
        // Hilfetexten unter beiden Feldern läge das Knopfpaar am PC sonst unter dem Rand (banking-import-gc66m).
        { model with
            EditingSection = Some section
            ConfirmingBankDisconnect = false
            LeaveYnab = leave
            IngPick = None
            RevealIngCard = model.RevealIngCard || section = IngSection },
        Cmd.none,
        NoOp

    | CancelEditing ->
        // Ein verworfener Entwurf der Lena-Farbe fällt auf den geladenen Stand zurück. Verworfene
        // Zugangsdaten verschwinden ganz: blieben sie stehen, gingen sie beim nächsten Speichern mit.
        { model with
            EditingSection = None
            YnabTokenInput = ""
            ComdirectClientIdInput = ""
            ComdirectClientSecretInput = ""
            ComdirectUsernameInput = ""
            ComdirectPasswordInput = ""
            IngUserIdInput = ""
            IngPinInput = ""
            IngPick = None
            LenaFlagColorInput = lenaFlagColorPreselection model.LenaFlag |> Option.defaultValue "" },
        Cmd.none,
        NoOp

    | FlashEnded target when model.Flash = Some target ->
        { model with Flash = None }, Cmd.none, NoOp

    | FlashEnded _ ->
        model, Cmd.none, NoOp

    | UpdateIngUserIdInput _
    | UpdateIngPinInput _
    | SaveIngCredentials
    | IngCredentialsSaved _
    | IngSettingsReloaded _
    | TestIngConnection
    | IngConnectionTested _
    | IngTestAnswerLost _
    | IngYnabAccountsLoaded _
    | ReloadIngYnabAccounts
    | ToggleIngAccount _
    | SetIngAccountYnab _
    | SetIngAccountStartDate _
    | SaveIngAccounts
    | IngAccountsSaved _ ->
        let next, cmd = ingStep ports msg model
        next, cmd, NoOp

    | PersonsMsg personsMsg ->
        let persons, cmd = Persons.updateWith ports.Persons personsMsg model.Persons
        { model with Persons = persons }, Cmd.map PersonsMsg cmd, NoOp

/// Jede Aktion des Nutzers nimmt die Rückmeldung weg (R3), dann gilt die Nachricht.
let updateWith (ports: SettingsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let model = if isNextAction msg then { model with Feedback = None; IngFaults = [] } else model
    step ports msg model

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    updateWith livePorts msg model
