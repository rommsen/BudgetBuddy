module Components.Settings.View

open Feliz
open Components.Settings.Types
open Types
open Shared.Domain
open Client.DesignSystem
open Fable.Core.JsInterop

// ============================================
// Settings Section Header
// ============================================

/// Die Status-Pille im Kopf einer Karte: grün mit Punkt, wenn `ok`, sonst gelb (braucht dich), Wort und Punkt in
/// derselben Farbe (Styleguide §2). `attrs` für eine Testkennung.
let private statusPill (attrs: IReactProperty list) (ok: bool) (text: string) =
    Html.span [
        yield! attrs
        prop.className (if ok then "status-label text-success" else "status-label text-attention")
        prop.children [
            Html.span [ prop.className (if ok then "status-dot connected" else "status-dot attention") ]
            Html.text text
        ]
    ]

/// Schriftgröße des Titels im Kopf einer Karte: `CardTitleSmall` 14 px in allen Karten außer „Personen“, deren Kopf so
/// groß ist wie die Namen der Liste (`CardTitleBody`, `FontSizes.body`, §7.14, factsheets-f5rb3).
type private CardTitleSize =
    | CardTitleSmall
    | CardTitleBody

// Der Fokus-Zusatz wirkt nur bei einem Titel mit `tabIndex -1` (Karte ING), an den übrigen ändert er nichts.
let private cardTitleSmallClass = $"{Tokens.FontSizes.sm} font-semibold font-display [&:focus:not(:focus-visible)]:outline-none"
let private cardTitleBodyClass = $"{Tokens.FontSizes.body} font-semibold font-display [&:focus:not(:focus-visible)]:outline-none"

/// Kopf einer Karte mit einer eigenen Statusanzeige rechts (`trailing`). `focusId`: der Titel bekommt diese Id und
/// `tabIndex -1`, damit ein Sprung von außen den Fokus darauf setzen kann (Karte ING); ohne Klick-Rahmen, mit Fokusring
/// bei Tastatur (Styleguide §2).
let private cardHeadWith (titleSize: CardTitleSize) (focusId: string option) (title: string) (trailing: ReactElement option) =
    Html.div [
        prop.className "flex items-center justify-between gap-3 p-4 border-b border-border-subtle"
        prop.children [
            Html.h2 [
                match focusId with
                | Some id ->
                    prop.id id
                    prop.tabIndex -1
                | None -> ()
                match titleSize with
                | CardTitleSmall -> prop.className cardTitleSmallClass
                | CardTitleBody -> prop.className cardTitleBodyClass
                prop.text title
            ]
            match trailing with
            | Some element -> element
            | None -> ()
        ]
    ]

/// Kopf einer Karte. Nach dem Speichern steht „✓ Gespeichert“ an der Stelle der Statusanzeige, bis zur nächsten
/// Aktion (Regel R3, Skizze `.mk-saved`). `status`: das Wort für „eingerichtet“ (grün) und ob die Karte es ist; sonst
/// steht gelb „Nicht eingerichtet“, Wort und Punkt in derselben Farbe (Styleguide §2). `None`: nur der Titel.
let private cardHead (title: string) (status: (string * bool) option) (saved: string option) =
    cardHeadWith CardTitleSmall None title (
        match saved, status with
        | Some text, _ -> Some (Feedback.saved text)
        | None, Some (configuredLabel, isConfigured) ->
            Some (statusPill [] isConfigured (if isConfigured then configuredLabel else notSetUpText))
        | None, None -> None)

let private sectionHeader (title: string) (isConfigured: bool) (saved: string option) =
    cardHead title (Some ("Verbunden", isConfigured)) saved

/// Rückmeldung unter einem Feld oder Knopf: „✓ …“ in der Erfolgsrolle, rot oder bei fehlender Antwort gelb (§2, §5).
let private noteBelow (note: SettingsNote option) =
    match note with
    | Some (SettingsNote.Done text) -> Html.div [ Feedback.saved text ]
    | Some (SettingsNote.Failed text) -> ErrorDisplay.inline' text
    | Some (SettingsNote.Uncertain text) -> ErrorDisplay.inlineAttention text
    | None -> Html.none

/// Rückmeldung unter einem Feld, das seinen Fehler selbst rot am Feld zeigt (`Input.groupWithError`,
/// `Input.groupForWithHelp`): „✓ …“ in der Erfolgsrolle oder gelb bei fehlender Antwort, ohne Fehlerrahmen; `Failed`
/// steht hier nicht. `noteId`: die Id des gelben Satzes, für `DescribedBy` am Feld.
let private noteBelowField (noteId: string option) (place: FeedbackPlace) (model: Model) =
    match feedbackAt place model with
    | Some (SettingsNote.Done text) -> Feedback.saved text
    | Some (SettingsNote.Uncertain text) ->
        match noteId with
        | Some id -> Html.div [ prop.id id; prop.children [ ErrorDisplay.inlineAttention text ] ]
        | None -> ErrorDisplay.inlineAttention text
    | Some (SettingsNote.Failed _)
    | None -> Html.none

/// Wie `noteBelow`, nur Fehler und unsicherer Ausgang: rot oder gelb, eine Bestätigung steht hier nicht.
let private problemBelow (place: FeedbackPlace) (model: Model) =
    match feedbackAt place model with
    | Some (SettingsNote.Done _) -> Html.none
    | note -> noteBelow note

// ============================================
// Read-Only Display Helpers
// ============================================

let private secretStatus (isSet: bool) =
    if isSet then "gesetzt" else "\u2014"

/// Der Hilfetext unter einem gesetzten Geheimnis-Feld, in den Karten Comdirect, ING und Consors gleich (Styleguide §8).
let private keepSecretHint = "Gesetzt. Leer lassen, um den Wert zu behalten"

/// Feld für einen Wert, den der Client nicht kennt: ist er gesetzt, darf es leer bleiben. Das Label zeigt per `for` auf
/// das Feld mit der Id `fieldId` (Styleguide §5 `groupFor`).
let private credentialGroup (fieldId: string) (label: string) (isSet: bool) (input: ReactElement) =
    Input.groupForProps fieldId {
        Label = label
        Required = not isSet
        Error = None
        HelpText = if isSet then Some keepSecretHint else None
        Children = input
    }

/// Ein Textfeld der Karte Comdirect mit Id, für das Label per `for`.
let private comdirectInput (fieldId: string) (inputType: string) (value: string) (onChange: string -> unit) (placeholder: string) =
    Input.text {
        Input.textInputDefaults with
            Id = Some fieldId
            Type = inputType
            Value = value
            OnChange = onChange
            Placeholder = placeholder
    }

/// Zeile wie `settingRow`, der Wert ist ein Element.
let private settingElementRow (flashed: bool) (label: string) (description: string) (value: ReactElement) =
    Html.div [
        // Nach dem Speichern leuchtet die Zeile kurz.
        prop.className ("setting-row" + (if flashed then " rounded-lg " + Feedback.flash else ""))
        prop.children [
            Html.div [
                prop.className "setting-info"
                prop.children [
                    Html.div [ prop.className "setting-label"; prop.text label ]
                    Html.div [ prop.className "setting-description"; prop.text description ]
                ]
            ]
            value
        ]
    ]

let private settingFlashRow (flashed: bool) (label: string) (description: string) (value: string) =
    Html.div [
        // Nach dem Speichern leuchtet die Zeile kurz.
        prop.className ("setting-row" + (if flashed then " rounded-lg " + Feedback.flash else ""))
        prop.children [
            Html.div [
                prop.className "setting-info"
                prop.children [
                    Html.div [ prop.className "setting-label"; prop.text label ]
                    Html.div [ prop.className "setting-description"; prop.text description ]
                ]
            ]
            Html.span [
                prop.className "setting-value"
                prop.text value
            ]
        ]
    ]

let private settingRow = settingFlashRow false

/// Eine Zeile im Auswahlfeld.
let private selectOption (value: string) (label: string) : Input.SelectOption =
    { Value = value; Label = label; Disabled = false }

/// Wie `credentialGroup`, mit dem Fehler eines gescheiterten Speicherns unter dem Feld.
let private credentialGroupWithError (label: string) (isSet: bool) (error: string option) (input: ReactElement) =
    Input.group {
        Label = label
        Required = not isSet
        Error = error
        HelpText = if isSet then Some keepSecretHint else None
        Children = input
    }

