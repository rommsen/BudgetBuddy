/// Die Steckbriefe (Context `factsheets`, ADR 0116, factsheets-bzan0): Typen, Remoting-Formen und die reine
/// Terminregel für den Kündigungstermin. Ein Steckbrief ist Zustand, kein Ereignis (ADR 0083): Er beschreibt einen
/// Vertrag und bewegt kein Geld. Kategorie und Target liest der Kontext aus `budgeting`, er schreibt dort nichts.
module Shared.Factsheets

open System
open Shared.Domain
open Shared.Budgeting

// ============================================
// Steckbrief
// ============================================

/// Die Art eines Steckbriefs. In dieser Version haben alle Arten dieselben Felder. Bei den vertragsartigen
/// (alle außer `Free`) ist der Anbieter Pflicht.
type FactsheetKind =
    | Insurance
    | Subscription
    | OtherContract
    | Free

/// Ist die Art vertragsartig (Versicherung, Abo, sonstiger Vertrag)? Dann ist der Anbieter Pflicht.
let isContractLike (kind: FactsheetKind) : bool =
    match kind with
    | Insurance
    | Subscription
    | OtherContract -> true
    | Free -> false

/// Der Zustand eines Steckbriefs, von Hand gesetzt. Beim Anlegen ist die Vorgabe `Running` (`newFactsheetSave`).
type FactsheetState =
    | Running
    | Cancelled
    | Ended

/// Die Einheit der Kündigungsfrist.
type NoticeUnit =
    | NoticeDays
    | NoticeWeeks
    | NoticeMonths

/// Die Kündigungsfrist: Zahl und Einheit.
type NoticePeriod = { Count: int; Unit: NoticeUnit }

/// Ein gespeicherter Steckbrief. Alle Felder außer Art und Kategorie dürfen fehlen. „Läuft bis“ ist ein
/// Kalendertag ohne Uhrzeit.
type Factsheet = {
    Id: Guid
    /// Der Anker: die Kategorie aus BBs Kategorienliste (ADR 0111). Eine Kategorie kann mehrere Steckbriefe tragen.
    CategoryId: Guid
    Kind: FactsheetKind
    State: FactsheetState
    Provider: string option
    /// Kunden- oder Vertragsnummer.
    CustomerNumber: string option
    /// „Läuft bis“: das Ende der gespeicherten Periode. Die Terminregel verändert es nie.
    RunsUntil: DateTime option
    /// „Verlängert sich um“ in Monaten.
    RenewsByMonths: int option
    NoticePeriod: NoticePeriod option
    PortalUrl: string option
    CancellationUrl: string option
    /// Unterlagen-Link: der Weg zu den Dokumenten des Vertrags (etwa Paperless), freie Adresse.
    DocumentsUrl: string option
    Note: string option
    /// „Läuft auf“: die Person aus der Personenliste des Kontexts.
    PersonId: Guid option
    CreatedAt: DateTime
    ChangedAt: DateTime
}

/// Welcher Steckbrief gespeichert wird (factsheets-grmc9). Die Id eines neuen Steckbriefs vergibt der Client beim Öffnen
/// des Formulars, so legt ein zweites Speichern nach einer verlorenen Antwort keinen zweiten an.
type FactsheetSaveTarget =
    /// Anlegen unter dieser Id. Gibt es sie schon (die erste Antwort ging verloren), ersetzt der Server den Steckbrief
    /// mit den geschickten Werten; der Zeitpunkt der Anlage bleibt.
    | NewFactsheet of Guid
    /// Einen vorhandenen Steckbrief als Ganzes ersetzen. Gibt es ihn nicht mehr, lehnt der Server ab, statt ihn still
    /// neu anzulegen.
    | ExistingFactsheet of Guid

/// Die Id hinter dem Ziel, ob neu oder vorhanden.
let saveTargetId (target: FactsheetSaveTarget) : Guid =
    match target with
    | NewFactsheet id
    | ExistingFactsheet id -> id

/// Anlegen oder Bearbeiten eines ganzen Steckbriefs (kein Feld-Patch), `Target` sagt welches.
type FactsheetSave = {
    Target: FactsheetSaveTarget
    CategoryId: Guid
    Kind: FactsheetKind
    State: FactsheetState
    Provider: string option
    CustomerNumber: string option
    RunsUntil: DateTime option
    RenewsByMonths: int option
    NoticePeriod: NoticePeriod option
    PortalUrl: string option
    CancellationUrl: string option
    /// Unterlagen-Link: der Weg zu den Dokumenten des Vertrags (etwa Paperless), freie Adresse.
    DocumentsUrl: string option
    Note: string option
    PersonId: Guid option
}

