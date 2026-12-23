/// Die Seite Targets prüfen `#/budget/target-check` (budgeting-q4v8n, ADR 0082): reine Übergänge. Die Regel
/// rechnet `targetCheckGroups` in `Shared.Budgeting`, hier liegen Laden, Aufklappen, Rückkehr, "übernehmen"
/// und das Panel "Anpassen …". Geschrieben wird über denselben Aufruf wie im Tab Target (`TargetCall`), mit
/// der Herkunft der Zeile oder des Panels. Alles rein, die View ruft es nur auf.
module Components.Budget.TargetCheck

open Shared.Domain
open Shared.Budgeting
open Types
open Client.DesignSystem
open Components.Budget.TargetFormCore
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.TargetEdit

let private withCheck (model: Model) (change: TargetCheckPage -> TargetCheckPage) : Model =
    { model with TargetCheck = change model.TargetCheck }

// ============================================
// Laden, Aufklappen, Rückkehr
// ============================================

/// Der Knopf "Targets prüfen": die Budget-Seite merkt sich die Rückkehr.
let openTargetCheck (model: Model) : Model =
    withCheck model (fun c -> { c with ReturnPending = true })

/// Beim Betreten offen: alle Gruppen außer "Passt" (budgeting-c4ve4).
let openOnEntry : Set<CheckGroup> = Set.ofList [ SpendsMore; SpendsLess; NeverSpends; WithoutTarget ]

/// Die Seite wird betreten: die Rohdaten kommen neu, die Gruppen offen außer "Passt", das Panel zu.
let enterTargetCheck (model: Model) : Model =
    withCheck { model with OnPage = TargetCheckShown } (fun c ->
        { c with Data = Loading; OpenGroups = openOnEntry; Panel = None; Generation = c.Generation + 1; LoadPending = true })

/// "Wiederholen": nur neu laden, das Aufklappen bleibt.
let retryTargetCheck (model: Model) : Model =
    withCheck model (fun c -> { c with Data = Loading; Generation = c.Generation + 1; LoadPending = true })

/// Das stille Neuladen nach einem abgebrochenen Aufruf: die Liste bleibt stehen, kein `Loading`.
let reloadTargetCheck (model: Model) : Model =
    withCheck model (fun c -> { c with Generation = c.Generation + 1; LoadPending = true })

/// Wie die Prüfung neu liest: mit `Loading`, solange die Seite noch lädt (Antwort `TargetCheckLoaded`), sonst
/// still (Antwort `TargetCheckReloaded`).
type CheckRead =
    | CheckLoad
    | CheckQuietReload

/// Liest die Prüfung neu, passend zu ihrem Stand: lädt sie noch, bleibt `Loading` und die Antwort ist eine
/// Lade-Antwort, sonst still. Die neue Generation verwirft die Antwort, die noch unterwegs ist.
let private readCheckAgain (model: Model) : Model * CheckRead =
    match model.TargetCheck.Data with
    | NotAsked
    | Loading -> retryTargetCheck model, CheckLoad
    | _ -> reloadTargetCheck model, CheckQuietReload

/// Neue Rohdaten: ein Panel eines anderen Monats schließt, es stünde sonst unsichtbar offen (`panelRow`).
let private settleLoaded (data: TargetCheckData) (c: TargetCheckPage) : TargetCheckPage =
    { c with
        Data = Success data
        LoadPending = false
        Stale = None
        Panel = c.Panel |> Option.filter (fun form -> form.Month = data.Month) }

/// Eine Antwort mit fremder Generation ist überholt: ein späteres Betreten oder Wiederholen lädt schon.
let applyTargetCheckLoaded (generation: int) (result: Result<TargetCheckData, string>) (model: Model) : Model =
    withCheck model (fun c ->
        if generation <> c.Generation then c
        else
            match result with
            | Ok data -> settleLoaded data c
            | Error message -> { c with Data = Failure message; LoadPending = false })

/// Die Antwort des stillen Neuladens. Ein Fehler lässt die Liste stehen und setzt den Hinweis „Prüfung nicht neu
/// gelesen“ oben auf der Seite (Zustand der Seite, Regel R3, budgeting-sx9v5; wie `Month.applyReloaded`); lud die Seite
/// noch, wird er zur Fehlerkarte, sonst bliebe sie beim Skelett stehen. Ein gelesener Stand nimmt den Hinweis weg.
let applyTargetCheckReloaded (generation: int) (result: Result<TargetCheckData, string>) (model: Model) : Model =
    let c = model.TargetCheck
    if generation <> c.Generation then model
    else
        match result, c.Data with
        | Ok data, _ -> withCheck model (settleLoaded data)
        | Error message, (NotAsked | Loading) ->
            withCheck model (fun c -> { c with Data = Failure message; LoadPending = false })
        | Error message, Success _ -> withCheck model (fun c -> { c with LoadPending = false; Stale = Some (ReadFailed message) })
        | Error _, Failure _ -> withCheck model (fun c -> { c with LoadPending = false })

