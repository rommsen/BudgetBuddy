module Components.Ledger.Capture

// "Neue Buchung" im Kassenbuch (ledger-at63w): der Zustand des Formulars und seine reinen
// Funktionen. Die Nachrichten stehen in `Types.fs`, ihre Verarbeitung in `State.fs`, die Ansicht
// in `View.fs` (Panel am PC, Sheet am Handy).

open System
open Shared.Domain
open Types
open Client.DesignSystem

/// Welche Auswahl aus dem Formular heraus offen ist.
type CapturePicker =
    | CaptureAccountPicker
    | CaptureTargetPicker

/// Die Eingaben des Formulars. Der Betrag bleibt Text, bis "Buchung anlegen" ihn liest.
type CaptureForm = {
    IsOutflow: bool
    AmountText: string
    AccountId: Guid option
    Target: LedgerBookingTarget option
    /// Das Ziel hat Roman selbst gewählt (Auswahl oder Zuletzt-Chip): die Kategorie zum Payee
    /// überschreibt es dann nicht mehr.
    TargetChosen: bool
    Payee: string
    /// Die Eingabe im Datumsfeld, auch leer oder ungültig (ledger-h5d5q): „Buchung anlegen“ geht nur mit einem Datum.
    Date: DateField.DateEntry
    Memo: string
}

/// Die Seite, auf der „Neue Buchung“ steht (ledger-p2pgd). Das Formular bleibt bei jedem Seitenwechsel im Modell.
type CapturePlace =
    /// Kassenbuch: Panel oder Sheet. Nach dem Anlegen kommt am PC die neue Buchung, nach dem Schließen das Detail der
    /// einen gewählten.
    | InLedger
    /// Übersicht: Dialog oder Sheet, man bleibt dort.
    | OnOverview
    /// Jede andere Seite (etwa das Durchgehen): das Formular ist nicht zu sehen.
    | OffPage

/// Das offene Formular samt Vorbelegung, offener Auswahl, laufendem Aufruf und Fehlern.
type CaptureState = {
    /// Die Id der Buchung (ledger-h5d5q): kommt beim Öffnen aus einem Effekt (`CaptureIdDrawn`) und bleibt bis zum Erfolg,
    /// damit ein zweites Absenden nach verlorener Antwort nicht noch einmal bucht.
    EntryId: Guid option
    Defaults: RemoteData<LedgerBookingDefaults>
    Form: CaptureForm
    Picker: CapturePicker option
    /// Läuft "Buchung anlegen"? Dann ist der Knopf gesperrt (kein Doppel-Tipp mit zwei Buchungen).
    /// Auch gesetzt, solange "Buchung anlegen" auf die Kategorie zum Payee wartet.
    Saving: bool
    /// Der Payee, zu dem die Kategorie gerade geholt wird (nach dem Verlassen des Felds).
    PayeeLookup: string option
    /// "Buchung anlegen" wurde getippt, während die Kategorie zum Payee lud: der Aufruf startet mit
    /// der Antwort, damit die vorgeschlagene Kategorie nicht fehlt.
    SubmitWhenLookedUp: bool
    /// Der Fehler am Betragsfeld aus der Prüfung im Client (leer, unlesbar oder 0); Tippen nimmt ihn zurück.
    AmountError: string option
    /// Der Fehler unter dem Feld "Konto"; die Wahl eines Kontos nimmt ihn zurück.
    AccountError: string option
    /// Der gescheiterte Aufruf über "Buchung anlegen" (`validateLedgerBooking` liefert Texte ohne Feldbezug): abgelehnt rot,
    /// abgebrochen gelb. Bleibt bis zum nächsten "Buchung anlegen" oder bis das Formular schließt (ledger-v8ejy).
    SubmitFailure: FailureLine option
    /// Wo das Formular gerade steht. Der Rahmen kennt die Seite und setzt es vor jeder Nachricht
    /// (`State.captureShownAt`), es hängt nicht an der Seite, auf der das Formular geöffnet wurde (ledger-s1weh).
    Place: CapturePlace
    /// Das Konto des Kassenbuch-Filters beim Öffnen (ledger-ea70s): auf der Übersicht und bei „Alle im Budget“ keines,
    /// dann gilt das Quick-Add-Konto.
    FilterAccount: Guid option
}