/// Ein leerer Steckbrief an `categoryId` mit dem Ziel `target`: Zustand läuft, alle freien Felder leer.
let newFactsheetSave (target: FactsheetSaveTarget) (categoryId: Guid) (kind: FactsheetKind) : FactsheetSave =
    { Target = target
      CategoryId = categoryId
      Kind = kind
      State = Running
      Provider = None
      CustomerNumber = None
      RunsUntil = None
      RenewsByMonths = None
      NoticePeriod = None
      PortalUrl = None
      CancellationUrl = None
      DocumentsUrl = None
      Note = None
      PersonId = None }

// ============================================
// Personen
// ============================================

/// Eine Person, auf die ein Vertrag läuft. Kein Nutzer: Die Liste hat nichts mit der Anmeldung zu tun.
type Person = { Id: Guid; Name: string; Position: int }

/// Eine Person umbenennen.
type PersonRename = { Id: Guid; Name: string }

// ============================================
// Terminregel
// ============================================

/// Das Ergebnis der Terminregel für einen Steckbrief an einem Tag.
type Deadline =
    /// Kündbar bis `lastDay` (der Tag selbst zählt noch), dann endet der Vertrag am `periodEnd`.
    | CancelBy of periodEnd: DateTime * lastDay: DateTime
    /// Ohne „läuft bis“, mit Frist: jederzeit kündbar, frühestes Ende heute plus Frist.
    | CancelAnytime of earliestEnd: DateTime
    /// Endet von selbst oder ist gekündigt: endet an diesem Tag.
    | EndsOn of DateTime
    /// Das Ende liegt vor heute.
    | ExpiredOn of DateTime
    /// Kein Termin (beendet, oder weder „läuft bis“ noch Frist).
    | NoDeadline

/// Das Ende der Periode `n` (0 ist die gespeicherte): immer vom gespeicherten Datum aus mit n mal der Verlängerung,
/// damit der Tag am Monatsende nicht wandert (31.01. plus ein Monat ist der letzte Tag im Februar, plus zwei Monate
/// der 31.03.).
let periodEnd (runsUntil: DateTime) (renewsByMonths: int) (n: int) : DateTime =
    runsUntil.Date.AddMonths(n * renewsByMonths)

/// Die Nummer der ersten Periode, die am Tag `day` oder später endet (0, wenn `day` nicht nach dem gespeicherten Datum
/// liegt). Jede Periode, die mindestens einen ganzen Monat vor dem Monat von `day` endet, liegt sicher davor: dort
/// beginnt die Suche, damit ein altes Datum keine lange Schleife braucht.
let periodEndingFrom (runsUntil: DateTime) (renewsByMonths: int) (day: DateTime) : int =
    let monthsBefore = (day.Year - runsUntil.Year) * 12 + day.Month - runsUntil.Month
    let rec find (n: int) =
        if periodEnd runsUntil renewsByMonths n >= day.Date then n else find (n + 1)
    find (if monthsBefore > 1 then (monthsBefore - 1) / renewsByMonths else 0)

/// Das Ende der Periode nach der, die am `currentEnd` endet: vom gespeicherten „läuft bis“ aus über die Nummer der
/// Periode (`periodEnd`), damit der Tag am Monatsende nicht wandert (läuft bis 31.01., ein Monat: nach dem 28.02. der
/// 31.03.). „sonst verlängert bis“ im Detail der Seite Steckbriefe.
let nextPeriodEnd (runsUntil: DateTime) (renewsByMonths: int) (currentEnd: DateTime) : DateTime =
    periodEnd runsUntil renewsByMonths (periodEndingFrom runsUntil renewsByMonths currentEnd + 1)

/// Der letzte Tag für die Kündigung zum Ende `periodEnd`: das Ende minus Frist, ohne Frist das Ende selbst.
let lastCancellationDay (periodEnd: DateTime) (notice: NoticePeriod option) : DateTime =
    match notice with
    | None -> periodEnd.Date
    | Some { Count = count; Unit = NoticeDays } -> periodEnd.Date.AddDays(float -count)
    | Some { Count = count; Unit = NoticeWeeks } -> periodEnd.Date.AddDays(float (-7 * count))
    | Some { Count = count; Unit = NoticeMonths } -> periodEnd.Date.AddMonths(-count)