/// Der Satz des Hinweises, wenn das stille Neuladen scheiterte.
[<Literal>]
let CheckStaleText = "Prüfung nicht neu gelesen, sie kann veraltet sein."

/// „Neu laden“ am Hinweis: liest die Prüfung still neu (`true`: der Aufrufer sendet). Läuft es schon, geschieht nichts.
let startCheckReread (model: Model) : Model * bool =
    match model.TargetCheck.Stale with
    | Some (ReadFailed reason) ->
        let reading = reloadTargetCheck model
        withCheck reading (fun c -> { c with Stale = Some (Rereading reason) }), true
    | Some (Rereading _)
    | None -> model, false

/// Ein Tipp auf den Kopf einer Gruppe klappt sie auf, ein zweiter zu.
let toggleCheckGroup (group: CheckGroup) (model: Model) : Model =
    withCheck model (fun c ->
        let groups = if c.OpenGroups.Contains group then c.OpenGroups.Remove group else c.OpenGroups.Add group
        { c with OpenGroups = groups })

/// Der Knopf Zurück: über den Knopf "Targets prüfen" geöffnet, liegt die Budget-Seite im Browser-Verlauf direkt
/// davor und Zurück geht einen Schritt zurück. Per Link geöffnet, führt es zur Budget-Seite (wie
/// `leaveGeneralHistory`).
let leaveTargetCheck (model: Model) : ExternalMsg =
    if model.TargetCheck.ReturnPending then StepBackToBudgetPage else ShowBudgetPage

/// Die Seite wurde woandershin verlassen: das nächste Betreten der Budget-Seite beginnt von vorn.
let abandonTargetCheck (model: Model) : Model =
    withCheck { model with OnPage = OtherPageShown } (fun c -> { c with ReturnPending = false })

// ============================================
// Gruppen und Zeilen
// ============================================

/// Die Gruppen der Seite, in der Reihenfolge aus `targetCheckGroups`.
let checkGroups (data: TargetCheckData) : (CheckGroup * TargetCheckRow list) list =
    targetCheckGroups data.Today data

/// "Nichts zu prüfen.", wenn die vier ersten Gruppen leer sind.
let nothingToCheck (groups: (CheckGroup * TargetCheckRow list) list) : bool =
    groups |> List.forall (fun (group, _) -> group = Fits)

[<Literal>]
let NothingToCheckText = "Nichts zu prüfen."

/// Die Zähler im Kopf: Zeilen außerhalb von "Passt" (Hinweise) und in "Passt".
type CheckCounts = { Hints: int; Fits: int }

let checkCounts (groups: (CheckGroup * TargetCheckRow list) list) : CheckCounts =
    let count predicate =
        groups |> List.filter (fst >> predicate) |> List.sumBy (snd >> List.length)
    { Hints = count (fun g -> g <> Fits); Fits = count (fun g -> g = Fits) }

/// Der Satz im Kopf, am Handy und am PC gleich (Prototyp `tcheck()`, budgeting-ht88a): "Vergleich mit dem Schnitt
/// der letzten 12 Monate. 7 Hinweise · 2 passen", in der Einzahl "1 Hinweis" und "1 passt".
let checkHeadText (counts: CheckCounts) : string =
    let hints = if counts.Hints = 1 then "1 Hinweis" else $"{counts.Hints} Hinweise"
    let fits = if counts.Fits = 1 then "1 passt" else $"{counts.Fits} passen"
    $"Vergleich mit dem Schnitt der letzten 12 Monate. {hints} · {fits}"

/// Der Regelsatz unter dem Titel einer Gruppe (ADR 0082 Punkt 8).
let checkGroupRule (group: CheckGroup) : string =
    match group with
    | SpendsMore -> "Ø mehr als 10 % und 10 € über dem Target, bei monatlichem oder wöchentlichem Rhythmus in mindestens der Hälfte der Monate. Bei längerem Rhythmus mit Zahlungen in wenigen Monaten liegt auch die Zahlung so weit über dem ganzen Target."
    | SpendsLess -> "Ø mehr als 30 % und 10 € unter dem Target."
    | NeverSpends -> "Höchstens ein Monat mit Ausgaben, bei längerem Rhythmus keiner. Für eine Rücklage ist das richtig."
    | WithoutTarget -> "Regelmäßige Ausgaben, aber kein Target."
    | Fits -> "Keine Auffälligkeit. Übernommene und neu gesetzte Targets stehen hier."

/// Breit die Zeile am PC (vier Spalten), schmal die Zeile am Handy und in einer schmalen Liste.
type CheckRowWidth =
    | Wide
    | Narrow

/// Die Texte einer Zeile in ganzen Euro (budgeting-c4ve4).
type CheckRowText = {
    /// "Target 50 € wöchentlich (217 € im Monat)", schmal ohne Klammer, ohne Target "Kein Target".
    Target: string
    /// Der Zusatz bei "Passt" ("neu gesetzt am 06.11.2026").
    Note: string option
    /// "Ø 175 € im Monat", schmal "Ø 175 €". `None` ohne gezählten Monat.
    Average: string option
    /// "11 von 12 Monaten über dem Target", schmal "11 von 12 Mon. darüber"; ohne Target "mit Ausgaben".
    /// `None` ohne gezählten Monat.
    Count: string option
}