/// Ein Auswahlfeld, das beim Ändern speichert (§2): darunter „✓ Gespeichert“ oder rot der Fehler. Es zeigt immer
/// den gespeicherten Wert, nach einer Ablehnung also wieder den alten.
let private selfSavingField
    (model: Model)
    (field: SettingsField)
    (label: string)
    (help: string option)
    (value: string)
    (onSelect: string -> unit)
    (options: Input.SelectOption list)
    =
    let error = faultAt (Field field) model
    Html.div [
        prop.className "space-y-1"
        prop.children [
            // Ein Erklärsatz steht unter dem Feld, ein Fehler an seiner Stelle.
            Input.group {
                Label = label
                Required = false
                Error = error
                HelpText = help
                Children =
                    Input.select {
                        Input.selectDefaults with
                            Value = value
                            OnChange = fun v -> if not (System.String.IsNullOrWhiteSpace v) then onSelect v
                            Options = options
                            State = (match error with Some message -> Input.Error message | None -> Input.Normal)
                            ClassName = Some "w-full"
                    }
            }
            match doneAt (Field field) model with
            | Some text -> Feedback.saved text
            | None -> ()
        ]
    ]

// ============================================
// Karte „Konten“
// ============================================

/// Beschriftung eines Kontos in der Konto-Auswahl, etwa "Bar (1.234,50 €)" (ledger-vq2g8).
/// Vorher englisch über `sprintf "%.2f"` als "Bar (1234.50 EUR)".
let accountOptionLabel (account: YnabAccount) : string =
    $"{account.Name} ({Money.formatAmountText false true account.Balance.Amount account.Balance.Currency})"

/// Sekundärer Knopf, der während eines laufenden Aufrufs der Karte gesperrt ist (Bank trennen, Karten ING und Consors).
let private lockableButton (isLocked: bool) (text: string) (onClick: unit -> unit) =
    Button.view {
        Button.defaultProps with
            Text = text
            OnClick = onClick
            Variant = Button.Secondary
            IsDisabled = isLocked
    }

/// Die Karte „Konten“ (ynab-sync-hvgyk, ynab-sync-km6rx): Import-Konto und Konto für Neue Buchung als Auswahlfelder, die
/// beim Ändern speichern (§2). Die Konten kommen aus dem Kassenbuch (`getBudgetAccounts`); gespeichert wird weiter die
/// YNAB-Konto-Id (ADR 0118 Punkt 3).
let private accountsCard (model: Model) (dispatch: Msg -> unit) =
    let current =
        match model.Settings with
        | Success settings -> Some settings
        | _ -> None
    let openAccounts =
        match model.IngYnabAccounts with
        | Success accounts -> accounts |> List.filter (fun a -> not a.Closed)
        | _ -> []
    let accountSelect
        (field: SettingsField)
        (label: string)
        (help: string option)
        (currentId: YnabAccountId option)
        (onSelect: YnabAccountId -> unit)
        =
        selfSavingField model field label help (
            currentId
            |> Option.map (fun (YnabAccountId id) -> id.ToString())
            |> Option.defaultValue "")
            (fun value -> onSelect (YnabAccountId (System.Guid.Parse value)))
            (selectOption "" ingTargetWords.Choose
             :: [ for account in openAccounts do
                      let (YnabAccountId id) = account.Id
                      selectOption (id.ToString()) (accountOptionLabel account) ])
    Card.standard [
        cardHead AccountsCardTitle None None
        Html.div [
            prop.className "p-4"
            prop.custom ("data-testid", "settings-accounts-card")
            prop.children [
                match model.IngYnabAccounts with
                | NotAsked
                | Loading -> Loading.inlineWithText ingTargetWords.Loading
                | Failure _ ->
                    Html.div [
                        prop.className "flex flex-wrap items-center justify-between gap-x-3 gap-y-1"
                        prop.children [
                            ErrorDisplay.inline' ingTargetWords.LoadFailed
                            Button.view {
                                Button.defaultProps with
                                    Text = "Erneut versuchen"
                                    Variant = Button.Secondary
                                    Size = Button.Small
                                    OnClick = fun () -> dispatch ReloadIngYnabAccounts
                            }
                        ]
                    ]
                | Success _ ->
                    Html.div [
                        prop.className "grid gap-4 sm:grid-cols-2"
                        prop.children [
                            accountSelect
                                DefaultAccountField
                                ImportAccountLabel
                                None
                                (current |> Option.bind (fun y -> y.DefaultAccountId))
                                (SetDefaultAccount >> dispatch)
                            accountSelect
                                QuickAddAccountField
                                QuickAddAccountLabel
                                (Some QuickAddAccountHelp)
                                (current |> Option.bind (fun y -> y.QuickAddAccountId))
                                (SetQuickAddAccount >> dispatch)
                        ]
                    ]
            ]
        ]
    ]

// ============================================
// Comdirect Settings Card
// ============================================

/// „Ich habe bestätigt“ ist die Hauptaktion, solange kein Formular offen ist. Ist eines offen, trägt
/// dessen Speichern den Akzent, und dieser Knopf wird sekundär (ADR 0087 Punkt 24).
let tanConfirmVariant (editing: SettingsSection option) : Button.ButtonVariant =
    match editing with
    | None -> Button.Primary
    | Some _ -> Button.Secondary

let private tanWaitingBlock (model: Model) (editing: SettingsSection option) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "space-y-3"
        prop.children [
            // Derselbe Text und derselbe Knopf wie im Sheet „Abrufen“ (Styleguide §8).
            ErrorDisplay.noticeWithLead Components.BankConnectionBadge.tanLead Components.BankConnectionBadge.tanText
            Button.view {
                Button.defaultProps with
                    Text = Components.BankConnectionBadge.tanConfirmText
                    Variant = tanConfirmVariant editing
                    // Läuft die eigene Bestätigung, dreht der Spinner und der Fokus bleibt (§5 `IsBusy`); gesperrt
                    // (`disabled`) nur, solange ein anderer Anmeldeaufruf läuft.
                    IsBusy = RemoteData.isLoading model.ComdirectTanConfirm
                    IsDisabled = comdirectTanConfirmLocked model && not (RemoteData.isLoading model.ComdirectTanConfirm)
                    OnClick = fun () -> dispatch ConfirmComdirectTan
            }
        ]
    ]

/// Stand, Meldung und TAN-Schritt. Steht über Lesen und Bearbeiten: eine offene TAN und eine
/// gescheiterte Trennung gelten in beiden Ansichten.
let private bankConnectionBlock (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "space-y-3 px-4 pt-4"
        prop.children [
            match model.BankStatus with
            | Success status ->
                settingElementRow
                    (model.Flash = Some BankRow)
                    "Bankverbindung"
                    (Components.BankConnectionBadge.nextSyncHint status)
                    (Components.BankConnectionBadge.view (comdirectSetUp model) status)
            | Failure _ ->
                settingElementRow false "Bankverbindung" Components.BankConnectionBadge.unreadableHint (
                    Html.div [
                        prop.className "flex items-center gap-2"
                        prop.children [
                            Components.BankConnectionBadge.unreadable ()
                            Button.ghost "Erneut versuchen" (fun () -> dispatch LoadBankStatus)
                        ]
                    ])
            | NotAsked
            | Loading -> ()

            // Ein Fehler des Servers rot, eine fehlende Antwort gelb (`bankDisconnectNote`), als Satz wie die fehlende
            // Antwort auf „Verbindung testen“ darunter (Styleguide §5, unsicherer Ausgang).
            match bankDisconnectNote model with
            | Some (SettingsNote.Uncertain text) -> ErrorDisplay.inlineAttention text
            | Some (SettingsNote.Failed reason) -> ErrorDisplay.cardCompact reason None
            | _ -> ()

            // Verbindungstest und TAN gescheitert: der Grund steht hier, in Lesen und Bearbeiten. Fehlt die Antwort auf
            // „Ich habe bestätigt“, steht der Satz gelb.
            problemBelow BankBlock model

            if isTanPending model then
                tanWaitingBlock model model.EditingSection dispatch
        ]
    ]

/// Automatisch abrufen (banking-import-t4raw, ADR 0093 Punkt 9): Schalter und Intervall speichern sofort. Gilt für
/// alle Banken und steht deshalb am Anfang der Karte Sync-Einstellungen (Skizze ING, Board 3). Fünf und
/// mehr Stufen sind ein Auswahlfeld (§7.5); bei abgeschaltetem Schalter ist es gesperrt, sein Wert bleibt. Eine
/// Ablehnung des Servers steht am Element, das gespeichert hat (§5).
let private autoFetchBlock (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "space-y-3 px-4 pt-4"
        prop.children [
            Input.switchRow
                "auto-fetch-switch"
                "Automatisch abrufen"
                "BB ruft ING und Comdirect im Hintergrund ab und bucht neue Umsätze als zu prüfen. Von Consors holt es den Depotbestand. Eine Push-TAN fragt es nie an."
                model.AutoFetchEnabledInput
                (autoFetchSwitchLocked model)
                (SetAutoFetchEnabled >> dispatch)
            noteBelow (feedbackAt (Field (AutoFetchField AutoFetchSwitch)) model)
            Input.groupWithError "Alle" (autoFetchErrorAt AutoFetchIntervalField model) (
                Input.select {
                    Input.selectDefaults with
                        Value = string model.AutoFetchIntervalInput
                        OnChange = fun value ->
                            match System.Int32.TryParse value with
                            | true, minutes -> dispatch (SetAutoFetchInterval minutes)
                            | false, _ -> ()
                        Options =
                            autoFetchIntervalOptions model.AutoFetchIntervalInput
                            |> List.map (fun (minutes, label) -> { Value = string minutes; Label = label; Disabled = false })
                        State =
                            match autoFetchErrorAt AutoFetchIntervalField model with
                            | Some message -> Input.Error message
                            | None -> Input.Normal
                        Disabled = autoFetchIntervalLocked model
                        ClassName = Some "w-full"
                })
            noteBelowField None (Field (AutoFetchField AutoFetchIntervalField)) model
        ]
    ]

