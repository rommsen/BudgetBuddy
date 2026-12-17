/// Modell und Nachrichten der Budget-Seite (budgeting-k7wmd, Liste und Inspektor budgeting-g8s3w).
///
/// Die Seite liest den Monat live aus YNAB und hält daneben nur, was gerade unterwegs ist (Schlange,
/// laufender Aufruf, offene Verschiebungen). Der Rahmen (`BudgetFrame`) liegt je Seitenaufruf im Modell: laufender Monat,
/// Monatsfenster und Kategorie-Reihenfolge. Eine Zeile wählt die Kategorie, alles zu ihr steht im
/// Inspektor. Ob Panel oder Sheet, entscheidet allein das Rendern.
module Components.Budget.Types

open Shared.Domain
open Shared.Budgeting
open Types
open Client.DesignSystem
open Components.Budget.TargetFormCore

/// Pausieren oder Aufheben aus der Vorschau "Targets anwenden" (budgeting-z3we7). Im Dialog läuft höchstens ein Aufruf.
type PreviewPauseCall =
    | PreviewPauseIdle
    | PreviewPauseRunning of categoryId: System.Guid * intent: PauseIntent
    /// Der Aufruf scheiterte. `message` ist der Text, wie er steht: beim Pausieren der ganze Satz unter der Zeile,
    /// beim Aufheben der Grund in der Zeile über den Knöpfen.
    | PreviewPauseFailed of categoryId: System.Guid * intent: PauseIntent * message: string

/// Die Vorschau im Dialog "Targets anwenden" mit der Auswahl (budgeting-m3x7f).
type PreviewShown = {
    /// Die Vorschau des Servers mit allen Zeilen.
    Shown: TargetPreview
    /// Sie wurde neu geladen, weil sich der Stand beim Übernehmen geändert hatte (es wurde nichts geschrieben).
    Changed: bool
    /// Die abgewählten Kategorien. Beim Öffnen leer: alle Zeilen sind gewählt. Nach "Stand hat sich geändert" bleibt die
    /// Abwahl für jede Kategorie, die in der neuen Vorschau noch steht.
    Excluded: Set<System.Guid>
    /// Im Dialog pausierte Kategorien (budgeting-z3we7): verborgen, sie zählen weder in Summe noch beim Anwenden.
    /// `Excluded` bleibt davon unberührt, so kehrt eine Zeile nach Rückgängig mit ihrem Häkchen zurück.
    Paused: Set<System.Guid>
    /// Die zuletzt im Dialog pausierte Zeile, ganz: Name und Zurückholen gehen auch nach "Stand hat sich geändert".
    LastPause: TargetLine option
    PauseCall: PreviewPauseCall
}

/// Warum Übernehmen scheiterte (budgeting-kyxjj). Die beiden Fälle stehen im Dialog verschieden da: rot die Ablehnung,
/// gelb der unklare Ausgang (Styleguide §7.13).
type ApplyFailure =
    /// Der Server lehnte ab, mit Grund. Er prüft vor dem Schreiben (`applyTargetsWith`).
    | ApplyRefused of message: string
    /// Die Antwort fehlt (Transportfehler): ob etwas geschrieben wurde, ist unbekannt. Der Text der Ausnahme
    /// (etwa „Http error (0) from server …“) steht nicht im Dialog, die Zeile nennt einen festen Grund (`ApplyLostText`).
    | ApplyLost

/// Ausgang einer Anwendung im Dialog (budgeting-m3x7f, vorher ein Tupel).
type AppliedTargets = {
    /// Die gesendete Vorschau, nur mit den gewählten Zeilen.
    Sent: TargetPreview
    Report: ApplyReport
    /// "Fehlgeschlagene erneut senden" läuft.
    Retrying: bool
    /// Der Aufruf von "Fehlgeschlagene erneut senden" scheiterte, mit Meldung.
    RetryError: string option
}

/// Stand des Dialogs "Targets anwenden" (budgeting-h2zfn).
type TargetsState =
    | TargetsClosed
    /// Die Vorschau wird geholt.
    | PreviewLoading
    | PreviewFailed of message: string
    /// Die Vorschau steht, mit Auswahl.
    | PreviewReady of PreviewShown
    /// Übernehmen läuft, mit der Vorschau und ihrer Auswahl. Gesendet sind nur die gewählten Zeilen (`selectedPreview`).
    | Applying of PreviewShown
    /// Übernehmen scheiterte: der Server lehnte ab, oder die Antwort fehlt (`ApplyFailure`).
    | ApplyFailed of preview: TargetPreview * failure: ApplyFailure
    /// Ausgang der Anwendung.
    | ApplyDone of AppliedTargets

/// Wie die Leiste Monatserster gerade steht (budgeting-m3x7f). Der Kopfknopf Monatserster überstimmt die Regel, bis die
/// Seite verlassen oder "Ausblenden" gedrückt wird. Er schreibt nichts auf den Server.
type MonthStartToggle =
    /// Die Regel entscheidet (`monthStartStands`).
    | MonthStartByRule
    /// Über den Kopfknopf geöffnet: steht auch ausgeblendet oder fertig.
    | MonthStartOpened
    /// Über den Kopfknopf geschlossen.
    | MonthStartClosed

/// Wo der Auftrag im Tab steht. Ob er läuft, sagt `Model.MoveInFlight`. Eine Absage bei offener Seite steht als rote
/// Zeile über dem Hauptknopf (`SheetLine`, budgeting-kyxjj), die Form merkt sie sich nicht.
type Submission =
    | Editing
    /// Eine Absage kam, während die Seite verlassen war, mit dem Text der Zeile: Sie hält den Tab beim Wiederkommen
    /// einmal fest und steht dann in der Zeile über dem Hauptknopf (`backOnPage`, aufgerufen von `enterPage`). Jede
    /// Änderung der Form und jeder Moduswechsel nimmt sie weg.
    | RejectedAway of string

/// Ein Aufruf aus dem Tab. Liegt auf `Model`, denn er überlebt Kategorie, Monat und Seite: am Tab
/// hing er nur, solange der Tab lebte.
type MoveCall =
    | NoMoveCall
    | MoveCallRunning
    /// Läuft, und die Seite ist verlassen.
    | MoveCallRunningAway

/// Gilt der Monat im Modell als gelesen? Nach einer Bewegung stimmt der Fehlbetrag nicht mehr, bis ein
/// Neu-Lesen gelingt: YNAB rechnet ihn, das Fortschreiben kann es nicht (`withAssigned`).
type MonthFreshness =
    | MonthRead
    | MonthStale
    /// Veraltet, und der Stand kann falsch sein: ein `assignMany` brach ab, ob er schrieb, ist offen (budgeting-tzvbs).
    /// Dann nimmt auch das Feld Zugewiesen nichts an, bis ein Neu-Lesen gelingt.
    | MonthUnclear

/// Die drei Ansichten des Tabs Geld (budgeting-c5w2n).
type MoneyMode =
    | AssignMode
    | TakeMode
    | GiveMode

/// Getippt oder per Schritt entstanden. `Exact` schützt negative Werte davor, als Rechnung zu gelten.
type AssignText =
    | Typed of string
    | Exact of decimal

