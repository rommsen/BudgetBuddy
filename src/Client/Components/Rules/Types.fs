/// Die Seite „Regeln“ unter dem Kassenbuch (categorization-n3sxw, ADR 0087 Punkte 9 und 16): die Regeln nach Kategorie
/// (categorization-k57rh), eine Regel öffnet am PC im Panel, am Handy im Sheet. Regeln sind Zustand, keine Ereignisse
/// (ADR 0083).
module Components.Rules.Types

open System
open Shared.Domain
open Types

/// Was das Formular bearbeitet: eine neue Regel oder eine bestehende.
type Editor =
    | NewRule
    | Editing of Rule

/// Die Eingaben im Formular. `CategoryId = None`: noch keine Kategorie gewählt. `AmountText`: der Betrag ohne Vorzeichen,
/// leer heißt jeder. `TestInput` ist der Text unter „Muster testen“, er wird nicht gespeichert.
type RuleDraft = {
    Name: string
    Pattern: string
    PatternType: PatternType
    TargetField: TargetField
    AmountText: string
    CategoryId: YnabCategoryId option
    Enabled: bool
    TestInput: string
}

module RuleDraft =
    /// Eine neue Regel: Enthält, in Payee & Memo, aktiv.
    let empty : RuleDraft = {
        Name = ""
        Pattern = ""
        PatternType = Contains
        TargetField = Combined
        AmountText = ""
        CategoryId = None
        Enabled = true
        TestInput = ""
    }

    let fromRule (rule: Rule) : RuleDraft = {
        Name = rule.Name
        Pattern = rule.Pattern
        PatternType = rule.PatternType
        TargetField = rule.TargetField
        AmountText = rule.Amount |> Option.map (fun amount -> formatAmountForInput amount.Amount) |> Option.defaultValue ""
        CategoryId = Some rule.CategoryId
        Enabled = rule.Enabled
        TestInput = ""
    }

    /// Eine neue Regel aus einer Buchung (ledger-hg5m5): Name und Muster sind der Payee, Enthält, gesucht im
    /// Payee, dazu die Kategorie der Buchung, falls sie eine eindeutige hat.
    let fromEntry (payee: string) (categoryId: YnabCategoryId option) : RuleDraft =
        let payee = payee.Trim()
        { empty with
            Name = payee
            Pattern = payee
            PatternType = Contains
            TargetField = Payee
            CategoryId = categoryId }

/// Eine Anfrage an `testRule`. Die Antwort trägt sie mit: passt sie nicht mehr zur Eingabe, zählt sie nicht.
type TestRequest = {
    Pattern: string
    PatternType: PatternType
    TargetField: TargetField
    Input: string
}

/// Das Urteil des Servers über das Muster.
type TestVerdict =
    | Matches
    | NoMatch
    /// Das Muster gilt nicht (etwa ein ungültiges Regex): der Grund in Worten, kein „Passt nicht“.
    | PatternFaulty of reason: string
    /// Der Server hat nicht geantwortet: kein Urteil über das Muster.
    | Unreachable
    /// Der Server hat geantwortet, konnte aber nicht prüfen (etwa ein Datenbankfehler): kein Urteil über das Muster.
    | TestFailed of message: string

/// „Muster testen“: ohne Text und Muster gibt es nichts zu prüfen, sonst läuft eine Anfrage oder ihr Urteil steht da.
type PatternTest =
    | NothingToTest
    | Testing of TestRequest
    | Tested of TestRequest * TestVerdict

/// Die Zeile „Greift auf diese Buchung“ unter dem Feld „Muster“, nur im Formular aus einer Buchung (categorization-enp54).
type EntryCheck =
    /// Keine Zeile: Formular der Seite, Buchung ohne Payee und Memo oder kein Muster.
    | NoEntryCheck
    /// Die Prüfung läuft. `previous`: das letzte Urteil (greift oder greift nicht), es bleibt gedämpft stehen, bis die
    /// Antwort kommt; ohne eines steht „Wird geprüft…“.
    | CheckingEntry of request: RulePatternCheck * previous: TestVerdict option
    | EntryChecked of RulePatternCheck * TestVerdict

/// Warum das Speichern scheiterte. Ein ungültiges Muster und ein ungültiger Betrag stehen an ihrem Feld, alles andere im
/// Formular.
type SaveFailure =
    | PatternRejected of reason: string
    | AmountRejected of reason: string
    | SaveRejected of message: string

/// `Saving request`: die Anfrage mit dieser Nummer läuft. Ihre Antwort gilt nur für das Formular, das sie noch trägt;
/// ist es inzwischen geschlossen oder ein anderes, zieht sie nur die Liste nach.
type SaveState =
    | NotSaving
    | Saving of request: int
    | SaveFailed of SaveFailure

module SaveState =
    let isSaving (save: SaveState) = match save with Saving _ -> true | _ -> false

/// Die Hülle, in der das Formular steht: am PC das Panel, das nach dem Speichern die Regel zeigt (§7.6), am Handy
/// das Sheet, das schließt.
type Shell =
    | InPanel
    | InSheet

