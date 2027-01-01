/// Erwartete Einnahmen im Client (Context `budgeting`, ADR 0127, budgeting-sctz7, Skizze `budgeting-wht0m`): die Karte in den
/// Einstellungen und das Formular „Jeden Monat erwarten“, das auch im Kassenbuch an der Buchung steht. Es gibt genau ein
/// offenes Formular; `FormPlace` sagt, wer es zeigt.
module Components.Settings.ExpectedIncomes

open System
open Elmish
open Shared.Domain
open Shared.Budgeting
open Types

// ============================================
// Modell
// ============================================

/// Wer das Formular zeigt.
type FormPlace =
    | InCard
    /// An dieser Buchung im Kassenbuch, mit der Unterzeile „<Payee>, <Tag. Monat>“.
    | AtEntry of entryId: Guid * subtitle: string

type FormField =
    | NameField
    | AmountField
    | DayField
    | PayeeField

/// Wo ein Fehler steht: an seinem Feld, sonst über den Knöpfen.
type ErrorPlace =
    | AtField of FormField
    | AboveButtons

type FormSave =
    | NotSaving
    /// Dieser Auftrag läuft. An ihm erkennt das Formular seine Antwort.
    | Saving of ExpectedIncomeSave
    /// Die Antwort fehlt, mit Grund. Es kann gespeichert sein; das bleibt bis zum nächsten Speichern oder Abbrechen stehen.
    | SaveUnclear of string

/// Der Entwurf. Während des Speicherns nimmt er keine Eingabe an, damit die Antwort zum gezeigten Stand passt.
type Form = {
    Place: FormPlace
    Target: ExpectedIncomeTarget
    Payee: string
    Name: string
    AmountText: string
    LatestDay: int
    /// Der Tag des letzten Eingangs, für „Zuletzt am 12.“.
    LastArrival: DateTime option
    Errors: (ErrorPlace * string) list
    Save: FormSave
}

type Model = {
    Incomes: RemoteData<ExpectedIncomeView list>
    /// Das letzte Neulesen scheiterte, die Liste davor steht noch da: der Grund.
    StaleRead: string option
    /// Zählt die Lesevorgänge. Eine Antwort mit älterer Nummer wird verworfen.
    ReadVersion: int
    /// „Einnahme hinzufügen“ ist offen: die Eingänge zur Auswahl.
    Choice: RemoteData<IncomeCandidate list> option
    Form: Form option
    /// Die Einnahme, deren Entfernen läuft.
    Removing: Guid option
    /// Das letzte Entfernen gelang nicht oder ist unklar, bis zur nächsten Aktion.
    RemoveFailure: Client.CallFailure option
    /// Die gerade gespeicherte Einnahme, ihre Zeile leuchtet kurz.
    Flash: Guid option
}

/// Die gespeicherte Liste: das Speichern liest sie gleich neu. `Error`: gespeichert, aber nicht neu gelesen.
type Reread = Result<ExpectedIncomeView list, string>

type Msg =
    | Load
    | Loaded of version: int * Reread
    | AddRequested
    | CandidatesLoaded of Result<IncomeCandidate list, string>
    | CandidateChosen of IncomeCandidate
    | ChoiceCancelled
    | EditRequested of Guid
    /// „Jeden Monat erwarten“ an einer Buchung: anlegen, oder bearbeiten, wenn ihr Payee schon hinterlegt ist.
    | EntryRequested of LedgerEntryView
    | NameTyped of string
    | AmountTyped of string
    | DayChosen of int
    | SaveRequested
    | Saved of ExpectedIncomeSave * Result<Reread, string list>
    | SaveAnswerLost of ExpectedIncomeSave * reason: string
    | FormClosed
    | Remove of Guid
    | Removed of Guid * Result<unit, Client.CallFailure>
    | FlashEnded of Guid

/// Was der Nutzer tut. Die Einstellungen nehmen dabei ihre eigene Rückmeldung weg (Regel R3).
let isUserAction (msg: Msg) : bool =
    match msg with
    | AddRequested
    | CandidateChosen _
    | ChoiceCancelled
    | EditRequested _
    | EntryRequested _
    | NameTyped _
    | AmountTyped _
    | DayChosen _
    | SaveRequested
    | FormClosed
    | Remove _ -> true
    | Load
    | Loaded _
    | CandidatesLoaded _
    | Saved _
    | SaveAnswerLost _
    | Removed _
    | FlashEnded _ -> false