/// „Verbindung testen“ der Karte Comdirect: gesperrt, wo `comdirectTestLocked` es sagt (dieselbe Funktion wie im
/// `update`). Läuft der eigene Test, dreht der Spinner und der Fokus bleibt (§5 `IsBusy`).
let private comdirectTestButton (model: Model) (dispatch: Msg -> unit) =
    let testing = RemoteData.isLoading model.ComdirectConnectionValid
    Button.view {
        Button.defaultProps with
            Text = "Verbindung testen"
            OnClick = fun () -> dispatch TestComdirectConnection
            Variant = Button.Secondary
            IsBusy = testing
            IsDisabled = comdirectTestLocked model && not testing
    }

/// Der linke Knopf in `buttonPair`.
type private PairSecondary = { Label: string; Locked: bool; OnClick: unit -> unit }

/// Zwei Knöpfe nebeneinander am Ende eines Formulars in einer Karte: links der zweite Knopf ohne Füllung (`Outline`, §5),
/// rechts die Hauptaktion. Am PC gleich breit wie in der Skizze ING; am Handy wächst jeder von seinem Text aus
/// (`flex-auto`), damit „Zugangsdaten speichern“ bei 412 px auf einer Zeile steht (in der halben Breite passt es nicht).
let private buttonPair (secondary: PairSecondary) (primaryText: string) (busy: bool) (disabled: bool) (onPrimary: unit -> unit) =
    Html.div [
        prop.className "flex gap-3"
        prop.custom ("data-form-pair", "true")
        prop.children [
            Button.view {
                Button.defaultProps with
                    Text = secondary.Label
                    Variant = Button.Outline
                    Size = Button.Pair
                    ClassName = Some "flex-auto md:flex-1"
                    IsDisabled = secondary.Locked
                    OnClick = secondary.OnClick
            }
            Button.view {
                Button.defaultProps with
                    Text = primaryText
                    Variant = Button.Primary
                    Size = Button.Pair
                    ClassName = Some "flex-auto md:flex-1"
                    IsBusy = busy
                    IsDisabled = disabled
                    OnClick = onPrimary
            }
        ]
    ]

/// `buttonPair` mit „Abbrechen“ links (Comdirect, ING, Consors, Sync-Einstellungen).
let private formButtonPair (saveText: string) (busy: bool) (disabled: bool) (onSave: unit -> unit) (dispatch: Msg -> unit) =
    buttonPair { Label = "Abbrechen"; Locked = false; OnClick = fun () -> dispatch CancelEditing } saveText busy disabled onSave

let private comdirectSettingsCard (model: Model) (dispatch: Msg -> unit) =
    let isConfigured =
        match model.Settings with
        | Success s -> s.Comdirect.IsSome
        | _ -> false

    let isEditing = model.EditingSection = Some ComdirectSection
    let isDisconnecting = comdirectActionsLocked model

    Card.standard [
        // Gesetzte Zugangsdaten sind noch keine Bankverbindung, den Stand zeigt das Badge darunter.
        cardHead "Comdirect-Verbindung" (Some ("Eingerichtet", isConfigured)) (doneAt (CardHead ComdirectSection) model)

        if isConfigured then
            bankConnectionBlock model dispatch

        if isConfigured && not isEditing then
            // READ-ONLY DISPLAY
            Html.div [
                prop.className "p-4"
                prop.children [
                    match model.Settings with
                    | Success settings ->
                        match settings.Comdirect with
                        | Some comdirect ->
                            // Nach dem Speichern leuchten die Zugangsdaten, die das Formular geschrieben hat.
                            let flashed = model.Flash = Some (SectionRow ComdirectSection)
                            settingFlashRow flashed "Client-ID" "Comdirect API Client-ID" (secretStatus comdirect.HasClientId)
                            settingFlashRow flashed "Client-Secret" "Comdirect API Client-Secret" (secretStatus comdirect.HasClientSecret)
                            settingFlashRow flashed "Benutzername" "Comdirect-Zugangsnummer" (secretStatus comdirect.HasUsername)
                            settingFlashRow flashed "PIN" "Comdirect-PIN" (secretStatus comdirect.HasPassword)

                            Html.div [
                                prop.className "flex flex-wrap gap-2 pt-4 mt-2 border-t border-border-subtle"
                                prop.children [
                                    lockableButton isDisconnecting "Bearbeiten" (fun () -> dispatch (StartEditing ComdirectSection))
                                    comdirectTestButton model dispatch
                                    // Während des Trennens bleibt „Bank trennen“ stehen und trägt den laufenden Aufruf
                                    // (§5 `confirmDanger`, `IsBusy`): der Fokus kehrt nach „Trennen“ hierher zurück.
                                    // Gesperrt, solange ein Anmeldeaufruf läuft (`bankDisconnectLocked`).
                                    if canDisconnectBank model && not model.ConfirmingBankDisconnect then
                                        Html.div [
                                            prop.custom ("data-bank-disconnect", "true")
                                            prop.children [
                                                Button.view {
                                                    Button.defaultProps with
                                                        Text = "Bank trennen"
                                                        OnClick = fun () -> dispatch RequestBankDisconnect
                                                        Variant = Button.Danger
                                                        IsBusy = isDisconnecting
                                                        IsDisabled = bankDisconnectLocked model && not isDisconnecting
                                                }
                                            ]
                                        ]
                                ]
                            ]
                            // Die Rückfrage als DS-Block (`BottomSheet.confirmDanger`, §5): „Abbrechen“ links hat beim
                            // Öffnen den Fokus, ein Doppeltipp auf „Bank trennen“ trifft nichts. Danach geht der Fokus
                            // auf „Bank trennen“ zurück.
                            if canDisconnectBank model && not isDisconnecting && model.ConfirmingBankDisconnect then
                                Html.div [
                                    prop.className "pt-3"
                                    prop.children [
                                        BottomSheet.confirmDanger
                                            { Title = "Bank trennen?"
                                              Message = "BB löscht die gespeicherte Bankverbindung. Der nächste Abruf fragt wieder eine Push-TAN an."
                                              ConfirmText = "Trennen"
                                              OnConfirm = fun () -> dispatch ConfirmBankDisconnect
                                              OnCancel = fun () -> dispatch AbortBankDisconnect
                                              ReturnFocus = Some "[data-bank-disconnect] button" }
                                    ]
                                ]
                        | None -> ()
                    | _ -> ()
                ]
            ]
        else
            // EDIT MODE - existing form code
            Html.div [
                prop.className "space-y-4 p-4"
                prop.children [
                    // API Credentials row
                    Html.div [
                        prop.className "grid gap-4 sm:grid-cols-2"
                        prop.children [
                            credentialGroup "comdirect-client-id" "Client-ID" (comdirectClientIdIsSet model) (
                                comdirectInput "comdirect-client-id" "text" model.ComdirectClientIdInput (UpdateComdirectClientIdInput >> dispatch) "Deine API Client-ID")

                            credentialGroup "comdirect-client-secret" "Client-Secret" (comdirectClientSecretIsSet model) (
                                comdirectInput "comdirect-client-secret" "password" model.ComdirectClientSecretInput (UpdateComdirectClientSecretInput >> dispatch) "Dein API Client-Secret")
                        ]
                    ]

                    // Login Credentials row
                    Html.div [
                        prop.className "grid gap-4 sm:grid-cols-2"
                        prop.children [
                            credentialGroup "comdirect-user" "Benutzername (Zugangsnummer)" (comdirectUsernameIsSet model) (
                                comdirectInput "comdirect-user" "text" model.ComdirectUsernameInput (UpdateComdirectUsernameInput >> dispatch) "Deine Zugangsnummer")

                            credentialGroup "comdirect-pin" "PIN" (comdirectPasswordIsSet model) (
                                comdirectInput "comdirect-pin" "password" model.ComdirectPasswordInput (UpdateComdirectPasswordInput >> dispatch) "Deine Comdirect-PIN")
                        ]
                    ]

                    // Account ID input (required)
                    Input.groupForProps "comdirect-account-id" {
                        Label = "Konto-ID"
                        Required = true
                        Error = None
                        HelpText = None
                        Children =
                            comdirectInput "comdirect-account-id" "text" model.ComdirectAccountIdInput (UpdateComdirectAccountIdInput >> dispatch) "Deine Comdirect Konto-ID"
                    }

                    // Der Server nennt kein Feld (`ComdirectCredentialsInvalid ("general", …)`), deshalb steht ein
                    // abgelehntes Speichern über dem Knopf statt unter einem Feld.
                    problemBelow (FormField ComdirectSection) model

                    // Hinweis in Blau (ADR 0087 Punkt 4) als DS-Baustein, der Link am Handy 48 px hoch.
                    ErrorDisplay.hintWithLink
                        "Du benötigst Zugang zur Comdirect API. Besuche "
                        "Comdirect API"
                        "https://www.comdirect.de/cms/kontakt-zugaenge-api.html"
                        ", um Zugang zu beantragen."

                    // Connection test section
                    Html.div [
                        prop.className "space-y-4 pt-4 border-t border-border-subtle"
                        prop.children [
                            // Bei offener TAN steht der Wartezustand schon über dem Formular.
                            if connectionTestVisible model then
                                match model.ComdirectConnectionValid with
                                | Loading ->
                                    Loading.inlineWithText "Verbindung wird getestet…"
                                | Success _ ->
                                    ErrorDisplay.success "Zugangsdaten geprüft"
                                // Der Grund steht im Block Bankverbindung über dem Formular.
                                | Failure _
                                | NotAsked ->
                                    comdirectTestButton model dispatch
                        ]
                    ]

                    // Speichern am Ende des Formulars. Läuft das eigene Speichern, dreht der Spinner und der Fokus
                    // bleibt; gesperrt, solange ein Anmeldeaufruf läuft oder eine TAN offen ist
                    // (`comdirectCredentialsSaveLocked`). Beim Bearbeiten steht „Abbrechen“ daneben wie in der Karte
                    // ING; bei der ersten Einrichtung gibt es nichts abzubrechen.
                    let saving = RemoteData.isLoading model.ComdirectCredentialsSave
                    let locked = comdirectCredentialsSaveLocked model && not saving
                    if isEditing then
                        let missing = Form.getMissingFields (comdirectRequiredFields model)
                        let state = Form.submitState (Form.BusyCall (saving, locked)) missing
                        Html.div [
                            prop.className "space-y-2"
                            prop.children [
                                formButtonPair
                                    "Zugangsdaten speichern"
                                    state.IsBusy
                                    state.IsDisabled
                                    (fun () -> dispatch SaveComdirectCredentials)
                                    dispatch
                                if state.ShowsMissing then Form.missingFieldsHint missing
                            ]
                        ]
                    else
                        Form.submitButtonBusy
                            "Zugangsdaten speichern"
                            (fun () -> dispatch SaveComdirectCredentials)
                            saving
                            locked
                            (comdirectRequiredFields model)
                ]
            ]
    ]