/// Woher das offene Formular kommt: von der Seite „Regeln“ oder aus einer Buchung im Kassenbuch (ledger-hg5m5).
/// Aus einer Buchung steht es dort, wo die Buchung steht (Detail oder Durchgehen), und führt zu ihr zurück.
type PanelOrigin =
    | FromRulesPage
    | FromEntry of entryId: Guid

/// Die Frage „Welche Regel gewinnt?“ zu einem Paar, das der Server als offen gemeldet hat (ADR 0128 Punkt 6), mit der
/// Antwort aus Sicht der Regel im Formular. `None`: noch nicht beantwortet, nichts ist vorgewählt.
type ConflictQuestion = {
    Collision: RuleCollision
    Answer: PrecedenceOutcome option
}

/// Das offene Formular, am PC im Panel, am Handy im Sheet.
type Panel = {
    Editor: Editor
    Draft: RuleDraft
    Save: SaveState
    Test: PatternTest
    /// Payee, Memo und Betrag der Buchung, aus der das Formular kommt (categorization-enp54), getrennt, wie die Regeln sie
    /// lesen. `None` auf der Seite und bei einer Buchung ohne Payee und Memo.
    Entry: RuleSubject option
    /// Das Urteil des Musters über diese Buchung (categorization-enp54).
    EntryCheck: EntryCheck
    /// Ist die Auswahl der Kategorie offen? Am PC ein Popover, am Handy ersetzt sie den Inhalt des Sheets (§7.15).
    PickerOpen: bool
    /// Die Fragen zum Vorrang, samt den schon gegebenen Antworten: der Server nennt nur die noch offenen Paare, das nächste
    /// Speichern schickt alle Antworten mit.
    Conflicts: ConflictQuestion list
    /// Mit „Umkehren“ gedrehte Vorränge, Teil des Entwurfs. Wer zweimal dreht, steht nicht mehr darin.
    Reversed: PrecedenceAnswer list
    Origin: PanelOrigin
}

/// Wie weit die gelöschte Regel ist (Regel R3, ADR 0098): `deleteRule` läuft, sie ist gelöscht, `restoreRule` läuft
/// oder das Wiederherstellen ist gescheitert (mit Grund).
type RemovedPhase =
    | Removing
    | Removed
    | Restoring
    | RestoreFailed of reason: string

/// Die gelöschte Regel hinterlässt an ihrer Stelle eine Zeile „„Name“ gelöscht“ mit „Rückgängig“, bis zur nächsten
/// Aktion auf der Seite.
type RemovedRule = { Rule: Rule; Phase: RemovedPhase }

/// Ein Fehler an einer Regel, rot unter ihr bis zur nächsten Aktion (etwa „Nicht gelöscht: …“). Steht die Regel nicht
/// (mehr) in der Liste, steht der Satz über der Liste.
type RuleFault = { RuleId: RuleId; Text: string }

type Model = {
    /// Alle Regeln, ohne Reihenfolge: die Liste ordnet sie nach Kategorie (`ByCategory.overview`).
    Rules: RemoteData<Rule list>
    /// Die gespeicherten Vorränge, geladen zusammen mit den Regeln.
    Precedences: RulePrecedence list
    /// Die Treffer je Regel aus dem Kassenbuch. Scheitert nur dieses Lesen, steht die Liste ohne Zahlen da.
    Hits: RemoteData<RuleHits>
    /// Nummer des zuletzt gestarteten Abrufs der Treffer. Nur dessen Antwort zählt. Eigene Nummer, weil eine Änderung an
    /// der Liste (`LoadVersion`) die Treffer nicht überholt.
    HitsRequest: int
    /// Die aufgeklappten Kategorien, beim Betreten der Seite keine.
    OpenCategories: Set<YnabCategoryId>
    /// Die Suche über der Liste, so wie getippt.
    Search: string
    /// In der Suche stehen alle Kategorien offen, außer den hier zugeklappten. Jede neue Suche beginnt leer.
    ClosedInSearch: Set<YnabCategoryId>
    /// Zählt jedes Laden und jede Änderung an der Liste. Eine Ladeantwort mit älterer Version ist überholt und
    /// ersetzt die Liste nicht (Befund `State.fs:52` aus categorization-krscs).
    LoadVersion: int
    /// Die Kategorien für die Auswahl. Sie liest der Root bei jedem Betreten der Seite und bei jedem „Regel anlegen“ an
    /// einer Buchung neu (budgeting-rfa0h); ein vorhandener Stand bleibt bis zur Antwort stehen.
    Categories: RemoteData<YnabCategory list>
    /// Nummer des zuletzt gestarteten Abrufs der Kategorien. Nur dessen Antwort zählt, eine ältere fällt weg.
    CategoriesGeneration: int
    /// Ein `LoadCategories` kam, während die Einstellungen luden oder gescheitert waren: `SettingsLoaded` liest die
    /// Kategorien nach, auch wenn schon ein Stand da ist.
    CategoriesAwaitSettings: bool
    Panel: Panel option
    /// Zählt die Anfragen zum Speichern; die Nummer bindet die Antwort an ihr Formular.
    SaveRequests: int
    /// Die Zeile „gelöscht“ am Platz, höchstens eine: ein zweites Löschen ersetzt sie.
    Removed: RemovedRule option
    /// Ein Fehler an einer Regel, bis zur nächsten Aktion (`isNextAction`).
    Fault: RuleFault option
    /// Das Neuladen ist gescheitert, die Liste steht noch: der Grund für den Hinweis über der Liste, bis ein Laden klappt.
    StaleLoad: string option
    /// Die Regel, die gerade kurz leuchtet (nach Speichern, Anlegen oder Wiederherstellen).
    Flashed: RuleId option
}