/// Die Zuweisen-Eingabe. Hält Kategorie und Monat selbst: Sie wird oft erst gespeichert, wenn beide
/// wechseln. Nicht zu verwechseln mit einem Entwurf, das ist eine Reihe von Verschiebungen.
type AssignEntry = {
    CategoryId: System.Guid
    Month: string
    /// Der Stand, zu dem die Rechnung gilt.
    BaseAssigned: decimal
    Text: AssignText
}

/// Holen und Abgeben. X kommt aus `MoneyTabState`, die Richtung aus `Mode`, Beträge aus `Model.Month`.
type TransferForm = {
    /// Die Gegenseite; `None`, solange keine gewählt ist. Sie ist nie vorbelegt.
    Counterpart: MoveSide option
    /// Eingabe im Betragsfeld; `None`, solange nichts getippt wurde: dann gilt die Vorbelegung
    /// aus dem aktuellen Monat.
    AmountInput: string option
    PickerOpen: bool
    Submission: Submission
}

/// Entwurfszustand des Tabs Geld, Schlüssel Kategorie und Monat (`syncMoneyTab`).
type MoneyTabState = {
    CategoryId: System.Guid
    Month: string
    Mode: MoneyMode
    Entry: AssignEntry option
    Transfer: TransferForm
}

type AssignWriteState =
    | WriteWaiting
    | WriteRunning

/// Eine gespeicherte Zuweisung in der Schlange (ADR 0078 Punkt 5).
type AssignWrite = {
    CategoryId: System.Guid
    Month: string
    Assigned: Money
    State: AssignWriteState
}

/// Läuft "Erneut senden" für eine Verschiebung gerade?
type MoveRetryState =
    | RetryReady
    | RetryRunning

/// Eine Verschiebung mit fehlgeschlagener Zeile. Bleibt auf der Seite sichtbar, auch wenn die Zeile im Sheet weg
/// ist, bis nichts mehr offen ist.
type OpenMoveRetry = {
    ApplicationId: string
    /// "Nicht vollständig verschoben" oder "Nicht zugewiesen".
    Headline: string
    /// Der Monat der Verschiebung, etwa "Oktober 2026": der Hinweis steht auch in anderen Monaten da.
    MonthLabel: string
    Summary: string
    Reason: string
    State: MoveRetryState
    /// Kategorie und Monat, wenn eine Zeile zugewiesen werden sollte: Eine neuere Zuweisung ersetzt
    /// den Eintrag. Eine Verschiebung hat keinen.
    AssignTarget: (System.Guid * string) option
}

/// Der Aufruf Target pausieren oder Pause aufheben (budgeting-t6p8z). Trägt Kategorie und Monat: die
/// Antwort wirkt nur auf sie, auch wenn inzwischen eine andere Kategorie oder ein anderer Monat gezeigt
/// wird. Er sperrt weder Auswahl noch Monatswechsel.
type PauseCall =
    | PauseIdle
    /// `generation` ist `MonthGeneration` beim Start: hat sie sich bis zur Antwort geändert, kann ein
    /// Lesen des Monats die Pause verpasst haben (budgeting-r3wq8).
    | PauseRunning of categoryId: System.Guid * month: string * generation: int

/// Wo ein Target-Aufruf ausgelöst wurde (budgeting-q4v8n): nur das Formular der Herkunft nimmt die Antwort
/// ein, nur ihr Knopf dreht.
type TargetOrigin =
    /// Das Formular im Tab Target.
    | FromTargetTab
    /// "<Betrag> übernehmen" an einer Zeile der Seite Targets prüfen.
    | FromCheckRow
    /// Das Formular im Panel der Seite Targets prüfen ("Anpassen …").
    | FromCheckPanel

/// Der Aufruf Target ändern oder entfernen. Trägt Kategorie, Monat und Herkunft: die Antwort wirkt nur auf
/// Kategorie und Monat, ins Formular kommt sie nur bei der Herkunft. Er sperrt weder Auswahl noch
/// Monatswechsel. Es läuft höchstens einer, für Tab und Seite Targets prüfen gemeinsam (budgeting-n7h3x).
type TargetCall =
    | TargetIdle
    | TargetSaving of categoryId: System.Guid * month: string * action: TargetAction * origin: TargetOrigin

/// Der einmalige Lauf "Targets nach YNAB schreiben" im Menü ⋮ (budgeting-e2z7v).
type TargetsToYnabRun =
    | TargetsToYnabClosed
    /// Die Bestätigung steht offen.
    | TargetsToYnabAsking
    | TargetsToYnabRunning
    | TargetsToYnabDone of TargetsToYnabReport
    | TargetsToYnabFailed of message: string

/// Der Filter nach Art in der allgemeinen Historie (budgeting-h7q4v).
type RunFilter =
    | AllRuns
    | RunsOf of HistoryOrigin
    /// Target-Änderungen und Pausen zusammen, keine Durchläufe (budgeting-r5h2n).
    | TargetChanges

/// Die allgemeine Historie `#/budget/history`. Liegt auf der Budget-Seite, damit die Rückkehr den
/// Monat behält.
type GeneralHistory = {
    /// Die Zeilen, einmal je Laden aus den Einträgen gebildet (`generalHistoryRows`), neueste zuerst: Durchläufe,
    /// Pausen und Target-Änderungen (budgeting-r5h2n).
    Rows: RemoteData<GeneralHistoryRow list>
    Filter: RunFilter
    /// Die kurze Auswahl „Historie zeigen“ hinter dem Feld „Zeigen“ steht offen (budgeting-yarty).
    FilterChoiceOpen: bool
    /// Die aufgeklappten Durchläufe Targets anwenden.
    Expanded: Set<System.Guid>
    /// Über den Knopf Historie geöffnet: die Rückkehr zur Budget-Seite behält Monat und Auswahl.
    ReturnPending: bool
    /// Zählt je Betreten und je "Wiederholen" hoch. Eine Antwort mit fremder Generation ist überholt und
    /// wird verworfen (budgeting-c6vn4, A1; Vorbild `HistoryGeneration`).
    Generation: int
}

/// Ton der Zeile im Sheet (Regel R3, ADR 0098, budgeting-gtrgk): ✓ grün, ! gelb, ! rot.
type SheetLineTone =
    | LineOk
    | LineWarning
    | LineError

/// Der Ton der Zeile als Ton des DS-Bausteins (`Feedback.sheetLine`, `Feedback.sheetLineWrapping`).
let feedbackToneOf (tone: SheetLineTone) : Feedback.Tone =
    match tone with
    | LineOk -> Feedback.Tone.Ok
    | LineWarning -> Feedback.Tone.Warning
    | LineError -> Feedback.Tone.Error

/// Eine Verschiebung aus dem Tab, wie sie gesendet wurde: Monat und Auftrag (budgeting-y1kkr, ADR 0099). Quelle für
/// „Rückgängig“; der Client rechnet sie nicht aus dem Bericht zurück, der Zu verteilen nur am Vorzeichen erkennt.
type SentMove = { Month: string; Request: MoveRequest }

/// Welcher Knopf im Tab Geld einen Auftrag hinausschickte (budgeting-kyxjj): nur er dreht, solange der Aufruf läuft.
/// Steht im Zustand, weil der Modus während des Laufs wechseln kann.
type MoveButton =
    /// „Fehlbetrag zuweisen“.
    | CoverButton
    /// „Holen“ oder „Abgeben“.
    | TransferButton