/// Heute plus Frist: das früheste Ende eines jederzeit kündbaren Vertrags.
let private plusNotice (today: DateTime) (notice: NoticePeriod) : DateTime =
    match notice.Unit with
    | NoticeDays -> today.AddDays(float notice.Count)
    | NoticeWeeks -> today.AddDays(float (7 * notice.Count))
    | NoticeMonths -> today.AddMonths(notice.Count)

/// Die Terminregel für einen laufenden Vertrag, rein, `today` als Parameter (Kalendertag in Europe/Berlin):
/// - mit „läuft bis“ und Verlängerung: die erste Periode, deren letzter Kündigungstag heute oder später liegt;
/// - mit „läuft bis“ ohne Verlängerung: endet am Datum, liegt es vor heute, abgelaufen;
/// - ohne „läuft bis“, mit Frist: jederzeit kündbar zu heute plus Frist;
/// - ohne beides: kein Termin.
let runningDeadline
    (today: DateTime)
    (runsUntil: DateTime option)
    (renewsByMonths: int option)
    (notice: NoticePeriod option)
    : Deadline =
    let today = today.Date
    match runsUntil, renewsByMonths, notice with
    | Some until, Some months, _ when months > 0 ->
        let until = until.Date
        // Eine Periode, die vor heute endet, hat ihren Stichtag sicher verpasst: die Suche beginnt bei der ersten, die
        // heute oder später endet.
        let rec find (n: int) =
            let ending = periodEnd until months n
            let lastDay = lastCancellationDay ending notice
            if lastDay >= today then CancelBy (ending, lastDay) else find (n + 1)
        find (periodEndingFrom until months today)
    | Some until, _, _ -> if until.Date >= today then EndsOn until.Date else ExpiredOn until.Date
    | None, _, Some period -> CancelAnytime (plusNotice today period)
    | None, _, None -> NoDeadline

/// Die Terminregel nach Zustand: läuft nach `runningDeadline`; gekündigt endet am „läuft bis“ (vor heute:
/// abgelaufen, ohne Datum kein Termin); beendet hat keinen Termin. Das gespeicherte „läuft bis“ bleibt unverändert.
/// Sie nimmt nur die Felder, die sie braucht: `deadlineOf` ruft sie für einen gespeicherten Steckbrief, die Zeile
/// „Ergibt“ im Formular der Seite (factsheets-rxszj) für die Eingaben beim Tippen. Beide zeigen denselben Termin.
let deadlineFor
    (today: DateTime)
    (state: FactsheetState)
    (runsUntil: DateTime option)
    (renewsByMonths: int option)
    (notice: NoticePeriod option)
    : Deadline =
    match state with
    | Running -> runningDeadline today runsUntil renewsByMonths notice
    | Cancelled ->
        match runsUntil with
        | Some until when until.Date >= today.Date -> EndsOn until.Date
        | Some until -> ExpiredOn until.Date
        | None -> NoDeadline
    | Ended -> NoDeadline

/// Die Terminregel für einen gespeicherten Steckbrief.
let deadlineOf (today: DateTime) (factsheet: Factsheet) : Deadline =
    deadlineFor today factsheet.State factsheet.RunsUntil factsheet.RenewsByMonths factsheet.NoticePeriod

// ============================================
// Lesemodell
// ============================================

/// Das Target der Kategorie, wie die Seite es zeigt: Betrag, Rhythmus und Monatswert (`monthlyValue`). Der Kontext
/// speichert keinen Betrag.
type FactsheetTarget = { Goal: Money; Rhythm: TargetRhythm; MonthlyValue: Money option }

/// Der Zustand der Kategorie, an der ein Steckbrief hängt. Der Steckbrief bleibt in jedem Zustand lesbar.
type AnchorState =
    | Active
    /// In BB deaktiviert, selbst oder über ihre Gruppe.
    | DeactivatedInBb
    /// In YNAB gelöscht, selbst oder über ihre Gruppe.
    | DeletedInYnab
    /// Steht nicht in BBs Kategorienliste.
    | NotInCategoryList