/// Der Satz zu einem Betrag, der nicht leer und nicht lesbar ist. Neue Buchung, Filter (Betrag von und bis) und die
/// Zeile im Split-Editor nennen denselben Satz.
let amountInvalidText = "Betrag nicht lesbar, etwa 12,50"
/// Das Betragsfeld ist leer (oder nur Leerzeichen).
let amountEmptyText = "Betrag fehlt"
let amountZeroText = "Der Betrag muss größer als 0 sein"
let accountMissingText = "Konto fehlt"

/// Die Id des Betragsfehlers, auf die das Betragsfeld per `aria-describedby` verweist (ledger-vf6z5).
let amountErrorId = "capture-amount-error"

/// Das Betragsfeld des Formulars, für Fokus und Meldung ins Bild.
let amountFieldSelector = "[data-testid='capture-amount'] input"

/// Die Id des Datumsfelds; sein Hinweis trägt `DateField.hintId` davon (ledger-h5d5q).
let dateFieldId = "capture-date-input"

/// Die Fehler, die der Client vor dem Aufruf kennt, je Feld.
type CaptureFieldErrors = {
    AmountMessage: string option
    AccountMessage: string option
    /// Kein Datum im Feld. Hinweis und roten Rand zeigt das Feld selbst (`dateInvalid`).
    DateInvalid: bool
}

/// Was die Konto-Auswahl zeigt (ledger-vf6z5): lädt, Ladefehler, kein wählbares Konto oder die Konten.
type CaptureAccountList =
    | CaptureAccountsLoading
    | CaptureAccountsFailed
    | NoBookableAccount
    | BookableAccounts of LedgerAccountView list

let accountsLoadingText = "Konten werden geladen"
let accountsFailedText = "Konten konnten nicht geladen werden"
let noBookableAccountText = "Kein Konto zum Buchen"

/// Ein leeres Formular für einen Tag (vor der Vorbelegung: Ausgabe, ohne Konto).
let emptyForm (today: DateTime) : CaptureForm = {
    IsOutflow = true
    AmountText = ""
    AccountId = None
    Target = None
    TargetChosen = false
    Payee = ""
    Date = DateField.ValidDate today.Date
    Memo = ""
}

/// Das gerade geöffnete Formular: die Vorbelegung lädt noch.
let opening : CaptureState = {
    EntryId = None
    Defaults = Loading
    Form = emptyForm DateTime.MinValue
    Picker = None
    Saving = false
    PayeeLookup = None
    SubmitWhenLookedUp = false
    AmountError = None
    AccountError = None
    SubmitFailure = None
    Place = InLedger
    FilterAccount = None
}

/// Wählt das Konto des Formulars. Jeder Kontowechsel läuft hier durch, von Hand (`ChooseCaptureAccount`) wie
/// vorbelegt (`withDefaultAccount`). Steht das Konto außerhalb des Budgets (`isOnBudget` sagt `false`), fällt das Ziel
/// weg, eine Kategorie (ledger-hhgab) wie ein Übertrag (ledger-zhcmq): der Server lehnt dort beides ab. Mit dem Ziel
/// verfällt auch die Wahl (`TargetChosen`), damit die Kategorie zum Payee zurück im Budget wieder kommt. Ein selbst
/// gewähltes „ohne Kategorie“ bleibt eine Wahl. Rein.
let withAccount (isOnBudget: Guid -> bool) (accountId: Guid) (form: CaptureForm) : CaptureForm =
    if isOnBudget accountId then
        { form with AccountId = Some accountId }
    else
        { form with
            AccountId = Some accountId
            Target = None
            TargetChosen = form.TargetChosen && form.Target.IsNone }

/// Steht das gewählte Konto außerhalb des Budgets? Dann zeigt das Feld „Kategorie“ den Text statt des Pickers
/// (ledger-hhgab). Ohne Konto nein. Rein.
let accountOutsideBudget (isOnBudget: Guid -> bool) (form: CaptureForm) : bool =
    form.AccountId |> Option.exists (isOnBudget >> not)

/// Setzt das Konto nach, wenn noch keines gewählt ist (die wählbaren Konten kommen nach der
/// Vorbelegung an). Ein gewähltes Konto bleibt. Das vorbelegte Konto geht durch `withAccount`. Rein.
let withDefaultAccount
    (isOnBudget: Guid -> bool)
    (defaults: LedgerBookingDefaults)
    (filterAccount: Guid option)
    (selectable: Guid list)
    (form: CaptureForm)
    : CaptureForm =
    match form.AccountId with
    | Some _ -> form
    | None ->
        match defaultBookingAccount filterAccount defaults.QuickAddAccountId defaults.LastUsedAccountId selectable with
        | Some account -> withAccount isOnBudget account form
        | None -> form