// ============================================
// ING Settings Card (banking-import-n4z2a, Skizze ING Boards 1, 2 und 7)
// ============================================

/// Anker der Karte ING: „Zu tun“ springt bei einer Sperre hierher (banking-import-kxjj1).
let ingCardAnchor = "ing-verbindung"

/// Id des Kopfs der Karte ING, den das Ziel von „Zu tun“ fokussiert.
let private ingCardHeadId = "ing-verbindung-kopf"

/// Kopf der Karte ING: Titel und Status „Eingerichtet“ (grün), „Nicht eingerichtet“ (gelb, braucht dich, wie die Karte
/// Comdirect; Abweichung von der Skizze ING, die Rot zeigt, Roman 2026-12-03) oder „Gesperrt“ (gelb).
/// Ohne FinTS-Dienst steht nur der Titel.
let private ingCardHeader (status: IngStatus option) =
    // Fokusziel mit `tabIndex -1`: „ING-Abruf gesperrt“ in „Zu tun“ setzt den Fokus hierher (`BankCardSection`).
    cardHeadWith CardTitleSmall (Some ingCardHeadId) "ING-Verbindung" (
        status |> Option.map (fun s -> statusPill [ prop.custom ("data-testid", "settings-ing-status") ] (s = IngReady) (ingStatusText s)))

/// Ein gespeichertes Importkonto im Lesen: „Girokonto …4711“, darunter „nach <Konto> · ab <Stichtag>“. Am PC
/// stehen die drei nebeneinander in Spalten (Board 7).
let private ingSavedAccountRow (model: Model) (account: IngImportAccount) =
    Html.div [
        prop.key account.Iban
        prop.className "flex flex-col md:grid md:grid-cols-3 md:gap-x-4"
        prop.children [
            // So groß wie der Titel einer Zeile (`setting-label`, §7.14; Skizze: wie „Benutzername“).
            Html.span [ prop.className "setting-label text-text-primary"; prop.text (ingAccountLabel account.Label account.Iban) ]
            Html.span [
                prop.className $"{Tokens.FontSizes.compact} text-text-secondary md:contents"
                prop.children [
                    Html.span [ prop.text $"nach {ingTargetName model.IngYnabAccounts account.YnabAccountId}" ]
                    Html.span [ prop.className "md:hidden"; prop.ariaHidden true; prop.text " · " ]
                    Html.span [ prop.text ("ab " + DateField.formatGermanDate account.StartDate) ]
                ]
            ]
        ]
    ]

/// Der Block „Konten“ im Lesen.
let private ingAccountsBlock (model: Model) (view: IngSettingsView) =
    Html.div [
        prop.className "flex flex-col gap-2.5 py-3 border-b border-border-subtle"
        prop.children [
            Html.span [ prop.className "setting-label text-text-primary"; prop.text "Konten" ]
            if view.Accounts.IsEmpty then
                Html.span [
                    prop.className $"{Tokens.FontSizes.compact} text-text-secondary"
                    prop.text "Noch keine. Nach „Verbindung testen“ wählst du hier, welche Konten BB abruft."
                ]
            else
                for account in view.Accounts do
                    ingSavedAccountRow model account
        ]
    ]

/// Ein gewähltes Depot im Lesen (banking-import-h6qw5, Skizze Lesen): „Direkt-Depot …1234“, darunter „Konto „<Name>“ ·
/// außerhalb des Budgets“, am PC drei Spalten wie eine gespeicherte Kontozeile.
let private savedDepotRow (testId: string) (depot: ChosenDepot) =
    Html.div [
        prop.key depot.DepotKey
        prop.custom ("data-testid", testId)
        prop.className "flex flex-col md:grid md:grid-cols-3 md:gap-x-4"
        prop.children [
            Html.span [ prop.className "setting-label text-text-primary"; prop.text (ingAccountLabel depot.DepotLabel depot.DepotKey) ]
            Html.span [
                prop.className $"{Tokens.FontSizes.compact} text-text-secondary md:contents"
                prop.children [
                    Html.span [ prop.text $"Konto „{depot.DepotAccountName}“" ]
                    Html.span [ prop.className "md:hidden"; prop.ariaHidden true; prop.text " · " ]
                    Html.span [ prop.text "außerhalb des Budgets" ]
                ]
            ]
        ]
    ]

/// Der Block „Depots“ im Lesen der Karten ING und Consors.
let private depotsBlock (testId: string) (rows: ReactElement list) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "flex flex-col gap-2.5 py-3 border-b border-border-subtle"
        prop.children [
            Html.span [ prop.className "setting-label text-text-primary"; prop.text "Depots" ]
            yield! rows
        ]
    ]

/// Die Depots der Karte ING. Ohne gewähltes Depot fehlt der Block ganz (ein Depot ist freiwillig, anders als „Konten“).
let private ingDepotsBlock (view: IngSettingsView) =
    if view.Depots.IsEmpty then Html.none
    else depotsBlock "settings-ing-depots" (view.Depots |> List.map (savedDepotRow "settings-ing-depot"))

/// Die Knöpfe der Karte ING beim Bearbeiten und beim Wählen der Konten: gesperrt, solange ein anderer Aufruf der Karte
/// läuft, und wenn `extraLock` gilt (beim Wählen der Konten `ingAccountsSaveLocked`, wie `update`).
let private ingFormButtons (model: Model) (saveText: string) (saving: bool) (extraLock: bool) (onSave: unit -> unit) (dispatch: Msg -> unit) =
    formButtonPair saveText saving ((model.IngCall.IsSome && not saving) || extraLock) onSave dispatch