let private monthsWord (n: int) : string = if n = 1 then "Monat" else "Monaten"

let checkRowText (width: CheckRowWidth) (row: TargetCheckRow) : CheckRowText =
    let n = List.length row.CountedMonths
    let target =
        match row.Target with
        | None -> "Kein Target"
        | Some t ->
            let read = $"Target {wholeEuroText t.Goal.Amount} {rhythmWordText t.Rhythm}"
            match row.Monthly, width with
            | Some m, Wide when t.Rhythm <> Months 1 -> $"{read} ({wholeEuroText m.Amount} im Monat)"
            | _ -> read
    let count =
        let months = match width with Wide -> monthsWord n | Narrow -> "Mon."
        match row.Monthly, width with
        | Some _, Wide -> $"{row.MonthsOver} von {n} {months} über dem Target"
        | Some _, Narrow -> $"{row.MonthsOver} von {n} {months} darüber"
        | None, _ -> $"{row.MonthsWithSpending} von {n} {months} mit Ausgaben"
    { Target = target
      Note = row.Note |> Option.map fitsNoteText
      Average =
        row.Average
        |> Option.map (fun a ->
            match width with
            | Wide -> $"Ø {wholeEuroText a.Amount} im Monat"
            | Narrow -> $"Ø {wholeEuroText a.Amount}")
      Count = if n = 0 then None else Some count }

/// Was die Mini-Balken vorlesen: "Ausgaben der letzten 12 Monate, 11 über dem Target".
let checkBarsLabel (row: TargetCheckRow) : string =
    let months = List.length row.Months
    match row.Monthly with
    | Some _ -> $"Ausgaben der letzten {months} Monate, {row.MonthsOver} über dem Target"
    | None -> $"Ausgaben der letzten {months} Monate, {row.MonthsWithSpending} mit Ausgaben"

/// Die Mini-Balken einer Zeile für den Baustein `Stats.sparkBars`: Linie in Prozent und Balken mit Ton und
/// Monatskürzel, gerechnet von `checkBars`.
let checkSparkBars (row: TargetCheckRow) : int option * Stats.SparkBar list =
    let bars = checkBars row
    bars.LinePercent,
    bars.Bars
    |> List.map (fun b ->
        { Key = b.Month
          Percent = b.Percent
          MonthText = shortMonthLabel b.Month
          Tone =
            match b.Tone with
            | OverTarget -> Stats.SparkOver
            | Counted -> Stats.SparkWithin
            | NotCounted -> Stats.SparkMuted } : Stats.SparkBar)

/// Der Satz im Panel "Anpassen …" je Gruppe (budgeting-c4ve4).
let checkPanelSentence (row: TargetCheckRow) : string =
    let n = List.length row.CountedMonths
    let avg = row.Average |> Option.map (fun a -> wholeEuroText a.Amount) |> Option.defaultValue (wholeEuroText 0m)
    let monthly = row.Monthly |> Option.map (fun m -> wholeEuroText m.Amount) |> Option.defaultValue (wholeEuroText 0m)
    match row.Group with
    | SpendsMore ->
        $"Du gibst im Ø {avg} im Monat aus, das Target sieht {monthly} vor. {row.MonthsOver} von {n} {monthsWord n} lagen darüber."
    | SpendsLess -> $"Du gibst im Ø {avg} im Monat aus, das Target sieht {monthly} vor."
    | NeverSpends ->
        let spent =
            if row.MonthsWithSpending = 0 then "gab es hier keine Ausgabe"
            else "gab es hier nur in einem Monat eine Ausgabe"
        $"In {n} {monthsWord n} {spent}. Für eine Rücklage ist das richtig, dann lässt du es so."
    | WithoutTarget -> $"Du gibst im Ø {avg} im Monat aus, ohne Target."
    | Fits when row.Target.IsNone -> "Ohne Target, die Ausgaben sind unauffällig."
    | Fits -> "Das Target passt zu den Ausgaben."

/// Der Hinweis unter dem Betragsfeld im Panel (ADR 0082 Punkt 9): "Vorschlag aus dem Ø, auf volle 5 € gerundet:
/// 175 € monatlich", wöchentlich "auf volle Euro gerundet". Ohne Vorschlag keiner.
let checkSuggestionHint (row: TargetCheckRow) : string option =
    row.Suggestion
    |> Option.map (fun s ->
        let rhythm = row.Target |> Option.map (fun t -> t.Rhythm) |> Option.defaultValue (Months 1)
        let rounded =
            match rhythm with
            | Weeks _ -> "auf volle Euro gerundet"
            | _ -> "auf volle 5 € gerundet"
        $"Vorschlag aus dem Ø, {rounded}: {wholeEuroText s.InRhythm.Amount} {rhythmWordText rhythm}")