let init: Model = {
    Incomes = NotAsked
    StaleRead = None
    ReadVersion = 0
    Choice = None
    Form = None
    Removing = None
    RemoveFailure = None
    Flash = None
}

// ============================================
// Reine Logik
// ============================================

/// Der vorbelegte späteste Tag: fünf Tage nach der Buchung, höchstens der 31.
let suggestedDay (date: DateTime) : int = min 31 (date.Day + 5)

let private newForm (place: FormPlace) (id: Guid) (payee: string) (amount: Money) (date: DateTime) : Form =
    let payee = payee.Trim()
    { Place = place
      Target = NewExpectedIncome (id, payee)
      Payee = payee
      Name = payee
      AmountText = formatAmountForInput amount.Amount
      LatestDay = suggestedDay date
      LastArrival = Some date
      Errors = []
      Save = NotSaving }

let private storedForm (place: FormPlace) (view: ExpectedIncomeView) : Form =
    { Place = place
      Target = StoredExpectedIncome view.Income.Id
      Payee = view.Income.Payee
      Name = view.Income.Name
      AmountText = formatAmountForInput view.Income.Amount.Amount
      LatestDay = view.Income.LatestDay
      LastArrival = view.LastArrival
      Errors = []
      Save = NotSaving }

let isSaving (form: Form) : bool =
    match form.Save with
    | Saving _ -> true
    | NotSaving
    | SaveUnclear _ -> false

let private incomesOf (model: Model) : ExpectedIncomeView list =
    match model.Incomes with
    | Success views -> views
    | _ -> []

/// Das Formular an einer Buchung: bearbeiten, wenn ihr Payee schon hinterlegt ist, sonst vorbelegt aus ihr.
let private formForEntry (model: Model) (newId: unit -> Guid) (entry: LedgerEntryView) : Form =
    let payee = entry.Payee |> Option.defaultValue ""
    let place = AtEntry (entry.Id, $"{payee.Trim()}, {dayMonthLabel entry.Date}")
    match incomesOf model |> List.tryFind (fun view -> payeeKey (Some view.Income.Payee) = payeeKey (Some payee)) with
    | Some view -> storedForm place view
    | None -> newForm place (newId ()) payee entry.Amount entry.Date

/// An welches Feld ein Satz der Ablehnung gehört.
let errorPlace (text: string) : ErrorPlace =
    match text with
    | ExpectedIncomeNameMissingText -> AtField NameField
    | ExpectedIncomeAmountText
    | ExpectedIncomeAmountTooLargeText
    | ExpectedIncomeAmountCentText -> AtField AmountField
    | ExpectedIncomeDayText -> AtField DayField
    | ExpectedIncomePayeeMissingText
    | ExpectedIncomePayeeTakenText -> AtField PayeeField
    | _ -> AboveButtons

/// Die Fehler an einem Platz als ein Satz.
let errorAt (place: ErrorPlace) (form: Form) : string option =
    match form.Errors |> List.filter (fun (at, _) -> at = place) |> List.map snd with
    | [] -> None
    | texts -> Some (String.concat " " texts)

let amountMissingText = "Der Betrag fehlt."

/// Der Auftrag aus dem Entwurf, oder alle Fehler, die schon der Client kennt. Die übrigen Regeln prüft der Server.
let saveRequest (form: Form) : Result<ExpectedIncomeSave, (ErrorPlace * string) list> =
    let nameErrors = if String.IsNullOrWhiteSpace form.Name then [ AtField NameField, ExpectedIncomeNameMissingText ] else []
    let amount =
        match parseAmountInput form.AmountText with
        | Some amount when amount > 0m -> Ok amount
        | None when String.IsNullOrWhiteSpace form.AmountText -> Error amountMissingText
        | None -> Error amountUnreadableText
        | _ -> Error ExpectedIncomeAmountText
    match nameErrors, amount with
    | [], Ok amount ->
        Ok { Target = form.Target; Name = form.Name; Amount = { Amount = amount; Currency = "EUR" }; LatestDay = form.LatestDay }
    | errors, Ok _ -> Error errors
    | errors, Error text -> Error (errors @ [ AtField AmountField, text ])

/// Ein Grund am Satzende, mit genau einem Punkt.
let private sentenceEnd (reason: string) : string = reason.TrimEnd '.' + "."