/// Bearbeiten: Benutzername und Passwort. Leer lassen behält den gespeicherten Wert; Fehler des Servers rot am Feld.
let private ingCredentialsForm (model: Model) (view: IngSettingsView) (dispatch: Msg -> unit) =
    let fieldError place = match ingFaultsAt place model with [] -> None | messages -> Some (String.concat " " messages)
    let stateOf error = match error with Some message -> Input.Error message | None -> Input.Normal
    let userError = fieldError IngUserIdField
    let pinError = fieldError IngPinField
    Html.div [
        prop.className "flex flex-col gap-4 p-4"
        prop.custom ("data-testid", "settings-ing-form")
        prop.children [
            Input.groupForProps "ing-user" {
              Label = "Benutzername (Zugangsnummer)"
              Required = false
              Error = userError
              HelpText = if view.HasUser then Some keepSecretHint else None
              Children =
                Input.text {
                    Input.textInputDefaults with
                        Id = Some "ing-user"
                        DescribedBy = userError |> Option.map (fun _ -> Input.fieldErrorId "ing-user")
                        Value = model.IngUserIdInput
                        OnChange = UpdateIngUserIdInput >> dispatch
                        State = stateOf userError
                        AriaInvalid = userError.IsSome
                        EnterKeyHint = Some "next"
                        ClassName = Some "w-full"
                } }
            Input.groupForProps "ing-pin" {
              Label = "Passwort"
              Required = false
              Error = pinError
              HelpText = if view.HasPin then Some keepSecretHint else None
              Children =
                Input.text {
                    Input.textInputDefaults with
                        Id = Some "ing-pin"
                        DescribedBy = pinError |> Option.map (fun _ -> Input.fieldErrorId "ing-pin")
                        Type = "password"
                        Value = model.IngPinInput
                        OnChange = UpdateIngPinInput >> dispatch
                        State = stateOf pinError
                        AriaInvalid = pinError.IsSome
                        ClassName = Some "w-full"
                } }
            Html.p [
                prop.className $"{Tokens.FontSizes.compact} text-text-secondary"
                prop.text "Gespeichert wird verschlüsselt."
            ]
            for message in ingFaultsAt IngCredentialsForm model do
                ErrorDisplay.inline' message
            // Fehlt die Antwort auf das Speichern, steht der gelbe Satz über dem Knopf (banking-import-fw53m).
            problemBelow (FormField IngSection) model
            ingFormButtons model "Zugangsdaten speichern" (model.IngCall = Some IngSavingCredentials) false (fun () -> dispatch SaveIngCredentials) dispatch
        ]
    ]

/// Ein Konto der ING in „Konten für den Import“: Häkchen „importieren“, mit Häkchen Konto und Stichtag.
let private ingDraftBlock (model: Model) (ynabOptions: (string * string) list) (balances: (string * ReactElement) list) (draft: IngAccountDraft) (dispatch: Msg -> unit) =
    let faults = ingFaultsAt (IngAccountChoice draft.Iban) model
    let label = ingAccountLabel draft.ProductName draft.Iban
    Html.div [
        prop.key draft.Iban
        prop.className "flex flex-col gap-3 rounded-2xl border border-border-default px-3.5 py-3"
        prop.custom ("data-testid", "settings-ing-draft")
        prop.children [
            Html.label [
                prop.className $"flex items-center gap-3 {Tokens.TouchTargets.minHeight} cursor-pointer"
                prop.children [
                    Input.checkboxNative draft.Chosen (fun _ -> dispatch (ToggleIngAccount draft.Iban))
                    Html.span [
                        prop.className "flex flex-col"
                        prop.children [
                            Html.span [ prop.className Tokens.Presets.blockTitle; prop.text label ]
                            Html.span [ prop.className $"{Tokens.FontSizes.compact} text-text-secondary"; prop.text "importieren" ]
                        ]
                    ]
                ]
            ]
            if draft.Chosen then
                Input.groupSimple ingTargetWords.Label (
                    Input.searchableSelectWithTrailing
                        $"settings-ing-ynab-{draft.Iban}"
                        $"{ingTargetWords.Label} für {label}"
                        draft.YnabAccountId
                        (fun value -> dispatch (SetIngAccountYnab (draft.Iban, value)))
                        (match model.IngYnabAccounts with
                         | Loading -> ingTargetWords.Loading
                         | Failure _ -> ingTargetWords.NotLoaded
                         | _ -> ingTargetWords.Choose)
                        ynabOptions
                        balances)
                let startDateId = ingStartDateFieldId draft.Iban
                // Der Fehler „Datum als TT.MM.JJJJ“ steht im Feld selbst (`DateField`, Styleguide §2).
                Input.groupFor startDateId "Ab (Stichtag)" None (
                    DateField.view {
                        Value = draft.StartDate
                        OnChange = fun entry -> dispatch (SetIngAccountStartDate (draft.Iban, entry))
                        Invalid = draft.StartDateInvalid
                        Disabled = false
                        ReadOnly = model.IngCall.IsSome
                        Label = $"Ab (Stichtag) für {label}"
                        Id = Some startDateId
                        Text = None
                        Flagged = false
                        DescribedBy = None
                    })
            for message in faults do
                ErrorDisplay.inline' message
        ]
    ]

/// Das Feld „Name im Kassenbuch“ eines Depots. Schreibgeschützt, solange ein Aufruf der Karte läuft (`locked`), wie „Ab
/// (Stichtag)“: eine Eingabe während des Speicherns ging sonst mit dem Schließen der Liste still verloren.
let private depotNameInput
    (testId: string)
    (fieldId: string)
    (locked: bool)
    (draft: DepotDraft)
    (error: string option)
    (onName: string -> unit)
    : Input.TextInputProps =
    { Input.textInputDefaults with
        Id = Some fieldId
        TestId = Some testId
        DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId fieldId)
        Value = draft.Name
        OnChange = onName
        State = (match error with Some message -> Input.Error message | None -> Input.Normal)
        AriaInvalid = error.IsSome
        EnterKeyHint = Some "done"
        ReadOnly = locked
        ClassName = Some "w-full" }

let ingDepotNameInput (model: Model) (draft: DepotDraft) (error: string option) (dispatch: Msg -> unit) : Input.TextInputProps =
    depotNameInput "settings-ing-depot-name" (ingDepotNameFieldId draft.Key) model.IngCall.IsSome draft error (fun name ->
        dispatch (SetIngDepotName (draft.Key, name)))

/// Ein Depot im Block „Depots“ der Karten ING (banking-import-h6qw5, Skizze Wählen) und Consors: Häkchen „Bestand abrufen“;
/// mit Häkchen und ohne Konto im Kassenbuch das Feld „Name im Kassenbuch“, mit Konto steht sein Name in der Unterzeile.
let private depotDraftBlock (testId: string) (faults: string list) (draft: DepotDraft) (onToggle: unit -> unit) (nameInput: string option -> Input.TextInputProps) =
    let label = ingAccountLabel draft.Product draft.Key
    let error = match faults with [] -> None | messages -> Some (String.concat " " messages)
    let subline =
        match draft.Chosen, draft.LedgerAccountName with
        | true, Some name -> $"Bestand abrufen · Konto „{name}“"
        | _ -> "Bestand abrufen"
    Html.div [
        prop.key draft.Key
        prop.className "flex flex-col gap-3 rounded-2xl border border-border-default px-3.5 py-3"
        prop.custom ("data-testid", testId)
        prop.children [
            Html.label [
                prop.className $"flex items-center gap-3 {Tokens.TouchTargets.minHeight} cursor-pointer"
                prop.children [
                    Input.checkboxNative draft.Chosen (fun _ -> onToggle ())
                    Html.span [
                        prop.className "flex flex-col"
                        prop.children [
                            Html.span [ prop.className Tokens.Presets.blockTitle; prop.text label ]
                            Html.span [ prop.className $"{Tokens.FontSizes.compact} text-text-secondary"; prop.text subline ]
                        ]
                    ]
                ]
            ]
            if depotNameShown draft then
                // Fehler des Servers rot am Feld (wie Benutzername), sonst der Satz darunter.
                let input = nameInput error
                Input.groupForProps (input.Id |> Option.defaultValue "") {
                  Label = "Name im Kassenbuch"
                  Required = false
                  Error = error
                  HelpText = Some "Neues Konto außerhalb des Budgets"
                  Children = Input.text input }
            else
                // Ein Fehler ohne Feld (etwa „steht nicht in der Kontenliste“) steht im Block.
                for message in faults do
                    ErrorDisplay.inline' message
        ]
    ]

/// Der Satz unter den Depots zur Wahl.
let private depotNote (testId: string) =
    Html.p [
        prop.custom ("data-testid", testId)
        prop.className $"{Tokens.FontSizes.compact} text-text-secondary"
        prop.text "BB holt beim Abrufen den Bestand des Depots. Ohne Häkchen endet nur der Abruf, das Konto bleibt im Kassenbuch."
    ]

