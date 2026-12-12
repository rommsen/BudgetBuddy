module Components.Fetch.Types

open Shared.Domain
open Types

// „Abrufen“ (banking-import-d0fey, ADR 0093): ein Sheet über der aktuellen Seite. Ein Abruf bucht neue
// Umsätze sofort ins Kassenbuch und mit YNAB-Ziel nach YNAB; das Sheet zeigt Push-TAN, Abruf und Ergebnis.

/// Warum das Sheet nachliest.
type RecoveryCause =
    /// Die Antwort von `startSync` oder `confirmTan` ging verloren. Trägt den Grund.
    | LostAnswer of reason: string
    /// „Abrufen“ las eine laufende Sitzung (zweites Gerät, Neuladen): das Sheet folgt ihr bis zum Ende, ohne zu starten.
    | RunningSession

/// Nachlesen nach verlorener Antwort von `startSync` oder `confirmTan` oder einer laufenden Sitzung beim Öffnen. Es
/// endet spätestens, wenn `ReadsLeft` aufgebraucht ist.
type StartRecovery = {
    Cause: RecoveryCause
    ReadsLeft: int
    /// Ein Lesen ist schon geplant. Eine zweite Lesantwort startet dann keine zweite Kette.
    ReadPlanned: bool
    /// Die Sitzung, die vor dem Start auf dem Server lag. Eine beendete Sitzung mit dieser Id ist
    /// nicht das Ergebnis des verlorenen Aufrufs.
    Before: SyncSessionId option
}

/// Wo ein Abruf steht. Solange er weder `FetchIdle` noch `FetchStillRunning` noch `FetchGoneUnseen` ist, löst „Abrufen“
/// nichts aus und ein zweiter Tipp keinen zweiten `startSync` oder `confirmTan`, sonst kommt womöglich eine zweite
/// Push-TAN (ADR 0071: keine Challenge ohne Roman). In `FetchStillRunning` liest „Abrufen“ die Sitzung neu und startet
/// nur ohne laufende. In `FetchGoneUnseen` zeigt jedes Öffnen („Abrufen“, „Ansehen“) den wartenden Satz ohne zu lesen
/// und geht nach `FetchIdle`; erst das nächste „Abrufen“ liest.
type FetchPhase =
    | FetchIdle
    /// „Abrufen“ kam als Auftrag: die Sitzung wird zuerst gelesen, gestartet wird erst bei keiner oder
    /// einer beendeten Sitzung.
    | FetchOrdered
    /// `startSync` ist unterwegs. Trägt die Sitzung, die vor dem Start auf dem Server lag.
    | FetchStarting of before: SyncSessionId option
    /// „Ich habe bestätigt“: `confirmTan` ist unterwegs.
    | FetchConfirmingTan
    /// Die Antwort von `startSync` oder `confirmTan` ging verloren, oder eine laufende Sitzung lag beim Öffnen vor: das
    /// Sheet liest nach.
    | FetchRecovering of StartRecovery
    /// Das Nachlesen einer laufenden Sitzung endete nach der Frist, ohne dass sie endete. Das Sheet sagt blau, dass der
    /// Abruf noch läuft; ein neues „Abrufen“ liest wieder.
    | FetchStillRunning
    /// Die laufende Sitzung verschwand beim Nachlesen (etwa auf dem anderen Gerät abgebrochen), während das Sheet zu
    /// war. Das Sheet springt dafür nicht auf (Roman, 2026-12-03, banking-import-gjm4f); „Abrufen“ zeigt den Satz
    /// `Session = Failure …` beim nächsten Öffnen, ohne zu lesen.
    | FetchGoneUnseen

type Model = {
    IsOpen: bool
    Session: RemoteData<SyncSession option>
    /// Stand der lesenden Abrufe: nur die Antwort zum aktuellen Stand zählt.
    SessionReadVersion: int
    Phase: FetchPhase
}

/// Läuft im Sheet gerade ein Abruf, den ein Neuladen verlöre (Push-TAN, Ergebnis)? `FetchStillRunning` zählt nicht:
/// das Sheet liest dort nicht mehr nach, ein neues „Abrufen“ liest die Sitzung frisch. `FetchGoneUnseen` zählt auch
/// nicht: die Sitzung ist weg, das Sheet hält nur den Satz dazu zurück, und nach einem Neuladen liest „Abrufen“ frisch.
let fetchInFlight (phase: FetchPhase) : bool =
    match phase with
    | FetchIdle | FetchStillRunning | FetchGoneUnseen -> false
    | FetchOrdered | FetchStarting _ | FetchConfirmingTan | FetchRecovering _ -> true