/// Das Formular nach dem Laden der Vorbelegung: heute (Berliner Kalender) und das vorbelegte
/// Konto (Filter, sonst Quick-Add-Konto, sonst zuletzt genutzt, nie das Import-Konto). Rein.
let formFromDefaults
    (isOnBudget: Guid -> bool)
    (defaults: LedgerBookingDefaults)
    (filterAccount: Guid option)
    (selectable: Guid list)
    : CaptureForm =
    withDefaultAccount isOnBudget defaults filterAccount selectable (emptyForm defaults.Today)

/// Der Betrag eines Chips im Eingabeformat ("8,60"). Rein.
let amountText (amount: decimal) : string =
    let cents = int64 (roundHalfUp (amount * 100m))
    let whole = cents / 100L
    let rest = cents % 100L
    // Ohne Format-Angabe `D2`: Fable übersetzt sie nicht wie .NET.
    string whole + "," + (string rest).PadLeft(2, '0')

/// Ein Zuletzt-Chip füllt Richtung, Betrag, Konto, Ziel, Payee und Memo; das Memo wird genau das der
/// Vorlage, ohne Memo leer (ledger-sre0f, kein altes Memo bleibt stehen). Das Datum bleibt. Auf einem Konto außerhalb
/// des Budgets fällt das Ziel der Vorlage weg (`withAccount`), und der Chip gilt nicht als Wahl eines Ziels. Rein.
let applyTemplate (isOnBudget: Guid -> bool) (template: LedgerBookingTemplate) (form: CaptureForm) : CaptureForm =
    { form with
        IsOutflow = template.IsOutflow
        AmountText = amountText template.Amount
        Target = template.Target
        TargetChosen = isOnBudget template.AccountId
        Payee = template.Payee
        Memo = template.Memo |> Option.defaultValue "" }
    |> withAccount isOnBudget template.AccountId

/// Die Zuletzt-Chips des gewählten Kontos in der Reihenfolge vom Server, höchstens fünf; ohne Konto
/// keine (ledger-sre0f). Wechselt das Konto, wechseln die Chips ohne neue Anfrage. Rein.
let templatesFor (accountId: Guid option) (defaults: LedgerBookingDefaults) : LedgerBookingTemplate list =
    match accountId with
    | Some id ->
        defaults.Recent
        |> List.filter (fun t -> t.AccountId = id)
        |> List.truncate LedgerBookingRecentCount
    | None -> []

/// Die Kategorie zum Payee übernehmen, solange Roman kein Ziel gewählt hat und der Payee noch
/// derselbe ist. Ohne Vorschlag bleibt das Ziel, auf einem Konto außerhalb des Budgets auch (ledger-hhgab). Rein.
let applyPayeeCategory (isOnBudget: Guid -> bool) (payee: string) (category: YnabCategoryId option) (form: CaptureForm) : CaptureForm =
    match category with
    | Some id when
        not form.TargetChosen && form.Payee.Trim() = payee.Trim() && not (accountOutsideBudget isOnBudget form) ->
        { form with Target = Some (BookOnCategory id) }
    | _ -> form

/// Steht im Datumsfeld kein Datum? Dann ist es rot mit Hinweis, leer wie unlesbar: ohne Datum gibt es keine Buchung
/// (ledger-h5d5q). Rein.
let dateInvalid (form: CaptureForm) : bool =
    match form.Date with
    | DateField.ValidDate _ -> false
    | DateField.EmptyDate
    | DateField.InvalidDate _ -> true

/// Der Betrag des Formulars ohne Vorzeichen, oder der Satz für das Betragsfeld. Rein.
let private readAmount (form: CaptureForm) : Result<decimal, string> =
    match parseAmountInput form.AmountText with
    | None when String.IsNullOrWhiteSpace form.AmountText -> Error amountEmptyText
    | None -> Error amountInvalidText
    | Some a when a <= 0m -> Error amountZeroText
    | Some a -> Ok a