/// Was der laufende Aufruf aus dem Tab ist (`Model.TabSend`).
type TabSend =
    /// Holen, Abgeben oder der Fehlbetrag-Knopf: ist danach jede Zeile geschrieben, bietet die Zeile „Rückgängig“ an.
    | ForwardMove of button: MoveButton * sent: SentMove
    /// Das Rückgängig selbst. Ein Rückgängig des Rückgängig gibt es nicht.
    | UndoingMove

/// Die eine Meldung im Sheet „Geld“ über dem Hauptknopf (Platz 2 aus ADR 0098). Sie bleibt bis zur nächsten Aktion im
/// Sheet, bis zum Kategorie- oder Monatswechsel oder bis das Sheet schließt; der Wechsel zwischen Zuweisen, Holen und
/// Abgeben beendet sie nicht. Kein ✕, kein Zeitlimit.
type SheetLine = {
    Tone: SheetLineTone
    Text: string
    /// Gruppen-Id einer offenen Verschiebung: rechts steht dann „Erneut senden“.
    Retry: string option
    /// Die Verschiebung, die „Rückgängig“ zurücknimmt (ADR 0099): rechts steht dann „Rückgängig“. Das Angebot lebt nur
    /// in der Zeile und endet mit ihr.
    Undo: SentMove option
}

/// Ein Lesen, das scheiterte, als Zustand der Seite (Hinweis „nicht neu gelesen“, budgeting-gtrgk). Kein Toast: der
/// Hinweis bleibt, bis ein Neu-Lesen gelingt.
type ReadNotice =
    /// Gescheitert, mit Grund.
    | ReadFailed of reason: string
    /// „Neu laden“ läuft; der Grund des letzten Fehlschlags steht weiter da.
    | Rereading of reason: string

/// Das stille Nachziehen mit YNAB nach dem Lesen des Monats (budgeting-ffjk9, ADR 0101 Punkt 6). Nur ein Fehlschlag ist
/// ein Zustand der Seite: der Hinweis „YNAB-Stand von <Uhrzeit>“ (F4), sonst zeigt die Seite nichts.
type YnabSyncState =
    /// Nichts zu zeigen: das Nachziehen läuft, gelang oder lief nicht.
    | SyncQuiet
    /// Das Nachziehen des Monats `month` scheiterte (mit Grund) oder „Neu laden“ daran läuft.
    | SyncFailed of month: string * notice: ReadNotice

/// Hat die Seite seit dem Start des laufenden Nachziehens selbst eine Pause oder ein Target in den geladenen Monat
/// gesetzt, ohne neu zu lesen (`withPause`, `withTarget`)? Dann kann eine Antwort „geändert“ älter sein als diese
/// Änderung: statt sie einzunehmen, liest die Seite still neu (`applyYnabSynced`).
type LocalSinceSync =
    | NoLocalChange
    | LocalChangeSinceSync

/// „Verfügbar“ im Tab Geld leuchtet kurz nach einem Bericht mit geschriebener Zeile (`Feedback.flash`). `Count` zählt
/// jedes Leuchten: das Ende eines älteren nimmt ein neueres nicht ab, und ein neues baut das Element neu auf.
type AvailableFlash = { Count: int; On: bool }

/// Die Rückmeldung einer Target-Antwort an der Zeile ihrer Kategorie auf der Seite Targets prüfen (Regel R3, ADR 0098,
/// budgeting-sx9v5). Sie bleibt bis zur nächsten Aktion auf der Seite (`TargetCheck.endsCheckNote`).
type CheckRowNote = {
    CategoryId: System.Guid
    Tone: SheetLineTone
    /// Der Satz in der Zeile, ohne Namen („Target jetzt 175 € monatlich“).
    Text: string
    /// Der Name der Kategorie für die schmale Zeile am bisherigen Platz, leer, wenn die Prüfung gerade lud.
    Name: string
    /// Gruppe und Platz der Zeile vor der Antwort. Steht die Kategorie danach in einer anderen Gruppe, steht die
    /// Rückmeldung an diesem Platz als schmale Zeile mit Namen. `None`: die Prüfung lud gerade.
    From: (CheckGroup * int) option
}

/// Die Seite Targets prüfen `#/budget/target-check` (budgeting-q4v8n, ADR 0082). Liegt auf der Budget-Seite
/// wie `GeneralHistory`, damit die Rückkehr Monat und Auswahl behält.
type TargetCheckPage = {
    /// Die Rohdaten des laufenden Monats. Eingeordnet wird beim Rendern mit `targetCheckGroups`.
    Data: RemoteData<TargetCheckData>
    /// Die aufgeklappten Gruppen (budgeting-c4ve4). Beim Betreten alle außer "Passt".
    OpenGroups: Set<CheckGroup>
    /// Das Formular von "Anpassen …", `None`: das Panel ist zu. Hält Kategorie und Monat der Zeile.
    Panel: TargetForm option
    /// Über den Knopf "Targets prüfen" geöffnet: die Rückkehr zur Budget-Seite behält Monat und Auswahl.
    ReturnPending: bool
    /// Zählt je Betreten, je "Wiederholen" und je stillem Neuladen hoch. Eine Antwort mit fremder Generation
    /// ist überholt und wird verworfen (Vorbild `GeneralHistory.Generation`).
    Generation: int
    /// Läuft ein Laden oder stilles Neuladen? Seine Antwort kann älter sein als eine Schreib-Antwort, die vor
    /// ihr kommt; dann lädt die Prüfung noch einmal (`applyCheckAnswered`).
    LoadPending: bool
    /// Die Rückmeldung der letzten Target-Antwort an ihrer Zeile (budgeting-sx9v5).
    Note: CheckRowNote option
    /// Die Zeile der Rückmeldung leuchtet kurz nach einem geschriebenen Target.
    Flash: AvailableFlash
    /// Das stille Neuladen scheiterte: Hinweis oben auf der Seite, bis ein Neu-Lesen gelingt.
    Stale: ReadNotice option
}

/// Filter über der Liste neben der Suche.
type CategoryFilter =
    | AllCategories
    | MissingOnly
    | OverdrawnOnly

/// Ein Eintrag aus „Zu tun“ der Übersicht, mit dem die Seite betreten wird (ledger-s1weh).
type EntryAction =
    /// Das Detail der Kategorie, Tab Geld, Holen; der Betrag ist mit dem Minus vorbelegt.
    | CoverFromOverview of categoryId: System.Guid
    /// Der Dialog Targets anwenden für den laufenden Monat.
    | ApplyTargetsFromOverview
    /// Eine angepinnte Kategorie aus dem Block „Angepinnt“ (budgeting-w9yt4): ihr Detail im Tab Geld.
    | OpenPinnedFromOverview of categoryId: System.Guid
    /// „Kategorie „X“ im Budget ›“ im Detail eines Steckbriefs (factsheets-zpdet): ihr Detail im Tab Geld wie aus Angepinnt.
    | OpenFromFactsheet of categoryId: System.Guid
    /// Zu verteilen ist im Minus (budgeting-q8m4z): das Sheet „Minus ausgleichen“ im laufenden Monat.
    | BalanceFromOverview