/// Die Liste mit der gespeicherten Einnahme, wenn BB sie nach dem Speichern nicht neu lesen konnte: sonst sähe sie aus wie
/// nicht gespeichert, und „Jeden Monat erwarten“ legte sie noch einmal an. Den Stand einer neuen kennt erst das nächste Lesen.
let private withSaved (save: ExpectedIncomeSave) (views: ExpectedIncomeView list) : ExpectedIncomeView list =
    let apply (income: ExpectedIncome) = { income with Name = save.Name.Trim(); Amount = save.Amount; LatestDay = save.LatestDay }
    let id = expectedIncomeIdOf save.Target
    match save.Target with
    | NewExpectedIncome (_, payee) when views |> List.forall (fun view -> view.Income.Id <> id) ->
        let income = apply { Id = id; Name = ""; Amount = save.Amount; LatestDay = save.LatestDay; Payee = payee.Trim() }
        views @ [ { Income = income; State = IncomeOpen; LastArrival = None } ]
    | _ -> views |> List.map (fun view -> if view.Income.Id = id then { view with Income = apply view.Income } else view)

let saveUnclearText (reason: string) : string = $"Ob die Einnahme gespeichert ist, ist unklar: {sentenceEnd reason}"
let staleReadText (reason: string) : string = $"Die Liste ist vielleicht nicht aktuell, das Neuladen ist gescheitert: {sentenceEnd reason}"
let removeUnclearText (reason: string) : string = $"Ob die Einnahme entfernt ist, ist unklar: {sentenceEnd reason}"

/// Was die Karte unter ihrer Einleitung zeigt.
type CardContent =
    | IncomeList
    | CandidateChoice of RemoteData<IncomeCandidate list>
    | IncomeForm of Form

let cardContent (model: Model) : CardContent =
    match model.Form, model.Choice with
    | Some ({ Place = InCard } as form), _ -> IncomeForm form
    | _, Some candidates -> CandidateChoice candidates
    | _ -> IncomeList

/// Das Formular gehört zu seiner Buchung: zeigt das Kassenbuch eine andere oder keine mehr, schließt es. `shown` ist die
/// Buchung, die es gerade zeigt (wie `Components.Rules.State.followEntry`).
let followEntry (shown: Guid option) (model: Model) : Model =
    match model.Form with
    | Some { Place = AtEntry (entryId, _) } when shown <> Some entryId -> { model with Form = None }
    | _ -> model

/// Was das Kassenbuch für die Zeile „Jeden Monat erwarten“ braucht. `None`, solange die Liste nicht gelesen ist.
let expectedPayees (model: Model) : ExpectedPayees option =
    let keyOf (view: ExpectedIncomeView) = payeeKey (Some view.Income.Payee)
    match model.Incomes with
    | Success views ->
        Some
            { Keys = views |> List.choose keyOf |> Set.ofList
              Flashing = views |> List.tryFind (fun view -> model.Flash = Some view.Income.Id) |> Option.bind keyOf }
    | NotAsked
    | Loading
    | Failure _ -> None

// ============================================
// Fokus (Styleguide §7.8 Punkt 6)
// ============================================

/// Wohin der Fokus geht, wenn sein Element verschwindet.
type Focus =
    | FocusAdd
    /// Der erste Knopf der Auswahl: der erste Eingang, ohne Eingänge „Abbrechen“, nach einem Ladefehler „Erneut versuchen“.
    | FocusChoice
    /// Die Überschrift des Formulars in der Karte: sie rollt ins Bild, ohne am Handy die Tastatur zu öffnen.
    | FocusForm
    | FocusEdit of Guid
    | FocusRemove of Guid
    /// Der Pfeil der Zeile im Detail der Buchung.
    | FocusEntryRow

/// Die Id um „Einnahme hinzufügen“.
let addButtonSlotId = "erwartet-hinzufuegen"

let formTitleId = "erwartet-formular"

let focusSelector (focus: Focus) : string =
    match focus with
    | FocusAdd -> $"#{addButtonSlotId} button"
    // Beim Laden steht dort nur „Abbrechen“.
    | FocusChoice -> "[data-testid='settings-expected-choose'][aria-busy='false'] button"
    | FocusForm -> $"#{formTitleId}"
    | FocusEdit id -> $"[data-income='{id}'] [data-testid='settings-expected-edit']"
    | FocusRemove id -> $"[data-income='{id}'] [data-testid='settings-expected-remove']"
    | FocusEntryRow -> "[data-testid='detail-expected-arrow']"

/// Nach dem Schließen des Formulars: zurück zu dem, was es geöffnet hat.
let private focusAfterForm (form: Form) : Focus =
    match form.Place, form.Target with
    | AtEntry _, _ -> FocusEntryRow
    | InCard, StoredExpectedIncome id -> FocusEdit id
    | InCard, NewExpectedIncome _ -> FocusAdd