// ============================================
// Übernehmen
// ============================================

/// Der Auftrag von "<Betrag> übernehmen" (ADR 0082 Punkt 10): nur bei "mehr", "weniger" und "Kein Target" mit
/// Vorschlag. `Shown` ist das gelesene Target, `Wanted` der Entwurf des Vorschlags, der Monat der der Prüfung.
/// Die Befehls-Id setzt der Aufruf (`Retry.command`).
let takeRequest (data: TargetCheckData) (row: TargetCheckRow) : (string * TargetChangeRequest) option =
    match row.Group, row.Suggestion with
    | (SpendsMore | SpendsLess | WithoutTarget), Some suggestion ->
        Some (
            data.Month,
            { CategoryId = row.CategoryId
              Shown = row.Target
              Wanted = Some suggestion.Draft
              CommandId = None }
        )
    | _ -> None

/// Die Beschriftung von "übernehmen" in ganzen Euro (budgeting-c4ve4): "175 € übernehmen" (monatlich ohne
/// Rhythmuswort), "35 € wöchentlich übernehmen", ohne Target "20 € monatlich anlegen".
let takeText (row: TargetCheckRow) : string option =
    row.Suggestion
    |> Option.map (fun s ->
        let amount = wholeEuroText s.InRhythm.Amount
        match row.Target with
        | None -> $"{amount} monatlich anlegen"
        | Some t when t.Rhythm = Months 1 -> $"{amount} übernehmen"
        | Some t -> $"{amount} {rhythmWordText t.Rhythm} übernehmen")

/// Läuft ein Target-Aufruf, oder eine Pause derselben Kategorie? Dann sendet "übernehmen" nichts.
let private takeBlocked (model: Model) (categoryId: System.Guid) : bool =
    match model.TargetCall with
    | TargetSaving _ -> true
    | TargetIdle -> Pause.pauseCallFor model categoryId

/// Der Knopf "übernehmen" einer Zeile, `None` ohne Knopf. Er dreht nur beim eigenen Aufruf, sonst ist er
/// gesperrt, solange ein Target-Aufruf oder eine Pause derselben Kategorie läuft.
let takeButton (model: Model) (data: TargetCheckData) (row: TargetCheckRow) : TargetButtonState option =
    takeRequest data row
    |> Option.map (fun _ ->
        let busy = (targetActionFrom FromCheckRow model row.CategoryId data.Month).IsSome
        { Busy = busy; Disabled = not busy && takeBlocked model row.CategoryId })

/// "<Betrag> übernehmen": startet den Aufruf, wenn die Zeile einen Vorschlag hat und nichts sperrt.
let startTake (categoryId: System.Guid) (model: Model) : Model * (string * TargetChangeRequest) option =
    match model.TargetCheck.Data with
    | Success data when not (takeBlocked model categoryId) ->
        match checkRowOf data categoryId |> Option.bind (takeRequest data) with
        | Some (month, request) ->
            { model with TargetCall = TargetSaving (categoryId, month, SavingTarget, FromCheckRow) }, Some (month, request)
        | None -> model, None
    | _ -> model, None

// ============================================
// Anpassen … (Panel)
// ============================================

/// "Anpassen …": öffnet das Panel für die Zeile. Eine offene Eingabe einer anderen Zeile ist verworfen.
let openPanel (categoryId: System.Guid) (model: Model) : Model =
    match model.TargetCheck.Data with
    | Success data ->
        match checkRowOf data categoryId with
        | Some row -> withCheck model (fun c -> { c with Panel = Some (panelForm data row) })
        | None -> model
    | _ -> model

/// "Abbrechen": zu, ohne Senden.
let closePanel (model: Model) : Model =
    withCheck model (fun c -> { c with Panel = None })

/// Die Zeile und das Formular des offenen Panels. Das gezeigte Target ist das Target der Zeile.
let panelRow (model: Model) : (TargetCheckRow * TargetForm) option =
    match model.TargetCheck.Data, model.TargetCheck.Panel with
    | Success data, Some form when form.Month = data.Month ->
        checkRowOf data form.CategoryId |> Option.map (fun row -> row, form)
    | _ -> None

/// Was die Liste von Targets prüfen kann (§7.8): keine Mehrfachauswahl, keine Tabs, keine Suche.
let targetCheckListTraits : ListKeys.Traits = { MultiSelect = false; Tabs = false; Search = false; TypeToSearch = false }

/// Die Kategorie, deren Panel offen ist: dieselbe Bedingung wie `panelRow` (Kategorie und Monat). Ihre Zeile ist
/// hinterlegt und ihr "Anpassen …" trägt `aria-expanded`.
let panelCategory (model: Model) : System.Guid option =
    panelRow model |> Option.map (fun (row, _) -> row.CategoryId)

/// Die Sperrlage des Panels: `targetFormLocksFor` mit dem Monat des Formulars und der Herkunft Panel.
let panelLocks (model: Model) (form: TargetForm) : TargetFormLocks =
    targetFormLocksFor model form.CategoryId form.Month FromCheckPanel