/// Konten wählen: nach einem gelungenen Verbindungstest die Konten der ING mit Umsätzen und ihre Depots.
let private ingPickForm (model: Model) (drafts: IngAccountDraft list) (dispatch: Msg -> unit) =
    // Einmal vor der Schleife: Optionen und Salden der offenen Konten.
    let openAccounts =
        match model.IngYnabAccounts with
        | Success accounts -> accounts |> List.filter (fun a -> not a.Closed)
        | _ -> []
    let idText (YnabAccountId id) = string id
    let ynabOptions = openAccounts |> List.map (fun a -> idText a.Id, a.Name)
    // Saldo rechts im Feld: Mono, negativ Rot, sonst gedämpft (§2, `Money.balanceInline`).
    let balances =
        openAccounts
        |> List.map (fun a -> idText a.Id, Money.balanceInline "settings-ing-ynab-balance" true "" a.Balance.Amount a.Balance.Currency)
    Html.div [
        prop.className "flex flex-col gap-3 p-4"
        prop.custom ("data-testid", "settings-ing-pick")
        prop.children [
            Feedback.savedLine (Some (ingVerifiedText drafts.Length model.IngDepotPick.Length))
            Html.h3 [ prop.className Tokens.Presets.blockTitle; prop.text "Konten für den Import" ]
            // Nach einem Ladefehler nur die Konten neu laden; ein neuer Verbindungstest wäre ein Anmeldeversuch.
            match model.IngYnabAccounts with
            | Failure _ ->
                Html.div [
                    prop.className "flex flex-wrap items-center justify-between gap-x-3 gap-y-1"
                    prop.children [
                        ErrorDisplay.inline' ingTargetWords.LoadFailed
                        Button.view {
                            Button.defaultProps with
                                Text = "Erneut versuchen"
                                Variant = Button.Secondary
                                Size = Button.Small
                                OnClick = fun () -> dispatch ReloadIngYnabAccounts
                        }
                    ]
                ]
            | _ -> ()
            for draft in drafts do
                ingDraftBlock model ynabOptions balances draft dispatch
            Html.p [
                prop.className $"{Tokens.FontSizes.compact} text-text-secondary"
                prop.text IngStartDateNote
            ]
            // Ohne Depot in der Kontenliste fehlen Überschrift, Blöcke und Hinweis.
            if not model.IngDepotPick.IsEmpty then
                Html.h3 [ prop.className $"{Tokens.Presets.blockTitle} pt-2"; prop.text "Depots" ]
                for depot in model.IngDepotPick do
                    depotDraftBlock
                        "settings-ing-depot-draft"
                        (ingFaultsAt (IngDepotChoice depot.Key) model)
                        depot
                        (fun () -> dispatch (ToggleIngDepot depot.Key))
                        (fun error -> ingDepotNameInput model depot error dispatch)
                depotNote "settings-ing-depot-note"
            for message in ingFaultsAt IngAccountsForm model do
                ErrorDisplay.inline' message
            problemBelow (FormField IngSection) model
            // Gesperrt auch, solange ein gewähltes Konto einen ungültigen Stichtag hat.
            ingFormButtons model "Konten speichern" (model.IngCall = Some IngSavingAccounts) (ingAccountsSaveLocked drafts) (fun () -> dispatch SaveIngAccounts) dispatch
        ]
    ]

/// Lesen: Zugangsdaten, Konten, Rückmeldung, Knöpfe. Bei einer Sperre statt der Zeilen der gelbe Hinweis (Board 2).
let private ingReadView (model: Model) (view: IngSettingsView) (dispatch: Msg -> unit) =
    let flashed = model.Flash = Some (SectionRow IngSection)
    Html.div [
        prop.className "px-4 pb-4"
        prop.children [
            match view.LoginBlock with
            | Some block ->
                Html.div [ prop.className "pt-4"; prop.children [ ErrorDisplay.notice (ingBlockText block) ] ]
            | None ->
                settingFlashRow flashed "Benutzername" "ING-Zugangsnummer" (secretStatus view.HasUser)
                settingFlashRow flashed "Passwort" "Passwort fürs Online-Banking" (secretStatus view.HasPin)
                ingAccountsBlock model view
                ingDepotsBlock view
            // Rot bei einem gescheiterten Test, gelb, wenn seine Antwort fehlt (banking-import-fw53m).
            match feedbackAt IngTestBlock model with
            | Some (SettingsNote.Failed _ | SettingsNote.Uncertain _) ->
                Html.div [ prop.className "pt-2"; prop.children [ problemBelow IngTestBlock model ] ]
            | _ -> ()
            // Bei einer Sperre steht der Hinweis an der Stelle der Zeilen; ohne Rückmeldung reicht ein schmaler Abstand
            // zu „Bearbeiten“ (Board 2).
            match view.LoginBlock, doneAt IngLine model with
            | Some _, None -> Html.div [ prop.className "h-4" ]
            | _, line -> Feedback.savedLine line
            Html.div [
                prop.className "flex flex-wrap gap-3"
                prop.children [
                    lockableButton model.IngCall.IsSome "Bearbeiten" (fun () -> dispatch (StartEditing IngSection))
                    if ingTestOffered view then
                        Button.view {
                            Button.defaultProps with
                                Text = "Verbindung testen"
                                Variant = Button.Secondary
                                IsBusy = (model.IngCall = Some IngTesting)
                                IsDisabled = ingTestLocked model && model.IngCall <> Some IngTesting
                                OnClick = fun () -> dispatch TestIngConnection
                        }
                ]
            ]
        ]
    ]

/// Welche Karte `BankCardSection` hält.
type private BankCardFrame = {
    /// Anker der Karte (`id` der `section`).
    Anchor: string
    /// Id des Kopfs, der beim Sprung den Fokus bekommt (`cardHeadWith`).
    HeadId: string
    TestId: string
    Title: string
}

/// Die Hülle der Karten ING und Consors. Ziel der Einträge in „Zu tun“, von „TAN eingeben“ im Sheet „Abrufen“ und von
/// „Bearbeiten“: ist `reveal` gesetzt, rollt die Karte nach dem Rendern einmal ins Bild (`scroll-mt-20` hält sie unter dem
/// Kopf), der Fokus geht auf ihren Kopf (Tastatur und Screenreader landen dort, `preventScroll`, damit das Rollen bleibt),
/// danach `onRevealed`. Im Effekt, nicht im Rendern: ein `dispatch` im `ref`-Callback lief mitten im Rendern.
[<ReactComponent>]
let private BankCardSection (frame: BankCardFrame) (reveal: bool) (onRevealed: unit -> unit) (card: ReactElement) =
    let section = React.useElementRef ()
    React.useEffect (
        (fun () ->
            if reveal then
                section.current
                |> Option.iter (fun element ->
                    element?scrollIntoView (createObj [ "block" ==> "start" ]) |> ignore
                    let head = Browser.Dom.document.getElementById frame.HeadId
                    if not (isNull head) then head?focus (createObj [ "preventScroll" ==> true ]) |> ignore)
                onRevealed ()),
        [| box reveal |])
    Html.section [
        prop.ref section
        prop.id frame.Anchor
        prop.custom ("data-testid", frame.TestId)
        prop.ariaLabel frame.Title
        prop.className "scroll-mt-20"
        prop.children [ card ]
    ]

/// Eine Karte zeigt das Rollen erst, wenn die Einstellungen geladen sind.
let private settingsLoaded (model: Model) : bool =
    match model.Settings with
    | Success _ -> true
    | _ -> false

/// Der Satz einer Bankkarte ohne FinTS-Dienst auf dem Server.
let private notOnServer (text: string) =
    Html.p [
        prop.className $"{Tokens.Padding.md} {Tokens.FontSizes.sm} {Tokens.Colors.textSecondary}"
        prop.text text
    ]

let private ingSettingsCard (model: Model) (dispatch: Msg -> unit) =
    let view = ingSettingsView model |> Option.filter (fun v -> v.SidecarConfigured)
    BankCardSection
        { Anchor = ingCardAnchor; HeadId = ingCardHeadId; TestId = "settings-ing-card"; Title = "ING-Verbindung" }
        (model.RevealIngCard && settingsLoaded model)
        (fun () -> dispatch IngCardRevealed)
        (
            Card.standard [
                ingCardHeader (view |> Option.map ingStatus)
                match view with
                | None -> notOnServer "ING-Abruf auf diesem Server nicht eingerichtet."
                | Some ing when model.EditingSection = Some IngSection -> ingCredentialsForm model ing dispatch
                | Some ing ->
                    match model.IngPick with
                    | Some drafts -> ingPickForm model drafts dispatch
                    | None -> ingReadView model ing dispatch
            ]
        )

// ============================================
// Karte Consors (banking-import-nqgt0, Skizze design/skizzen/banking-import-nqgt0)
// ============================================

/// Anker der Karte Consors: „TAN eingeben“ im Sheet „Abrufen“ und die Einträge in „Zu tun“ springen hierher.
let consorsCardAnchor = "consors-verbindung"

/// Id des Kopfs der Karte Consors, den der Sprung fokussiert.
let private consorsCardHeadId = "consors-verbindung-kopf"

/// Die Fehler an diesem Platz in einem Satz, für ein Feld.
let private consorsFieldError (place: ConsorsFaultPlace) (model: Model) : string option =
    match consorsFaultsAt place model with
    | [] -> None
    | messages -> Some (String.concat " " messages)

/// Kopf der Karte Consors mit dem Status („Eingerichtet“ grün, sonst gelb). Ohne FinTS-Dienst steht nur der Titel.
let private consorsCardHeader (status: ConsorsStatus option) =
    cardHeadWith CardTitleSmall (Some consorsCardHeadId) "Consors-Verbindung" (
        status
        |> Option.map (fun s ->
            statusPill [ prop.custom ("data-testid", "settings-consors-status") ] (s = ConsorsReady) (consorsStatusText s)))