/// Nach dem Entfernen: das Entfernen der nächsten Zeile, sonst der vorigen, ohne Zeilen „Einnahme hinzufügen“.
let focusAfterRemove (views: ExpectedIncomeView list) (removed: Guid) : Focus =
    let others = views |> List.filter (fun view -> view.Income.Id <> removed)
    let index = views |> List.tryFindIndex (fun view -> view.Income.Id = removed) |> Option.defaultValue 0
    match List.tryItem index others |> Option.orElse (List.tryLast others) with
    | Some view -> FocusRemove view.Income.Id
    | None -> FocusAdd

let nameFieldId = "erwartet-name"
let amountFieldId = "erwartet-betrag"
let dayFieldId = "erwartet-tag"

/// Das Feld zum ersten Fehler mit eigenem Feld. Der Payee ist keines, sein Satz steht ohne Fokus da.
let private firstFieldWithError (errors: (ErrorPlace * string) list) : string option =
    errors
    |> List.tryPick (fun (place, _) ->
        match place with
        | AtField NameField -> Some nameFieldId
        | AtField AmountField -> Some amountFieldId
        | AtField DayField -> Some dayFieldId
        | AtField PayeeField
        | AboveButtons -> None)

// ============================================
// Update
// ============================================

/// Die Aufrufe als Funktionswerte (Doktrin Punkt 1): `Components.Settings.State.livePorts` schließt `livePorts` an.
type ExpectedIncomesPorts = {
    LoadIncomes: unit -> Async<Result<ExpectedIncomeView list, string>>
    LoadCandidates: unit -> Async<Result<IncomeCandidate list, string>>
    SaveIncome: ExpectedIncomeSave -> Async<Result<unit, string list>>
    RemoveIncome: Guid -> Async<Result<unit, string>>
    NewId: unit -> Guid
    /// Setzt den Fokus nach dem nächsten Rendern, wenn er verloren ist oder noch auf `from` steht.
    MoveFocus: Focus -> Focus option -> unit
    /// Fokus in das Feld mit dieser Id, sein Fehler rollt ins Bild.
    RevealField: string -> unit
}

let livePorts: ExpectedIncomesPorts = {
    LoadIncomes = fun () -> Client.Retry.reading (fun () -> Api.budget.getExpectedIncomes ()) ()
    LoadCandidates = fun () -> Client.Retry.reading (fun () -> Api.budget.getIncomeCandidates ()) ()
    SaveIncome = fun save -> async { return! Api.budget.saveExpectedIncome save }
    RemoveIncome = fun id -> async { return! Api.budget.removeExpectedIncome id }
    NewId = Guid.NewGuid
    MoveFocus = fun target from -> Persons.focusWhenLost (focusSelector target) (from |> Option.map focusSelector)
    RevealField =
        fun fieldId -> Client.DesignSystem.Viewport.focusAndReveal $"#{fieldId}" (Client.DesignSystem.Input.fieldErrorId fieldId)
}

/// So lange leuchtet eine Zeile (`.feedback-flash` in styles.css).
let flashDurationMs = 700

let private readFailed (ex: exn) : Reread = Error (Client.Retry.failureText ex)