/// Was Esc auf der Seite am PC auslöst (F5, design-system-gcpws), über die gemeinsame Regel (`ListKeys.actionFor`).
/// Die offene Rückfrage im Panel (Warnung vor dem Wechsel der Art, Bestätigung von "Target entfernen") ist eine
/// eigene Stufe davor: Esc schließt zuerst sie, die Eingabe bleibt. Erst danach schließt Esc „Anpassen …“. Solange
/// der Aufruf des Panels läuft, schließt Esc nichts. Die Pfeile belegt die Seite nicht: die Zeilen tragen eigene
/// Knöpfe, das Panel ist ein Formular (F5).
let targetCheckKeyMsg (model: Model) (focus: ListKeys.Focus) (command: bool) (shift: bool) (handled: bool) (key: string) : Msg option =
    let panel = panelRow model
    let action =
        ListKeys.actionFor
            targetCheckListTraits
            { Key = key
              Focus = focus
              Command = command
              Shift = shift
              Handled = handled
              LayerOpen = false
              RowSelected = panel.IsSome
              PanelOpen = panel.IsSome
              SelectionActive = false }
    match panel with
    | Some (row, form) when action = ListKeys.ClosePanel ->
        let locks = panelLocks model form
        // Offen ist die Auswahl nur, solange ihr Feld steht: macht ein Neuladen das Target nicht wöchentlich,
        // bleibt das Flag stehen, die Auswahl ist aber weg (dasselbe Feld wie in `TargetFormView`).
        if locks.Running.IsSome then None
        elif targetWeekdayField row.Target locks form |> Option.exists (fun f -> f.Open) then Some CloseCheckWeekdayChoice
        elif form.ConfirmingChange then Some CancelCheckTargetChange
        elif form.ConfirmingRemove then Some CancelRemoveCheckTarget
        else Some CloseCheckPanel
    | _ -> None

let private changePanel (change: Target option -> TargetFormLocks -> TargetForm -> TargetForm) (model: Model) : Model =
    match panelRow model with
    | Some (row, form) -> withCheck model (fun c -> { c with Panel = Some (change row.Target (panelLocks model form) form) })
    | None -> model

let typeCheckAmount (text: string) (model: Model) : Model =
    changePanel (fun _ -> formTypeAmount text) model

let typeCheckDate (entry: DateField.DateEntry) (model: Model) : Model =
    changePanel (fun _ -> formTypeDate entry) model

let chooseCheckRhythm (frequency: TargetFrequency) (model: Model) : Model =
    changePanel (formChooseRhythm frequency) model

let chooseCheckSetAside (setAside: SetAsideChoice) (model: Model) : Model =
    changePanel (fun _ -> formChooseSetAside setAside) model

let chooseCheckWeekday (day: int) (model: Model) : Model =
    changePanel (fun _ -> formChooseWeekday day) model

let openCheckWeekdayChoice (model: Model) : Model =
    changePanel formOpenWeekdayChoice model

let closeCheckWeekdayChoice (model: Model) : Model =
    changePanel (fun _ _ -> formCloseWeekdayChoice) model

let cancelCheckChange (model: Model) : Model =
    changePanel (fun _ _ -> formCancelChange) model

let askRemoveCheck (model: Model) : Model =
    changePanel formAskRemove model

let cancelRemoveCheck (model: Model) : Model =
    changePanel (fun _ _ -> formCancelRemove) model

/// Ein Übergang des Kerns im Panel, der einen Aufruf auslösen kann. Startet er einen, läuft er für Kategorie
/// und Monat des Formulars mit der Herkunft Panel.
let private startPanel
    (step: Target option -> TargetFormLocks -> TargetForm -> TargetForm * TargetFormSend option)
    (model: Model)
    : Model * (string * TargetChangeRequest) option =
    match panelRow model with
    | Some (row, form) ->
        match step row.Target (panelLocks model form) form with
        | form', Some send ->
            { model with
                TargetCall = TargetSaving (form.CategoryId, form.Month, send.Action, FromCheckPanel)
                TargetCheck = { model.TargetCheck with Panel = Some form' } },
            Some (form.Month, send.Request)
        | form', None -> withCheck model (fun c -> { c with Panel = Some form' }), None
    | None -> model, None

/// Speichern im Panel (`formPlanSave`).
let startCheckSave (model: Model) = startPanel formPlanSave model

/// Die Warnung vor dem Wechsel der Art bestätigt (`formConfirmChange`).
let confirmCheckChange (model: Model) = startPanel formConfirmChange model

/// Entfernen bestätigt (`formConfirmRemove`).
let startCheckRemove (model: Model) = startPanel formConfirmRemove model

// ============================================
// Antworten
// ============================================

/// Nimmt das Panel die Antwort ein? Nur, wenn der Aufruf aus dem Panel kam und es noch für Kategorie und Monat
/// offen ist.
let panelOwnsAnswer (origin: TargetOrigin option) (categoryId: System.Guid) (month: string) (model: Model) : bool =
    origin = Some FromCheckPanel
    && model.TargetCheck.Panel |> Option.exists (fun f -> f.CategoryId = categoryId && f.Month = month)