/// Pause zwischen zwei Lesevorgängen, solange der Server nach verlorener Antwort noch abruft.
let interruptedStartPollMs = 3000

/// Frist für das Nachlesen in Pausen. Ein normaler Abruf endet weit davor.
let interruptedStartReadLimit = 40

/// Die Frist des Nachlesens in ganzen Minuten, für die Sätze nach ihrem Ablauf.
let interruptedStartLimitMinutes = interruptedStartReadLimit * interruptedStartPollMs / 60000

let init : Model = {
    IsOpen = false
    Session = NotAsked
    SessionReadVersion = 0
    Phase = FetchIdle
}

type Msg =
    /// „Abrufen“: das Sheet öffnet, gelesen wird die Sitzung, gestartet nur ohne laufende.
    | Opened
    | Closed
    | SessionReadAnswered of version: int * Result<SyncSession option, string>
    | SyncStarted of Result<SyncStart, SyncError>
    /// Die Antwort von `startSync` ging verloren. Der Server kann trotzdem weit sein.
    | SyncStartInterrupted of string
    /// Die Pause vor dem nächsten Lesen ist um. Trägt den Stand von `ReadsLeft` beim Planen.
    | InterruptedStartReadDue of int
    | ConfirmTan
    | TanConfirmed of Result<SyncSession, SyncError>
    | TanConfirmInterrupted of string
    | CancelSync
    | SyncCancelled of Result<unit, SyncError>
    /// „Jetzt durchgehen“.
    | ReviewRequested
    /// „Ansehen“ an der Meldung nach einem Abruf mit Problem einer Bank: das Sheet öffnet mit dem Ergebnis, ohne neuen
    /// Abruf.
    | ResultShown
    /// „Erneut abrufen“ im Fehlerzustand des Sheets: ein neuer Lauf wie bei „Abrufen“ (Sitzung lesen, starten nur ohne
    /// laufende, banking-import-zm271).
    | RetryRequested

/// Die Meldung nach einem Abruf, während das Sheet zu war (`resultMessage`). Rot (`FeedbackError`) heißt: eine Bank hatte
/// ein Problem, und die Meldung trägt „Ansehen“, das das Sheet mit dem Ergebnis öffnet (`showsResult`).
type FetchResultMessage = {
    Tone: FeedbackTone
    Action: string
    Detail: string
}

/// Trägt die Meldung „Ansehen“? Genau dann, wenn sie rot ist: nur ein Problem einer Bank färbt sie rot. Rein.
let showsResult (message: FetchResultMessage) : bool = message.Tone = FeedbackError

type ExternalMsg =
    | NoOp
    /// Eine Meldung für den Meldungsplatz der Seite (Leiste am Handy, Toast am PC): Ton, Aktion (nie gekürzt),
    /// darunter der Grund. Heute nur ein gescheitertes Abbrechen, das Sheet ist dann schon zu.
    | ShowFeedback of FeedbackTone * action: string * detail: string option
    /// Ein Abruf ist beendet: Zu tun, Zähler, Importzeile und eine offene Kassenbuch-Liste laden neu. War das
    /// Sheet zu, trägt er die Meldung des Ergebnisses für den Meldungsplatz (`resultMessage`).
    | FetchFinished of resultMessage: FetchResultMessage option
    /// Der Bankstatus kann sich geändert haben, ohne dass ein Abruf endete: eine Sitzung wartet auf die Push-TAN
    /// (`TanRequired` oder nachgelesen nach verlorener Antwort), oder „Abbrechen“ hat die offene TAN verworfen. Auf der
    /// Seite Einstellungen liest die Karte Comdirect den Bankstatus neu (banking-import-fw53m).
    | BankStatusMayHaveChanged
    /// „Jetzt durchgehen“: das Durchgehen Karte für Karte (ledger-v6s7c).
    | OpenReview

// ============================================
// Was das Sheet zeigt (rein, Doktrin Punkt 1)
// ============================================

/// Wie die Zeile einer Bank im Ergebnis steht: gelaufen, nicht abgerufen (rot), teilweise abgerufen (Zahl, Satz rot)
/// oder übersprungen (grau).
type BankLineTone =
    | BankLineRan
    /// Abgelehnt, gesperrt oder gescheitert, ohne eine neue Buchung: „nicht abgerufen“.
    | BankLineFailed
    /// Trotz Problem gebucht (ein Konto der ING scheiterte, das andere nicht): rechts die Zahl, darunter der Satz.
    | BankLinePartial
    | BankLineSkipped