/// Neu lesen mit der nächsten Nummer. Ältere Antworten gelten danach nicht mehr.
let private reload (ports: ExpectedIncomesPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.ReadVersion + 1
    // Ein Port wird schon beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd (wie `PersonsPorts`).
    let pending = ports.LoadIncomes ()
    { model with ReadVersion = version },
    Cmd.OfAsync.either (fun () -> pending) () (fun result -> Loaded (version, result)) (fun ex -> Loaded (version, readFailed ex))

/// Speichern und danach die Liste lesen: das Formular schließt erst, wenn die neue Liste da ist. Ein gescheitertes Lesen
/// ist kein gescheitertes Speichern.
let private saveCmd (ports: ExpectedIncomesPorts) (save: ExpectedIncomeSave) : Cmd<Msg> =
    let pending = ports.SaveIncome save
    let saveAndRead () =
        async {
            match! pending with
            | Error errors -> return Error errors
            | Ok () ->
                let! read = ports.LoadIncomes () |> Async.Catch
                match read with
                | Choice1Of2 result -> return Ok result
                | Choice2Of2 ex -> return Ok (readFailed ex)
        }
    Cmd.OfAsync.either saveAndRead () (fun result -> Saved (save, result)) (fun ex -> SaveAnswerLost (save, Client.Retry.failureText ex))

let private loadCandidates (ports: ExpectedIncomesPorts) (model: Model) : Model * Cmd<Msg> =
    let pending = ports.LoadCandidates ()
    { model with Choice = Some Loading },
    Cmd.OfAsync.either (fun () -> pending) () CandidatesLoaded (fun ex -> CandidatesLoaded (Error (Client.Retry.failureText ex)))

let private focusCmd (ports: ExpectedIncomesPorts) (target: Focus) (from: Focus option) : Cmd<Msg> =
    Cmd.ofEffect (fun _ -> ports.MoveFocus target from)

/// Ändert den Entwurf und nimmt den Fehler am Feld weg. Während des Speicherns wirkt es nicht.
let private edit (field: FormField) (change: Form -> Form) (model: Model) : Model =
    match model.Form with
    | Some form when not (isSaving form) ->
        { model with Form = Some { change form with Errors = form.Errors |> List.filter (fun (place, _) -> place <> AtField field) } }
    | _ -> model

/// Das Formular, dessen Speichern diese Antwort meint. Ist es zu oder ein anderes, gilt die Antwort nur der Liste, und ein
/// Misserfolg steht im Meldungsplatz (`failedElsewhere`).
let private savingForm (save: ExpectedIncomeSave) (model: Model) : Form option =
    model.Form |> Option.filter (fun form -> form.Save = Saving save)

/// Die Meldung zu einem Speichern, das abgelehnt oder unklar ist, wenn sein Formular nicht mehr offen ist (die nächste Karte
/// im Durchgehen, eine andere Buchung, eine andere Seite). `model` ist der Stand vor der Nachricht.
let failedElsewhere (msg: Msg) (model: Model) : FailureLine option =
    let line (save: ExpectedIncomeSave) (failure: Client.CallFailure) =
        if (savingForm save model).IsSome then None
        else
            let name = save.Name.Trim()
            Some (FailureLine.ofFailure $"„{name}“ nicht gespeichert" $"„{name}“ gespeichert ist" failure)
    match msg with
    | Saved (save, Error texts) -> line save (Client.CallRefused (String.concat " " texts))
    | SaveAnswerLost (save, reason) -> line save (Client.CallBroken reason)
    | _ -> None

/// Kann die Nachricht die offene Summe und damit Buddy, Übersicht und Budget geändert haben (budgeting-wht0m)? Nicht nach
/// einer Ablehnung, ein Abbruch zählt wie ein Erfolg (wie `Components.Budget.State.changesBudget`).
let changesBudgetStand (msg: Msg) : bool =
    match msg with
    | Saved (_, Ok _)
    | SaveAnswerLost _
    | Removed (_, Ok ())
    | Removed (_, Error (Client.CallBroken _)) -> true
    | _ -> false

/// Zeigt die Fehler am Entwurf und steuert das erste betroffene Feld an.
let private refuse (ports: ExpectedIncomesPorts) (form: Form) (errors: (ErrorPlace * string) list) (model: Model) : Model * Cmd<Msg> =
    { model with Form = Some { form with Save = NotSaving; Errors = errors } },
    (match firstFieldWithError errors with
     | Some fieldId -> Cmd.ofEffect (fun _ -> ports.RevealField fieldId)
     | None -> Cmd.none)

let updateWith (ports: ExpectedIncomesPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    let model = if isUserAction msg then { model with RemoveFailure = None } else model
    match msg with
    | Load ->
        // Neu lesen lässt die Liste stehen, nur das erste Lesen zeigt „wird geladen“.
        let incomes =
            match model.Incomes with
            | Success _ -> model.Incomes
            | _ -> Loading
        reload ports { model with Incomes = incomes }

    | Loaded (version, _) when version <> model.ReadVersion -> model, Cmd.none
    | Loaded (_, Ok views) -> { model with Incomes = Success views; StaleRead = None }, Cmd.none
    | Loaded (_, Error reason) ->
        { model with
            Incomes = RemoteData.lateFailure reason model.Incomes
            StaleRead = (if RemoteData.isSuccess model.Incomes then Some reason else None) },
        Cmd.none

    | AddRequested -> loadCandidates ports model

    | CandidatesLoaded _ when model.Choice.IsNone -> model, Cmd.none
    | CandidatesLoaded result ->
        let choice =
            match result with
            | Ok candidates -> Success candidates
            | Error reason -> Failure reason
        { model with Choice = Some choice }, focusCmd ports FocusChoice None

    | CandidateChosen candidate ->
        { model with Choice = None; Form = Some (newForm InCard (ports.NewId ()) candidate.Payee candidate.Amount candidate.Date) },
        focusCmd ports FocusForm None

    | ChoiceCancelled -> { model with Choice = None }, focusCmd ports FocusAdd None

    | EditRequested id ->
        match incomesOf model |> List.tryFind (fun view -> view.Income.Id = id) with
        | Some view -> { model with Choice = None; Form = Some (storedForm InCard view) }, focusCmd ports FocusForm None
        | None -> model, Cmd.none

    | EntryRequested entry -> { model with Form = Some (formForEntry model ports.NewId entry) }, Cmd.none

    | NameTyped name -> edit NameField (fun form -> { form with Name = name }) model, Cmd.none
    | AmountTyped text -> edit AmountField (fun form -> { form with AmountText = text }) model, Cmd.none
    | DayChosen day -> edit DayField (fun form -> { form with LatestDay = day }) model, Cmd.none

    | SaveRequested ->
        match model.Form with
        | Some form when not (isSaving form) ->
            match saveRequest form with
            | Ok save -> { model with Form = Some { form with Save = Saving save; Errors = [] } }, saveCmd ports save
            | Error errors -> refuse ports form errors model
        | _ -> model, Cmd.none

    | Saved (save, Ok reread) ->
        let id = expectedIncomeIdOf save.Target
        let incomes, staleRead =
            match reread, model.Incomes with
            | Ok views, _ -> Success views, None
            | Error reason, Success views -> Success (withSaved save views), Some reason
            | Error reason, _ -> Failure reason, None
        // Die Liste ist neuer als jede noch laufende Antwort auf ein Lesen.
        let listed = { model with Incomes = incomes; StaleRead = staleRead; ReadVersion = model.ReadVersion + 1; Flash = Some id }
        let flash = Client.Debounce.delayed flashDurationMs (FlashEnded id)
        match savingForm save model with
        | Some form -> { listed with Form = None }, Cmd.batch [ focusCmd ports (focusAfterForm form) None; flash ]
        | None -> listed, flash

    // Der Server kennt mehr als die gezeigte Liste (ein anderes Gerät hat den Payee hinterlegt oder die Einnahme
    // entfernt): neu lesen.
    | Saved (save, Error texts) ->
        let reloaded, reloadCmd = reload ports model
        match savingForm save model with
        | Some form ->
            let refused, reveal = refuse ports form (texts |> List.map (fun text -> errorPlace text, text)) reloaded
            refused, Cmd.batch [ reloadCmd; reveal ]
        | None -> reloaded, reloadCmd

    | SaveAnswerLost (save, reason) ->
        let form =
            match savingForm save model with
            | Some form -> Some { form with Save = SaveUnclear reason }
            | None -> model.Form
        reload ports { model with Form = form }

    | FormClosed ->
        match model.Form with
        | Some form when not (isSaving form) -> { model with Form = None }, focusCmd ports (focusAfterForm form) None
        | _ -> model, Cmd.none

    | Remove _ when model.Removing.IsSome -> model, Cmd.none
    | Remove id ->
        let pending = ports.RemoveIncome id
        { model with Removing = Some id },
        Client.Retry.sending (fun () -> pending) () (fun result -> Removed (id, result))

    | Removed (id, Ok ()) ->
        let views = incomesOf model
        let incomes =
            match model.Incomes with
            | Success _ -> Success (views |> List.filter (fun view -> view.Income.Id <> id))
            | other -> other
        // Zu einer entfernten gibt es nichts mehr zu bearbeiten (wie bei „Personen“).
        let form = model.Form |> Option.filter (fun form -> expectedIncomeIdOf form.Target <> id || isSaving form)
        // Auch ein laufendes Lesen kann den Stand von davor bringen.
        { model with Removing = None; Incomes = incomes; Form = form; ReadVersion = model.ReadVersion + 1 },
        focusCmd ports (focusAfterRemove views id) (Some (FocusRemove id))
    | Removed (_, Error failure) ->
        let failed = { model with Removing = None; RemoveFailure = Some failure }
        match failure with
        | Client.CallRefused _ -> failed, Cmd.none
        | Client.CallBroken _ -> reload ports failed

    | FlashEnded id -> (if model.Flash = Some id then { model with Flash = None } else model), Cmd.none