/// Der Aufruf aus dem Formular, oder die Fehler, die der Client schon kennt, je Feld (Betrag, Konto, Datum).
/// Die übrigen Regeln prüft der Server (`Validation.validateLedgerBooking`). Rein.
let captureRequest (capture: CaptureState) : Result<LedgerBookingRequest, CaptureFieldErrors> =
    let form = capture.Form
    let amount = readAmount form
    match amount, form.AccountId, form.Date with
    | Ok a, Some account, DateField.ValidDate date ->
        Ok {
            EntryId = capture.EntryId
            AccountId = account
            Amount = a
            IsOutflow = form.IsOutflow
            PayeeName = form.Payee.Trim()
            Target = form.Target
            Date = date
            Memo = if String.IsNullOrWhiteSpace form.Memo then None else Some (form.Memo.Trim())
        }
    | _ ->
        Error {
            AmountMessage = (match amount with Error e -> Some e | Ok _ -> None)
            AccountMessage = (if form.AccountId.IsNone then Some accountMissingText else None)
            DateInvalid = dateInvalid form
        }

/// Wartet "Buchung anlegen" auf die Kategorie zum Payee? Nur, wenn die Abfrage zum Payee im Feld
/// läuft; eine Abfrage zu einem alten Payee wird ohnehin verworfen. Rein.
let awaitsPayeeCategory (capture: CaptureState) : bool =
    capture.PayeeLookup |> Option.exists (fun p -> p = capture.Form.Payee.Trim())

/// Der React-Key eines Zuletzt-Chips: alles, wonach `recentBookingTemplates` Doppelte trennt (Konto, Payee,
/// Ziel, Betrag, Richtung). Zwei Vorlagen mit gleichem Text, aber anderem Ziel oder anderer Richtung bekommen
/// so verschiedene Keys; ein doppelter Key ließe React Chips vertauschen oder stehen lassen. Rein.
let templateKey (template: LedgerBookingTemplate) : string =
    let target =
        match template.Target with
        | Some (BookOnCategory (YnabCategoryId id)) -> $"k{id}"
        | Some (BookAsTransfer (LedgerAccountId id)) -> $"u{id}"
        | None -> "-"
    $"{template.AccountId}|{template.Payee.Trim().ToLowerInvariant()}|{target}|{amountText template.Amount}|{template.IsOutflow}"

/// Der Text eines Zuletzt-Chips: "Bäckerei Lange · 8,60", eine Einnahme mit Plus ("Gehalt · +2.000,00"), damit
/// Einnahme und Ausgabe mit gleichem Payee und Betrag nicht gleich aussehen (Roman, 2026-11-14). Rein.
let templateLabel (template: LedgerBookingTemplate) : string =
    let sign = if template.IsOutflow then "" else "+"
    $"{template.Payee} · {sign}{amountText template.Amount}"

/// Die zweite Zeile der Meldung „✓ Angelegt“ (ledger-gwr9j, Entscheidung Roman): „Payee · Betrag“, dahinter „· Konto“
/// nur, wenn die Buchung nicht im gezeigten Konto liegt; ohne Payee „Konto · Betrag“. Eine Ausgabe mit Minus, ohne
/// bekannten Betrag fehlt er. Rein.
let createdDetail (payee: string option) (accountName: string) (amount: decimal option) (inShownAccount: bool) : string =
    let money = amount |> Option.map (fun a -> Client.DesignSystem.Money.formatAmountText true true a "EUR")
    let parts =
        match payee |> Option.filter (fun p -> not (String.IsNullOrWhiteSpace p)) with
        | Some name -> [ Some (name.Trim()); money; (if inShownAccount then None else Some accountName) ]
        | None -> [ Some accountName; money ]
    parts |> List.choose id |> String.concat " · "

/// Der Betrag des gerade angelegten Formulars mit Vorzeichen: eine Ausgabe negativ. `None`, wenn er nicht lesbar
/// ist. Rein.
let signedAmount (form: CaptureForm) : decimal option =
    match readAmount form with
    | Ok amount -> Some (if form.IsOutflow then -amount else amount)
    | Error _ -> None

/// Hat Roman im Formular etwas angefangen, das ein Neuladen verlöre (ledger-ea70s, vorher der Schutz von Quick Add)?
/// Betrag, Payee, Memo, ein selbst gewähltes Ziel oder ein ungültig getipptes Datum (ledger-h5d5q), oder "Buchung
/// anlegen" läuft. Die Vorbelegung allein zählt nicht. Rein.
let inputStarted (capture: CaptureState) : bool =
    let filled (text: string) = not (String.IsNullOrWhiteSpace text)
    capture.Saving
    || filled capture.Form.AmountText
    || filled capture.Form.Payee
    || filled capture.Form.Memo
    || capture.Form.TargetChosen
    || (match capture.Form.Date with DateField.InvalidDate _ -> true | _ -> false)