/// Der Pin-Knopf im Kopf des Kategorie-Details (budgeting-w9yt4). Die Pins gehören der Übersicht, die Wurzel reicht
/// Stand und Umschalten herein; `None`, solange sie nicht geladen sind (dann fehlt der Knopf).
type InspectorPin = {
    IsPinned: System.Guid -> bool
    /// Umschalten mit der Id der Kategorie, ohne Meldung: der Knopf zeigt den neuen Stand (budgeting-p3sk0).
    Toggle: System.Guid -> unit
}

/// Die Tabs des Inspektors.
type InspectorTab =
    | MoneyTab
    | EntriesTab
    | HistoryTab
    | TargetTab

/// Die Tabs in ihrer Reihenfolge, dieselbe für Leiste und Pfeiltasten.
let inspectorTabs =
    [ "Geld", MoneyTab
      "Buchungen", EntriesTab
      "Historie", HistoryTab
      "Target", TargetTab ]

/// Richtung beim Wechsel der Kategorie ohne Schließen.
type Direction =
    | Previous
    | Next

/// Wo der Fokus steht, wenn eine Pfeiltaste fällt. `TextField` sperrt alle Richtungen,
/// `SearchField` Links und Rechts nur ohne Auswahl.
type KeyFocus =
    | TextField
    | SearchField
    | OtherFocus

/// Was eine Pfeiltaste auf der Budget-Seite auslöst.
type PageKeyAction =
    | StepRow of Direction
    | FirstRow
    | LastRow
    | StepTab of Direction
    /// Esc: der Inspektor schließt.
    | ClosePanelKey
    | LeaveKey


/// Die gewählte Kategorie, der einzige Auswahl-Zustand. Hält nur die Id: Zugewiesen, Aktivität und
/// Verfügbar kommen aus `Model.Month`, also live aus YNAB. Aus der Datenbank kommen die Tab-Daten
/// (Buchungen, Historie), je für Kategorie und gezeigten Monat.
type SelectedCategory = {
    CategoryId: System.Guid
    Entries: RemoteData<CategoryMonthEntry list>
    /// Der Tab Historie (budgeting-dyn8g): Bewegungen und Ausgaben der letzten 6 Monate.
    History: RemoteData<CategoryHistory>
    /// Tipp auf eine Buchung: die Seite ist verlassen, die Auswahl wartet auf die Rückkehr.
    ReturnPending: bool
}

/// Ein laufender Aufruf über `assignMany` („Minus ausgleichen“, „decken“): seine Nummer und der Monat, an den er ging.
/// Bricht er ab, ist nur dieser Monat unklar (`MonthUnclear`).
type AssignManyCall = { Number: int; ForMonth: string }