/// Die Zeile einer Bank unter Kopf und Satz des Ergebnisses (Skizze `SheetBeide`, `SheetProblem`): links der Name,
/// rechts der Stand („3 neu“, „nicht abgerufen“, „übersprungen“), darunter bei Problem der feste Satz der Bank (rot) und
/// bei einer übersprungenen Bank der Grund (grau).
type BankLine = {
    Name: string
    Status: string
    Tone: BankLineTone
    Note: string option
}

/// Der Stand einer gelaufenen Bank: „<n> neu“.
let private newText (counts: FetchCounts) = $"{counts.NewEntries} neu"

/// Eine Zeile je Bank aus `SyncSession.Banks`, in der Reihenfolge des Laufs (ING zuerst). Eine Bank, die nicht in `Banks`
/// steht, bekommt keine Zeile. Eine Sperre der ING (`LoginBlocked`) steht wie eine Ablehnung im Lauf: „nicht abgerufen“
/// rot mit dem Satz zur Sperre, weil Roman handeln muss. Hat eine gelaufene Bank trotz Problem gebucht (ein Konto der ING
/// scheiterte, das andere nicht), steht rechts die Zahl und darunter das Problem. Rein.
let bankLines (banks: BankFetch list) : BankLine list =
    banks
    |> List.map (fun bank ->
        let name = importBankName bank.Bank
        match bank.Outcome with
        | BankRan (counts, None) -> { Name = name; Status = newText counts; Tone = BankLineRan; Note = None }
        | BankRan (counts, Some problem) when counts.NewEntries = 0 ->
            { Name = name; Status = "nicht abgerufen"; Tone = BankLineFailed; Note = Some problem }
        | BankRan (counts, Some problem) ->
            { Name = name; Status = newText counts; Tone = BankLinePartial; Note = Some problem }
        | BankSkipped (LoginBlocked message) ->
            { Name = name; Status = "nicht abgerufen"; Tone = BankLineFailed; Note = Some message }
        | BankSkipped NotSetUp ->
            { Name = name; Status = "übersprungen"; Tone = BankLineSkipped; Note = Some "nicht eingerichtet" }
        | BankSkipped NotConnected ->
            { Name = name; Status = "übersprungen"; Tone = BankLineSkipped; Note = Some "nicht verbunden" })

/// Die kurze Form der Banken mit Problem für die Meldung bei geschlossenem Sheet: „ING nicht abgerufen“, bei einer Bank,
/// die trotz Problem gebucht hat, „ING teilweise abgerufen“. `None` ohne Problem. Nie der lange Satz. Rein.
let bankProblemSummary (banks: BankFetch list) : string option =
    bankLines banks
    |> List.choose (fun line ->
        match line.Tone with
        | BankLineFailed -> Some $"{line.Name} nicht abgerufen"
        | BankLinePartial -> Some $"{line.Name} teilweise abgerufen"
        | BankLineRan | BankLineSkipped -> None)
    |> function
        | [] -> None
        | parts -> Some (String.concat ", " parts)

/// Der Ton der Zeile im DS-Ergebnis (`Card.sheetResult`): nicht abgerufen rot (`Alert`), teilweise abgerufen mit der
/// Zahl normal und dem Satz rot (`Partial`), übersprungen gedämpft (`Muted`). Rein.
let resultRowTone (tone: BankLineTone) : Client.DesignSystem.Card.ResultRowTone =
    match tone with
    | BankLineRan -> Client.DesignSystem.Card.ResultRowTone.Plain
    | BankLineFailed -> Client.DesignSystem.Card.ResultRowTone.Alert
    | BankLinePartial -> Client.DesignSystem.Card.ResultRowTone.Partial
    | BankLineSkipped -> Client.DesignSystem.Card.ResultRowTone.Muted