type Msg =
    /// Die Seite „Regeln“ ist betreten: alle Kategorien zu, keine Suche, alles neu laden.
    | RulesEntered
    | LoadRules
    | RulesLoaded of version: int * Result<Rule list * RulePrecedence list, string>
    | HitsLoaded of request: int * Result<RuleHits, string>
    | LoadCategories
    | CategoriesLoaded of generation: int * Result<YnabCategory list, YnabError>

    // Liste
    | CategoryToggled of YnabCategoryId
    | SearchEntered of string
    | NewRuleRequested
    /// „Regel anlegen“ an einer Buchung: das Formular, vorbelegt aus Payee und Kategorie der Buchung (ledger-hg5m5).
    /// Memo und Betrag braucht die Zeile „Greift auf diese Buchung“ (categorization-enp54).
    | EntryRuleRequested of entryId: Guid * entry: RuleSubject * categoryId: YnabCategoryId option
    | RuleChosen of RuleId
    /// „Alle in <Kategorie> im Kassenbuch“.
    | CategoryEntriesRequested of YnabCategoryId
    | PanelClosed
    /// Die Seite „Regeln“ ist verlassen: ein offenes Formular schließt.
    | RulesLeft

    // Formular
    | NameEntered of string
    | PatternEntered of string
    | PatternTypeChosen of PatternType
    | TargetFieldChosen of TargetField
    | AmountEntered of string
    /// „Nur bei <Betrag>“ im Formular aus einer Buchung: ihr Betrag steht im Feld.
    | EntryAmountTaken
    | CategoryPickerOpened
    | CategoryPickerClosed
    | CategoryChosen of YnabCategoryId option
    | EnabledSwitched of bool
    | TestInputEntered of string
    | PatternTested of TestRequest * Result<bool, RulesError>
    | PatternTestLost of TestRequest
    | EntryTested of RulePatternCheck * Result<bool, RulesError>
    | EntryTestLost of RulePatternCheck
    /// Die Antwort auf „Welche Regel gewinnt?“ gegen diese Regel.
    | ConflictAnswered of RuleId * PrecedenceOutcome
    /// „Umkehren“ am Vorrang gegen diese Regel.
    | PrecedenceReversed of RuleId
    | CreateRequested of Shell
    /// `origin`: woher das Formular kam. Aus einer Buchung ist die Regel nicht zu sehen, die Meldung geht an die Seite.
    /// `answers`: der mitgeschickte Vorrang, gespeichert, wenn die Regel es ist.
    | RuleCreated of Shell * origin: PanelOrigin * request: int * answers: PrecedenceAnswer list * Result<Rule, RulesError>
    | ChangeRequested of Shell
    /// `ruleId`: die geänderte Regel. Ist ihr Formular schon zu, steht ein Fehler unter ihr.
    | RuleChanged of Shell * ruleId: RuleId * request: int * answers: PrecedenceAnswer list * Result<Rule, RulesError>
    /// Das kurze Leuchten der Regel ist vorbei.
    | FlashEnded of RuleId

    // Löschen mit Rückgängig (Zeile „gelöscht“ am Platz)
    | DeleteRequested
    | RuleDeleted of Rule * Result<unit, RulesError>
    /// „Rückgängig“ bzw. „Erneut“ an der Zeile „gelöscht“: die Regel aus `Model.Removed` kommt zurück.
    | RestoreRequested
    | RuleRestored of Rule * Result<Rule list, RulesError>

/// Was die Regeln dem Root melden. Alles, was man in der Liste sieht, meldet die Seite dort selbst (Regel R3,
/// ADR 0098); an die Seite geht nur, was keinen Ort in der Liste hat (eine Regel aus einer Buchung, eine neue Regel
/// mit geschlossenem Formular).
type ExternalMsg =
    | NoOp
    /// Eine Meldung für den Meldungsplatz der Seite: Ton, Aktion (nie gekürzt), darunter Name oder Grund.
    | ShowFeedback of FeedbackTone * action: string * detail: string option
    /// Das Kassenbuch mit genau dieser Kategorie im Filter zeigen.
    | ShowCategoryEntries of YnabCategoryId