type Model = {
    /// Laufender Monat, Monatsfenster und Reihenfolge. Je Seitenaufruf gelesen.
    Frame: RemoteData<BudgetFrame>
    /// Der gewählte Monat. `None` heißt laufender Monat: ein offener Tab springt am Monatsersten mit.
    ChosenMonth: string option
    /// Der geladene Monat, Gruppen und Kategorien in Romans Reihenfolge. Beim Blättern bleibt der alte
    /// Monat hier stehen, bis die Antwort kommt (`monthChanging`).
    Month: RemoteData<BudgetMonth>
    /// Der Dialog "Targets anwenden".
    Targets: TargetsState
    /// Suchtext über der Kategorie-Liste (budgeting-rxxb4). Bleibt beim Monatswechsel stehen, wird
    /// nicht gespeichert.
    CategorySearch: string
    /// Filter über der Liste. Bleibt beim Monatswechsel stehen.
    Filter: CategoryFilter
    /// Die zugeklappten Gruppen der Liste, Schlüssel ist der Gruppenname (budgeting-c9z7h). Gilt nur für die Sitzung:
    /// bleibt beim Monatswechsel und beim Verlassen der Seite, ein Neuladen der App klappt alles auf. Steht eine Suche
    /// oder ein Filter, sind alle Gruppen offen (`visibleGroups`), der Zustand bleibt hier.
    CollapsedGroups: Set<string>
    /// Der Filter, mit dem das nächste Betreten der Seite beginnt, etwa „Im Minus“ aus der Übersicht
    /// (design-system-k6kfw). Das Betreten verbraucht ihn.
    EntryFilter: CategoryFilter option
    /// Was das nächste Betreten der Seite tut, sobald der Monat frisch gelesen ist: ein Eintrag aus „Zu tun“ der
    /// Übersicht (ledger-s1weh). Das Betreten verbraucht es.
    EntryAction: EntryAction option
    /// Der Tab Geld der gewählten Kategorie.
    TabMoney: MoneyTabState option
    /// Gespeicherte Zuweisungen: es läuft höchstens eine, die erste (ADR 0078 Punkt 5).
    AssignQueue: AssignWrite list
    /// Der laufende Aufruf aus dem Tab.
    MoveInFlight: MoveCall
    /// Was dieser Aufruf ist, solange er läuft: eine Verschiebung mit ihrem Auftrag oder ein Rückgängig.
    TabSend: TabSend option
    /// Sperrt den Fehlbetrag-Knopf, `MonthUnclear` auch das Feld Zugewiesen.
    Freshness: MonthFreshness
    /// "Zuletzt verwendet" im Picker der Gegenseite.
    RecentCounterparts: RemoteData<System.Guid list>
    /// Zählt die Abfragen von `RecentCounterparts`: eine späte Antwort ersetzt keinen neueren Stand (budgeting-vk926).
    RecentCounterpartsGeneration: int
    /// Verschiebungen, die noch erneut gesendet werden können.
    OpenRetries: OpenMoveRetry list
    /// "Erneut senden" an der Markierung "noch nicht in YNAB" läuft für diese Gruppen-Id, ohne Hinweis in
    /// `OpenRetries` (budgeting-dgrp7).
    WriteBackRetry: string option
    /// Target pausieren oder Pause aufheben.
    PauseCall: PauseCall
    /// Das Formular im Tab Target, nur im laufenden Monat und mit Target (budgeting-k8wq3).
    TargetForm: TargetForm option
    /// Target ändern oder entfernen.
    TargetCall: TargetCall
    /// "Erneut senden" am Hinweis "Nicht in YNAB" des Targets läuft für diese Kategorie (budgeting-e2z7v).
    TargetYnabRetry: System.Guid option
    /// „Erneut senden“ am Target scheiterte für diese Kategorie: der Grund steht rot unter der Markierung
    /// (budgeting-sx9v5).
    TargetRetryFailed: (System.Guid * string) option
    /// Der Target-Wert im Tab Target leuchtet kurz, nachdem „Erneut senden“ gelang.
    TargetFlash: AvailableFlash
    /// Der einmalige Lauf "Targets nach YNAB schreiben" (budgeting-e2z7v).
    TargetsToYnab: TargetsToYnabRun
    /// Die gewählte Kategorie. Filter und Suche wirken nur auf die Liste, sie bleibt gewählt.
    Selected: SelectedCategory option
    /// Der Tab des Inspektors. Bleibt bei Kategorie- und Monatswechsel stehen.
    Tab: InspectorTab
    /// Die allgemeine Historie (budgeting-h7q4v).
    GeneralHistory: GeneralHistory
    /// Die Seite Targets prüfen (budgeting-q4v8n).
    TargetCheck: TargetCheckPage
    /// Zählt die Stände der Buchungen zu Kategorie und Monat: eine späte Antwort zu einem älteren
    /// Stand ersetzt nichts. Jeder Tab hat seine eigene, damit die Historie nach einer Bewegung neu
    /// kommt, ohne laufende Buchungen zu verwerfen (budgeting-x4k7p).
    EntriesGeneration: int
    /// Zählt die Stände der Historie, wie `EntriesGeneration`.
    HistoryGeneration: int
    /// Zählt die Abfragen des Monats: eine späte Antwort ersetzt keinen neueren Stand, auch nicht
    /// bei gleicher Monatswahl (zwei Reloads nach schnellen Verschiebungen, Wechsel A, B, A).
    MonthGeneration: int
    /// Der Kopfknopf Monatserster (budgeting-m3x7f).
    MonthStartToggle: MonthStartToggle
    /// Monate, in denen "Ausblenden" auf dieser Seite gedrückt wurde. Dazu kommen die aus dem Rahmen
    /// (`BudgetFrame.MonthStartHidden`), gespeichert auf dem Server.
    MonthStartHidden: Set<string>
    /// Die Rohdaten von Targets prüfen für das Feld Targets prüfen der Leiste, im Hintergrund je Betreten der Seite
    /// geladen. Ein Fehler macht nur das Feld leer.
    MonthStartCheck: RemoteData<TargetCheckData>
    /// Zählt die Abfragen von `MonthStartCheck`: eine späte Antwort ersetzt keinen neueren Stand.
    MonthStartCheckGeneration: int
    /// Zählt das Öffnen der Vorschau von Targets anwenden (budgeting-gvajj): nur die Antwort der jüngsten Öffnung
    /// füllt den Dialog.
    TargetsPreviewGeneration: int
    /// Das Menü ⋮ im Seitenkopf ist offen (budgeting-pscgb).
    MenuOpen: bool
    /// Die Seite Kategorien `#/budget/categories` (budgeting-pscgb). Liegt auf der Budget-Seite wie
    /// `GeneralHistory`.
    CategoryAdmin: Components.Budget.Categories.Model
    /// Die Zeile im Sheet über dem Hauptknopf (budgeting-gtrgk).
    SheetLine: SheetLine option
    /// „Verfügbar“ leuchtet im Tab Geld.
    AvailableFlash: AvailableFlash
    /// Das stille Neu-Lesen der Beträge scheiterte: Hinweis unter „Zu verteilen“.
    StaleAmounts: ReadNotice option
    /// Das Lesen der Monate (Rahmen) scheiterte, der alte Rahmen blieb: derselbe Hinweis.
    StaleMonths: ReadNotice option
    /// Das stille Nachladen der Historie scheiterte: Hinweis oben im Tab Historie.
    StaleHistory: ReadNotice option
    /// Das stille Nachziehen mit YNAB (budgeting-ffjk9): scheiterte es, steht der Hinweis „YNAB-Stand von <Uhrzeit>“.
    YnabSync: YnabSyncState
    /// Eigene Änderung seit dem Start des Nachziehens (`LocalSinceSync`).
    LocalSinceSync: LocalSinceSync
    /// Das Sheet „Minus ausgleichen“ (budgeting-q8m4z), am PC das Panel an der Stelle des Inspektors. `None`: zu.
    Balance: Components.Budget.Balance.BalanceSheet option
    /// Die Nummer des letzten Aufrufs im Sheet „Minus ausgleichen“. Sie zählt über Schließen und Öffnen hinweg, so
    /// gilt eine Antwort nur ihrem Aufruf, nicht einem neuen Lauf im selben Monat.
    BalanceCalls: int
    /// Der laufende Aufruf des Sheets „Minus ausgleichen“ (Zurücknehmen, „Erneut senden“, Rückgängig), über Schließen und
    /// Öffnen hinweg; `None`, wenn keiner läuft. Sperrt das Feld Zugewiesen und jede andere Bewegung (`Moves.moveGate`).
    BalancePending: AssignManyCall option
    /// Die Erklärung zur Überziehung (budgeting-hv4t8), am PC ein Popover unter dem Knopf, am Handy ein Sheet. `None`: zu.
    Explanation: Components.Budget.Overspent.ExplanationState option
    /// Die Nummer des letzten Aufrufs von „decken“ und seinem Rückgängig, über Schließen und Öffnen hinweg.
    CoverCalls: int
    /// Der laufende Aufruf von „decken“ oder seinem Rückgängig, über Schließen und Öffnen der Erklärung hinweg; `None`,
    /// wenn keiner läuft. Solange einer läuft, deckt die Erklärung nicht (`Month.explanationCoverMonth`), und Feld und andere
    /// Bewegungen sind gesperrt wie bei `BalancePending`.
    CoverPending: AssignManyCall option
    /// BB läuft ohne YNAB (ynab-sync-hvgyk): der Root setzt es aus seinen Einstellungen (`WithoutYnabSince`), vor dem
    /// Laden und nach einem Ladefehler `false`. Seite, Historie und Kategorien blenden damit ihre YNAB-Texte aus.
    WithoutYnab: bool
}