/// Der Untertitel des Sheets: die eingerichteten Banken in der Reihenfolge des Laufs, „ING und Comdirect“, „ING“ oder
/// „Comdirect“. Eingerichtet heißt wie beim Abruf auf dem Server: Comdirect mit Client-ID, Secret, Benutzer, PIN und
/// Konto-Id; die ING mit Kennung, PIN, FinTS-Dienst und mindestens einem Importkonto. Ohne geladene Einstellungen oder
/// ohne eingerichtete Bank kein Untertitel: BB behauptet keine Bank, die es nicht kennt. Rein.
let fetchSubtitle (settings: AppSettingsView option) : string option =
    match settings with
    | None -> None
    | Some settings ->
        let ing =
            settings.Ing
            |> Option.exists (fun ing -> ing.HasUser && ing.HasPin && ing.SidecarConfigured && not ing.Accounts.IsEmpty)
        let comdirect = settings.Comdirect |> Option.exists Components.BankConnectionBadge.comdirectSetUp
        match ing, comdirect with
        | true, true -> Some "ING und Comdirect"
        | true, false -> Some "ING"
        | false, true -> Some "Comdirect"
        | false, false -> None

/// Der blaue Satz, wenn eine laufende Sitzung nach der Frist des Nachlesens noch läuft: ein Hinweis, kein Fehler und
/// nichts zu tun (§2 Blau, banking-import-gjm4f).
let stillRunningLead = "Der Abruf läuft noch."

let stillRunningText =
    $"Er dauert länger als {interruptedStartLimitMinutes} Minuten. Öffne „Abrufen“ später wieder, dann steht hier das Ergebnis."

type SheetScreen =
    | TanScreen
    | RunningScreen
    /// Eine laufende Sitzung lief nach der Frist des Nachlesens noch (`stillRunningLead`, blau).
    | StillRunningScreen
    /// Die Summe und je Bank ihr Ergebnis (`bankLines`).
    | DoneScreen of FetchCounts * banks: BankFetch list
    | ErrorScreen of string

let sheetScreen (model: Model) : SheetScreen =
    match model.Session with
    | Failure message -> ErrorScreen message
    | NotAsked | Loading -> RunningScreen
    | _ when model.Phase = FetchStillRunning -> StillRunningScreen
    | _ when model.Phase <> FetchIdle -> RunningScreen
    | Success None -> RunningScreen
    | Success (Some session) ->
        match session.Status with
        | AwaitingTan -> TanScreen
        | AwaitingBankAuth | FetchingTransactions | ImportingToYnab -> RunningScreen
        | Completed -> DoneScreen (session.Counts, session.Banks)
        | Failed message -> ErrorScreen message

/// Der Fuß des Sheets: der zweite Knopf (ohne Füllung neben einer Hauptaktion, sonst allein) und die Hauptaktion, je
/// als Text und Nachricht.
type SheetFooter = {
    Secondary: string * Msg
    Primary: (string * Msg) option
}

/// Der Fuß je Zustand. Im Fehlerzustand steht „Erneut abrufen“ als Hauptaktion neben „Schließen“ (Entscheidung Roman,
/// 2026-12-12, §7.13). Ob der Fehler selbst an einer TAN hing, lässt sich am Zustand nicht sicher erkennen: er trägt
/// nur den Satz. Der Knopf steht deshalb immer da; ein neuer Lauf, der eine TAN braucht, zeigt den TAN-Schritt. Ohne
/// neue Buchung gibt es nichts durchzugehen (Review-Fund, Abweichung vom Prototyp). Rein.
let sheetFooter (screen: SheetScreen) : SheetFooter option =
    let closeOnly = Some { Secondary = "Schließen", Closed; Primary = None }
    match screen with
    | TanScreen -> Some { Secondary = "Abbrechen", CancelSync; Primary = Some (Components.BankConnectionBadge.tanConfirmText, ConfirmTan) }
    | RunningScreen -> None
    | StillRunningScreen -> closeOnly
    | DoneScreen (counts, _) when counts.NewEntries = 0 -> closeOnly
    | DoneScreen _ -> Some { Secondary = "Später", Closed; Primary = Some ("Jetzt durchgehen", ReviewRequested) }
    | ErrorScreen _ -> Some { Secondary = "Schließen", Closed; Primary = Some ("Erneut abrufen", RetryRequested) }

/// „<n> neue Buchung(en)“ oder „Nichts Neues“ nach der Summe allein. Die kurze Meldung bei geschlossenem Sheet
/// (`resultMessage`) nimmt sie ohne Blick auf die Banken. Rein.
let countsTitle (counts: FetchCounts) : string =
    match counts.NewEntries with
    | 0 -> "Nichts Neues"
    | 1 -> "1 neue Buchung"
    | n -> $"{n} neue Buchungen"