/// „Bearbeiten“ im Lesen und neben „Mit TAN anmelden“ ist gesperrt, solange ein Aufruf der Karte läuft.
let private consorsEdit (dispatch: Msg -> unit) () = dispatch (StartEditing ConsorsSection)

/// Bearbeiten: Kennung und Passwort. Leer lassen behält den gespeicherten Wert; Fehler des Servers rot am Feld. Ein Feld ohne
/// gespeicherten Wert erklärt, was hineingehört (Skizze Zugang), ein gesetztes sagt wie bei der ING, dass es leer bleiben darf.
let private consorsCredentialsForm (model: Model) (view: ConsorsSettingsView) (dispatch: Msg -> unit) =
    let field (fieldId: string) (testId: string) (label: string) (hint: string) (isSet: bool) (place: ConsorsFaultPlace) (props: Input.TextInputProps) =
        let error = consorsFieldError place model
        Input.groupForProps fieldId {
          Label = label
          Required = false
          Error = error
          HelpText = Some (if isSet then keepSecretHint else hint)
          Children =
            Input.text {
                props with
                    Id = Some fieldId
                    TestId = Some testId
                    DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId fieldId)
                    State = (match error with Some message -> Input.Error message | None -> Input.Normal)
                    AriaInvalid = error.IsSome
                    AutoComplete = Some "off"
                    ClassName = Some "w-full"
            } }
    Html.div [
        prop.className "flex flex-col gap-4 p-4"
        prop.custom ("data-testid", "settings-consors-form")
        prop.children [
            field
                "consors-user"
                "settings-consors-user"
                "Kontonummer mit Berechtigtennummer"
                "Ohne Leerzeichen, zum Beispiel 123456789001. 001 steht für den Kontoinhaber."
                view.HasUser
                ConsorsUserIdField
                { Input.textInputDefaults with
                    Value = model.ConsorsUserIdInput
                    OnChange = UpdateConsorsUserIdInput >> dispatch
                    InputMode = Some "numeric"
                    EnterKeyHint = Some "next" }
            field
                "consors-pin"
                "settings-consors-pin"
                "Passwort"
                "Die PIN vom Online-Banking"
                view.HasPin
                ConsorsPinField
                { Input.textInputDefaults with
                    Type = "password"
                    Value = model.ConsorsPinInput
                    OnChange = UpdateConsorsPinInput >> dispatch }
            Html.p [
                prop.className $"{Tokens.FontSizes.compact} text-text-secondary"
                prop.text "Gespeichert wird verschlüsselt."
            ]
            for message in consorsFaultsAt ConsorsCredentialsForm model do
                ErrorDisplay.inline' message
            problemBelow (FormField ConsorsSection) model
            let saving = model.ConsorsCall = Some ConsorsSavingCredentials
            formButtonPair "Zugangsdaten speichern" saving (model.ConsorsCall.IsSome && not saving) (fun () -> dispatch SaveConsorsCredentials) dispatch
        ]
    ]

/// Das Feld „TAN aus der Consorsbank-App“. Schreibgeschützt, solange ein Aufruf der Karte läuft: seine Antwort leert es.
let consorsTanInput (model: Model) (error: string option) (dispatch: Msg -> unit) : Input.TextInputProps =
    { Input.textInputDefaults with
        Id = Some "consors-tan"
        TestId = Some "settings-consors-tan-input"
        DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId "consors-tan")
        Value = model.ConsorsTanInput
        OnChange = UpdateConsorsTanInput >> dispatch
        InputMode = Some "numeric"
        AutoComplete = Some "one-time-code"
        EnterKeyHint = Some "done"
        State = (match error with Some message -> Input.Error message | None -> Input.Normal)
        AriaInvalid = error.IsSome
        ReadOnly = model.ConsorsCall.IsSome
        ClassName = Some "w-full" }

/// Die TAN-Eingabe, der einzige Ort dafür (Skizze TAN).
let private consorsTanForm (model: Model) (dispatch: Msg -> unit) =
    let error = consorsFieldError ConsorsTanField model
    let sending = model.ConsorsCall = Some ConsorsSendingTan
    Html.div [
        prop.className "flex flex-col gap-4 p-4"
        prop.custom ("data-testid", "settings-consors-tan")
        prop.children [
            ErrorDisplay.noticeFor
                "settings-consors-tan-notice"
                $"{consorsTanNeededText} Öffne die Consorsbank-App, melde dich an und tippe auf Profil, dann TAN."
            Input.groupForProps "consors-tan" {
              Label = "TAN aus der Consorsbank-App"
              Required = false
              Error = error
              HelpText = Some "Bis dahin ruft BB das Depot nicht ab."
              Children = Input.text (consorsTanInput model error dispatch) }
            problemBelow ConsorsTestBlock model
            buttonPair
                { Label = "Bearbeiten"; Locked = model.ConsorsCall.IsSome; OnClick = consorsEdit dispatch }
                "Mit TAN anmelden"
                sending
                (consorsTanLocked model && not sending)
                (fun () -> dispatch ConnectConsorsWithTan)
        ]
    ]

let consorsDepotNameInput (model: Model) (draft: DepotDraft) (error: string option) (dispatch: Msg -> unit) : Input.TextInputProps =
    depotNameInput "settings-consors-depot-name" (consorsDepotNameFieldId draft.Key) model.ConsorsCall.IsSome draft error (fun name ->
        dispatch (SetConsorsDepotName (draft.Key, name)))

/// Depot wählen nach einer gelungenen Anmeldung (Skizze Wählen).
let private consorsPickForm (model: Model) (drafts: DepotDraft list) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "flex flex-col gap-3 p-4"
        prop.custom ("data-testid", "settings-consors-pick")
        prop.children [
            Feedback.savedLine (Some (consorsVerifiedText drafts.Length))
            Html.h3 [ prop.className Tokens.Presets.blockTitle; prop.text "Depots" ]
            for draft in drafts do
                depotDraftBlock
                    "settings-consors-depot-draft"
                    (consorsFaultsAt (ConsorsDepotChoice draft.Key) model)
                    draft
                    (fun () -> dispatch (ToggleConsorsDepot draft.Key))
                    (fun error -> consorsDepotNameInput model draft error dispatch)
            depotNote "settings-consors-depot-note"
            for message in consorsFaultsAt ConsorsDepotForm model do
                ErrorDisplay.inline' message
            problemBelow (FormField ConsorsSection) model
            let saving = model.ConsorsCall = Some ConsorsSavingDepot
            formButtonPair "Depot speichern" saving (model.ConsorsCall.IsSome && not saving) (fun () -> dispatch SaveConsorsDepot) dispatch
        ]
    ]

/// Lesen: Kennung und Passwort als „gesetzt“, das gewählte Depot, Rückmeldung, Knöpfe. Bei einer Sperre statt der Zeilen der
/// gelbe Hinweis, wie bei der ING.
let private consorsReadView (model: Model) (view: ConsorsSettingsView) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "px-4 pb-4"
        prop.children [
            match view.LoginBlock with
            | Some block ->
                Html.div [ prop.className "pt-4"; prop.children [ ErrorDisplay.notice (consorsBlockText block) ] ]
            | None ->
                settingRow "Kennung" "Kontonummer mit Berechtigtennummer" (secretStatus view.HasUser)
                settingRow "Passwort" "PIN vom Online-Banking" (secretStatus view.HasPin)
                depotsBlock "settings-consors-depots" [
                    match view.Depot with
                    | Some depot -> savedDepotRow "settings-consors-depot" depot
                    | None ->
                        Html.span [
                            prop.className $"{Tokens.FontSizes.compact} text-text-secondary"
                            prop.text "Noch keins. Nach „Verbindung testen“ wählst du hier, welches Depot BB abruft."
                        ]
                ]
            match feedbackAt ConsorsTestBlock model with
            | Some (SettingsNote.Failed _ | SettingsNote.Uncertain _) ->
                Html.div [ prop.className "pt-2"; prop.children [ problemBelow ConsorsTestBlock model ] ]
            | _ -> ()
            // Wie bei der ING: neben dem Hinweis reicht ohne Rückmeldung ein schmaler Abstand zu den Knöpfen.
            match view.LoginBlock, doneAt ConsorsLine model with
            | Some _, None -> Html.div [ prop.className "h-4" ]
            | _, line -> Feedback.savedLine line
            Html.div [
                prop.className "flex flex-wrap gap-3"
                prop.children [
                    lockableButton model.ConsorsCall.IsSome "Bearbeiten" (consorsEdit dispatch)
                    if consorsTestOffered view then
                        let testing = model.ConsorsCall = Some ConsorsTesting
                        Button.view {
                            Button.defaultProps with
                                Text = "Verbindung testen"
                                Variant = Button.Secondary
                                IsBusy = testing
                                IsDisabled = consorsTestLocked model && not testing
                                OnClick = fun () -> dispatch TestConsorsConnection
                        }
                ]
            ]
        ]
    ]