type Msg =
    /// Die Seite wird betreten: Rahmen und Monat holen, bei erhaltener Seite nur den Monat (`KeptPage`).
    | PageEntered
    /// Rahmen und Monat (neu) holen: "Wiederholen".
    | Load
    /// Antwort auf den Rahmen. Danach kommt der Monat.
    | FrameLoaded of Result<BudgetFrame, string>
    /// Antwort des stillen Nachlesens, wenn das Fenster gewachsen sein kann.
    | FrameRefreshed of Result<BudgetFrame, string>
    /// `‹ ›` oder der Monatsname.
    | SelectMonth of month: string
    /// Antwort auf eine Abfrage des Monats, mit ihrer Generation.
    | Loaded of generation: int * Result<BudgetMonth, string>
    /// Antwort des stillen Neu-Lesens nach einer Bewegung oder Zuweisung.
    | Reloaded of generation: int * Result<BudgetMonth, string>
    /// Feld Targets anwenden der Leiste, oder "Wiederholen" nach gescheiterter Vorschau: Vorschau öffnen.
    | OpenTargets
    /// Die Checkbox einer Zeile der Vorschau: ab- oder wieder anwählen (budgeting-m3x7f).
    | ToggleTargetLine of categoryId: System.Guid
    /// Das Pause-Symbol einer Zeile der Vorschau: das Target der Kategorie für den Monat der Vorschau pausieren
    /// (budgeting-z3we7).
    | PausePreviewLine of categoryId: System.Guid
    /// "Rückgängig" (und "Erneut") in der Zeile über den Knöpfen: die zuletzt pausierte Kategorie wieder aufheben.
    | UndoPreviewPause
    /// Antwort auf Pausieren oder Aufheben aus der Vorschau, mit der Öffnung (`TargetsPreviewGeneration`), Monat,
    /// Kategorie und Absicht des Aufrufs.
    | PreviewPauseAnswered of
        generation: int * month: string * categoryId: System.Guid * intent: PauseIntent * Result<PauseSource option, string>
    /// Der Aufruf aus der Vorschau brach ab: ob er gespeichert ist, ist unbekannt.
    | PreviewPauseCallLost of generation: int * month: string * categoryId: System.Guid * intent: PauseIntent * message: string
    /// Der Kopfknopf Monatserster: die Leiste öffnen oder schließen (budgeting-m3x7f).
    | ToggleMonthStart
    /// "Ausblenden" an der Leiste: für den gezeigten Monat ausblenden, auf dem Server gespeichert.
    | HideMonthStart
    /// Antwort auf das Speichern von "Ausblenden".
    | MonthStartHideAnswered of Result<unit, string>
    /// Antwort des stillen Nachziehens (budgeting-ffjk9), mit der Generation und dem Monat beim Start.
    | MonthSynced of generation: int * month: string * Result<BudgetMonthSync, string>
    /// „Neu laden“ am Hinweis „YNAB-Stand von <Uhrzeit>“: das Nachziehen noch einmal.
    | RetryYnabSync
    /// Feld Überzogene decken: Filter Überzogen, am PC (`panel`) die erste überzogene Zeile mit Tab Geld.
    | CoverOverdrawn of panel: bool
    /// Antwort auf das Laden der Rohdaten für das Feld Targets prüfen, mit der Generation beim Start.
    | MonthStartCheckLoaded of generation: int * Result<TargetCheckData, string>
    /// Antwort der Vorschau, mit dem Monat, zu dem sie gehört, und der Generation der Öffnung.
    | PreviewLoaded of month: string * generation: int * Result<TargetPreview, string>
    /// "Übernehmen".
    | ConfirmTargets
    /// Antwort des Servers auf "Übernehmen"; `Error` ist eine Ablehnung.
    | TargetsApplied of Result<ApplyResult, string>
    /// Die Antwort auf "Übernehmen" fehlt (Transportfehler, budgeting-kyxjj), mit dem Text der Ausnahme.
    | TargetsApplyLost of message: string
    /// "Fehlgeschlagene erneut senden".
    | RetryFailed
    | TargetsRetried of Result<ApplyReport, string>
    /// "Abbrechen" oder "Schließen".
    | CloseTargets
    /// Eingabe im Suchfeld über der Kategorie-Liste.
    | CategorySearchChanged of string
    /// Das ✕ im Suchfeld.
    | ClearCategorySearch
    /// Alle, Fehlt oder Überzogen.
    | SelectFilter of CategoryFilter
    /// Klick oder Tipp auf einen Gruppenkopf der Liste: klappt die Gruppe zu oder auf (budgeting-c9z7h).
    | ToggleGroup of name: string
    /// Die Seite wird gleich mit diesem Filter betreten (Übersicht, „Im Minus“).
    | EnterWithFilter of CategoryFilter
    /// Die Seite wird gleich für einen Eintrag aus „Zu tun“ betreten (ledger-s1weh).
    | EnterWithAction of EntryAction
    /// Der Umschalter Zuweisen, Holen, Abgeben.
    | SwitchMoneyMode of MoneyMode
    /// Eingabe im Feld Zugewiesen.
    | AssignTextChanged of string
    /// Ein Schritt am Handy, -50 bis +50.
    | AssignStepped of decimal
    /// Enter oder Fokus weg im Feld Zugewiesen.
    | AssignFieldLeft
    /// Esc im Feld Zugewiesen.
    | AssignDiscarded
    /// Der Fehlbetrag-Knopf.
    | CoverMissing
    /// Antwort auf die laufende Zuweisung der Schlange. `Error` heißt: nichts geschrieben.
    | AssignAnswered of Result<ApplyReport, string>
    /// Der Aufruf selbst brach ab: ob zugewiesen wurde, ist unbekannt.
    | AssignCallLost of string
    | TransferAmountChanged of string
    /// Esc im Betragsfeld: zurück zur Vorbelegung.
    | TransferAmountReset
    | OpenPicker
    | ClosePicker
    | PickCounterpart of MoveSide
    | RecentCounterpartsLoaded of generation: int * Result<System.Guid list, string>
    /// Der Knopf in Holen und Abgeben.
    | ConfirmTransfer
    /// Antwort des Servers. `Error` heißt: nichts geschrieben.
    | MoveAnswered of Result<ApplyReport, string>
    /// Der Aufruf selbst brach ab: ob etwas geschrieben wurde, ist unbekannt.
    | MoveCallLost of string
    /// "Erneut senden" an der Zeile im Sheet, am Hinweis auf der Seite oder an der Markierung "noch nicht in YNAB" einer
    /// Kategorie (budgeting-dgrp7): die Gruppen-Id der fehlgeschlagenen oder offenen Rückschreibung.
    | RetryMove of applicationId: string
    | MoveRetried of applicationId: string * Result<ApplyReport, string>
    /// „Rückgängig“ an der Zeile im Sheet (budgeting-y1kkr, ADR 0099): die Verschiebung der Zeile in die Gegenrichtung.
    | UndoMove
    /// Eine Kategorie wählen: Pfeiltasten, Rückweg aus dem Kassenbuch, „Überzogene decken“. Dieselbe Id ändert nichts.
    | SelectCategory of System.Guid
    /// Klick auf eine Zeile der Liste (budgeting-me13q): eine andere Zeile wählt sie, die schon gewählte wählt ab und
    /// geht denselben Weg wie `CloseInspector` (`Inspector.rowClickMsg`).
    | CategoryRowClicked of System.Guid
    /// Klick auf eine Kategorie in „Braucht dich“ im Panel ohne Auswahl (budgeting-me13q,
    /// `PanelOverview.selectNeedsYouCategory`).
    | NeedsYouCategoryClicked of System.Guid
    /// `˄ ˅` im Sheet.
    | StepCategory of Direction
    /// Pfeiltaste am PC, seitenweit.
    | PageKeyPressed of PageKeyAction
    /// Das Sheet schließen.
    | CloseInspector
    | SelectInspectorTab of InspectorTab
    /// Die Route der Buchung wurde nicht per Zurück verlassen: die Auswahl wartet nicht mehr.
    | ReturnAbandoned
    /// Die Budget-Seite wird verlassen: eine offene Zuweisen-Eingabe ginge sonst verloren.
    | PageLeft
    /// Der Knopf Historie im Seitenkopf (budgeting-h7q4v).
    | OpenGeneralHistory
    /// Die Seite `#/budget/history` wird betreten: die Bewegungen holen.
    | GeneralHistoryEntered
    /// "Wiederholen" nach einem Fehler: nur neu laden, Filter und Aufklappen bleiben (budgeting-c6vn4, A2).
    | RetryGeneralHistory
    /// Die Antwort, mit der Generation beim Start des Ladens.
    | GeneralHistoryLoaded of generation: int * Result<HistoryEntry list, string>
    /// Das Feld „Zeigen“ öffnet die Auswahl „Historie zeigen“ (budgeting-yarty).
    | OpenRunFilterChoice
    /// Die Auswahl schließt ohne Wahl (Schließen, Esc, Tipp daneben).
    | CloseRunFilterChoice
    /// Eine Art in der Auswahl gewählt: sie schließt und filtert.
    | SelectRunFilter of RunFilter
    /// Tipp auf einen Durchlauf Targets anwenden: auf- oder zuklappen.
    | ToggleRun of System.Guid
    /// Der Knopf Zurück der Historie.
    | LeaveGeneralHistory
    /// Die Historie wurde auf eine andere Seite als die Budget-Seite verlassen: keine Rückkehr.
    | GeneralHistoryAbandoned
    /// Die Buchungen (neu) holen: "Wiederholen".
    | LoadCategoryEntries
    | CategoryEntriesLoaded of generation: int * Result<CategoryMonthEntry list, string>
    /// Die Historie (neu) holen: "Wiederholen".
    | LoadCategoryHistory
    | CategoryHistoryLoaded of generation: int * Result<CategoryHistory, string>
    /// Antwort des stillen Nachladens der Historie nach einer Bewegung: die geladene Historie blieb
    /// stehen, ein Fehler wird zum Warn-Toast.
    | CategoryHistoryReloaded of generation: int * Result<CategoryHistory, string>
    /// Tipp auf eine Buchung im Tab Buchungen: ins Kassenbuch springen.
    | OpenEntryInLedger of System.Guid
    /// Der Knopf "Target pausieren" oder "Pause aufheben".
    | SetTargetPause of PauseIntent
    /// Antwort auf Pausieren oder Aufheben, mit Kategorie und Monat des Aufrufs. `Error` ist die echte
    /// Ablehnung des Servers.
    | TargetPauseAnswered of categoryId: System.Guid * month: string * Result<PauseSource option, string>
    /// Der Aufruf selbst brach ab: ob die Pause gespeichert ist, ist unbekannt (Vorbild `MoveCallLost`).
    | TargetPauseCallLost of categoryId: System.Guid * month: string * message: string
    /// Eingabe im Betragsfeld des Tabs Target.
    | TargetAmountChanged of string
    /// Eingabe im Datumsfeld des Tabs Target.
    | TargetDateChanged of DateField.DateEntry
    /// Rhythmus im `Segmented` gewählt (budgeting-xp46a).
    | TargetRhythmChanged of TargetFrequency
    /// „Zurücklegen“ oder „Auffüllen bis“ im Feld „Ansparen“ gewählt (budgeting-m4r3z).
    | TargetSetAsideChanged of SetAsideChoice
    /// Wochentag eines wöchentlichen Targets gewählt, 0 Sonntag bis 6 Samstag (budgeting-eh8xe).
    | TargetWeekdayChanged of int
    /// Tipp auf das Feld Wochentag: die kurze Auswahl öffnen (budgeting-h2brj).
    | OpenTargetWeekdayChoice
    /// Esc, „Zurück“ oder Schließen in der Auswahl des Wochentags: zu, ohne Wahl.
    | CloseTargetWeekdayChoice
    /// Die Warnung vor dem Wechsel der Art bestätigt: jetzt senden.
    | ConfirmTargetChange
    /// Die Warnung abgebrochen: nichts gesendet, die Eingabe bleibt.
    | CancelTargetChange
    /// Der Knopf "Target speichern".
    | SaveTarget
    /// Der Knopf "Target entfernen": die Bestätigung öffnen.
    | AskRemoveTarget
    /// Entfernen bestätigt.
    | ConfirmRemoveTarget
    /// Entfernen abgebrochen.
    | CancelRemoveTarget
    /// Antwort auf Ändern oder Entfernen, mit Kategorie und Monat des Aufrufs.
    | TargetChangeAnswered of categoryId: System.Guid * month: string * Result<TargetChangeResult, string>
    /// Der Aufruf von Target ändern brach auch im zweiten Versuch ab: ob das Target gespeichert ist, ist
    /// unbekannt (budgeting-eh8xe, Vorbild `TargetPauseCallLost`).
    | TargetChangeCallLost of categoryId: System.Guid * month: string * message: string
    /// Das Feld Targets prüfen der Leiste (budgeting-m3x7f, vorher ein Knopf im Seitenkopf).
    | OpenTargetCheck
    /// Die Seite `#/budget/target-check` wird betreten: die Rohdaten holen.
    | TargetCheckEntered
    /// "Wiederholen" nach einem Fehler: nur neu laden, das Aufklappen bleibt.
    | RetryTargetCheck
    /// Die Antwort, mit der Generation beim Start des Ladens.
    | TargetCheckLoaded of generation: int * Result<TargetCheckData, string>
    /// Antwort des stillen Neuladens nach einem abgebrochenen Aufruf: die Liste blieb stehen.
    | TargetCheckReloaded of generation: int * Result<TargetCheckData, string>
    /// Tipp auf den Kopf einer Gruppe: auf- oder zuklappen (budgeting-c4ve4).
    | ToggleCheckGroup of CheckGroup
    /// Der Knopf Zurück der Seite Targets prüfen.
    | LeaveTargetCheck
    /// Die Seite Targets prüfen wurde auf eine andere Seite als die Budget-Seite verlassen: keine Rückkehr.
    | TargetCheckAbandoned
    /// "<Betrag> übernehmen" an einer Zeile.
    | TakeSuggestion of categoryId: System.Guid
    /// "Anpassen …" an einer Zeile: das Panel öffnen oder seinen Inhalt ersetzen.
    | AdjustTarget of categoryId: System.Guid
    /// "Abbrechen" im Panel oder das Sheet schließen: zu, ohne Senden.
    | CloseCheckPanel
    /// Eingaben und Knöpfe im Panel, wie im Tab Target.
    | CheckAmountChanged of string
    | CheckDateChanged of DateField.DateEntry
    | CheckRhythmChanged of TargetFrequency
    | CheckSetAsideChanged of SetAsideChoice
    | CheckWeekdayChanged of int
    | OpenCheckWeekdayChoice
    | CloseCheckWeekdayChoice
    | SaveCheckTarget
    | ConfirmCheckTargetChange
    | CancelCheckTargetChange
    | AskRemoveCheckTarget
    | ConfirmRemoveCheckTarget
    | CancelRemoveCheckTarget
    /// Der Knopf ⋮ im Seitenkopf: das Menü öffnen oder schließen (budgeting-pscgb).
    | ToggleBudgetMenu
    | CloseBudgetMenu
    /// "Kategorien verwalten" im Menü.
    | OpenCategoryAdmin
    /// "Erneut senden" am Hinweis "Nicht in YNAB" des Targets (budgeting-e2z7v).
    | RetryTargetToYnab of categoryId: System.Guid
    | TargetToYnabRetried of categoryId: System.Guid * Result<unit, string>
    /// "Targets nach YNAB schreiben" im Menü: die Bestätigung öffnen.
    | AskWriteAllTargets
    | ConfirmWriteAllTargets
    | AllTargetsWritten of Result<TargetsToYnabReport, string>
    /// Bestätigung abbrechen oder den Bericht schließen.
    | CloseWriteAllTargets
    /// Nachrichten der Seite Kategorien.
    | CategoryAdminMsg of Components.Budget.Categories.Msg
    /// „Neu laden“ am Hinweis „nicht neu gelesen“ unter „Zu verteilen“: Beträge und, falls offen, Monate neu lesen.
    | RereadStale
    /// „Neu laden“ am Hinweis im Tab Historie.
    | RereadStaleHistory
    /// Das Leuchten von „Verfügbar“ endet, mit seiner Zählung.
    | AvailableFlashEnded of count: int
    /// „Neu laden“ am Hinweis „Prüfung nicht neu gelesen“ auf der Seite Targets prüfen (budgeting-sx9v5).
    | RereadTargetCheck
    /// Das Leuchten der Zeile auf der Seite Targets prüfen endet, mit seiner Zählung.
    | CheckFlashEnded of count: int
    /// Das Leuchten des Target-Werts im Tab Target endet, mit seiner Zählung.
    | TargetFlashEnded of count: int
    /// „Ausgleichen ›“ am Kopf, wenn Zu verteilen im Minus ist (budgeting-q8m4z): das Sheet „Minus ausgleichen“ öffnen.
    | OpenBalance
    /// Nachrichten des Sheets „Minus ausgleichen“.
    | BalanceMsg of Components.Budget.Balance.Msg
    /// Der Knopf zur Überziehung im Kopf (budgeting-hv4t8): öffnet die Erklärung für den gezeigten Monat oder schließt sie.
    | ToggleExplanation
    /// Esc, ✕ oder ein Klick daneben schließt die Erklärung.
    | CloseExplanation
    /// „decken“ und sein Rückgängig in der Erklärung.
    | ExplanationMsg of Components.Budget.Overspent.Msg
    /// Ein Klick auf eine Ursache der Erklärung oder auf „<n> Buchungen ohne Kategorie“ in „Braucht dich“.
    | CauseClicked of Components.Budget.Overspent.CauseTarget
    /// „Zum <Vormonat> ›“ in der Erklärung: schließt sie und wechselt in den Monat.
    | ExplanationGoToMonth of month: string