/// Steht das Formular des Aufrufs noch offen und zeigt die Antwort selbst? Das Panel (`panelOwnsAnswer`) oder der
/// Tab Target, wenn der Aufruf von dort kam (`targetAnswerInTab`). Dann gibt es keinen Toast.
let answerFormOpen (origin: TargetOrigin option) (categoryId: System.Guid) (month: string) (model: Model) : bool =
    panelOwnsAnswer origin categoryId month model
    || (origin = Some FromTargetTab && targetAnswerInTab categoryId month model)

/// Setzt das Target der Kategorie in den Rohdaten, wenn sie zum Monat des Aufrufs gehören. `written`: mit
/// heute als letzter Änderung (`withWrittenTarget`), sonst nur BBs Stand.
let private setCheckTarget (categoryId: System.Guid) (month: string) (target: Target option) (written: bool) (model: Model) : Model =
    match model.TargetCheck.Data with
    | Success data when data.Month = month ->
        let data' =
            if written then withWrittenTarget categoryId target data
            else
                { data with
                    Categories =
                        data.Categories
                        |> List.map (fun c -> if c.CategoryId = categoryId then { c with Target = target } else c) }
        withCheck model (fun c -> { c with Data = Success data' })
    | _ -> model

let private onPanel (change: TargetForm -> TargetForm option) (model: Model) : Model =
    withCheck model (fun c -> { c with Panel = c.Panel |> Option.bind change })

/// Nimmt die Antwort auf der Seite ein, egal woher der Aufruf kam: das Target in den Rohdaten. Ins Panel kommt
/// sie nur bei `panelOwnsAnswer`: festgehalten schließt es, inzwischen geändert und abgelehnt bleibt es offen
/// mit Hinweis und Eingabe (`formTakeAnswer`). Läuft noch ein Laden, kann seine Antwort älter sein als diese:
/// dann liest die Prüfung neu (`Some`), und die Antwort, die noch unterwegs ist, zählt nicht mehr.
let applyCheckAnswered
    (origin: TargetOrigin option)
    (categoryId: System.Guid)
    (month: string)
    (result: Result<TargetChangeResult, string>)
    (model: Model)
    : Model * CheckRead option =
    let owns = panelOwnsAnswer origin categoryId month model
    let panel change = if owns then onPanel change else id
    let answered =
        match result with
        | Ok (TargetWritten target) -> model |> setCheckTarget categoryId month target true |> panel (fun _ -> None)
        | Ok (TargetChangedMeanwhile target) ->
            model |> setCheckTarget categoryId month target false |> panel (formTakeAnswer result >> Some)
        | Error _ -> model |> panel (formTakeAnswer result >> Some)
    // Gesetzt hätte die Antwort, wenn sie ein Target trägt und die Rohdaten zum Monat gehören oder noch kommen.
    let setsData =
        match result, answered.TargetCheck.Data with
        | Error _, _ -> false
        | Ok _, (NotAsked | Loading) -> true
        | Ok _, Success data -> data.Month = month
        | Ok _, Failure _ -> false
    if setsData && answered.TargetCheck.LoadPending then
        let again, read = readCheckAgain answered
        again, Some read
    else
        answered, None

/// Der Aufruf brach ab: der Ausgang ist offen, die Prüfung liest neu, wenn sie zum Monat des Aufrufs steht oder
/// noch lädt. Im eigenen Panel steht der Satz aus `targetCallLostText`, er verspricht das Neuladen nur, wenn es
/// läuft; die Eingabe bleibt.
let applyCheckCallLost
    (origin: TargetOrigin option)
    (categoryId: System.Guid)
    (month: string)
    (message: string)
    (model: Model)
    : Model * CheckRead option =
    let open' =
        match model.TargetCheck.Data with
        | Success data -> data.Month = month
        | Loading -> true
        | NotAsked
        | Failure _ -> false
    let reading, read =
        if open' then
            let again, how = readCheckAgain model
            again, Some how
        else
            model, None
    let owns = panelOwnsAnswer origin categoryId month model
    let noted =
        if owns then onPanel (formTakeCallLost (targetCallLostText read.IsSome message) >> Some) reading else reading
    noted, read

// ============================================
// Rückmeldung am Ort (Regel R3, ADR 0098, budgeting-sx9v5)
// ============================================

/// Wo eine Target-Antwort steht. Am Handy und am PC gleich; einen Toast gibt es nur über `FeedbackLine` bei
/// geschlossenem Sheet (Leiste, am PC der Toast unten rechts).
type TargetFeedback =
    /// Nichts: das offene Formular (Tab oder Panel) zeigt die Antwort selbst, oder es gibt nichts zu melden.
    | NoFeedback
    /// In der Zeile der Kategorie auf der Seite Targets prüfen.
    | InCheckRow of SheetLineTone * string
    /// Die Zeile im Sheet der Kategorie, sonst die Leiste mit ihrem Namen (`ShowCategoryLine`).
    | FeedbackLine of SheetLineTone * string

let private fromCheckPage (origin: TargetOrigin option) : bool =
    origin = Some FromCheckRow || origin = Some FromCheckPanel

/// Ein Betrag in der Bestätigung: ganze Euro ohne Cent ("175 €"), sonst genau ("172,50 €").
let private noteAmountText (amount: decimal) : string =
    if amount = System.Math.Floor amount then wholeEuroText amount else euroText { Amount = amount; Currency = TargetCurrency }

/// Die Bestätigung in der Zeile nach einem Schreiben von der Seite (budgeting-c4ve4), ohne Namen, weil die Zeile ihn
/// zeigt: "Target jetzt 175 € monatlich", entfernt "Target entfernt".
let targetWrittenRowText (target: Target option) : string =
    match target with
    | Some t -> $"Target jetzt {noteAmountText t.Goal.Amount} {rhythmWordText t.Rhythm}"
    | None -> "Target entfernt"

/// Die schmale Zeile am bisherigen Platz, wenn die Kategorie die Gruppe verlassen hat: "Essen auswärts: Target jetzt
/// 175 € monatlich". Ohne bekannten Namen nur der Satz.
let checkNoteMovedText (note: CheckRowNote) : string =
    if System.String.IsNullOrEmpty note.Name then note.Text else $"{note.Name}: {note.Text}"

/// Die Rückmeldung zu einer Antwort auf "übernehmen" in der Zeile: festgehalten grün mit dem neuen Target,
/// inzwischen geändert gelb, abgelehnt rot, beide mit demselben Satz wie im Tab.
let takeAnswerNote (result: Result<TargetChangeResult, string>) : SheetLineTone * string =
    match result with
    | Ok (TargetWritten target) -> LineOk, targetWrittenRowText target
    | Ok (TargetChangedMeanwhile _) -> LineWarning, targetRejectedText TargetChangedMeanwhileText
    | Error message -> LineError, targetRejectedText message

/// Wo eine Target-Antwort steht. Festgehalten von der Seite (Zeile und Panel): grün in der Zeile, auch aus dem Panel,
/// das dabei schließt. Eine Ablehnung im offenen Tab Target steht rot in der Zeile des Sheets über „Target speichern“,
/// eine Meldung je Sheet, die jüngste (budgeting-kyxjj, wie die Pause). Sonst: `formOpen`, das Formular des Aufrufs
/// (Panel, im Tab Target inzwischen geändert) steht noch offen und zeigt die Antwort selbst, dann nichts. Aufrufe von
/// der Seite melden in der Zeile wie "übernehmen" (`takeAnswerNote`), solange man sie sieht, alle anderen eine Ablehnung gelb in der Zeile im
/// Sheet (bei geschlossenem Sheet die Leiste).
let targetAnswerFeedback (origin: TargetOrigin option) (formOpen: bool) (result: Result<TargetChangeResult, string>) : TargetFeedback =
    match result with
    | Ok (TargetWritten _) when fromCheckPage origin -> InCheckRow (takeAnswerNote result)
    | Error message when formOpen && origin = Some FromTargetTab -> FeedbackLine (LineError, targetRejectedText message)
    | _ when formOpen -> NoFeedback
    | _ when fromCheckPage origin -> InCheckRow (takeAnswerNote result)
    | Error message -> FeedbackLine (LineWarning, targetRejectedText message)
    | Ok (TargetChangedMeanwhile _) -> FeedbackLine (LineWarning, targetRejectedText TargetChangedMeanwhileText)
    | Ok (TargetWritten _) -> NoFeedback

/// Wo ein abgebrochener Target-Aufruf steht: im offenen Panel dort, von der Seite rot in der Zeile, sonst rot in der
/// Zeile im Sheet (bei geschlossenem Sheet die Leiste), auch bei offenem Tab Target: dort steht die Zeile über
/// „Target speichern“ (budgeting-kyxjj). Der Satz verspricht das Neulesen nur, wenn es läuft: von der Seite das
/// Neuladen der Prüfung (`checkReads`), sonst auch das Neulesen des Monats (`monthRereads`).
let targetCallLostFeedback
    (origin: TargetOrigin option)
    (formOpen: bool)
    (checkReads: bool)
    (monthRereads: bool)
    (message: string)
    : TargetFeedback =
    if formOpen && origin <> Some FromTargetTab then NoFeedback
    elif fromCheckPage origin then InCheckRow (LineError, targetCallLostText checkReads message)
    else FeedbackLine (LineError, targetCallLostText (checkReads || monthRereads) message)

/// Eine Antwort, die nur das offene Formular zeigen würde (`NoFeedback`), braucht eine Meldung, wenn seine Seite
/// verlassen ist (budgeting-nv1td): dann gilt, was bei geschlossenem Formular steht. `feedback`: der Ort je nach
/// offenem Formular (`targetAnswerFeedback`, `targetCallLostFeedback`).
let feedbackWhereSeen (origin: TargetOrigin option) (formOpen: bool) (model: Model) (feedback: bool -> TargetFeedback) : TargetFeedback =
    let formPage = if fromCheckPage origin then TargetCheckShown else BudgetPageShown
    match feedback formOpen with
    | NoFeedback when formOpen && model.OnPage <> formPage -> feedback false
    | placed -> placed

/// Gruppe und Platz der Zeile einer Kategorie in der geladenen Prüfung, `None` ohne Rohdaten oder Zeile.
let checkRowPlace (categoryId: System.Guid) (model: Model) : (CheckGroup * int) option =
    match model.TargetCheck.Data with
    | Success data ->
        checkGroups data
        |> List.tryPick (fun (group, rows) ->
            rows |> List.tryFindIndex (fun r -> r.CategoryId = categoryId) |> Option.map (fun i -> group, i))
    | _ -> None

/// Sieht man die Zeile der Kategorie auf der Seite? Nicht, solange die Prüfung lädt oder ihre Gruppe zu ist.
let checkRowShown (categoryId: System.Guid) (model: Model) : bool =
    checkRowPlace categoryId model |> Option.exists (fun (group, _) -> model.TargetCheck.OpenGroups.Contains group)

/// Der Name der Kategorie in der geladenen Prüfung, leer ohne.
let private checkCategoryName (categoryId: System.Guid) (model: Model) : string =
    match model.TargetCheck.Data with
    | Success data ->
        data.Categories
        |> List.tryFind (fun c -> c.CategoryId = categoryId)
        |> Option.map (fun c -> c.Name)
        |> Option.defaultValue ""
    | _ -> ""

/// Die Rückmeldung an ihre Zeile setzen. `before`: das Modell vor der Antwort, aus ihm kommen Name und bisheriger Platz.
/// Ein geschriebenes Target lässt die Zeile kurz leuchten (`Flash`), jedes neue Leuchten zählt hoch.
let noteInCheckRow (categoryId: System.Guid) (tone: SheetLineTone, text: string) (before: Model) (after: Model) : Model =
    let note =
        { CategoryId = categoryId
          Tone = tone
          Text = text
          Name = checkCategoryName categoryId before
          From = checkRowPlace categoryId before }
    withCheck after (fun c ->
        { c with
            Note = Some note
            Flash = if tone = LineOk then { Count = c.Flash.Count + 1; On = true } else { c.Flash with On = false } })

/// Wo die Rückmeldung steht. In der Zeile, wenn die Kategorie in ihrer bisherigen Gruppe steht (oder die Prüfung beim
/// Antworten lud); sonst als schmale Zeile am bisherigen Platz der alten Gruppe, und fiel die Gruppe ganz weg, vor der
/// Gruppe, die in der Reihenfolge danach kommt (`None`: am Ende).
type CheckNotePlace =
    | NoteInRow
    | NoteAt of CheckGroup * int
    | NoteBefore of CheckGroup option
    | NoteHidden

let checkNotePlace (groups: (CheckGroup * TargetCheckRow list) list) (note: CheckRowNote) : CheckNotePlace =
    let current =
        groups |> List.tryPick (fun (group, rows) -> if rows |> List.exists (fun r -> r.CategoryId = note.CategoryId) then Some group else None)
    match note.From, current with
    | None, Some _ -> NoteInRow
    | None, None -> NoteHidden
    | Some (group, _), Some now when now = group -> NoteInRow
    | Some (group, index), _ ->
        match groups |> List.tryFind (fun (g, _) -> g = group) with
        | Some (_, rows) -> NoteAt (group, min index (List.length rows))
        | None ->
            let later = checkGroupOrder |> List.skipWhile (fun g -> g <> group) |> List.tail
            NoteBefore (groups |> List.map fst |> List.tryFind (fun g -> List.contains g later))

/// Endet mit dieser Nachricht die Rückmeldung an der Zeile? Jede Aktion auf der Seite beendet sie; Aufklappen einer
/// Gruppe, Antworten und Laden nicht.
let endsCheckNote (msg: Msg) : bool =
    match msg with
    | TargetCheckEntered
    | RetryTargetCheck
    | RereadTargetCheck
    | LeaveTargetCheck
    | TakeSuggestion _
    | AdjustTarget _
    | CloseCheckPanel
    | CheckAmountChanged _
    | CheckDateChanged _
    | CheckRhythmChanged _
    | CheckSetAsideChanged _
    | CheckWeekdayChanged _
    | OpenCheckWeekdayChoice
    | CloseCheckWeekdayChoice
    | SaveCheckTarget
    | ConfirmCheckTargetChange
    | CancelCheckTargetChange
    | AskRemoveCheckTarget
    | CancelRemoveCheckTarget
    | ConfirmRemoveCheckTarget -> true
    | _ -> false

/// Wie lange die Zeile leuchtet (wie „Verfügbar“ im Tab Geld): 0,7 s Animation, danach nimmt die App die Klasse ab.
let checkFlashMs = 900