let private consorsSettingsCard (model: Model) (dispatch: Msg -> unit) =
    let view = consorsSettingsView model |> Option.filter (fun v -> v.SidecarConfigured)
    BankCardSection
        { Anchor = consorsCardAnchor; HeadId = consorsCardHeadId; TestId = "settings-consors-card"; Title = "Consors-Verbindung" }
        (model.RevealConsorsCard && settingsLoaded model)
        (fun () -> dispatch ConsorsCardRevealed)
        (
            Card.standard [
                consorsCardHeader (view |> Option.map consorsStatus)
                match view with
                | None -> notOnServer "Consors-Abruf auf diesem Server nicht eingerichtet."
                | Some consors ->
                    match consorsBody consors model with
                    | ConsorsCredentialsBody -> consorsCredentialsForm model consors dispatch
                    | ConsorsPickBody drafts -> consorsPickForm model drafts dispatch
                    | ConsorsTanBody -> consorsTanForm model dispatch
                    | ConsorsReadBody -> consorsReadView model consors dispatch
            ]
        )

// ============================================
// Sync Settings Card
// ============================================

let private syncSettingsCard (model: Model) (dispatch: Msg -> unit) =
    let isEditing = model.EditingSection = Some SyncSection

    let daysToFetch =
        match model.Settings with
        | Success settings -> settings.Sync.DaysToFetch
        | _ -> model.SyncDaysInput

    Card.standard [
        // Kein Status im Kopf: die Karte hat keinen Zustand „verbunden“ (Roman 2026-12-03).
        cardHead "Sync-Einstellungen" None (doneAt (CardHead SyncSection) model)

        autoFetchBlock model dispatch

        if not isEditing then
            // READ-ONLY DISPLAY
            Html.div [
                prop.className "p-4"
                prop.children [
                    settingElementRow
                        (model.Flash = Some (SectionRow SyncSection))
                        "Transaktionszeitraum"
                        "Wie weit Comdirect zurückliegende Umsätze holt"
                        (Html.span [
                            // `setting-value` ist schon Mono; nur gleich breite Ziffern, nicht halbfett wie
                            // `Presets.monoNumber`, damit alle Werte der Einstellungen gleich schwer sind.
                            prop.className "setting-value tabular-nums"
                            prop.text $"{daysToFetch} Tage"
                        ])

                    Html.div [
                        prop.className "flex gap-2 pt-4 mt-2 border-t border-border-subtle"
                        prop.children [
                            Button.secondary "Bearbeiten" (fun () -> dispatch (StartEditing SyncSection))
                        ]
                    ]
                ]
            ]
        else
            // Auswahlfeld mit Stufen statt Schieberegler (§7.5: fünf Optionen, am Handy 48 px hoch). Der Server nimmt
            // weiter 1 bis 90 Tage; ein gespeicherter Wert dazwischen steht zusätzlich in der Liste (`syncDaysOptions`).
            let error = faultAt (FormField SyncSection) model
            let syncDaysNoteId = "sync-days-note"
            Html.div [
                prop.className "flex flex-col gap-4 p-4"
                prop.children [
                    Input.groupForWithHelp "sync-days" "Transaktionszeitraum" "Wie weit Comdirect zurückliegende Umsätze holt" error (
                        Input.select {
                            Input.selectDefaults with
                                Id = Some "sync-days"
                                // Rot hängt der Fehler am Feld, gelb der Satz darunter (unsicherer Ausgang).
                                DescribedBy =
                                    match error, uncertainAt (FormField SyncSection) model with
                                    | Some _, _ -> Some (Input.fieldErrorId "sync-days")
                                    | None, Some _ -> Some syncDaysNoteId
                                    | None, None -> None
                                // Gesperrt, solange die Tage speichern: das Gelingen schließt das Formular mit dem gesendeten
                                // Wert, ein Wechsel in der Zwischenzeit ginge verloren.
                                Disabled = syncDaysSaving model
                                Value = string model.SyncDaysInput
                                OnChange = fun value ->
                                    match System.Int32.TryParse value with
                                    | true, days -> dispatch (UpdateSyncDaysInput days)
                                    | false, _ -> ()
                                Options =
                                    syncDaysOptions model.SyncDaysInput
                                    |> List.map (fun (days, label) -> selectOption (string days) label)
                                State =
                                    match error with
                                    | Some message -> Input.Error message
                                    | None -> Input.Normal
                                ClassName = Some "w-full"
                        })
                    // Fehlt die Antwort auf das Speichern, steht der Satz gelb unter dem Feld, ohne Fehlerrahmen. Ein
                    // „✓ Gespeichert“ steht im Kopf der Karte (`savedForm`), nie an diesem Platz.
                    noteBelowField (Some syncDaysNoteId) (FormField SyncSection) model

                    // Speichern die Tage, dreht der Spinner und der Fokus bleibt (§5 `IsBusy`); gesperrt, solange
                    // „Automatisch abrufen“ speichert (syncSaveLocked).
                    formButtonPair
                        "Einstellungen speichern"
                        (syncDaysSaving model)
                        (syncSaveLocked model && not (syncDaysSaving model))
                        (fun () -> dispatch SaveSyncSettings)
                        dispatch
                ]
            ]
    ]

// ============================================
// Page Header
// ============================================

let private pageHeader (back: ReactElement) (dispatch: Msg -> unit) =
    PageHeader.top
        (Some back)
        "Einstellungen"
        (Some "Verbindungen und Konfiguration")
        [
            Button.view {
                Button.defaultProps with
                    Text = ""
                    OnClick = fun () -> dispatch LoadSettings
                    Variant = Button.Ghost
                    Icon = Some (Icons.sync Icons.SM Icons.Default)
                    Title = Some "Einstellungen aktualisieren"
            }
        ]

// ============================================
// Main View
// ============================================

/// `back`: „Zurück“ zur Seite, die vor den Einstellungen offen war (design-system-k6kfw).
let view (back: ReactElement) (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "space-y-5 md:space-y-6 max-w-3xl mx-auto"
        prop.children [
            // Header
            pageHeader back dispatch

            // Loading state
            match model.Settings with
            | Loading ->
                Loading.centered "Einstellungen werden geladen…"

            | Failure error ->
                ErrorDisplay.cardCompact $"Einstellungen konnten nicht geladen werden: {error}" (Some (fun () -> dispatch LoadSettings))

            | _ ->
                Html.div [
                    prop.className "space-y-5"
                    prop.children [
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "20ms") ]
                            prop.children [
                                Card.standard [
                                    cardHeadWith CardTitleBody None "Nutzer" None
                                    UsersView.body model.Users (UsersMsg >> dispatch)
                                ]
                            ]
                        ]
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "35ms") ]
                            prop.children [
                                Card.standard [
                                    cardHeadWith CardTitleBody None (Notifications.title (Users.deviceUser model.Users)) None
                                    NotificationsView.body model.Notifications (NotificationsMsg >> dispatch)
                                ]
                            ]
                        ]
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "50ms") ]
                            prop.children [
                                accountsCard model dispatch
                            ]
                        ]
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "120ms") ]
                            prop.children [ comdirectSettingsCard model dispatch ]
                        ]
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "155ms") ]
                            prop.children [ ingSettingsCard model dispatch ]
                        ]
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "170ms") ]
                            prop.children [ consorsSettingsCard model dispatch ]
                        ]
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "190ms") ]
                            prop.children [ syncSettingsCard model dispatch ]
                        ]
                        Html.div [
                            prop.className "animate-slide-up"
                            prop.style [ style.custom ("animationDelay", "245ms") ]
                            prop.children [
                                Card.standard [
                                    cardHeadWith CardTitleBody None "Personen" None
                                    PersonsView.body model.Persons (PersonsMsg >> dispatch)
                                ]
                            ]
                        ]
                        // Discreet entry point to the living Styleguide gallery.
                        // Uses a plain hash-router anchor so Settings stays free of
                        // new Msg cases — navigation is a root concern handled by
                        // router.onUrlChanged.
                        Html.div [
                            prop.className "animate-slide-up pt-2"
                            prop.style [ style.custom ("animationDelay", "260ms") ]
                            prop.children [
                                Html.a [
                                    prop.href "#/styleguide"
                                    // Am Handy 48 px Trefferfläche (Sweep-Zustand einstellungen, banking-import-t4raw).
                                    prop.className "inline-flex items-center gap-2 min-h-[48px] md:min-h-0 text-sm text-accent hover:underline"
                                    prop.children [
                                        Icons.externalLink Icons.XS Icons.Accent
                                        Html.span [ prop.text "Styleguide ansehen (Design-System-Galerie)" ]
                                    ]
                                ]
                            ]
                        ]
                    ]
                ]
        ]
    ]