/// Was die Seite an die App meldet (wie im Kassenbuch).
type ExternalMsg =
    | NoOp
    | ShowToast of string * ToastType
    | ShowToastWithAction of string * ToastType * ToastAction
    /// Eine Meldung mit Ort: bei offenem Sheet die Zeile über dem Hauptknopf, sonst die Leiste (am PC der Toast).
    /// `update` löst sie auf (`routeSheetLine`), die App bekommt sie nie zu sehen.
    | ShowLine of SheetLine
    /// Sprung ins Kassenbuch auf diese Buchung.
    | JumpToEntry of System.Guid
    /// Zur allgemeinen Historie `#/budget/history`.
    | ShowGeneralHistory
    /// Zur Seite Targets prüfen `#/budget/target-check` (budgeting-q4v8n).
    | ShowTargetCheck
    /// Zur Budget-Seite als neuer Eintrag im Browser-Verlauf: die Historie wurde per Link geöffnet.
    | ShowBudgetPage
    /// Ein Schritt zurück im Browser-Verlauf, wie der Zurück-Knopf des Browsers: die Historie kam über den
    /// Knopf Historie, die Budget-Seite liegt direkt davor (budgeting-c6vn4, A9; Vorbild die Rückkehr aus
    /// dem Kassenbuch, `BackToBudget`).
    | StepBackToBudgetPage
    /// Zur Seite Kategorien `#/budget/categories` (budgeting-pscgb).
    | ShowCategoryAdmin
    /// Ins Kassenbuch über alle Konten mit Chip „Ohne Kategorie“ und dem Monat "YYYY-MM-01" (budgeting-hv4t8), Weg wie
    /// „Im Kassenbuch zeigen“ im Report.
    | ShowUncategorizedInLedger of month: string