/// Ein Steckbrief für die Seite.
type FactsheetView = {
    Factsheet: Factsheet
    /// Der Name der Kategorie, `None`, wenn sie nicht in BBs Liste steht.
    CategoryName: string option
    GroupName: string option
    Anchor: AnchorState
    /// Das Target der Kategorie im laufenden Monat, `None` ohne Target.
    Target: FactsheetTarget option
    PersonName: string option
    /// Das Ergebnis der Terminregel für heute (Europe/Berlin).
    Deadline: Deadline
    /// Wie viele Steckbriefe an derselben Kategorie hängen (Sammeltopf), mindestens 1.
    FactsheetsOnCategory: int
}

/// Eine aktive Kategorie ohne Steckbrief: im Eingangskorb oder, wenn als „Keiner nötig“ markiert, in dieser Liste.
/// `Target`: das Target der Kategorie im laufenden Monat, `None` ohne Target (factsheets-n5b2z, für den Satz „Betrag
/// und Rhythmus kommen aus dem Target der Kategorie“ im Formular).
type CategoryWithoutFactsheet = { CategoryId: Guid; CategoryName: string; GroupName: string; Target: FactsheetTarget option }

/// Das Lesemodell der Seite Steckbriefe.
type FactsheetOverview = {
    Factsheets: FactsheetView list
    /// Der Eingangskorb: aktive Kategorien ohne Steckbrief, die nicht als „Keiner nötig“ markiert sind.
    CategoriesWithoutFactsheet: CategoryWithoutFactsheet list
    /// Aktive Kategorien ohne Steckbrief, die als „Keiner nötig“ markiert sind (factsheets-aa7y2), zum Zurückholen.
    NoFactsheetNeeded: CategoryWithoutFactsheet list
}

// ============================================
// Meldungen der Prüfung (factsheets-bzan0, geteilt seit factsheets-rxszj)
// ============================================
// Der Server prüft mit `Server.Validation.validateFactsheet` und meldet diese Sätze. Sie stehen hier, damit die Seite
// jeden Satz seinem Feld zuordnen kann (Fehler am Feld, Styleguide §5).

let FactsheetProviderMaxLength = 200
let FactsheetCustomerNumberMaxLength = 200
let FactsheetUrlMaxLength = 2000
let FactsheetNoteMaxLength = 4000
let RenewsByMonthsMax = 120

let FactsheetCategoryUnknownText = "Die Kategorie gibt es in BBs Kategorienliste nicht."
let FactsheetPersonUnknownText = "Die Person gibt es nicht mehr."
let FactsheetCategoryNotAnchorableText = "Diese Kategorie bekommt keinen Steckbrief (intern, „Zuweisen“ oder in YNAB gelöscht)."
let FactsheetProviderRequiredText = "Bei Versicherung, Abo und sonstigem Vertrag ist der Anbieter Pflicht."
let FactsheetProviderTooLongText = $"Der Anbieter hat höchstens {FactsheetProviderMaxLength} Zeichen."
let FactsheetCustomerNumberTooLongText = $"Die Kunden- oder Vertragsnummer hat höchstens {FactsheetCustomerNumberMaxLength} Zeichen."
let FactsheetNoteTooLongText = $"Die Notiz hat höchstens {FactsheetNoteMaxLength} Zeichen."
let FactsheetPortalUrlInvalidText = "Der Portal-Link muss eine vollständige Adresse mit http:// oder https:// sein."
let FactsheetCancellationUrlInvalidText = "Der Kündigungslink muss eine vollständige Adresse mit http:// oder https:// sein."
let FactsheetDocumentsUrlInvalidText = "Der Unterlagen-Link muss eine vollständige Adresse mit http:// oder https:// sein."
let FactsheetPortalUrlTooLongText = $"Der Portal-Link hat höchstens {FactsheetUrlMaxLength} Zeichen."
let FactsheetCancellationUrlTooLongText = $"Der Kündigungslink hat höchstens {FactsheetUrlMaxLength} Zeichen."
let FactsheetDocumentsUrlTooLongText = $"Der Unterlagen-Link hat höchstens {FactsheetUrlMaxLength} Zeichen."
let FactsheetRenewsByMonthsText = $"„Verlängert sich um“ liegt zwischen 1 und {RenewsByMonthsMax} Monaten."
let FactsheetNoticeNotPositiveText = "Die Kündigungsfrist muss größer als 0 sein."
let FactsheetNoticeTooLongText = "Die Kündigungsfrist ist höchstens 24 Monate, 104 Wochen oder 730 Tage."
let FactsheetIdEmptyText = "Der Steckbrief hat keine Id."
let FactsheetRunsUntilOutOfRangeText = "„Läuft bis“ liegt zwischen dem Jahr 1900 und dem Jahr 2999."