/// Ohne neue Buchung und mit einer Bank, die nicht abgerufen wurde (`BankLineFailed`): die Namen der gelaufenen Banken
/// in der Reihenfolge des Laufs. `None` ohne Bank mit Problem; dann gilt der Satz wie bisher (banking-import-zm271). Rein.
let private ranBanksWhenOneFailed (banks: BankFetch list) : string list option =
    let lines = bankLines banks
    if lines |> List.exists (fun line -> line.Tone = BankLineFailed) then
        lines
        |> List.filter (fun line -> line.Tone = BankLineRan || line.Tone = BankLinePartial)
        |> List.map (fun line -> line.Name)
        |> Some
    else
        None

/// Der Kopf des Ergebnisses: „<n> neue Buchung(en)“ oder „Nichts Neues“. Lief keine Bank, weil jede scheiterte oder
/// übersprungen wurde und mindestens eine nicht abgerufen war, heißt er „Nichts abgerufen“ (Entscheidung Roman,
/// 2026-12-12): „Nichts Neues“ behauptete sonst etwas über Banken, die BB nicht gefragt hat. Rein.
let resultTitle (banks: BankFetch list) (counts: FetchCounts) : string =
    match counts.NewEntries, ranBanksWhenOneFailed banks with
    | 0, Some [] -> "Nichts abgerufen"
    | _ -> countsTitle counts

/// Der Satz unter dem Kopf des Ergebnisses: Teile mit 0 entfallen, Einzahl und Mehrzahl je Teil.
/// Ohne neue Buchung steht der feste Satz des Prototyps da. Umsätze mit Datum in der Zukunft bucht der
/// Abruf noch nicht, ein eigener Satz nennt sie (dann auch ohne neue Buchung statt des festen Satzes).
/// Wurde eine Bank nicht abgerufen, nennt der Satz ohne neue Buchung nur die gelaufenen Banken („Von Comdirect gibt
/// es keine neuen Umsätze.“); lief keine, steht kein Satz da (Entscheidung Roman, 2026-12-12). Rein.
let resultSentence (withoutYnab: bool) (banks: BankFetch list) (counts: FetchCounts) : string =
    let later =
        match counts.FutureDated with
        | 0 -> None
        | 1 -> Some "1 mit Datum in der Zukunft folgt beim nächsten Abruf."
        | n -> Some $"{n} mit Datum in der Zukunft folgen beim nächsten Abruf."
    if counts.NewEntries = 0 then
        match later, ranBanksWhenOneFailed banks with
        | Some sentence, _ -> sentence
        | None, None -> "Seit dem letzten Abruf gibt es keine neuen Umsätze."
        | None, Some [] -> ""
        | None, Some names ->
            let banks = String.concat " und " names
            $"Von {banks} gibt es keine neuen Umsätze."
    else
        let part (n: int) (text: string) = if n > 0 then Some $"{n} {text}" else None
        let sentence (parts: string option list) =
            match List.choose id parts with
            | [] -> None
            | items -> Some ((String.concat ", " items) + ".")
        let first =
            sentence [
                part counts.ByRule "per Regel kategorisiert"
                part counts.ByOrderId "aus Bestellnummer"
                part counts.WithoutCategory "ohne Kategorie"
            ]
        let second =
            sentence [
                part counts.SafeDuplicatesSkipped (if counts.SafeDuplicatesSkipped = 1 then "sicheres Duplikat übersprungen" else "sichere Duplikate übersprungen")
                // Ohne YNAB (ynab-sync-hvgyk) entfällt „und geht erst danach nach YNAB“.
                // Das unsichere Duplikat heißt „vielleicht doppelt“ wie Plakette und Karte (Entscheidung Roman, 2026-12-12).
                part counts.Held (
                    match counts.Held = 1, withoutYnab with
                    | true, false -> "vielleicht doppelt, wartet auf dich und geht erst danach nach YNAB"
                    | false, false -> "vielleicht doppelt, warten auf dich und gehen erst danach nach YNAB"
                    | true, true -> "vielleicht doppelt, wartet auf dich"
                    | false, true -> "vielleicht doppelt, warten auf dich")
            ]
        let third =
            if counts.NotInYnab > 0 then Some $"{counts.NotInYnab} noch nicht in YNAB, sie stehen unter Zu tun."
            else None
        [ first; second; third; later ] |> List.choose id |> String.concat " "

/// Der Erklärsatz unter dem TAN-Hinweis.
let tanExplanation (daysToFetch: int) : string =
    $"Danach ruft BB die Umsätze der letzten {daysToFetch} Tage ab und gleicht sie mit dem Kassenbuch ab."