/// Die Einträge des Menüs ⋮ im Seitenkopf (budgeting-pscgb).
type BudgetMenuEntry =
    | ManageCategories
    | WriteTargetsToYnab

/// Was im Kopf der Budget-Seite zwischen Historie und Monatserster steht. Mit YNAB das Menü ⋮ mit seinen Einträgen.
/// Ohne YNAB (budgeting-px4n7) bliebe dort nur „Kategorien verwalten“, darum steht an der Stelle des Menüs ein Knopf;
/// „Targets nach YNAB schreiben“ fehlt, und mit ihm der Dialog (ynab-sync-hvgyk).
type BudgetHeadAction =
    | ManageCategoriesButton
    | BudgetMenu of BudgetMenuEntry list

let budgetHeadAction (withoutYnab: bool) : BudgetHeadAction =
    if withoutYnab then ManageCategoriesButton else BudgetMenu [ ManageCategories; WriteTargetsToYnab ]

/// Steht „Targets nach YNAB schreiben“ im Kopf? Nur dann gibt es den Dialog dazu.
let offersTargetsToYnab (action: BudgetHeadAction) : bool =
    match action with
    | BudgetMenu entries -> List.contains WriteTargetsToYnab entries
    | ManageCategoriesButton -> false

/// Der Leerzustand eines Monats ohne sichtbare Kategorie; ohne YNAB (ynab-sync-hvgyk) ohne „YNAB liefert“.
let noCategoriesText (withoutYnab: bool) : string =
    if withoutYnab then "Für diesen Monat gibt es keine sichtbaren Kategorien."
    else "YNAB liefert für diesen Monat keine sichtbaren Kategorien."

/// Der Satz, solange „Targets anwenden“ läuft; ohne YNAB (ynab-sync-hvgyk) ohne „nach YNAB“.
let applyingText (withoutYnab: bool) : string =
    if withoutYnab then "Wird angewendet …" else "Schreibe nach YNAB ..."

let init () : Model =
    { Frame = NotAsked
      ChosenMonth = None
      Month = NotAsked
      Targets = TargetsClosed
      CategorySearch = ""
      Filter = AllCategories
      CollapsedGroups = Set.empty
      EntryFilter = None
      EntryAction = None
      TabMoney = None
      AssignQueue = []
      MoveInFlight = NoMoveCall
      TabSend = None
      Freshness = MonthRead
      RecentCounterparts = NotAsked
      RecentCounterpartsGeneration = 0
      OpenRetries = []
      WriteBackRetry = None
      PauseCall = PauseIdle
      TargetForm = None
      TargetCall = TargetIdle
      TargetYnabRetry = None
      TargetRetryFailed = None
      TargetFlash = { Count = 0; On = false }
      TargetsToYnab = TargetsToYnabClosed
      Selected = None
      Tab = MoneyTab
      GeneralHistory = { Rows = NotAsked; Filter = AllRuns; FilterChoiceOpen = false; Expanded = Set.empty; ReturnPending = false; Generation = 0 }
      TargetCheck = { Data = NotAsked; OpenGroups = Set.empty; Panel = None; ReturnPending = false; Generation = 0; LoadPending = false; Note = None; Flash = { Count = 0; On = false }; Stale = None }
      EntriesGeneration = 0
      HistoryGeneration = 0
      MonthGeneration = 0
      MonthStartToggle = MonthStartByRule
      MonthStartHidden = Set.empty
      MonthStartCheck = NotAsked
      MonthStartCheckGeneration = 0
      TargetsPreviewGeneration = 0
      MenuOpen = false
      CategoryAdmin = Components.Budget.Categories.init ()
      SheetLine = None
      AvailableFlash = { Count = 0; On = false }
      StaleAmounts = None
      StaleMonths = None
      StaleHistory = None
      YnabSync = SyncQuiet
      LocalSinceSync = NoLocalChange
      Balance = None
      BalanceCalls = 0
      BalancePending = None
      Explanation = None
      CoverCalls = 0
      CoverPending = None
      WithoutYnab = false }
