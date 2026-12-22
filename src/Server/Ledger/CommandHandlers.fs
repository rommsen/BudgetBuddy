/// Die Kassenbuch-Befehle: erfassen, ändern, löschen, wiederherstellen.
///
/// Geschrieben wird ausschließlich über `Ledger.Persistence.appendAndApply`, den einen Schreibpfad (ADR 0013, Punkt 5).
/// Den Spiegel-Lauf gibt es seit ledger-wy10y nicht mehr, Push, Rückschreibung und „Erneut senden“ seit ledger-cmd1j
/// (ADR 0119); ihre Ereignisse bleiben lesbar.
module Ledger.CommandHandlers

open System
open Shared.Domain
open Ledger.Events
open Ledger.Domain

/// Das Kern-Persistenz-Modul (Settings, Verbindungen). Alias, weil der einfache Name
/// `Persistence` hier auf `Ledger.Persistence` zeigen wuerde.
module Core = global.Persistence

/// Die Ablehnung einer Buchung, die nicht mehr zählt, mit dem Wort ihres Grunds (`removedRefusal`).
let private refuseRemoved (removal: EntryRemoval) : Async<Result<'T, string>> =
    async { return Error (removedRefusal removal) }

/// Die Schreib-Sperre (ADR 0055, Punkt 6, Nachtrag 2026-11-07): Kassenbuch-Befehle, die ein Ereignis schreiben, laufen
/// nicht ineinander (ledger-kfd5m). Bis ledger-wy10y nahm auch der Spiegel-Lauf diese Sperre, bis ledger-cmd1j pushten die
/// Befehle mit YNAB-Ziel darunter. Ein Befehl wartet höchstens auf einen anderen Befehl. `internal`, damit ein Test die
/// Sperre halten kann (`InternalsVisibleTo "Tests"`).
///
/// Kein Verschachteln: `SemaphoreSlim` ist nicht wiedereintrittsfähig. Kein gesperrter
/// Befehl ruft einen anderen gesperrten Befehl. Bobs `bookingGate` (`BotApi`) wird immer vor dieser Sperre genommen,
/// nie umgekehrt: `bookPreview` hält `bookingGate` und ruft darin `addCashExpense`.
module internal WriteGuard =
    let private gate = new System.Threading.SemaphoreSlim(1, 1)
    let private waiting = ref 0

    /// Wie viele Aufrufe gerade an der Sperre stehen. Damit belegt ein Test, dass ein Aufruf wartet, ohne eine feste
    /// Zeit abzuwarten.
    let waitingCount () : int = System.Threading.Volatile.Read(&waiting.contents)

    /// Führt `work` aus, sobald die Sperre frei ist, und gibt sie danach wieder frei,
    /// auch bei einer Ausnahme.
    let exclusive (work: Async<'a>) : Async<'a> =
        async {
            System.Threading.Interlocked.Increment(&waiting.contents) |> ignore
            do! gate.WaitAsync() |> Async.AwaitTask
            System.Threading.Interlocked.Decrement(&waiting.contents) |> ignore
            try
                return! work
            finally
                gate.Release() |> ignore
        }

// ============================================
// Erfassen und Bob: Buchung ins Kassenbuch (ADR 0021, ADR 0119)
// ============================================

/// Die Eingabe einer erfassten Buchung (Neue Buchung oder Bob): Kassenbuch-Konto, Betrag, Payee, Memo, Kategorie. Das
/// Konto aufzulösen ist Sache des Aufrufers (`Server.Api`, `Server.BotApi`).
type CashExpenseInput = {
    AccountId: LedgerAccountId
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Category: CategoryRef option
}

/// Schreibt die Kassenbuch-Buchung (`CashExpenseAdded`, Actor `actor`: `UserInBb` für "Neue Buchung", `Bob` für die
/// `/bot/`-Schnittstelle, ADR 0066), ohne `import_id` (ADR 0004 Nachtrag 2026-11-13, ledger-ay81j). Seit ledger-cmd1j
/// geht nichts mehr nach YNAB (ADR 0119): kein Push, kein Fehlschlag-Ereignis, das Ergebnis ist die `entryId`.
///
/// Die Ereignisse laufen unter der Schreib-Sperre (`WriteGuard`, ledger-kfd5m). `now` kommt von außen, damit der
/// Ablauf ohne Uhr testbar ist.
///
/// Die `entryId` legt der Aufrufer vorab fest ("Neue Buchung" mit `newEntryId ()`, die Bot-Schnittstelle je Vorschau,
/// ledger-z71ka). So kann ein Aufrufer nach einem Abbruch im Kassenbuch nachsehen, ob die Buchung schon steht.
///
/// `followUps` (ledger-at63w): Ereignisse, die mit `CashExpenseAdded` im selben Schritt stehen, etwa
/// `EntryTransferTargetSetInBb` für eine erfasste Buchung auf ein anderes Konto. `pairEventsOf` (ledger-g6x1m):
/// Ereignisse an anderen Buchungen im selben Anhängen, aus dem Stand der neuen Buchung nach den Folge-Ereignissen, etwa
/// die Gegenbuchung eines Übertrags (`transferPairEvents`).
let private addCashExpenseWith
    (followUps: LedgerEventBody list)
    (pairEventsOf: Entry -> LedgerEvent list)
    (actor: Actor)
    (now: DateTime)
    (entryId: EntryId)
    (input: CashExpenseInput)
    : Async<EntryId> =
    WriteGuard.exclusive (
        async {
            let cashExpenseAdded = {
                EntryId = entryId
                OccurredAt = now
                Actor = actor
                Body =
                    CashExpenseAdded {
                        AccountId = input.AccountId
                        Date = input.Date
                        Amount = input.Amount
                        Payee = input.Payee
                        Memo = input.Memo
                        Category = input.Category
                        // Manuelle Eintraege sind immer uncleared (ADR 0004, Punkt 4).
                        Cleared = Uncleared
                        // Eine erfasste Buchung ist unbestätigt (ADR 0032).
                        Approved = false
                        // In BB erfasst: ohne `import_id` (ADR 0004 Nachtrag 2026-11-13, ledger-ay81j).
                        ImportId = None
                    }
            }
            let followUpEvents =
                followUps |> List.map (fun body -> { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body })
            let ownEvents = cashExpenseAdded :: followUpEvents
            let pairEvents =
                match replay ownEvents with
                | Some entry -> pairEventsOf entry
                | None -> []
            do! Ledger.Persistence.appendAndApply (ownEvents @ pairEvents)
            return entryId
        }
    )

/// Die Barbuchung ohne Folge-Ereignisse (Bob). "Neue Buchung" nimmt `addCashExpenseWith`. Schreibt nur
/// `CashExpenseAdded` (ADR 0119 Punkt 5).
let addCashExpense (actor: Actor) (now: DateTime) (entryId: EntryId) (input: CashExpenseInput) : Async<EntryId> =
    addCashExpenseWith [] (fun _ -> []) actor now entryId input

// ============================================
// Barbuchung: Befehl für Bob (ledger-bk3q8)
// ============================================

/// Eine Barbuchung auf dem Quick-Add-Konto, wie Bob sie fachlich angibt:
/// `Amount` ohne Vorzeichen, die Richtung steht in `IsOutflow`. Payee und Memo kommen
/// roh; Trimmen und das Weglassen leerer Werte macht `cashBookingInput`.
type CashBooking = {
    AccountId: LedgerAccountId
    Date: DateTime
    Amount: decimal
    IsOutflow: bool
    Payee: string
    Memo: string option
    Category: CategoryRef option
}

/// Die Kassenbuch-Eingabe einer Barbuchung (ledger-bk3q8): eine Ausgabe steht mit negativem Betrag im Kassenbuch, eine
/// Einnahme mit positivem. Ein leerer Payee wird `None`, ein leeres Memo fällt weg, beide getrimmt. Rein.
let cashBookingInput (booking: CashBooking) : CashExpenseInput =
    let payee =
        if String.IsNullOrWhiteSpace booking.Payee then None else Some (booking.Payee.Trim())
    let memo =
        booking.Memo
        |> Option.filter (fun m -> not (String.IsNullOrWhiteSpace m))
        |> Option.map (fun m -> m.Trim())
    let signedAmount = if booking.IsOutflow then -booking.Amount else booking.Amount
    {
        AccountId = booking.AccountId
        Date = booking.Date
        Amount = { Amount = signedAmount; Currency = "EUR" }
        Payee = payee
        Memo = memo
        Category = booking.Category
    }

/// Die Form von `addCashExpense` als Port: Bobs Umgebung reicht sie durch, damit Tests
/// dort Ausnahmen vor und nach dem Schreiben auslösen können (ledger-z71ka).
type AddCashExpense = Actor -> DateTime -> EntryId -> CashExpenseInput -> Async<EntryId>

/// Barbuchung (Bob mit Actor `Bob`, ADR 0066): bildet die Kassenbuch-Eingabe (`cashBookingInput`) und bucht über
/// `addExpense`, in Produktion `addCashExpense`, das die Schreib-Sperre hält (ledger-kfd5m). Der Befehl nimmt die Sperre
/// nicht selbst. Bobs Umgebung reicht `addExpense` als Port durch (`AddCashExpense`). Ohne Push (ADR 0119 Punkt 5).
let addCashBookingWith
    (addExpense: AddCashExpense)
    (actor: Actor)
    (now: DateTime)
    (entryId: EntryId)
    (booking: CashBooking)
    : Async<EntryId> =
    addExpense actor now entryId (cashBookingInput booking)

// ============================================
// Wartende Buchung: Ist neu, Ist doppelt verwerfen, Rückgängig (ledger-r7h2w, ADR 0093 Punkt 4)
// ============================================

/// Die Sätze, mit denen die drei Befehle eine Buchung ablehnen (ledger-r7h2w).
let duplicateNotAwaitingText = "Die Buchung wartet nicht als vielleicht doppelt"
let duplicateAlreadyDiscardedText = "Die Buchung ist schon als doppelt verworfen"
let duplicateAlreadyInYnabText = "Die Buchung ist schon in YNAB"
let duplicateNotDiscardedText = "Nur eine als doppelt verworfene Buchung lässt sich zurückholen"

/// Die Ablehnung für „Ist neu“ und „Ist doppelt, verwerfen“: nur eine wartende, nicht verworfene,
/// nicht verknüpfte Buchung. Rein, Spiegel der Invariante in `apply`.
let duplicateDecisionRefusal (entry: Entry option) : string option =
    match entry with
    | None -> Some "Buchung nicht gefunden"
    | Some e when isDiscardedAsDuplicate e -> Some duplicateAlreadyDiscardedText
    | Some e when e.LinkedToYnab -> Some duplicateAlreadyInYnabText
    | Some e when not (isAwaitingDuplicateDecision e) -> Some duplicateNotAwaitingText
    | Some _ -> None

/// „Ist neu“ (ledger-r7h2w, ADR 0093 Punkt 4): schreibt `EntryConfirmedAsNewInBb` (Actor `UserInBb`), danach ist sie
/// eine gewöhnliche Buchung. Abgelehnt ohne Ereignis, wenn sie nicht wartet (`duplicateDecisionRefusal`). Unter der
/// Schreib-Sperre. Seit ledger-cmd1j ohne Push (ADR 0119): das Ergebnis ist immer `WrittenInBbOnly`.
let confirmEntryIsNew (now: DateTime) (entryId: EntryId) : Async<Result<PushToYnabWriteBack, string>> =
    WriteGuard.exclusive (
        async {
            let! loaded = Ledger.Persistence.loadEntry entryId
            match duplicateDecisionRefusal loaded with
            | Some reason -> return Error reason
            | None ->
                do!
                    Ledger.Persistence.appendAndApply [
                        { EntryId = entryId; OccurredAt = now; Actor = UserInBb; Body = EntryConfirmedAsNewInBb }
                    ]
                return Ok WrittenInBbOnly
        }
    )
/// Das Payload des Verwerfens aus der Wartemarke: eine leere YNAB-Id des Treffers (der Abruf fand
/// ihn nicht wieder) wird `None`. Rein.
let discardedAsDuplicatePayloadOf (held: EntryHeldAsPossibleDuplicatePayload) : EntryDiscardedAsDuplicateInBbPayload =
    { MatchedYnabTransactionId =
        if String.IsNullOrWhiteSpace held.MatchYnabTransactionId then None
        else Some held.MatchYnabTransactionId
      MatchedEntryId = held.MatchEntryId }

/// „Ist doppelt, verwerfen“ (ledger-r7h2w, ADR 0093 Punkt 4): schreibt
/// `EntryDiscardedAsDuplicateInBb` (Actor `UserInBb`). Kein YNAB-Aufruf, sie war nie in YNAB; danach
/// zählt sie nirgends. Abgelehnt ohne Ereignis wie „Ist neu“. Unter der Schreib-Sperre.
let discardDuplicateEntry (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            let! loaded = Ledger.Persistence.loadEntry entryId
            match duplicateDecisionRefusal loaded, loaded |> Option.bind (fun e -> e.PossibleDuplicate) with
            | Some reason, _ -> return Error reason
            | None, None -> return Error duplicateNotAwaitingText
            | None, Some held ->
                do!
                    Ledger.Persistence.appendAndApply [
                        { EntryId = entryId
                          OccurredAt = now
                          Actor = UserInBb
                          Body = EntryDiscardedAsDuplicateInBb (discardedAsDuplicatePayloadOf held) }
                    ]
                return Ok ()
        }
    )

/// Rückgängig des Verwerfens (ledger-r7h2w, ADR 0093 Punkt 4): schreibt `EntryDiscardRevokedInBb`
/// (Actor `UserInBb`), die Buchung wartet wieder. Ohne Zeitgrenze (wie ADR 0091 Punkt 4), kein
/// YNAB-Aufruf. Nur für eine als doppelt verworfene Buchung. Unter der Schreib-Sperre.
let restoreDiscardedDuplicate (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when not (isDiscardedAsDuplicate entry) -> return Error duplicateNotDiscardedText
            | Some _ ->
                do!
                    Ledger.Persistence.appendAndApply [
                        { EntryId = entryId; OccurredAt = now; Actor = UserInBb; Body = EntryDiscardRevokedInBb }
                    ]
                return Ok ()
        }
    )

// ============================================
// Rückgängig des Ersetzens beim Abruf (ledger-xbgv2, ADR 0113 Nachtrag ledger-xbgv2)
// ============================================

/// Rückgängig, nachdem der Abruf mit dieser Buchung die Gegenbuchung eines Übertrags ersetzt hat (ledger-xbgv2, Actor
/// `UserInBb`): BBs Gegenbuchung lebt wieder und ist Partner der Partnerseite, die Buchung ist kein Übertrag mehr und
/// wartet als „doppelt?“ mit der Gegenbuchung als Treffer (`counterpartTakeoverRevokedEvents`, ein Anhängen). Nur solange
/// seit dem Ersetzen an der Buchung und an der Partnerseite nichts geändert wurde (`counterpartTakeoverUndo`); sonst
/// Ablehnung ohne Ereignis mit `counterpartTakeoverChangedText`. Kein YNAB-Aufruf: ersetzt wird nur ohne YNAB-Ziel. Unter
/// der Schreib-Sperre.
let revokeCounterpartTakeover (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some _ ->
                let! recorded = Ledger.Persistence.loadEventsForEntry entryId
                let bodies = recorded |> List.map (fun r -> r.Event.Body)
                match counterpartTakeoverOf bodies with
                | None -> return Error counterpartTakeoverMissingText
                | Some takeover ->
                    let! partnerEvents = Ledger.Persistence.loadEventsForEntry takeover.PartnerEntryId
                    let! counterpart = Ledger.Persistence.loadEntry takeover.ReplacedCounterpartEntryId
                    let partnerLast = partnerEvents |> List.tryLast |> Option.map (fun r -> r.Event.Body)
                    match counterpartTakeoverUndo entryId bodies partnerLast counterpart with
                    | Error reason -> return Error reason
                    | Ok (p, counterpart) ->
                        do! Ledger.Persistence.appendAndApply (counterpartTakeoverRevokedEvents now entryId counterpart p.PartnerEntryId)
                        return Ok ()
        }
    )

// ============================================
// Import: Kassenbuch-Schreibpfad einer Bank (ADR 0021, ADR 0112 Punkt 3, ADR 0119)
// ============================================

/// Eine zu importierende Bank-Buchung, wie sie der Kassenbuch-Schreibpfad braucht: der vorbereitete Umsatz
/// (`ImportPreparation.prepareImport`, trägt TransactionId, ImportId, Payee und Memo) plus Herkunft, Rohdaten und
/// Review-Spur, aus denen `recordImportPush` die Ereignisfolge baut.
type ImportCandidate = {
    Prepared: Server.ImportPreparation.PreparedImport
    /// Woher die Buchung kommt (`FromComdirect reference` oder `FromIng`). Bestimmt das Entstehungs-Ereignis und den Actor
    /// (`importActorOf`) von Entstehung und Wartemarke; die Ereignisse der Review-Schritte behalten ihren eigenen Actor
    /// (`Rule`, `UserInBb`, `OrderIdMatch`).
    Origin: ImportOrigin
    Date: DateTime
    Amount: Money
    /// Wie vorbereitet (`Prepared.PayeeName`), also mit einem zu diesem Zeitpunkt schon aktiven Override.
    Payee: string option
    /// Der rohe, von der Bank gelieferte Payee (`BankTransaction.Payee`), unabhängig
    /// von jedem Override. Fallback in `recordImportPush`, wenn ein Review-Schritt
    /// keinen Override (mehr) trägt (ledger-jkb0f).
    RawPayee: string option
    Memo: string option
    ReviewSteps: ReviewStep list
    /// Gesetzt, wenn der Abruf die neue Buchung als unsicheres Duplikat zurückhält (ADR 0093
    /// Punkt 3): dann folgt der Entstehung `EntryHeldAsPossibleDuplicate`.
    Hold: EntryHeldAsPossibleDuplicatePayload option
    /// Darf die neue Buchung eine offene Gegenbuchung im Konto ersetzen (ledger-xbgv2)? Der Abruf setzt es
    /// für jeden Umsatz ohne Wartemarke aus der Prüfung seiner Quelle (bei der ING „Bei der ING geändert?“); eine
    /// Wartemarke der Duplikatprüfung schließt es nicht aus, das Ersetzen geht ihr vor.
    MayReplaceCounterpart: bool
}

/// Wie eine einzelne Buchung aus dem Import hervorgegangen ist.
type ImportPushOutcome =
    /// Neu ins Kassenbuch geschrieben, ohne Wartemarke (ADR 0112 Punkt 3): kein Ereignis außer der Entstehung samt
    /// Review-Schritten.
    | BookedInBbOnly of EntryId
    /// Schon eine verknüpfte Buchung für diese ImportId (ADR 0021 Punkt 3): kein zweites Entstehen. Kommt nur bei einer
    /// Buchung aus der Zeit vor ADR 0119 vor, die mit YNAB verknüpft wurde.
    | AlreadyImported of EntryId
    /// Das Kassenbuch-Schreiben ist gescheitert (Task-Notes, Schritt 7b).
    | LedgerWriteFailed of string
    /// Neu gebucht und als unsicheres Duplikat zurückgehalten (ADR 0093 Punkt 3).
    | HeldAsPossibleDuplicate of EntryId
    /// Neu gebucht als andere Seite eines Übertrags, an der Stelle der offenen Gegenbuchung, die BB beim
    /// Setzen angelegt hatte (ledger-xbgv2). Zählt als gebucht, nicht als „Vielleicht doppelt“.
    | ReplacedTransferCounterpart of EntryId
    /// Schon im Kassenbuch (wartend, verworfen oder gebucht und nicht verknüpft): kein Ereignis (ADR 0093 Punkt 7,
    /// `knownImportDecision`).
    | SkippedKnownImport of EntryId

/// Ergebnis eines Imports: der Ausgang je Buchung.
type ImportPushResult = {
    Outcomes: Map<TransactionId, ImportPushOutcome>
    /// Wo das Konto steht (ledger-hhgab): außerhalb des Budgets hat keine der Buchungen eine Kategorie, und keine zählt
    /// im Ergebnis des Abrufs als „ohne Kategorie“.
    BudgetAxis: BudgetAxis
}

/// Die offenen Gegenbuchungen, die neue Umsätze ersetzen (ledger-xbgv2, `assignCounterpartTakeovers`):
/// je `import_id` die Gegenbuchung, ihre Partnerseite und der Name des Kontos der Partnerseite. Fehlt dieses Konto im
/// Kassenbuch, ersetzt der Umsatz nicht und läuft durch die Duplikatprüfung. Ohne Kandidaten leer, ohne Abfrage.
let private counterpartTakeoversOf
    (accountId: LedgerAccountId)
    (candidates: ImportCandidate list)
    : Async<Map<string, Entry * Entry * string>> =
    async {
        if candidates.IsEmpty then
            return Map.empty
        else
            let! counterparts = Ledger.Persistence.loadCounterpartCandidates accountId
            if counterparts |> List.exists isOpenCounterpart |> not then
                return Map.empty
            else
                let! accounts = Ledger.Persistence.loadAccounts ()
                let imports =
                    candidates
                    |> List.map (fun c -> { Key = c.Prepared.ImportId; AccountId = accountId; Amount = c.Amount; Date = c.Date })
                return
                    assignCounterpartTakeovers counterparts imports
                    |> Map.toList
                    |> List.choose (fun (key, (counterpart, partner)) ->
                        ledgerAccountNameIn accounts partner.AccountId
                        |> Option.map (fun name -> key, (counterpart, partner, name)))
                    |> Map.ofList
    }

/// Schreibt die Buchungen eines Bank-Imports ins Kassenbuch (ADR 0021, ADR 0112 Punkt 3, seit banking-import-h71zn ohne
/// Push, ADR 0119). Entstehung und Wartemarke tragen den Actor der Herkunft (`importActorOf`), die Ereignisse der
/// Review-Schritte ihren eigenen.
///
/// Je Buchung: existiert schon eine Buchung mit ihrer ImportId, entsteht keine zweite; `knownImportDecision` (ADR 0093
/// Punkt 7) unterscheidet verknüpft (`AlreadyImported`) von allem anderen (`SkippedKnownImport`), beides ohne
/// Ereignis. Sonst ersetzt der Umsatz eine offene Gegenbuchung im Konto (ledger-xbgv2, `ReplacedTransferCounterpart`),
/// oder `appendAndApply` schreibt die Ereignisfolge aus `recordImportPush`, mit Wartemarke
/// (`HeldAsPossibleDuplicate`) oder ohne (`BookedInBbOnly`). Scheitert das Schreiben, ist die Buchung
/// `LedgerWriteFailed`, die übrigen behalten ihren Ausgang.
///
/// Auf einem Konto außerhalb des Budgets setzt keine Regel und kein Bestellnummer-Treffer eine Kategorie
/// (ledger-hhgab): die Review-Schritte entfallen, der Payee der Regel bleibt an der Entstehung.
///
/// Alles läuft unter der Schreib-Sperre (`WriteGuard`): kein Befehl ändert eine Gegenbuchung zwischen Lesen und
/// Ersetzen.
let pushBankImports
    (now: DateTime)
    (accountId: LedgerAccountId)
    (candidates: ImportCandidate list)
    : Async<ImportPushResult> =
    WriteGuard.exclusive (
        async {
            // Kategorie-Namen-Resolver (ledger-jkb0f): einmal vorab geladen (Muster wie
            // `loadCategoryGroups`, ADR 0039), damit `recordImportPush` einen frischeren
            // Namen liefern kann als der Review-Schritt selbst kennt, ohne je Buchung
            // erneut nachzuschlagen.
            let! categoryNames = Ledger.Persistence.loadCategoryNames ()
            let resolveCategoryName (YnabCategoryId id) = Map.tryFind id categoryNames
            let! accounts = Ledger.Persistence.loadAccounts ()
            let budgetAxis = budgetAxisOf accounts accountId

            // Dieselbe ImportId zweimal in einem Aufruf entstünde sonst zweimal.
            let candidates = candidates |> List.distinctBy (fun c -> c.Prepared.ImportId)

            // Die schon gebuchten Buchungen gebündelt, nicht je Kandidat (Review-Fund, N+1).
            let! knownIds =
                Ledger.Persistence.findEntriesByLinks ImportIdSystem (candidates |> List.map (fun c -> c.Prepared.ImportId))
            let! knownEntries = Ledger.Persistence.loadEntries (knownIds |> Map.toList |> List.map snd)

            // Ein neuer Umsatz ersetzt die offene Gegenbuchung eines Übertrags im Konto (ledger-xbgv2), unter derselben
            // Sperre wie das Schreiben: kein Befehl ändert die Gegenbuchung dazwischen.
            let! takeovers =
                counterpartTakeoversOf
                    accountId
                    (candidates |> List.filter (fun c -> c.MayReplaceCounterpart && not (knownIds.ContainsKey c.Prepared.ImportId)))

            let! outcomes =
                candidates
                |> List.map (fun candidate ->
                    async {
                        let prepared = candidate.Prepared

                        match Map.tryFind prepared.ImportId knownIds with
                        | Some entryId ->
                            // Schon eine Buchung für diese ImportId (ADR 0021 Punkt 3): kein zweites Entstehen.
                            match Map.tryFind entryId knownEntries with
                            | Some entry ->
                                match knownImportDecision entry with
                                | AlreadyLinkedImport -> return prepared.TransactionId, AlreadyImported entryId
                                | SkipKnownImport
                                | SendImportAgain -> return prepared.TransactionId, SkippedKnownImport entryId
                            | None -> return prepared.TransactionId, LedgerWriteFailed "Buchung zur ImportId nicht lesbar"
                        | None ->
                            let entryId = newEntryId ()
                            let takeover = Map.tryFind prepared.ImportId takeovers
                            let creation =
                                recordImportPush resolveCategoryName {
                                    EntryId = entryId
                                    AccountId = accountId
                                    ImportId = prepared.ImportId
                                    Origin = candidate.Origin
                                    Date = candidate.Date
                                    Amount = candidate.Amount
                                    // Als andere Seite eines Übertrags (ledger-xbgv2) der Payee der Bank ohne
                                    // Regel-Override, und keine Regel: ein Übertrag hat keine Kategorie.
                                    Payee =
                                        match takeover with
                                        | Some _ -> Some (Server.PayeeFormatting.resolvePayeeName None candidate.RawPayee)
                                        | None -> candidate.Payee
                                    RawPayee = candidate.RawPayee
                                    Memo = candidate.Memo
                                    PushedAt = now
                                    ReviewSteps =
                                        (match takeover, budgetAxis with
                                         | None, InBudget -> candidate.ReviewSteps
                                         | Some _, _
                                         | None, OutsideBudget -> [])
                                    // Kein Flag beim Import: "Lena fragen" geht im Kassenbuch (ADR 0093).
                                    LenaFlagColor = None
                                }
                            let hold =
                                match takeover with
                                | Some (counterpart, partner, partnerAccountName) ->
                                    counterpartTakeoverEvents
                                        now (importActorOf candidate.Origin) entryId counterpart partner partnerAccountName
                                | None ->
                                    candidate.Hold
                                    |> Option.map (fun payload ->
                                        { EntryId = entryId
                                          OccurredAt = now
                                          Actor = importActorOf candidate.Origin
                                          Body = EntryHeldAsPossibleDuplicate payload })
                                    |> Option.toList

                            try
                                do! Ledger.Persistence.appendAndApply (creation @ hold)
                                if takeover.IsSome then
                                    return prepared.TransactionId, ReplacedTransferCounterpart entryId
                                elif candidate.Hold.IsSome then
                                    return prepared.TransactionId, HeldAsPossibleDuplicate entryId
                                else
                                    return prepared.TransactionId, BookedInBbOnly entryId
                            with ex ->
                                return prepared.TransactionId, LedgerWriteFailed ex.Message
                    })
                |> Async.Sequential

            return { Outcomes = Map.ofArray outcomes; BudgetAxis = budgetAxis }
        }
    )

/// Fasst die `LedgerWriteFailed`-Fälle aus einem Push-Ergebnis zusammen: Anzahl und eine
/// zusammengefasste Fehlermeldung. `None`, wenn keine Buchung gescheitert ist. Pure,
/// extrahiert damit `Server.Api.importToYnab` das Sichtbarmachen eines gescheiterten
/// Kassenbuch-Schreibens (Session nicht abschließen, Fehler melden statt still
/// schlucken) ohne HTTP testen kann (Verifier-Fund, Iteration 3).
let summarizeLedgerWriteFailures (result: ImportPushResult) : (int * string) option =
    let failures =
        result.Outcomes
        |> Map.toList
        |> List.choose (fun (_, outcome) -> match outcome with LedgerWriteFailed msg -> Some msg | _ -> None)
    if failures.IsEmpty then None else Some (failures.Length, String.concat "; " failures)

/// Die schon gebuchten Importe unter diesen ImportIds, über die `import_id`-Verknüpfung ohne Konto, und was
/// ein erneuter Abruf mit ihnen tut (ADR 0093 Punkt 7, `knownImportDecision`). Eine ImportId ohne Buchung
/// fehlt in der Map. Die ImportIds bildet das Schema der Quelle (`ImportScheme.ImportIdOf`).
let knownImports (importIds: string list) : Async<Map<string, KnownImportDecision>> =
    async {
        let! found = Ledger.Persistence.findEntriesByLinks ImportIdSystem importIds
        let! entries = Ledger.Persistence.loadEntries (found |> Map.toList |> List.map snd)
        return
            found
            |> Map.toList
            |> List.choose (fun (importId, entryId) ->
                Map.tryFind entryId entries |> Option.map (fun e -> importId, knownImportDecision e))
            |> Map.ofList
    }

// ============================================
// Prüfvermerk setzen (ADR 0050, ledger-r777c)
// ============================================

let private toReviewClearedState (c: ClearedState) : ReviewClearedState =
    match c with
    | Uncleared -> ReviewUncleared
    | Cleared -> ReviewCleared
    | Reconciled -> ReviewReconciled

let private fromReviewClearedState (c: ReviewClearedState) : ClearedState =
    match c with
    | ReviewUncleared -> Uncleared
    | ReviewCleared -> Cleared
    | ReviewReconciled -> Reconciled

let private toReviewMarkState (approved: bool, cleared: ClearedState) : ReviewMarkState =
    { IsApproved = approved; ClearedState = toReviewClearedState cleared }

let private reviewMarkEvent (entryId: EntryId) (now: DateTime) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body }

/// Gemeinsamer Ablauf für `setReviewMark` und `restoreReviewMark`: lädt die Buchung, lehnt gelöschte ab, bestimmt den
/// Zielzustand (`resolveTarget`) und schreibt bei einer Änderung `EntryReviewMarkChangedInBb` (ADR 0050, Punkt 3 bis 5).
/// Ziel gleich Ist: kein Ereignis, `ReviewMarkUnchanged`. Seit ledger-cmd1j ohne Rückschreibung nach YNAB (ADR 0119):
/// `WriteBack` ist immer `ReviewMarkNotSent`. Läuft unter der Schreib-Sperre (`WriteGuard`, ledger-kfd5m).
let private changeReviewMark
    (now: DateTime)
    (entryId: EntryId)
    (resolveTarget: Entry -> bool * ClearedState)
    : Async<Result<ReviewMarkOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry ->
                let previous = reviewMarkOf entry
                let newApproved, newCleared = resolveTarget entry
                let oldApproved, oldCleared = previous

                if newApproved = oldApproved && newCleared = oldCleared then
                    return
                        Ok {
                            Previous = toReviewMarkState previous
                            Change = ReviewMarkUnchanged
                            WriteBack = ReviewMarkNotSent
                        }
                else
                    do!
                        Ledger.Persistence.appendAndApply [
                            reviewMarkEvent entryId now UserInBb (
                                EntryReviewMarkChangedInBb {
                                    OldApproved = oldApproved
                                    NewApproved = newApproved
                                    OldCleared = oldCleared
                                    NewCleared = newCleared
                                }
                            )
                        ]

                    return
                        Ok {
                            Previous = toReviewMarkState previous
                            Change = ReviewMarkChanged
                            WriteBack = ReviewMarkNotSent
                        }
        }
    )

/// "Geprüft" / "Ungeprüft" (ADR 0050).
let setReviewMark (now: DateTime) (entryId: EntryId) (target: ReviewMarkTarget) : Async<Result<ReviewMarkOutcome, string>> =
    changeReviewMark now entryId (reviewMarkTarget target)

/// "Rückgängig": stellt `approved` und `cleared` des Vorzustands her. Fasst `Reconciled`
/// nie an (ADR 0050, Punkt 2 und 10).
let restoreReviewMark
    (now: DateTime)
    (entryId: EntryId)
    (previous: ReviewMarkState)
    : Async<Result<ReviewMarkOutcome, string>> =
    let previousState = previous.IsApproved, fromReviewClearedState previous.ClearedState
    changeReviewMark now entryId (reviewMarkRestoreTarget previousState)

// ============================================
// Prüfvermerk für eine ganze Auswahl (ledger-nhwrt)
// ============================================

/// Löst die Auswahl des Clients in Buchungs-Ids auf. `BatchPicked`: genau diese Ids.
/// `BatchAllExcept`: der Treffer der Seitenanfrage (alle Seiten, derselbe Filter wie
/// `getLedgerEntriesPage`) ohne die Ausnahmen, auch die Buchungen, die der Client nie
/// geladen hat.
let resolveReviewMarkBatchSelection (selection: ReviewMarkBatchSelection) : Async<EntryId list> =
    async {
        match selection with
        | BatchPicked ids -> return ids |> List.distinct |> List.map EntryId
        | BatchAllExcept (query, excluded) ->
            let accountId = query.AccountId |> Option.map LedgerAccountId
            let filter = Ledger.Persistence.entryFilterOfPageQuery query
            // Das `Sort` der Anfrage wird nicht gelesen (ADR 0051 Punkt 3): die aufgelöste Menge
            // hat keine Reihenfolge, und der teure F#-Pfad bleibt aus dem Stapel-Befehl heraus.
            let! entries = Ledger.Persistence.loadEntriesPage accountId 0 Int32.MaxValue filter LedgerSort.defaultSort
            let excludedSet = Set.ofList excluded
            return
                entries
                |> List.map (fun e -> e.Id)
                |> List.filter (fun (EntryId id) -> not (excludedSet.Contains id))
    }

/// Gemeinsamer Ablauf für `setReviewMarkBatch` und `restoreReviewMarkBatch`: prüft jede Buchung wie `changeReviewMark`
/// (gelöscht oder unbekannt: gescheitert, ohne Ereignis; wartend: zurückgehalten; Ziel gleich Ist: unverändert, ohne
/// Ereignis) und schreibt für jede geänderte Buchung ein eigenes `EntryReviewMarkChangedInBb`, alle in einem Schreiben.
/// Jede geänderte Buchung meldet `ReviewMarkNotSent` (ohne Rückschreibung seit ledger-cmd1j, ADR 0119). Läuft unter der
/// Schreib-Sperre (`WriteGuard`, ledger-kfd5m).
let private changeReviewMarkBatch
    (now: DateTime)
    (targets: (EntryId * (Entry -> bool * ClearedState)) list)
    : Async<Result<ReviewMarkBatchOutcome, string>> =
    WriteGuard.exclusive (
        async {
            let changed = ResizeArray<EntryId * (bool * ClearedState) * (bool * ClearedState)>()
            let mutable unchanged = 0
            let mutable failed = 0
            let mutable held = 0
            let! entries = Ledger.Persistence.loadEntries (targets |> List.map fst)

            for entryId, resolveTarget in targets do
                match Map.tryFind entryId entries with
                | None -> failed <- failed + 1
                | Some entry when isHeldAsPossibleDuplicate entry -> held <- held + 1
                | Some (Removed _) -> failed <- failed + 1
                | Some entry ->
                    let previous = reviewMarkOf entry
                    let target = resolveTarget entry
                    if target = previous then unchanged <- unchanged + 1
                    else changed.Add(entryId, previous, target)

            let changed = changed |> Seq.toList

            if not (List.isEmpty changed) then
                do!
                    Ledger.Persistence.appendAndApply [
                        for entryId, previous, target in changed ->
                            reviewMarkEvent entryId now UserInBb (
                                EntryReviewMarkChangedInBb {
                                    OldApproved = fst previous
                                    NewApproved = fst target
                                    OldCleared = snd previous
                                    NewCleared = snd target
                                }
                            )
                    ]

            let (outcomes: ReviewMarkBatchChange list) =
                [ for EntryId id, previous, _ in changed ->
                    { EntryId = id; Previous = toReviewMarkState previous; WriteBack = ReviewMarkNotSent } ]

            return Ok { Changed = outcomes; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
        }
    )

/// "Geprüft" für die ganze Auswahl (ledger-nhwrt): löst die Auswahl auf dem Server auf und setzt `Reviewed` je Buchung.
let setReviewMarkBatch (now: DateTime) (selection: ReviewMarkBatchSelection) : Async<Result<ReviewMarkBatchOutcome, string>> =
    async {
        // Die Auflösung der Auswahl liegt vor der Sperre, wie bei `setLenaFlagBatch`: sie bestimmt nur die Ids. Ist- und
        // Zielstand jeder Buchung liest `changeReviewMarkBatch` erst unter der Sperre (ledger-kfd5m).
        let! ids = resolveReviewMarkBatchSelection selection
        return! changeReviewMarkBatch now [ for id in ids -> id, reviewMarkTarget Reviewed ]
    }

/// Ein "Rückgängig" für den ganzen Stapel: stellt für jede genannte Buchung den Vorzustand wieder her (Logik von
/// `restoreReviewMark`, `Reconciled` bleibt unberührt), je ein Ereignis. Buchungen, die schon im Vorzustand stehen,
/// bleiben unangetastet.
let restoreReviewMarkBatch (now: DateTime) (items: ReviewMarkRestoreItem list) : Async<Result<ReviewMarkBatchOutcome, string>> =
    changeReviewMarkBatch now [
        for item in items ->
            let previousState = item.Previous.IsApproved, fromReviewClearedState item.Previous.ClearedState
            EntryId item.EntryId, reviewMarkRestoreTarget previousState
    ]

// ============================================
// Kategorie ändern (ADR 0055, ledger-k2rbn)
// ============================================

let private categoryChoiceOf (names: Map<Guid, string>) (category: CategoryRef) : CategoryChoice =
    {
        CategoryId = category.CategoryId
        CategoryName = Ledger.Persistence.liveCategoryName names category.CategoryId category.CategoryName
    }

/// Warum die Kategorie einer Buchung nicht änderbar ist (ADR 0055, Punkt 7), oder `None`.
/// Die eine Quelle der Prüfung: `categoryNotChangeableText` (Text für den Einzelweg) und
/// `setEntryCategoryBatch` (Überspring-Grund) lesen beide diese Funktion. Ein alter Fehlschlag der Rückschreibung
/// sperrt seit ledger-cmd1j nicht mehr (ADR 0119).
let private categoryNotChangeable (entry: Entry) : CategorySkipReason option =
    match entry.Removal with
    | Some removal -> Some (SkipRemoved (removalShown removal))
    | None ->
    if not (List.isEmpty entry.Splits) then Some SkipSplit
    elif entry.Category.IsNone && (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome) then
        Some SkipTransfer
    else None

/// Der Text zu einem Grund, warum die Kategorie einer Buchung nicht änderbar ist.
let private categoryNotChangeableText (reason: CategorySkipReason) : string =
    match reason with
    | SkipRemoved removal -> removedRefusalText removal
    | SkipSplit -> "Die Buchung ist aufgeteilt, die Kategorien ändert der Split-Editor"
    | SkipTransfer -> "Ein Übertrag zwischen Budget-Konten hat keine Kategorie"
    | SkipOutsideBudget -> Server.Validation.categoryAccountNotBudgetText
    | SkipNotFound -> "Buchung nicht gefunden"
    | SkipPossibleDuplicate -> possibleDuplicateLockedText

// ============================================
// Buchung zum Übertrag machen und zurück (ledger-qvjvs)
// ============================================

/// Der Payee eines Übertrags: "Transfer : <Kontoname>", wie YNAB ihn gab. BB schreibt ihn mit dem Ereignis.
let transferPayeeName (accountName: string) : string = transferPayeeOf accountName

let transferSplitReason = "Die Buchung ist aufgeteilt, ein Übertrag geht nur für eine einzelne Buchung"

/// Eine Bewertungsbuchung (ledger-nwd34, ADR 0117 Punkt 5) wird nie Seite eines Übertrags, weder ganz
/// (`setEntryTransfer`) noch über eine Übertragszeile (`setEntrySplits`): sonst änderte sich ihr Betrag über die
/// Gegenbuchung, und ihre Kategorie „Zu verteilen“ fiele weg.
let valuationTransferReason = "Bewertung aus dem Depotbestand, sie lässt sich nicht zum Übertrag machen"

/// Ist die Entstehung der Buchung (`originOf`) eine Bewertung? Rein.
let isValuationOrigin (origin: (Actor * LedgerEventBody) option) : bool =
    match origin with
    | Some (_, ValuationRecorded _) -> true
    | _ -> false
/// R1 (Roman, 2026-12-07, ledger-g6x1m): Ziel wechseln und Aufheben verschöben bzw. löschten die andere Seite mit.
/// Ist sie ein Bankimport, wiche ihr Konto danach von der Bank ab, und der Abruf brächte ihn nicht wieder.
let transferPartnerBankImportReason = "Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort ändern."
/// Ein Übertrag, dessen andere Seite BB nicht als Partner führt (ledger-n2c7d; Alt-Übertrag ohne Verweis,
/// `wholeTransferPartner` ist `None`). Ziel wechseln, Aufheben, Löschen und Verwerfen ließen die andere Seite stehen.
let transferPartnerUnknownReason = "BB kennt die andere Seite dieses Übertrags nicht."

/// Ziel wechseln und Aufheben an der Gegenbuchung einer Übertragszeile (ledger-s2f8v): die Zeile gehört
/// der Aufteilung der Ursprungsbuchung. Den Betrag sperrt `amountSplitCounterpartReason`.
let splitCounterpartTransferReason =
    "Diese Gegenbuchung gehört zu einer Aufteilung. Ziel und Betrag ändern sich über die Aufteilung der Ursprungsbuchung."

/// Ein Übertrag zwischen Budget-Konten: ohne Kategorie, ohne Split, mit Ziel.
let private isBudgetTransfer (entry: Entry) : bool =
    entry.Category.IsNone
    && List.isEmpty entry.Splits
    && (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome)

/// Die andere Seite eines ganzen Übertrags aus dem Kassenbuch (`wholeTransferPartner`, ledger-g6x1m), oder `None`.
let private loadPairPartner (entry: Entry) : Async<Entry option> =
    async {
        match entry.TransferEntryId with
        | None -> return None
        | Some partnerId ->
            let! partner = Ledger.Persistence.loadEntry partnerId
            return wholeTransferPartner entry partner
    }

/// Ist die Buchung ein Bankimport (`isBankImport` über ihre Verknüpfungen)?
let private entryIsBankImport (entryId: EntryId) : Async<bool> =
    async {
        let! links = Ledger.Persistence.linksForEntry entryId
        return isBankImport links
    }

/// Ist die andere Seite ein Bankimport (R1, ledger-g6x1m)? Ohne bekannte andere Seite nein.
let private partnerIsBankImport (partner: Entry option) : Async<bool> =
    match partner with
    | None -> async.Return false
    | Some p -> entryIsBankImport p.Id

/// Das Übertragsziel, das die andere Seite eines Übertrags von `own` bekommt (ADR 0118): das Kassenbuch-Konto, seit
/// ledger-fb961 auch ein BB-eigenes. Immer `Some`; die Option bleibt, weil das Ereignisfeld `PartnerAccountId` für alte
/// Ereignisse optional ist.
let private counterpartTransferTargetOf (own: LedgerAccount) : LedgerAccountId option = Some own.Id

/// Die Ereignisse an der anderen Seite beim Setzen oder Wechseln eines Ziels (ledger-g6x1m) und die andere Seite, auf
/// die das Ereignis an `entry` zeigt: Kennt BB die andere Seite, zieht sie ins Konto des neuen Ziels; ist `entry` noch
/// kein Übertrag, legt BB im Konto des Ziels eine neue an (`newCounterpartId`). Ein Übertrag, dessen andere Seite BB
/// nicht kennt, bleibt ohne (wie vor ledger-g6x1m).
let private targetPairEvents
    (now: DateTime)
    (accounts: LedgerAccount list)
    (entry: Entry)
    (partner: Entry option)
    (target: LedgerAccountId)
    (newCounterpartId: EntryId)
    : EntryId option * LedgerEvent list =
    let isTransfer = entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome
    match partner, accounts |> List.tryFind (fun a -> a.Id = target), accounts |> List.tryFind (fun a -> a.Id = entry.AccountId) with
    | Some p, Some targetAccount, _ ->
        Some p.Id, transferPairEvents now entry (Some p) (CounterpartMoved (targetAccount.Id, targetAccount.Name))
    | None, Some targetAccount, Some own when not isTransfer ->
        Some newCounterpartId,
        transferPairEvents
            now
            entry
            None
            (CounterpartAdded (newCounterpartId, targetAccount.Id, counterpartTransferTargetOf own, own.Name))
    // Ein Übertrag, dessen andere Seite BB nicht kennt: wie vor ledger-g6x1m. Fehlt dagegen das Kassenbuch-Konto des
    // Ziels oder der Buchung, entstünde ein halb verknüpftes Paar; das ist nicht erreichbar. `setTransferInLedger` ruft die
    // Funktion erst, nachdem `Validation.checkTransferTargetInLedger` das Ziel gegen dieselbe Liste `accounts` geprüft hat.
    // Beides liest der Befehl unter der Schreib-Sperre; die Buchung steht in einem Kassenbuch-Konto, Konten löscht BB nicht.
    | _ -> None, []

/// Hat eine Aufteilung eine Übertragszeile?
let private hasTransferLine (splits: TransactionSplit list) : bool =
    splits
    |> List.exists (fun split ->
        match split.Target with
        | ToTransfer _ -> true
        | _ -> false)

/// Fasst die Buchung einen Übertrag an: ganz (Ziel oder Gegenbuchung) oder als Zeile einer Aufteilung?
let private touchesTransfer (entry: Entry) : bool =
    entry.TransferAccountId.IsSome
    || entry.TransferEntryId.IsSome
    || hasTransferLine entry.Splits
    || not entry.SplitTransferCounterparts.IsEmpty

/// Warum ein Befehl die andere Seite eines Übertrags nicht allein mitführen kann (ledger-n2c7d), oder `None`. Eine
/// aufgeteilte Buchung mit Übertrag und die Gegenbuchung einer Übertragszeile lehnen mit `splitReason` ab:
/// Ziel wechseln und Aufheben (`setTransferInLedger`, `clearTransfer`) mit
/// `splitCounterpartTransferReason`; Löschen, Verwerfen und Wiederherstellen führen eine solche Gruppe vorher selbst
/// (`loadSplitGroup`, ledger-s2f8v) und landen hier nur ohne bekannte Gruppe (`splitCounterpartUnknownReason`). Ein ganzer
/// Übertrag braucht die andere Seite als Partner (`partner`, aus `loadPairPartner`), sonst `transferPartnerUnknownReason`.
/// Löschen und Verwerfen nehmen den Partner im selben Anhängen mit, Ziel wechseln und Aufheben fragen nur ohne Partner.
let private removalRefusalInLedger (splitReason: string) (entry: Entry) (partner: Entry option) : Async<string option> =
    async {
        if hasTransferLine entry.Splits || not entry.SplitTransferCounterparts.IsEmpty then
            return Some splitReason
        elif partner.IsSome || (entry.TransferAccountId.IsNone && entry.TransferEntryId.IsNone) then
            return None
        else
            let! linked =
                match entry.TransferEntryId with
                | Some id -> Ledger.Persistence.loadEntry id
                | None -> async.Return None
            match linked with
            | Some side when not (List.isEmpty side.Splits) -> return Some splitReason
            | _ -> return Some transferPartnerUnknownReason
    }

/// Die Ereignisse beider Seiten eines Paars in ihrer Reihenfolge, zuerst `entry`, dann `other`: die Eingabe der reinen
/// Paarfragen `linkedPairCategoryOnUnlink` und `transferPairOrigin`.
let private pairEventBodies (entry: Entry) (other: Entry) : Async<LedgerEventBody list * LedgerEventBody list> =
    async {
        let! own = Ledger.Persistence.loadEventsForEntry entry.Id
        let! others = Ledger.Persistence.loadEventsForEntry other.Id
        let bodies (recorded: RecordedLedgerEvent list) = recorded |> List.map (fun r -> r.Event.Body)
        return bodies own, bodies others
    }

/// Ist das Paar aus `entry` und seiner anderen Seite `other` durch Verbinden entstanden (ledger-g4d0b)? Dann die
/// Kategorie, die `other` nach dem Lösen trägt (`Ledger.Domain.linkedPairCategoryOnUnlink`), sonst `None`.
let private linkedPairCategory (entry: Entry) (other: Entry) : Async<CategoryRef option option> =
    async {
        let! own, others = pairEventBodies entry other
        return linkedPairCategoryOnUnlink entry.Id own other.Id others
    }

/// Ist die andere Seite `other` des Übertrags an `entry` BBs eigene Gegenbuchung oder eine vorhandene Buchung
/// (ledger-s5ytq, `Ledger.Domain.transferPairOrigin`)?
let private transferPairOriginOf (entry: Entry) (other: Entry) : Async<TransferPairOrigin> =
    async {
        let! own, others = pairEventBodies entry other
        return transferPairOrigin entry.Id own other.Id others
    }

/// Übertrag setzen oder Ziel wechseln (ledger-n2c7d, bis ledger-cmd1j der Zweig ohne YNAB-Ziel, seitdem der einzige
/// Weg, ADR 0119). Das Ziel prüft BB nur gegen die eigene Kontenliste
/// (`Validation.checkTransferTargetInLedger`), ohne Übertrags-Payee.
/// Ziel gleich Ist: `CategoryUnchanged` vor der Prüfung der anderen Seite. Ist die Buchung schon ein Übertrag, muss BB die andere
/// Seite kennen (`removalRefusalInLedger`: an der Gegenbuchung einer Split-Zeile `splitCounterpartTransferReason`, sonst
/// `transferPartnerUnknownReason`), R1 gilt (`transferPartnerBankImportReason`). Ereignisse beider Seiten in einem
/// Anhängen (`targetPairEvents`). Ist die Buchung noch kein Übertrag und steht im
/// Kassenbuch-Konto des Ziels eine passende Buchung (`transferLinkFor`, ledger-g4d0b), verbindet BB sie als andere Seite
/// (`TransferCounterpartLinkedInBb`) statt eine Gegenbuchung anzulegen; die Antwort trägt dann ihr Datum
/// (`LinkedCounterpartDate`, `OtherSideEntryId`). Dafür braucht BB den Namen des eigenen Kontos; fehlt es im Kassenbuch,
/// `transferSetAccountUnknownText`. Ziel wechseln an einem Paar mit vorhandener Buchung (`transferPairOrigin`: verbunden
/// oder ein Import, der die Gegenbuchung ersetzt hat) lehnt ohne Ereignis ab (`linkedPairRetargetReason`, Roman
/// 2026-12-13, ledger-s5ytq): die vorhandene Buchung ist eine echte Buchung ihres Kontos und zöge sonst mit ins neue
/// Zielkonto. An der Partnerseite eines ersetzten Paars ist die andere Seite der Bankimport, dort gilt R1
/// (`transferPartnerBankImportReason`), weil Aufheben erst am Import die Verbindung löst.
let private setTransferInLedger
    (now: DateTime)
    (entry: Entry)
    (target: LedgerAccountId)
    : Async<Result<CategoryChangeOutcome, string>> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        match Server.Validation.checkTransferTargetInLedger accounts entry.AccountId target with
        | Error reason -> return Error reason
        | Ok targetAccount ->
            let isTransfer = entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome
            let unchanged = entry.TransferAccountId = Some targetAccount.Id && isBudgetTransfer entry
            let! names = Ledger.Persistence.loadCategoryNames ()
            let outcome change (linked: Entry option) =
                { Previous = entry.Category |> Option.map (categoryChoiceOf names)
                  Change = change
                  WriteBack = CategoryNotSent
                  PreviousTransferAccountId = entry.TransferAccountId
                  LinkedCounterpartDate = linked |> Option.map (fun e -> e.Date)
                  OtherSideEntryId = linked |> Option.map (fun e -> let (EntryId g) = e.Id in g) }
            if unchanged then
                return Ok (outcome CategoryUnchanged None)
            else
                let! partner = loadPairPartner entry
                let! refusal =
                    if isTransfer && partner.IsNone then removalRefusalInLedger splitCounterpartTransferReason entry partner
                    else async.Return None
                let! pairBodies =
                    match partner with
                    | Some p -> async { let! bodies = pairEventBodies entry p in return Some (p, bodies) }
                    | None -> async.Return None
                let linkedPair =
                    pairBodies
                    |> Option.bind (fun (p, (own, others)) -> linkedPairCategoryOnUnlink entry.Id own p.Id others)
                let withExistingEntry =
                    match pairBodies with
                    | Some (p, (own, others)) ->
                        match transferPairOrigin entry.Id own p.Id others with
                        | WithExistingEntry _ -> true
                        | WithOwnCounterpart -> false
                    | None -> false
                let! partnerIsImport = partnerIsBankImport partner
                let own = accounts |> List.tryFind (fun a -> a.Id = entry.AccountId)
                match refusal with
                | Some reason -> return Error reason
                | None when linkedPair.IsSome -> return Error linkedPairRetargetReason
                | None when partnerIsImport -> return Error transferPartnerBankImportReason
                // ledger-s5ytq: am Import, der die Gegenbuchung ersetzt hat. Ein neues Ziel nähme ihn sonst als Übertrag
                // ins neue Konto mit, und Verwerfen der Erfassung nähme danach den Bankimport weg.
                | None when withExistingEntry -> return Error linkedPairRetargetReason
                | None when not isTransfer && own.IsNone -> return Error transferSetAccountUnknownText
                | None ->
                    // Nur eine Buchung, die noch kein Übertrag ist, verbindet BB; Ziel wechseln zieht die bekannte andere
                    // Seite mit (`targetPairEvents`), auch wenn im neuen Zielkonto eine passende Buchung steht.
                    let! linked =
                        if isTransfer then async.Return None
                        else
                            async {
                                let! candidates = Ledger.Persistence.loadTransferLinkCandidates targetAccount.Id entry.Date
                                return transferLinkFor entry targetAccount.Id candidates
                            }
                    let counterpartId, pairEvents =
                        match linked, own with
                        | Some other, Some own ->
                            Some other.Id,
                            transferPairEvents
                                now
                                entry
                                (Some other)
                                (CounterpartLinked (counterpartTransferTargetOf own, own.Name))
                        // Ohne Treffer anlegen oder mitziehen; ein Treffer ohne eigenes Konto ist oben abgelehnt.
                        | _ -> targetPairEvents now accounts entry partner targetAccount.Id (newEntryId ())
                    do!
                        Ledger.Persistence.appendAndApply (
                            reviewMarkEvent entry.Id now UserInBb (
                                EntryTransferTargetSetInBb {
                                    OldCategory = entry.Category
                                    OldPayee = entry.Payee
                                    OldTransferAccountId = entry.TransferAccountId
                                    NewTransferAccountId = targetAccount.Id
                                    NewTransferAccountName = targetAccount.Name
                                    TransferPayeeId = None
                                    NewPayee = Some (transferPayeeName targetAccount.Name)
                                    CounterpartEntryId = counterpartId
                                }
                            )
                            :: pairEvents
                        )
                    return Ok (outcome CategoryChanged linked)
    }

/// Der Befehl `setEntryTransfer` (ledger-qvjvs): macht eine Buchung zum Übertrag auf ein anderes Budget-Konto oder
/// wechselt das Ziel. Dieselben Ablehnungen wie `setEntryCategory` (unbekannt, gelöscht, Split) und eine Bewertung
/// (`valuationTransferReason`, ledger-nwd34), dann
/// `setTransferInLedger` (ledger-n2c7d): das Ziel prüft BB gegen die eigene Kontenliste
/// (`Validation.checkTransferTargetInLedger`), die andere Seite zieht im selben Anhängen mit. Unter der Schreib-Sperre.
/// Seit ledger-cmd1j ohne PUT nach YNAB (ADR 0119): `WriteBack` ist immer `CategoryNotSent`.
let setEntryTransfer
    (now: DateTime)
    (entryId: EntryId)
    (target: LedgerAccountId)
    : Async<Result<CategoryChangeOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry ->
                let! origin = Ledger.Persistence.loadEntryOrigin entryId
                match categoryNotChangeable entry with
                | _ when isValuationOrigin origin -> return Error valuationTransferReason
                | Some SkipSplit -> return Error transferSplitReason
                | Some SkipTransfer
                | None -> return! setTransferInLedger now entry target
                | Some reason -> return Error (categoryNotChangeableText reason)
        }
    )
// ============================================
// Buchung im Kassenbuch erfassen (ledger-at63w)
// ============================================

/// Die Umgebung des Erfassens: Kassenbuch-Konten, das Import-Konto und die Kategorie-Auflösung. Tests setzen
/// Fälschungen ein.
type LedgerBookingTools = {
    LedgerAccounts: unit -> Async<LedgerAccount list>
    ImportAccount: unit -> Async<YnabAccountId option>
    ResolveCategory: YnabCategoryId -> Async<Result<CategoryRef, string>>
}
let entryDeleteDeletedText = "Die Buchung ist schon gelöscht"
let entryRestoreMergedText = "Die Buchung ist in YNAB mit einer anderen zusammengelegt."

// --------------------------------------------
// Übertragszeilen im Split (ledger-s2f8v, ADR 0113 Nachtrag ledger-s2f8v)
// --------------------------------------------

/// Eine aufgeteilte Buchung mit Übertragszeile, zu der BB nicht so viele lebende Gegenbuchungen kennt, wie sie
/// Übertragszeilen hat (Alt-Split aus YNAB, bis ledger-v7c6q den Altbestand verknüpft). Split ändern, Löschen, Verwerfen
/// und Wiederherstellen lehnen ab: BB könnte die Gegenbuchung nicht mitführen.
let splitCounterpartUnknownReason = "BB kennt die Gegenbuchung dieser Übertragszeile nicht."

// Sperrsätze für eine andere Buchung der Gruppe (Roman, 2026-12-09: eigene Sätze, die die gesperrte Buchung nennen). Sie
// gelten für Split ändern, Löschen, Verwerfen und Wiederherstellen ohne Ziel; die Buchung, an der Roman selbst handelt,
// behält ihre bisherigen Sätze.

/// Eine Gegenbuchung der Aufteilung ist mit einer anderen zusammengelegt.
let splitCounterpartMergedReason = "Eine Gegenbuchung dieser Aufteilung ist mit einer anderen zusammengelegt."
/// Eine Gegenbuchung der Aufteilung ist als mögliche Doublette zurückgehalten.
let splitCounterpartHeldReason = "Eine Gegenbuchung dieser Aufteilung ist als mögliche Doublette zurückgehalten."
/// Die aufgeteilte Buchung ist mit einer anderen zusammengelegt (Roman handelt an einer Gegenbuchung).
let splitOriginMergedReason = "Die aufgeteilte Ursprungsbuchung ist mit einer anderen zusammengelegt."
/// Die aufgeteilte Buchung ist als mögliche Doublette zurückgehalten (Roman handelt an einer Gegenbuchung).
let splitOriginHeldReason = "Die aufgeteilte Ursprungsbuchung ist als mögliche Doublette zurückgehalten."

/// Eine aufgeteilte Buchung mit Übertrag und die Gegenbuchungen ihrer Übertragszeilen, wie BB sie führt (ledger-s2f8v).
type private SplitGroup = {
    Split: Entry
    /// Je Schlüssel von `Split.SplitTransferCounterparts` die Gegenbuchung, wenn sie per `TransferEntryId` auf `Split`
    /// zeigt; gelöschte mit. In der Reihenfolge der Schlüssel.
    Counterparts: (string * Entry) list
}

/// Die Gruppe einer Buchung (ledger-s2f8v): ist sie aufgeteilt mit Übertragszeile oder Zuordnung, ist sie selbst die
/// aufgeteilte Buchung; zeigt sie per `TransferEntryId` auf eine aufgeteilte Buchung, deren Zuordnung sie enthält, ist sie
/// die Gegenbuchung einer Zeile und die Gruppe die der aufgeteilten. Sonst `None`: ein veralteter Zeiger (etwa nach
/// `EntryReplacedInYnab`, das die Zuordnung leert) macht keine Gruppe, sonst nähmen Löschen und Wiederherstellen an ihr
/// eine fremde Aufteilung mit (Review-Fund zu ledger-s2f8v).
let private loadSplitGroup (entry: Entry) : Async<SplitGroup option> =
    async {
        let isSplitWithTransfer (e: Entry) =
            not (List.isEmpty (splitTransferLines e.Splits)) || not e.SplitTransferCounterparts.IsEmpty
        let! split =
            if isSplitWithTransfer entry then
                async.Return (Some entry)
            else
                match entry.TransferEntryId with
                | Some id ->
                    async {
                        let! linked = Ledger.Persistence.loadEntry id
                        return
                            linked
                            |> Option.filter (fun s ->
                                s.Id <> entry.Id
                                && not (List.isEmpty s.Splits)
                                && s.SplitTransferCounterparts |> Map.exists (fun _ counterpartId -> counterpartId = entry.Id))
                    }
                | None -> async.Return None
        match split with
        | None -> return None
        | Some split ->
            let keys = split.SplitTransferCounterparts |> Map.toList
            let! loaded = Ledger.Persistence.loadEntries (keys |> List.map snd)
            let counterparts =
                keys
                |> List.choose (fun (key, id) ->
                    Map.tryFind id loaded
                    |> Option.filter (fun c -> c.Id <> split.Id && c.TransferEntryId = Some split.Id)
                    |> Option.map (fun c -> key, c))
            return Some { Split = split; Counterparts = counterparts }
    }

/// Die Gegenbuchungen der Gruppe, die als lebend zählen: nicht gelöscht, oder zusammengelegt (dann gesperrt, siehe
/// `groupMemberLockReason`). Rein.
let private liveSplitCounterparts (group: SplitGroup) : (string * Entry) list =
    group.Counterparts |> List.filter (fun (_, c) -> c.Removal.IsNone || c.MergedIntoEntryId.IsSome)

/// Kennt BB weniger Gegenbuchungen (`known`), als die Aufteilung Übertragszeilen hat? Rein.
let private splitCounterpartsMissing (splits: TransactionSplit list) (known: int) : bool =
    List.length (splitTransferLines splits) > known

/// Warum ein Befehl eine Buchung der Gruppe nicht mitführen kann (ledger-s2f8v): zurückgehalten oder zusammengelegt.
/// Sonst `None`. Die Sätze nennen die gesperrte Buchung: die aufgeteilte Buchung (`splitOrigin…`), eine Gegenbuchung
/// (`splitCounterpart…`); für `acting`, die Buchung, an der Roman handelt, gelten ihre eigenen Sätze. Ein alter offener
/// Ersatz sperrt seit ledger-cmd1j nicht mehr (ADR 0119). Rein.
let private groupMemberLockReason (group: SplitGroup) (acting: Entry) (member': Entry) : string option =
    let held, merged =
        if member'.Id = acting.Id then possibleDuplicateLockedText, entryRestoreMergedText
        elif member'.Id = group.Split.Id then splitOriginHeldReason, splitOriginMergedReason
        else splitCounterpartHeldReason, splitCounterpartMergedReason
    if isHeldAsPossibleDuplicate member' then Some held
    elif member'.MergedIntoEntryId.IsSome then Some merged
    else None

/// Löschen und Verwerfen einer Gruppe (ledger-s2f8v): warum es nicht geht, oder `None`. `acting` ist die
/// Buchung, an der Roman handelt (ihre eigenen Sperren prüft der Befehl vorher). Jede andere Buchung der Gruppe darf nicht
/// gesperrt sein (`groupMemberLockReason`; geprüft vor dem Löschstand, weil eine zusammengelegte aufgeteilte Buchung
/// auch als gelöscht gilt). Ist `acting` eine Gegenbuchung, darf die aufgeteilte Buchung nicht schon gelöscht sein. BB
/// muss zu jeder Übertragszeile eine lebende Gegenbuchung kennen.
let private groupRemovalRefusal (acting: Entry) (group: SplitGroup) : string option =
    let live = liveSplitCounterparts group
    let others =
        (if group.Split.Id = acting.Id then [] else [ group.Split ])
        @ (live |> List.map snd |> List.filter (fun c -> c.Id <> acting.Id))
    match others |> List.tryPick (groupMemberLockReason group acting) with
    | Some reason -> Some reason
    | None when group.Split.Id <> acting.Id && group.Split.Removal.IsSome -> Some entryDeleteDeletedText
    | None when splitCounterpartsMissing group.Split.Splits (List.length live) -> Some splitCounterpartUnknownReason
    | None -> None

/// Die Ereignisse beim Löschen oder Verwerfen einer Gruppe: an der aufgeteilten Buchung `splitEvent`, an jeder lebenden
/// Gegenbuchung `TransferCounterpartRemovedInBb` mit `reason` (`PartnerEntryId` ist die aufgeteilte Buchung).
let private groupRemovalEvents
    (now: DateTime)
    (group: SplitGroup)
    (splitEvent: LedgerEventBody)
    (reason: TransferCounterpartRemovalReason)
    : LedgerEvent list =
    // Hier nur nicht gelöschte, anders als `liveSplitCounterparts`: eine zusammengelegte hat `groupRemovalRefusal` vorher
    // abgelehnt, und eine gelöschte bekommt kein zweites Wegnehmen.
    let live = group.Counterparts |> List.map snd |> List.filter (fun c -> c.Removal.IsNone)
    { EntryId = group.Split.Id; OccurredAt = now; Actor = UserInBb; Body = splitEvent }
    :: splitGroupEvents now group.Split live (CounterpartRemoved reason)

/// Der Befehl "Buchung erfassen" (ledger-at63w): eine Buchung auf einem Konto ohne Import, mit Actor `UserInBb`.
/// `request` ist an der API-Grenze geprüft (`Validation.validateLedgerBooking`). Konto und Ziel prüft
/// `Validation.resolveLedgerBookingAccounts` gegen die Kassenbuch-Konten; jede Ablehnung ohne Ereignis. Dann derselbe
/// Weg wie Bob (`addCashExpenseWith`): `CashExpenseAdded` ohne `import_id` (ledger-ay81j). Ist das Ziel ein Konto
/// (ledger-n2c7d), stehen `EntryTransferTargetSetInBb` ohne `TransferPayeeId` und die Gegenbuchung im Konto des Ziels
/// (ledger-g6x1m) im selben Anhängen. Seit ledger-cmd1j ohne Push (ADR 0119): `PushFailure` ist immer `None`.
let addLedgerBooking
    (now: DateTime)
    (entryId: EntryId)
    (tools: LedgerBookingTools)
    (request: LedgerBookingRequest)
    : Async<Result<LedgerBookingCreated, string>> =
    async {
        let! ledgerAccounts = tools.LedgerAccounts ()
        let! importAccount = tools.ImportAccount ()
        match Server.Validation.resolveLedgerBookingAccounts ledgerAccounts importAccount request with
        // Die Sätze durch ein Leerzeichen getrennt wie bei `validateLedgerBooking` an der API-Grenze.
        | Error reasons -> return Error (String.concat " " reasons)
        | Ok (account, transferTarget) ->
            let! category =
                match request.Target with
                | Some (BookOnCategory categoryId) ->
                    async {
                        let! resolved = tools.ResolveCategory categoryId
                        return resolved |> Result.map Some
                    }
                | _ -> async.Return (Ok None)
            match category with
            | Error reason -> return Error reason
            | Ok category ->
                let input =
                    cashBookingInput {
                        AccountId = account.LedgerAccountId
                        Date = request.Date
                        Amount = request.Amount
                        IsOutflow = request.IsOutflow
                        Payee = request.PayeeName
                        Memo = request.Memo
                        Category = category
                    }
                let counterpart = transferTarget |> Option.map (fun targetAccount -> newEntryId (), targetAccount)
                let followUps =
                    match counterpart with
                    | None -> []
                    | Some (counterpartId, targetAccount) ->
                        [ EntryTransferTargetSetInBb {
                              OldCategory = None
                              OldPayee = input.Payee
                              OldTransferAccountId = None
                              NewTransferAccountId = targetAccount.Id
                              NewTransferAccountName = targetAccount.Name
                              TransferPayeeId = None
                              NewPayee = Some (transferPayeeName targetAccount.Name)
                              CounterpartEntryId = Some counterpartId } ]
                let pairEventsOf (side: Entry) =
                    match counterpart with
                    | Some (counterpartId, targetAccount) ->
                        transferPairEvents
                            now
                            side
                            None
                            (CounterpartAdded (counterpartId, targetAccount.Id, Some account.LedgerAccountId, account.Name))
                    | None -> []
                do! addCashExpenseWith followUps pairEventsOf UserInBb now entryId input |> Async.Ignore
                let (EntryId id) = entryId
                return Ok { EntryId = id; AccountName = account.Name; PushFailure = None }
    }

let discardNotCapturedText = "Nur eine in BB erfasste Buchung lässt sich so zurücknehmen"
let discardReconciledText = "Die Buchung ist abgeglichen"

/// "Rückgängig" nach dem Erfassen (ledger-at63w, ADR "Erfasste Buchung verwerfen"): schreibt `EntryDiscardedInBb` ohne
/// YNAB-Id (Actor `UserInBb`). Nur für eine Buchung, die mit `CashExpenseAdded` durch `UserInBb` entstand, nicht
/// gelöscht und nicht abgeglichen ist; sonst Ablehnung ohne Ereignis. Eine wartende Buchung lehnt der erste Zweig mit
/// dem Satz der Wartesperre ab (ADR 0093 Punkt 6). Unter der Schreib-Sperre. `origin` liefert den Actor des ersten
/// Ereignisses der Buchung.
/// Bei einem ganzen Übertrag nimmt BB die andere Seite im selben Anhängen weg (ledger-n2c7d); ist die andere Seite eine
/// vorhandene Buchung (verbunden oder ein Import, der die Gegenbuchung ersetzt hat, `transferPairOrigin`), löst BB
/// stattdessen die Verbindung (`TransferCounterpartUnlinkedInBb` mit ihrer Kategorie von davor, ledger-s5ytq; ohne Konto
/// der Erfassung im Kassenbuch `discardUnlinkAccountUnknownText`). Eine Aufteilung mit Übertragszeilen verwirft BB mit
/// dem Wegnehmen jeder lebenden Gegenbuchung ihrer Zeilen (`PartnerDiscarded`) im selben Anhängen (ledger-s2f8v,
/// `groupRemovalEvents`). Ein Übertrag mit unbekannter anderer Seite (`transferPartnerUnknownReason`), eine
/// Übertragszeile ohne bekannte Gegenbuchung (`splitCounterpartUnknownReason`) und eine gesperrte Gegenbuchung
/// (`groupRemovalRefusal`) lehnen ab. Seit ledger-cmd1j ohne YNAB-Löschen (ADR 0119); ein alter offener Ersatz sperrt
/// nicht mehr.
let discardCapturedBooking
    (now: DateTime)
    (origin: EntryId -> Async<(Actor * LedgerEventBody) option>)
    (entryId: EntryId)
    : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry ->
                match! origin entryId with
                | Some (UserInBb, CashExpenseAdded _) when entry.Cleared = Reconciled -> return Error discardReconciledText
                | Some (UserInBb, CashExpenseAdded _) ->
                    // ledger-g6x1m: die andere Seite eines Übertrags fällt im selben Schritt weg.
                    let! partner = loadPairPartner entry
                    let record (otherSide: TransferPairChange) =
                        async {
                            do!
                                Ledger.Persistence.appendAndApply (
                                    { EntryId = entryId
                                      OccurredAt = now
                                      Actor = UserInBb
                                      Body = EntryDiscardedInBb { YnabTransactionId = None } }
                                    :: transferPairEvents now entry partner otherSide
                                )
                            return Ok ()
                        }
                    // ledger-s2f8v: eine Aufteilung mit Übertragszeilen nimmt die Gegenbuchungen der Zeilen mit.
                    match! loadSplitGroup entry with
                    | Some group ->
                        match groupRemovalRefusal entry group with
                        | Some reason -> return Error reason
                        | None ->
                            do!
                                Ledger.Persistence.appendAndApply (
                                    groupRemovalEvents now group (EntryDiscardedInBb { YnabTransactionId = None }) PartnerDiscarded
                                )
                            return Ok ()
                    | None ->
                        match! removalRefusalInLedger splitCounterpartUnknownReason entry partner with
                        | Some reason -> return Error reason
                        | None ->
                            // ledger-s5ytq: ist die andere Seite eine vorhandene Buchung, löst BB die Verbindung, statt
                            // sie wegzunehmen.
                            let! origin =
                                match partner with
                                | Some p -> transferPairOriginOf entry p
                                | None -> async.Return WithOwnCounterpart
                            match origin with
                            | WithOwnCounterpart -> return! record (CounterpartRemoved PartnerDiscarded)
                            | WithExistingEntry category ->
                                let! accounts = Ledger.Persistence.loadAccounts ()
                                match ledgerAccountNameIn accounts entry.AccountId with
                                | None -> return Error discardUnlinkAccountUnknownText
                                | Some ownName -> return! record (CounterpartUnlinked (ownName, category))
                | _ -> return Error discardNotCapturedText
        }
    )

/// Der Weg zurück (ledger-qvjvs, ledger-n2c7d; bis ledger-cmd1j der Zweig ohne YNAB-Ziel, seitdem der einzige Weg,
/// ADR 0119): ein Übertrag zwischen Budget-Konten wird wieder eine normale Buchung. BB muss die andere Seite kennen (`removalRefusalInLedger`: an der Gegenbuchung einer Split-Zeile `splitCounterpartTransferReason`,
/// sonst `transferPartnerUnknownReason`). Dann `EntryTransferTargetClearedInBb` (Payee von vor dem Übertrag, ohne ihn
/// „ohne Payee“) und im selben Anhängen die Folge an der anderen Seite: BB nimmt sie weg (`TransferCleared`). Ist sie ein
/// Bankimport, gilt R1 (`transferPartnerBankImportReason`, Ablehnung ohne Ereignis), außer die handelnde Seite ist selbst
/// ein Bankimport: dann löst BB die Verbindung (`TransferCounterpartUnlinkedInBb`, ledger-xbgv2, Roman 2026-12-13), beide
/// bleiben als normale Buchungen stehen. Ist das Paar durch Verbinden entstanden (ledger-g4d0b), löst BB immer, auch ohne
/// Bankimport, und die andere Seite trägt ihre Kategorie von vor dem Verbinden (`linkedPairCategory`). Fehlt dafür das
/// eigene Konto im Kassenbuch, `transferUnlinkAccountUnknownText`. Nach dem Lösen nennt die Antwort die gelöste Seite
/// (`OtherSideEntryId`), damit der Client ihre Zeile neu lädt.
/// Läuft innerhalb von `setEntryCategory`.
let private clearTransfer
    (now: DateTime)
    (entry: Entry)
    (names: Map<Guid, string>)
    (newCategory: CategoryRef option)
    : Async<Result<CategoryChangeOutcome, string>> =
    async {
        let! partner = loadPairPartner entry
        match entry.TransferAccountId, partner with
        | Some oldTarget, Some p ->
            let! partnerIsImport = partnerIsBankImport partner
            let! linkedCategory = linkedPairCategory entry p
            let! accounts = Ledger.Persistence.loadAccounts ()
            let unlink (newCategory: CategoryRef option) =
                async {
                    match ledgerAccountNameIn accounts entry.AccountId with
                    | None -> return Error transferUnlinkAccountUnknownText
                    | Some ownName ->
                        let (EntryId other) = p.Id
                        return
                            Ok (
                                transferPairEvents now entry partner (CounterpartUnlinked (ownName, newCategory)),
                                Some other
                            )
                }
            let! otherSide =
                async {
                    match linkedCategory with
                    | Some newCategory -> return! unlink newCategory
                    | None when not partnerIsImport ->
                        return Ok (transferPairEvents now entry partner (CounterpartRemoved TransferCleared), None)
                    | None ->
                        let! selfIsImport = entryIsBankImport entry.Id
                        if not selfIsImport then return Error transferPartnerBankImportReason
                        else return! unlink None
                }
            match otherSide with
            | Error reason -> return Error reason
            | Ok (otherSideEvents, unlinkedSide) ->
                do!
                    Ledger.Persistence.appendAndApply (
                        reviewMarkEvent entry.Id now UserInBb (
                            EntryTransferTargetClearedInBb {
                                OldTransferAccountId = oldTarget
                                NewCategory = newCategory
                                OldPayee = entry.Payee
                                NewPayee = entry.PayeeBeforeTransfer
                            }
                        )
                        :: otherSideEvents
                    )
                return
                    Ok
                        { Previous = entry.Category |> Option.map (categoryChoiceOf names)
                          Change = CategoryChanged
                          WriteBack = CategoryNotSent
                          PreviousTransferAccountId = Some oldTarget
                          LinkedCounterpartDate = None
                          OtherSideEntryId = unlinkedSide }
        | _ ->
            let! refusal = removalRefusalInLedger splitCounterpartTransferReason entry partner
            return Error (refusal |> Option.defaultValue transferPartnerUnknownReason)
    }

/// Der Befehl `setEntryCategory` (ADR 0055): lädt die Buchung, lehnt Unzulässiges ab (Fehler, kein Ereignis) und
/// schreibt bei einer Änderung `EntryRecategorized` (Actor `UserInBb`). Ziel gleich Ist (`categorizationIdentity`): kein
/// Ereignis, `CategoryUnchanged`. Läuft unter der Schreib-Sperre (`WriteGuard`). Bei einem Übertrag zwischen
/// Budget-Konten ist es der Weg zurück zur normalen Buchung (`clearTransfer`, ledger-qvjvs). Seit ledger-cmd1j ohne
/// Rückschreibung nach YNAB (ADR 0119): `WriteBack` ist immer `CategoryNotSent`. Eine Kategorie auf einem Konto
/// außerhalb des Budgets lehnt er ab (`categoryAccountNotBudgetText`, ledger-hhgab), `None` räumt dort eine alte ab.
let setEntryCategory
    (now: DateTime)
    (entryId: EntryId)
    (target: YnabCategoryId option)
    : Async<Result<CategoryChangeOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry ->
                match categoryNotChangeable entry with
                | Some reason when reason <> SkipTransfer -> return Error (categoryNotChangeableText reason)
                | blocked ->
                    let! names = Ledger.Persistence.loadCategoryNames ()
                    let! accounts = Ledger.Persistence.loadAccounts ()

                    let targetRef : Result<CategoryRef option, string> =
                        match target with
                        | None -> Ok None
                        | Some _ when Server.Validation.accountOutsideBudget accounts entry.AccountId ->
                            Error (categoryNotChangeableText SkipOutsideBudget)
                        | Some categoryId ->
                            let (YnabCategoryId id) = categoryId
                            match Map.tryFind id names with
                            | Some name -> Ok (Some { CategoryId = categoryId; CategoryName = name })
                            | None -> Error "Unbekannte Kategorie"

                    match targetRef with
                    | Error reason -> return Error reason
                    | Ok newCategory when blocked = Some SkipTransfer -> return! clearTransfer now entry names newCategory
                    | Ok newCategory ->
                        let previous = entry.Category |> Option.map (categoryChoiceOf names)
                        let outcome change =
                            { Previous = previous
                              Change = change
                              WriteBack = CategoryNotSent
                              PreviousTransferAccountId = None
                              LinkedCounterpartDate = None
                              OtherSideEntryId = None }

                        if categorizationIdentity entry.Category entry.Splits = categorizationIdentity newCategory [] then
                            return Ok (outcome CategoryUnchanged)
                        else
                            do!
                                Ledger.Persistence.appendAndApply [
                                    reviewMarkEvent entryId now UserInBb (
                                        EntryRecategorized {
                                            OldCategory = entry.Category
                                            NewCategory = newCategory
                                            OldSplits = []
                                            NewSplits = []
                                            OldPayee = entry.Payee
                                            NewPayee = entry.Payee
                                            SplitTransferCounterparts = None
                                        }
                                    )
                                ]
                            return Ok (outcome CategoryChanged)
        }
    )

// ============================================
// Kategorie für eine ganze Auswahl (ledger-w29y6)
// ============================================

/// Setzt die Kategorie (oder "ohne Kategorie") für die ganze Auswahl. Eine unbekannte Ziel-Kategorie lehnt den ganzen
/// Befehl ab (Fehler, kein Ereignis). Je Buchung wie `setEntryCategory`: nicht änderbar (`categoryNotChangeable`) oder
/// Ziel gleich Ist (`categorizationIdentity`) wird übersprungen, ohne Ereignis; eine Buchung auf einem Konto außerhalb
/// des Budgets immer (`SkipOutsideBudget`, ledger-hhgab), auch bei "ohne Kategorie". Für jede geänderte Buchung steht ein
/// eigenes `EntryRecategorized`, alle in einem Schreiben; jedes `WriteBack` ist `CategoryNotSent` (ohne Rückschreibung
/// seit ledger-cmd1j, ADR 0119). Läuft unter der Schreib-Sperre (`WriteGuard`).
let setEntryCategoryBatch
    (now: DateTime)
    (selection: ReviewMarkBatchSelection)
    (target: YnabCategoryId option)
    : Async<Result<CategoryBatchOutcome, string>> =
    WriteGuard.exclusive (
        async {
            let! names = Ledger.Persistence.loadCategoryNames ()

            let targetRef : Result<CategoryRef option, string> =
                match target with
                | None -> Ok None
                | Some categoryId ->
                    let (YnabCategoryId id) = categoryId
                    match Map.tryFind id names with
                    | Some name -> Ok (Some { CategoryId = categoryId; CategoryName = name })
                    | None -> Error "Unbekannte Kategorie"

            match targetRef with
            | Error reason -> return Error reason
            | Ok newCategory ->
                let! ids = resolveReviewMarkBatchSelection selection
                let candidates = ResizeArray<Entry>()
                let skipped = ResizeArray<CategorySkipReason>()
                let mutable unchanged = 0

                let! entries = Ledger.Persistence.loadEntries ids
                let! accounts = Ledger.Persistence.loadAccounts ()
                let outsideBudget = outsideBudgetAccountIds accounts

                for entryId in ids do
                    match Map.tryFind entryId entries with
                    | None -> skipped.Add SkipNotFound
                    | Some entry when isHeldAsPossibleDuplicate entry -> skipped.Add SkipPossibleDuplicate
                    | Some entry ->
                        match categoryNotChangeable entry with
                        | Some reason -> skipped.Add reason
                        | None when outsideBudget.Contains entry.AccountId -> skipped.Add SkipOutsideBudget
                        | None ->
                            if categorizationIdentity entry.Category entry.Splits = categorizationIdentity newCategory [] then
                                unchanged <- unchanged + 1
                            else
                                candidates.Add entry

                let changed = candidates |> Seq.toList

                if not (List.isEmpty changed) then
                    do!
                        Ledger.Persistence.appendAndApply [
                            for entry in changed ->
                                reviewMarkEvent entry.Id now UserInBb (
                                    EntryRecategorized {
                                        OldCategory = entry.Category
                                        NewCategory = newCategory
                                        OldSplits = []
                                        NewSplits = []
                                        OldPayee = entry.Payee
                                        NewPayee = entry.Payee
                                        SplitTransferCounterparts = None
                                    }
                                )
                        ]

                let outcomes : CategoryBatchChange list =
                    [ for entry in changed ->
                        let (EntryId id) = entry.Id
                        { EntryId = id
                          Previous = entry.Category |> Option.map (categoryChoiceOf names)
                          WriteBack = CategoryNotSent } ]

                return Ok { Changed = outcomes; UnchangedCount = unchanged; Skipped = skipped |> Seq.toList }
        }
    )

// ============================================
// Split-Schreibweg (ADR 0058, ledger-kxme4)
// ============================================

let private replacementSuffix = System.Text.RegularExpressions.Regex(@"^(.*):r(\d+)$")

/// Zerlegt eine `import_id` in Stamm und Zahl der bisherigen Ersätze (`BB:abc:r2` ist
/// `BB:abc` und 2; ohne Suffix ist die Zahl 0). Rein.
let private splitReplacementSuffix (importId: string) : string * int =
    let m = replacementSuffix.Match importId
    if m.Success then m.Groups.[1].Value, int m.Groups.[2].Value else importId, 0

/// Die aktuelle `import_id` einer Buchung: unter ihren `import_id`-Verknüpfungen die mit der
/// höchsten Ersatz-Zahl (ADR 0058, Punkt 2; Ersätze schrieb BB bis ledger-cmd1j). Rein.
let currentImportId (links: EntryLink list) : string option =
    links
    |> List.filter (fun l -> l.System = ImportIdSystem)
    |> List.sortBy (fun l -> snd (splitReplacementSuffix l.Value))
    |> List.tryLast
    |> Option.map (fun l -> l.Value)

/// Die Form einer Split-Anfrage nach der Prüfung: eine Kategorie (Aufheben oder
/// gewöhnliche Kategorie) oder mindestens zwei Zeilen.
type SplitRequest =
    | SingleLine of CategoryRef option
    | MultipleLines of TransactionSplit list

let private formatAmount (value: decimal) : string =
    value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)

/// Prüft die Zeilen einer Split-Anfrage gegen den Buchungsbetrag (ADR 0058, Punkt 1; die
/// Invarianten stehen in `Shared.Domain.mkSplits`, ADR 0006). Leere Liste: abgelehnt. Eine
/// Zeile: Kategorie oder unkategorisiert, voller Betrag; eine einzelne Übertrags-Zeile ist
/// abgelehnt. Zwei oder mehr: `mkSplits`. Rein. Die Kategorie-Namen prüft der Befehl danach
/// gegen den Bestand (`SingleLine` trägt hier nur die Id mit dem übergebenen Namen).
let classifySplitLines (total: Money) (lines: TransactionSplit list) : Result<SplitRequest, string> =
    match lines with
    | [] -> Error "Es fehlen die Zeilen des Splits"
    | [ single ] ->
        if single.Amount.Currency <> total.Currency || abs (single.Amount.Amount - total.Amount) > 0.01m then
            Error "Eine einzelne Zeile muss den ganzen Buchungsbetrag tragen"
        else
            match single.Target with
            | ToTransfer _ -> Error "Eine einzelne Übertrags-Zeile ist kein Split"
            | ToCategory (id, name) -> Ok (SingleLine (Some { CategoryId = id; CategoryName = name }))
            | Uncategorized -> Ok (SingleLine None)
    | many ->
        match mkSplits total many with
        | Ok splits -> Ok (MultipleLines splits)
        | Error (SumMismatch (expected, actual)) ->
            Error $"Die Summe der Zeilen ({formatAmount actual}) weicht vom Betrag ({formatAmount expected}) ab"
        | Error CurrencyMismatch -> Error "Die Zeilen haben nicht dieselbe Währung wie die Buchung"
        | Error (TooFewLines _) -> Error "Ein Split braucht mindestens zwei Zeilen"

/// Setzt die Namen der Kategorien aus dem Bestand ein und lehnt unbekannte ab.
let private resolveSplitNames
    (names: Map<Guid, string>)
    (request: SplitRequest)
    : Result<CategoryRef option * TransactionSplit list, string> =
    let live (YnabCategoryId id as categoryId) (name: string) =
        match Map.tryFind id names with
        | Some current -> Some (categoryId, Ledger.Persistence.liveCategoryName names categoryId name)
        | None -> None

    match request with
    | SingleLine None -> Ok (None, [])
    | SingleLine (Some category) ->
        match live category.CategoryId category.CategoryName with
        | Some (id, name) -> Ok (Some { CategoryId = id; CategoryName = name }, [])
        | None -> Error "Unbekannte Kategorie"
    | MultipleLines lines ->
        let resolved =
            lines
            |> List.map (fun line ->
                match line.Target with
                | ToCategory (id, name) ->
                    match live id name with
                    | Some (resolvedId, resolvedName) ->
                        Ok { line with Target = ToCategory (resolvedId, resolvedName) }
                    | None -> Error "Unbekannte Kategorie"
                | _ -> Ok line)
        match resolved |> List.tryPick (function Error e -> Some e | Ok _ -> None) with
        | Some e -> Error e
        | None -> Ok (None, resolved |> List.choose (function Ok l -> Some l | Error _ -> None))

/// Warum eine Buchung nicht aufgeteilt oder in ihrem Split geändert werden kann (ADR 0058,
/// Punkt 6 und 7), oder `None`. Rein.
let splitNotChangeableReason (entry: Entry) : string option =
    match entry.Removal with
    | Some removal -> Some (removedRefusal removal)
    | None ->
    if entry.Cleared = Reconciled then Some "Abgeglichene Buchungen lassen sich nicht aufteilen"
    elif entry.Category.IsNone
         && List.isEmpty entry.Splits
         && (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome) then
        Some "Ein Übertrag zwischen Budget-Konten lässt sich nicht aufteilen"
    else None

/// Der Sperrsatz für eine Split-Buchung mit einer `import_id` aus YNAB (ADR 0058, Punkt 2): sie lässt sich nur aufteilen,
/// nicht ändern oder aufheben.
let foreignImportIdChangeReason =
    "Eine Split-Buchung mit einer import_id aus YNAB lässt sich nur aufteilen, nicht ändern oder aufheben"

/// Hat die Buchung eine `import_id`, die nicht von BB stammt (`isBbOwnImportId`)? Rein.
let private hasForeignImportId (importId: string option) : bool =
    match importId with
    | Some id -> not (isBbOwnImportId id)
    | None -> false

/// Die Sperren des Split-Schreibwegs für den Lesepfad (ledger-pafkp), nach denselben Regeln wie `setEntrySplits`: lokale
/// Sperren aus `splitNotChangeableReason` und eine Fremd-`import_id` (sperrt nur Ändern und Aufheben; bei einer
/// unaufgeteilten Buchung heißt das: eine Aufteilung ließe sich danach nicht mehr zurücknehmen, der Client lässt
/// "Rückgängig" dann weg). `importId` kommt von außen (Verknüpfungen), die Funktion bleibt rein. `None`, wenn nichts
/// gesperrt ist. Ein alter offener Ersatz zählt seit ledger-cmd1j nicht mehr (ADR 0119).
let splitLocksOf (importId: string option) (entry: Entry) : SplitLocks option =
    let cannotSplit = splitNotChangeableReason entry

    let cannotChange =
        match cannotSplit with
        | Some reason -> Some reason
        | None -> if hasForeignImportId importId then Some foreignImportIdChangeReason else None

    if cannotSplit.IsNone && cannotChange.IsNone then
        None
    else
        Some { CannotSplitReason = cannotSplit; CannotChangeReason = cannotChange }

// ============================================
// Betrag ändern: Sperren (ADR 0092, ledger-m7mye)
// ============================================

/// Der Sperrgrund für den Betrag einer Buchung, die nicht mehr zählt, etwa „Gelöscht, der Betrag lässt sich nicht
/// ändern“ (ledger-k2p9w).
let amountRemovedReason (removal: EntryRemovalView) : string =
    removedLockReason removal "der Betrag lässt sich nicht ändern"
let amountReconciledReason = "Abgeglichen, der Betrag lässt sich nicht ändern"
/// Ein Übertrag, dessen Gegenbuchung BB nicht kennt (ledger-t4rk8): BB könnte sie nicht mitziehen. Seit ledger-cmd1j
/// verknüpft kein Spiegel sie mehr nachträglich, die Sperre bleibt.
let amountTransferUnlinkedReason =
    "BB kennt die andere Seite dieses Übertrags nicht, der Betrag lässt sich nicht ändern."
/// Die Gegenbuchung einer Split-Übertrags-Zeile (ledger-t4rk8, ADR 0092 Nachtrag 2026-11-10): ihr Betrag folgt der
/// Zeile in der Aufteilung der Ursprungsbuchung, BB zieht sie beim Speichern der Aufteilung mit.
let amountSplitCounterpartReason =
    "Gegenbuchung einer Aufteilung, der Betrag ändert sich über die Aufteilung der Ursprungsbuchung"
/// `setEntrySplitsWithAmount` für eine unaufgeteilte Buchung: ihr Betrag geht über `setEntryAmount`.
let amountNotSplitReason = "Die Buchung ist nicht aufgeteilt, der Betrag geht ohne Aufteilung"

/// Eine Bewertungsbuchung (ledger-nwd34, ADR 0117 Nachtrag 2026-12-21 Punkt 5): Betrag, Datum und Konto stehen fest wie
/// bei einer importierten Buchung; Memo und Kategorie ändern sich, löschen geht.
let amountValuationReason = "Bewertung aus dem Depotbestand, der Betrag lässt sich nicht ändern"

/// Lehnt den Befehl für eine Bewertungsbuchung ab, ohne Ereignis, sonst `run`.
let private refuseValuationAmount (entryId: EntryId) (run: unit -> Async<Result<'T, string>>) : Async<Result<'T, string>> =
    async {
        let! origin = Ledger.Persistence.loadEntryOrigin entryId
        if isValuationOrigin origin then return Error amountValuationReason else return! run ()
    }

/// Ist die Buchung ein Übertrag (ganz, auf Buchungsebene)?
let private isWholeTransfer (entry: Entry) : bool =
    entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome

/// Warum der Betrag einer Buchung sich nicht ändern lässt (ADR 0092 Punkt 3 mit Nachtrag 2026-11-10), oder `None`. Die
/// eine Quelle der Regel: die Befehle (`setEntryAmount`, `setEntrySplitsWithAmount`) und der Lesepfad
/// (`LedgerEntryView.AmountLockReason`) lesen beide diese Funktion. `partner` ist die Gegenbuchung eines Übertrags
/// (`TransferEntryId` aufgelöst). Gesperrt sind Buchungen, die nicht mehr zählen (mit dem Wort ihres Grunds,
/// ledger-k2p9w) und abgeglichene; bei einem Übertrag zusätzlich: Gegenbuchung nicht im Kassenbuch, Gegenbuchung einer
/// Aufteilung, Gegenbuchung weggenommen oder abgeglichen. Seit ledger-cmd1j sperren weder „wartet auf YNAB“ noch ein
/// alter Fehlschlag der Rückschreibung (ADR 0119). Rein.
let amountNotChangeableReason (entry: Entry) (partner: Entry option) : string option =
    let removed (removal: EntryRemoval) = Some (amountRemovedReason (removalShown removal))
    let partnerReason =
        if not (isWholeTransfer entry) then
            None
        else
            match partner with
            | None -> Some amountTransferUnlinkedReason
            | Some p when not (List.isEmpty p.Splits) -> Some amountSplitCounterpartReason
            | Some (Removed removal) -> removed removal
            | Some p when p.Cleared = Reconciled -> Some amountReconciledReason
            | Some _ -> None
    match entry.Removal with
    | Some removal -> removed removal
    | None ->
    if entry.Cleared = Reconciled then Some amountReconciledReason
    else partnerReason

/// Der Sperrgrund des Betrags mit der Herkunft der Buchung: eine Bewertung ist immer gesperrt, sonst
/// `amountNotChangeableReason`. Der Lesepfad nutzt diese Funktion mit der Herkunft der Sicht.
let amountLockReasonFor (valuation: bool) (entry: Entry) (partner: Entry option) : string option =
    if valuation then Some amountValuationReason else amountNotChangeableReason entry partner

/// Die Gegenbuchung eines Übertrags aus dem Kassenbuch (`TransferEntryId`), oder `None`.
let private loadTransferPartner (entry: Entry) : Async<Entry option> =
    match entry.TransferEntryId with
    | Some partnerId -> Ledger.Persistence.loadEntry partnerId
    | None -> async.Return None

/// Plant die Gegenbuchungen der Übertragszeilen beim Speichern einer Aufteilung (ledger-s2f8v,
/// `splitCounterpartEvents`). Abgelehnt, ohne Ereignis: zu einer alten Übertragszeile kennt BB keine lebende Gegenbuchung
/// (`splitCounterpartUnknownReason`), ein neues Zeilenziel (Kassenbuch-Konto, ledger-pjqs6) ist unbekannt, geschlossen,
/// außerhalb des Budgets oder das eigene Konto (`Validation.checkTransferTargetInLedger` wie beim Übertrag, seit
/// ledger-fb961 auch ein BB-eigenes Konto im Budget; steht die Buchung außerhalb des Budgets, geht keine Übertragszeile),
/// oder eine Gegenbuchung, an der ein
/// Ereignis stünde, ist zurückgehalten oder zusammengelegt (`groupMemberLockReason`, die Sätze
/// `splitCounterpart…`).
let private planSplitCounterparts
    (now: DateTime)
    (entry: Entry)
    (lines: TransactionSplit list)
    : Async<Result<SplitCounterpartPlan, string>> =
    async {
        let! group = loadSplitGroup entry
        let live =
            match group with
            | Some g when g.Split.Id = entry.Id -> liveSplitCounterparts g
            | _ -> []
        if splitCounterpartsMissing entry.Splits (List.length live) then
            return Error splitCounterpartUnknownReason
        else
            let! accounts = Ledger.Persistence.loadAccounts ()
            // Die Buchung steht in einem Kassenbuch-Konto, und Konten löscht BB nicht: fehlt es hier, ist das ein
            // Programmierfehler, kein Fall für einen leeren Namen im Payee der neuen Gegenbuchung.
            let own =
                match accounts |> List.tryFind (fun a -> a.Id = entry.AccountId) with
                | Some account -> account
                | None -> invalidOp $"Kein Kassenbuch-Konto {entry.AccountId} für die aufgeteilte Buchung {entry.Id}"
            let checkedTargets =
                splitTransferLines lines
                |> List.map fst
                |> List.distinct
                |> List.map (fun target ->
                    target, Server.Validation.checkTransferTargetInLedger accounts own.Id target)
            match checkedTargets |> List.tryPick (fun (_, r) -> match r with Error e -> Some e | Ok _ -> None) with
            | Some reason -> return Error reason
            | None ->
                let targets =
                    checkedTargets
                    |> List.choose (fun (target, r) ->
                        match r with
                        | Ok account -> Some (target, { Account = account.Id; AccountName = account.Name })
                        | Error _ -> None)
                    |> Map.ofList
                let newIds = lines |> List.map (fun _ -> newEntryId ())
                let plan =
                    splitCounterpartEvents now entry (counterpartTransferTargetOf own) own.Name live lines targets newIds
                let touched = plan.Events |> List.map (fun e -> e.EntryId) |> Set.ofList
                // `live` sind Gegenbuchungen, `entry` ist die aufgeteilte Buchung: der Zweig für `acting` in
                // `groupMemberLockReason` ist unerreichbar.
                let lock =
                    match group with
                    | Some g ->
                        live
                        |> List.tryPick (fun (_, c) ->
                            if touched.Contains c.Id then groupMemberLockReason g entry c else None)
                    | None -> None
                match lock with
                | Some reason -> return Error reason
                | None -> return Ok plan
    }

/// Der gemeinsame Ablauf von `setEntrySplits` und `setEntrySplitsWithAmount`. `newAmount`: der neue Betrag mit
/// Vorzeichen (ADR 0092 Punkt 3), dann gelten zusätzlich die Betrags-Sperren, die Zeilen werden gegen den neuen Betrag
/// geprüft, und vor `EntryRecategorized` steht `EntryAmountChangedInBb`. Die Gegenbuchungen der Übertragszeilen führt BB
/// selbst (ledger-s2f8v, `planSplitCounterparts`): ihre Ereignisse stehen im selben Anhängen hinter `EntryRecategorized`,
/// das die neue Zuordnung trägt (`SplitTransferCounterparts = Some`). Eine aufgeteilte Buchung mit Fremd-`import_id`
/// lässt sich nicht ändern oder aufheben (`foreignImportIdChangeReason`). Seit ledger-cmd1j ohne Push (ADR 0119):
/// `WriteBack` ist immer `CategoryNotSent`; ein alter offener Ersatz oder Fehlschlag sperrt nicht mehr. Unter der
/// Schreib-Sperre. Eine Zeile mit Kategorie auf einem Konto außerhalb des Budgets lehnt sie ab
/// (`categoryAccountNotBudgetText`, ledger-hhgab).
let private changeSplits
    (now: DateTime)
    (entryId: EntryId)
    (lines: TransactionSplit list)
    (newAmount: decimal option)
    : Async<Result<CategoryChangeOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry ->
                let! partner = loadTransferPartner entry
                let! origin = Ledger.Persistence.loadEntryOrigin entryId
                let! accounts = Ledger.Persistence.loadAccounts ()
                let hasCategoryLine =
                    lines |> List.exists (fun line -> match line.Target with ToCategory _ -> true | _ -> false)
                let amountLock =
                    match newAmount with
                    | _ when isValuationOrigin origin && not (List.isEmpty (splitTransferLines lines)) ->
                        Some valuationTransferReason
                    | None -> None
                    | Some _ when List.isEmpty entry.Splits -> Some amountNotSplitReason
                    | Some _ -> amountNotChangeableReason entry partner
                match amountLock, splitNotChangeableReason entry with
                | Some reason, _ -> return Error reason
                | None, Some reason -> return Error reason
                | None, None ->
                    let total =
                        match newAmount with
                        | Some amount -> { entry.Amount with Amount = amount }
                        | None -> entry.Amount
                    let amountChanged = total <> entry.Amount
                    // Die Übertragszeilen ändert die Namensauflösung nicht, deshalb plant BB auf den eingegangenen Zeilen.
                    let! counterpartPlan = planSplitCounterparts now entry lines
                    match counterpartPlan, classifySplitLines total lines with
                    | Error reason, _ -> return Error reason
                    // Nach dem Plan: eine Übertragszeile nennt ihren eigenen Grund (`transferAccountNotBudgetText`).
                    | _ when hasCategoryLine && Server.Validation.accountOutsideBudget accounts entry.AccountId ->
                        return Error Server.Validation.categoryAccountNotBudgetText
                    | _, Error reason -> return Error reason
                    | Ok counterpartPlan, Ok request ->
                        let! names = Ledger.Persistence.loadCategoryNames ()

                        match resolveSplitNames names request with
                        | Error reason -> return Error reason
                        | Ok (newCategory, newSplits) ->
                            let! links = Ledger.Persistence.linksForEntry entryId
                            let previous = entry.Category |> Option.map (categoryChoiceOf names)
                            let outcome change =
                                { Previous = previous
                                  Change = change
                                  WriteBack = CategoryNotSent
                                  PreviousTransferAccountId = None
                                  LinkedCounterpartDate = None
                                  OtherSideEntryId = None }
                            let categorizationChanged =
                                categorizationIdentity entry.Category entry.Splits
                                <> categorizationIdentity newCategory newSplits

                            if not categorizationChanged && not amountChanged then
                                return Ok (outcome CategoryUnchanged)
                            elif not (List.isEmpty entry.Splits) && hasForeignImportId (currentImportId links) then
                                return Error foreignImportIdChangeReason
                            else
                                // Der Betrag zuerst: `EntryRecategorized` prüft die Zeilen gegen den Betrag der Buchung
                                // (`requireCategoryXorSplits`).
                                let amountEvent =
                                    if amountChanged then
                                        [ reviewMarkEvent entryId now UserInBb (
                                              EntryAmountChangedInBb { OldAmount = entry.Amount; NewAmount = total }
                                          ) ]
                                    else
                                        []
                                let recategorized =
                                    if categorizationChanged then
                                        [ reviewMarkEvent entryId now UserInBb (
                                              EntryRecategorized {
                                                  OldCategory = entry.Category
                                                  NewCategory = newCategory
                                                  OldSplits = entry.Splits
                                                  NewSplits = newSplits
                                                  OldPayee = entry.Payee
                                                  NewPayee = entry.Payee
                                                  SplitTransferCounterparts = Some counterpartPlan.Counterparts
                                              }
                                          ) ]
                                    else
                                        []
                                do!
                                    Ledger.Persistence.appendAndApply (
                                        amountEvent @ recategorized @ counterpartPlan.Events
                                    )
                                return Ok (outcome CategoryChanged)
        }
    )

/// Der Befehl `setEntrySplits` (ADR 0058): lädt die Buchung, lehnt Unzulässiges ab (Fehler, kein Ereignis) und schreibt
/// bei einer Änderung `EntryRecategorized` (Actor `UserInBb`, mit `NewSplits` bzw. beim Aufheben `NewCategory`) samt den
/// Gegenbuchungen der Übertragszeilen. Ziel gleich Ist: kein Ereignis. Eine Übertragszeile an einer Bewertung lehnt
/// es ab (`valuationTransferReason`, ledger-nwd34). Läuft unter der Schreib-Sperre (`WriteGuard`).
let setEntrySplits (now: DateTime) (entryId: EntryId) (lines: TransactionSplit list) : Async<Result<CategoryChangeOutcome, string>> =
    changeSplits now entryId lines None

/// Betrag und Aufteilung einer aufgeteilten Buchung zusammen (ADR 0092 Punkt 3, ledger-m7mye): wie `setEntrySplits`, die
/// Zeilen werden gegen `newAmount` (mit Vorzeichen) geprüft (`mkSplits`). Zuerst `EntryAmountChangedInBb`, dann
/// `EntryRecategorized`. Abgelehnt ohne Ereignis, was `amountNotChangeableReason` sperrt, und eine unaufgeteilte Buchung
/// (ihr Betrag geht über `setEntryAmount`).
let setEntrySplitsWithAmount
    (now: DateTime)
    (entryId: EntryId)
    (lines: TransactionSplit list)
    (newAmount: decimal)
    : Async<Result<CategoryChangeOutcome, string>> =
    refuseValuationAmount entryId (fun () -> changeSplits now entryId lines (Some newAmount))

// ============================================
// Buchung löschen und Rückgängig (ledger-z6sya, ADR 0092)
// ============================================

let entryDeleteReconciledText = discardReconciledText
let entryRestoreNotDeletedInBbText = "Nur eine in BB gelöschte Buchung lässt sich wiederherstellen"

/// Der Stand einer Buchung vor dem Löschen, wie ihn `EntryDeletedInBb` festhält, ohne YNAB-Id (seit ledger-cmd1j löscht
/// BB nichts mehr in YNAB, ADR 0119). Rein.
let deletedInBbPayloadOf (entry: Entry) (importId: string option) : EntryDeletedInBbPayload =
    { YnabTransactionId = None
      Date = entry.Date
      Amount = entry.Amount
      Payee = entry.Payee
      Memo = entry.Memo
      Category = entry.Category
      Splits = entry.Splits
      TransferAccountId = entry.TransferAccountId
      FlagColor = entry.FlagColor
      Cleared = entry.Cleared
      Approved = entry.Approved
      ImportId = importId }

/// Das noch nicht zurückgenommene Löschen einer Buchung: das letzte `EntryDeletedInBb` im Log,
/// wenn danach kein `EntryRestoredInBb` folgt. Rein.
let pendingDeletionIn (events: LedgerEvent list) : EntryDeletedInBbPayload option =
    events
    |> List.choose (fun e ->
        match e.Body with
        | EntryDeletedInBb p -> Some (Some p)
        | EntryRestoredInBb _ -> Some None
        | _ -> None)
    |> List.tryLast
    |> Option.flatten

/// Der Befehl *BuchungLöschen* (ledger-z6sya, ADR 0092 Punkt 1, ledger-t8k2h): für jede Buchung außer abgeglichenen und
/// schon gelöschten (dann Ablehnung ohne Ereignis, ADR 0091 Punkt 3). Unter der Schreib-Sperre schreibt BB
/// `EntryDeletedInBb` (Actor `UserInBb`) ohne YNAB-Id mit dem Stand vor dem Löschen. Einen ganzen Übertrag löscht BB mit
/// dem Wegnehmen der anderen Seite im selben Anhängen (ledger-n2c7d); ein Übertrag mit unbekannter anderer Seite
/// (`transferPartnerUnknownReason`) lehnt ab. Eine Aufteilung mit Übertragszeilen löscht BB samt jeder lebenden
/// Gegenbuchung ihrer Zeilen in einem Anhängen (ledger-s2f8v, F3): `EntryDeletedInBb` an der aufgeteilten Buchung,
/// `TransferCounterpartRemovedInBb` (`PartnerDeleted`) an jeder Gegenbuchung, auch wenn Roman an der Gegenbuchung einer
/// Zeile löscht und auch, wenn die aufgeteilte Buchung ein Bankimport ist. Abgelehnt mit `groupRemovalRefusal`: eine
/// Übertragszeile ohne bekannte Gegenbuchung, eine gesperrte Buchung der Gruppe, eine schon gelöschte Aufteilung. Seit
/// ledger-cmd1j ohne YNAB-DELETE (ADR 0119); ein alter offener Ersatz sperrt nicht mehr.
let deleteEntry (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry when entry.Cleared = Reconciled -> return Error entryDeleteReconciledText
            | Some entry ->
                let! links = Ledger.Persistence.linksForEntry entryId
                // ledger-g6x1m: die andere Seite eines Übertrags fällt im selben Schritt weg, auch ein Bankimport (F3).
                let! partner = loadPairPartner entry
                // ledger-s2f8v: eine Aufteilung mit Übertragszeilen, an ihr oder an der Gegenbuchung einer Zeile.
                match! loadSplitGroup entry with
                | Some group ->
                    match groupRemovalRefusal entry group with
                    | Some reason -> return Error reason
                    | None ->
                        let! splitLinks =
                            if group.Split.Id = entryId then async.Return links
                            else Ledger.Persistence.linksForEntry group.Split.Id
                        do!
                            Ledger.Persistence.appendAndApply (
                                groupRemovalEvents
                                    now
                                    group
                                    (EntryDeletedInBb (deletedInBbPayloadOf group.Split (currentImportId splitLinks)))
                                    PartnerDeleted
                            )
                        return Ok ()
                | None ->
                    match! removalRefusalInLedger splitCounterpartUnknownReason entry partner with
                    | Some reason -> return Error reason
                    | None ->
                        do!
                            Ledger.Persistence.appendAndApply (
                                { EntryId = entryId
                                  OccurredAt = now
                                  Actor = UserInBb
                                  Body = EntryDeletedInBb (deletedInBbPayloadOf entry (currentImportId links)) }
                                :: transferPairEvents now entry partner (CounterpartRemoved PartnerDeleted)
                            )
                        return Ok ()
        }
    )
/// Wiederherstellen einer Aufteilung mit Übertragszeilen (ledger-s2f8v), an der aufgeteilten Buchung oder
/// an einer ihrer mit weggenommenen Gegenbuchungen (`acting`): `EntryRestoredInBb` ohne YNAB-Ids an der aufgeteilten
/// Buchung und `TransferCounterpartRestoredInBb` an jeder gelöschten Gegenbuchung, in einem Anhängen. `actingDeletion`
/// ist das offene Löschen von `acting` selbst, wenn es eins gibt. Abgelehnt, ohne Ereignis und alle Seiten bleiben
/// gelöscht: die aufgeteilte Buchung ist nicht in BB gelöscht (`entryRestoreNotDeletedInBbText`; hat `acting` ein eigenes
/// Löschen, `splitCounterpartUnknownReason`), sie oder eine Gegenbuchung ist zurückgehalten oder zusammengelegt
/// (`groupMemberLockReason`), oder BB kennt zu einer Übertragszeile keine Gegenbuchung (im Zustand oder im
/// Lösch-Ereignis, `splitCounterpartUnknownReason`).
let private restoreSplitGroup
    (now: DateTime)
    (acting: Entry)
    (group: SplitGroup)
    (actingDeletion: EntryDeletedInBbPayload option)
    : Async<Result<unit, string>> =
    async {
        let split = group.Split
        let! splitDeletion =
            if split.Id = acting.Id then
                async.Return actingDeletion
            else
                async {
                    let! recorded = Ledger.Persistence.loadEventsForEntry split.Id
                    return pendingDeletionIn (recorded |> List.map (fun r -> r.Event))
                }
        let counterparts = group.Counterparts |> List.map snd
        match splitDeletion with
        | Some deleted when split.Removal.IsSome ->
            let lineCount =
                max (List.length (splitTransferLines split.Splits)) (List.length (splitTransferLines deleted.Splits))
            let others = (if split.Id = acting.Id then [] else [ split ]) @ counterparts
            match others |> List.tryPick (groupMemberLockReason group acting) with
            | Some reason -> return Error reason
            | None when lineCount > List.length counterparts -> return Error splitCounterpartUnknownReason
            | None ->
                do!
                    Ledger.Persistence.appendAndApply (
                        { EntryId = split.Id
                          OccurredAt = now
                          Actor = UserInBb
                          Body = EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None } }
                        :: splitGroupEvents now split counterparts CounterpartRestored
                    )
                return Ok ()
        | _ when actingDeletion.IsSome -> return Error splitCounterpartUnknownReason
        | _ -> return Error entryRestoreNotDeletedInBbText
    }

/// Wiederherstellen einer Buchung mit Übertrag (ledger-w4r8t, ADR 0113). Ein ganzer Übertrag kommt an beiden Seiten zurück:
/// `EntryRestoredInBb` ohne YNAB-Ids an `entry` und, ist die andere Seite gelöscht, `TransferCounterpartRestoredInBb`
/// an ihr, in einem Anhängen (`transferPairEvents` mit `CounterpartRestored`). Die andere Seite findet
/// `wholeTransferPartnerEvenIfDeleted`; wie sie gelöscht wurde, zählt nicht. Eine Aufteilung mit Übertragszeilen und die
/// Gegenbuchung einer Zeile gehen über `restoreSplitGroup` (ledger-s2f8v). Ablehnung ohne Ereignis: eine
/// Übertragszeile nur im Lösch-Ereignis ohne bekannte Gruppe (`splitCounterpartUnknownReason`), ein Übertrag mit
/// unbekannter anderer Seite
/// (`transferPartnerUnknownReason`, auch wenn nur das Lösch-Ereignis das Ziel trägt) und eine andere Seite, die
/// zusammengelegt oder zurückgehalten ist (die Sätze, die für die Buchung selbst gelten).
let private restoreTransfer (now: DateTime) (entry: Entry) (deleted: EntryDeletedInBbPayload) : Async<Result<unit, string>> =
    async {
        match! loadSplitGroup entry with
        | Some group -> return! restoreSplitGroup now entry group (Some deleted)
        | None ->
            let! partner =
                match entry.TransferEntryId with
                | None -> async.Return None
                | Some partnerId ->
                    async {
                        let! loaded = Ledger.Persistence.loadEntry partnerId
                        return wholeTransferPartnerEvenIfDeleted entry loaded
                    }
            let! refusal =
                if hasTransferLine deleted.Splits then
                    async.Return (Some splitCounterpartUnknownReason)
                else
                    removalRefusalInLedger splitCounterpartUnknownReason entry partner
            match refusal, partner with
            | Some reason, _ -> return Error reason
            | None, None when deleted.TransferAccountId.IsSome -> return Error transferPartnerUnknownReason
            | None, Some p when isHeldAsPossibleDuplicate p -> return Error possibleDuplicateLockedText
            | None, Some p when p.MergedIntoEntryId.IsSome -> return Error entryRestoreMergedText
            // Ohne Partner kommt hier nichts an: `restoreDeletedEntry` ruft nur bei einem Übertrag im Zustand oder im
            // Lösch-Ereignis, und jeder dieser Fälle ohne Partner ist oben abgelehnt (`removalRefusalInLedger` bzw. das
            // Ziel im Lösch-Ereignis). Eine Seite kommt deshalb nie allein zurück.
            | None, _ ->
                do!
                    Ledger.Persistence.appendAndApply (
                        { EntryId = entry.Id
                          OccurredAt = now
                          Actor = UserInBb
                          Body = EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None } }
                        :: transferPairEvents now entry partner CounterpartRestored
                    )
                return Ok ()
    }

let valuationRestoreSupersededText =
    "Das Konto ist seitdem neu bewertet, die alte Bewertung lässt sich nicht zurückholen."

/// Ist das Konto einer gelöschten Bewertung seit ihrem Löschen neu bewertet (nicht gelöschte Bewertung, die im Log nach
/// dem Löschen steht)? Die neue hat ohne die alte ausgeglichen, zusammen zählten beide (ledger-eaab1). Eine spätere
/// Bewertung von vor dem Löschen hat mit der alten gerechnet und steht dem Wiederherstellen nicht im Weg.
let private revaluedSinceDeletion (deleted: Entry) : Async<bool> =
    async {
        let! entries, events = Ledger.Persistence.loadAccountHistory deleted.AccountId
        let deletedAt =
            events
            |> List.choose (fun (position, e) ->
                match e.Body with
                | EntryDeletedInBb _ when e.EntryId = deleted.Id -> Some position
                | _ -> None)
            |> List.max
        let valuations, _ = Ledger.Depot.accountHistory entries events
        return valuations |> List.exists (fun v -> not v.Removed && v.Position > deletedAt)
    }

/// Der Befehl *GelöschteBuchungWiederherstellen* (ledger-z6sya, ADR 0092 Punkt 2, ledger-t8k2h), "Rückgängig" nach dem
/// Löschen: unter der Schreib-Sperre `EntryRestoredInBb` (Actor `UserInBb`) ohne YNAB-Ids, auch wenn das Löschen eine
/// YNAB-Id festhält (die alte Verknüpfung bleibt die aktuelle). Nur für eine Buchung, deren letztes Löschen ein
/// `EntryDeletedInBb` ist und die noch als gelöscht gilt; eine wartende Buchung lehnt der erste Zweig mit dem Satz der
/// Wartesperre ab (ADR 0093 Punkt 6), eine zusammengelegte mit `entryRestoreMergedText`. Eine Buchung mit Übertrag
/// läuft in `restoreTransfer` (ledger-w4r8t): ein ganzer Übertrag kommt samt anderer Seite zurück, eine Aufteilung mit
/// Übertragszeilen samt ihren Gegenbuchungen (ledger-s2f8v, `restoreSplitGroup`). An der mit weggenommenen Gegenbuchung
/// einer Übertragszeile (ohne eigenes Löschen) holt „Rückgängig“ die ganze Aufteilung zurück. Eine Bewertung kommt nicht
/// zurück, wenn das Konto seit dem Löschen neu bewertet ist (`valuationRestoreSupersededText`, ledger-eaab1). Seit
/// ledger-cmd1j ohne POST nach YNAB (ADR 0119); ein alter offener Ersatz sperrt nicht mehr.
let restoreDeletedEntry (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            // ledger-nkwqb: eine in YNAB zusammengelegte Buchung lässt sich nicht wiederherstellen.
            | Some entry when entry.MergedIntoEntryId.IsSome -> return Error entryRestoreMergedText
            | Some entry when entry.Removal.IsNone -> return Error entryRestoreNotDeletedInBbText
            | Some entry ->
                let! recorded = Ledger.Persistence.loadEventsForEntry entryId
                let events = recorded |> List.map (fun r -> r.Event)
                match pendingDeletionIn events with
                | None ->
                    // ledger-s2f8v: die mit weggenommene Gegenbuchung einer Übertragszeile hat kein eigenes Löschen;
                    // sie holt die ganze Aufteilung zurück.
                    match! loadSplitGroup entry with
                    | Some group when group.Split.Id <> entryId -> return! restoreSplitGroup now entry group None
                    | _ -> return Error entryRestoreNotDeletedInBbText
                // Zustand und Lösch-Ereignis können sich unterscheiden (bis ledger-wy10y änderte der Spiegel auch eine
                // gelöschte Buchung): deshalb beide Prüfungen.
                | Some deleted when
                    touchesTransfer entry || deleted.TransferAccountId.IsSome || hasTransferLine deleted.Splits
                    ->
                    return! restoreTransfer now entry deleted
                | Some _ ->
                    let isValuation =
                        events |> List.exists (fun e -> match e.Body with ValuationRecorded _ -> true | _ -> false)
                    let! superseded = if isValuation then revaluedSinceDeletion entry else async.Return false
                    if superseded then return Error valuationRestoreSupersededText
                    else
                        do!
                            Ledger.Persistence.appendAndApply [
                                { EntryId = entryId
                                  OccurredAt = now
                                  Actor = UserInBb
                                  Body =
                                    EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None } }
                            ]
                        return Ok ()
        }
    )

// ============================================
// Lena fragen: Flag setzen (ADR 0056, ledger-xfjcp)
// ============================================

let private flagPairOf (entry: Entry) : string option * string option = entry.FlagColor, entry.FlagName

let private flagStateOf (entry: Entry) : FlagState = { Color = entry.FlagColor; Name = entry.FlagName }

/// Gemeinsamer Ablauf für `setLenaFlag` und `restoreFlag`: lädt die Buchung, lehnt gelöschte ab, bestimmt das Ziel
/// (`resolveTarget`: `Error` lehnt ab, `Ok None` heißt nichts zu tun) und schreibt bei einer Änderung
/// `EntryFlagChangedInBb` (ADR 0056, Punkt 2 bis 4). Ziel gleich Ist: kein Ereignis, `FlagUnchanged`. Seit ledger-cmd1j
/// ohne Rückschreibung nach YNAB (ADR 0119): `WriteBack` ist immer `FlagNotSent`. Läuft unter der Schreib-Sperre
/// (`WriteGuard`).
let private changeFlag
    (now: DateTime)
    (entryId: EntryId)
    (resolveTarget: Entry -> Result<(string option * string option) option, string>)
    : Async<Result<FlagOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry ->
                match resolveTarget entry with
                | Error reason -> return Error reason
                | Ok None ->
                    return Ok { Previous = flagStateOf entry; Change = FlagUnchanged; WriteBack = FlagNotSent }
                | Ok (Some (newColor, newName)) when (newColor, newName) = flagPairOf entry ->
                    return Ok { Previous = flagStateOf entry; Change = FlagUnchanged; WriteBack = FlagNotSent }
                | Ok (Some (newColor, newName)) ->
                    do!
                        Ledger.Persistence.appendAndApply [
                            reviewMarkEvent entryId now UserInBb (
                                EntryFlagChangedInBb {
                                    OldFlagColor = entry.FlagColor
                                    OldFlagName = entry.FlagName
                                    NewFlagColor = newColor
                                    NewFlagName = newName
                                }
                            )
                        ]
                    return Ok { Previous = flagStateOf entry; Change = FlagChanged; WriteBack = FlagNotSent }
        }
    )

/// Das Ziel-Flag einer Buchung für "Lena fragen" bzw. "Rückfrage zurücknehmen" (ADR 0056):
/// `Error` lehnt ab (fehlende Farbe), `Ok None` heißt nichts zu tun, `Ok (Some (Farbe, Name))`
/// ist das neue Flag. Die eine Quelle für den Einzelweg `setLenaFlag` und den Stapel
/// `setLenaFlagBatch`.
let private lenaFlagTargetOf
    (lenaColor: string option)
    (target: LenaFlagTarget)
    (entry: Entry)
    : Result<(string option * string option) option, string> =
    let isLena = isLenaFlagName entry.FlagName
    match target with
    | AssignLena ->
        match lenaColor with
        | Some color when List.contains color ynabFlagColors ->
            if isLena then Ok None else Ok (Some (Some color, Some lenaFlagName))
        | _ -> Error lenaColorMissingReason
    | WithdrawLena -> if isLena then Ok (Some (None, None)) else Ok None

/// "Lena fragen" und "Rückfrage zurücknehmen" (ADR 0056). `lenaColor` ist die Einstellung
/// `lena_flag_color`.
///
/// `AssignLena`: ohne gültige Farbe abgelehnt (Fehler, kein Ereignis); deutet der Ist-Stand
/// schon als *Rückfrage Lena* (Flag-Name "Lena"), nichts zu tun; sonst schreibt der Befehl
/// Farbe und Name "Lena" und überschreibt ein anderes Flag (*Markiert*). `WithdrawLena`:
/// schreibt "kein Flag", aber nur, wenn die Buchung *Rückfrage Lena* ist; ein anderes Flag
/// bleibt stehen, weil "Rückfrage zurücknehmen" nur die Lena-Rückfrage meint.
let setLenaFlag
    (now: DateTime)
    (lenaColor: string option)
    (entryId: EntryId)
    (target: LenaFlagTarget)
    : Async<Result<FlagOutcome, string>> =
    changeFlag now entryId (lenaFlagTargetOf lenaColor target)

/// "Rückgängig": stellt Farbe und Name des Vorzustands her, auch ein anderes Flag wie
/// *Markiert* (ADR 0056, Punkt 2).
let restoreFlag (now: DateTime) (entryId: EntryId) (previous: FlagState) : Async<Result<FlagOutcome, string>> =
    changeFlag now entryId (fun _ -> Ok (Some (previous.Color, previous.Name)))

// ============================================
// Memo bearbeiten (ADR 0062, ledger-fa1fp)
// ============================================

/// Ändert sich das Memo einer aufgeteilten Buchung, folgt die Gegenbuchung jeder Übertragszeile ohne eigenes Memo
/// (ledger-s2f8v, `splitCounterpartMemo`). Kennt BB nicht zu jeder Übertragszeile eine lebende Gegenbuchung (Alt-Split),
/// folgt keine; eine gesperrte Gegenbuchung (`groupMemberLockReason`) folgt nicht. Die Zuordnung von Zeile und
/// Gegenbuchung ist die von `splitCounterpartEvents`, davon zählen nur die Memo-Ereignisse.
let private splitCounterpartMemoEvents (now: DateTime) (entry: Entry) (newMemo: string option) : Async<LedgerEvent list> =
    async {
        match! loadSplitGroup entry with
        | Some group when group.Split.Id = entry.Id ->
            let live = liveSplitCounterparts group
            if splitCounterpartsMissing entry.Splits (List.length live) then
                return []
            else
                let! accounts = Ledger.Persistence.loadAccounts ()
                let targets =
                    splitTransferLines entry.Splits
                    |> List.choose (fun (target, _) ->
                        accounts
                        |> List.tryFind (fun a -> a.Id = target)
                        |> Option.map (fun a -> target, { Account = a.Id; AccountName = a.Name }))
                    |> Map.ofList
                let complete = splitTransferLines entry.Splits |> List.forall (fun (target, _) -> targets.ContainsKey target)
                if not complete then
                    return []
                else
                    // `live` sind Gegenbuchungen, `entry` ist die aufgeteilte Buchung: der Zweig für `acting` ist
                    // unerreichbar.
                    let unlocked = live |> List.filter (fun (_, c) -> (groupMemberLockReason group entry c).IsNone)
                    let plan =
                        splitCounterpartEvents
                            now { entry with Memo = newMemo } None "" live entry.Splits targets
                            (entry.Splits |> List.map (fun _ -> newEntryId ()))
                    let unlockedIds = unlocked |> List.map (fun (_, c) -> c.Id) |> Set.ofList
                    return
                        plan.Events
                        |> List.filter (fun e ->
                            unlockedIds.Contains e.EntryId
                            && (match e.Body with
                                | EntryMemoChangedInBb _ -> true
                                | _ -> false))
        | _ -> return []
    }

/// Memo setzen, ändern oder leeren (ADR 0062) und "Rückgängig" (derselbe Befehl mit dem alten Memo). Die Eingabe läuft
/// durch `normalizeMemo`: getrimmt, leer heißt "kein Memo", zu lang wird abgelehnt (kein Ereignis). Gelöschte und
/// unbekannte Buchungen werden abgelehnt. Ziel gleich Ist: kein Ereignis (`MemoUnchanged`). Sonst schreibt der Befehl
/// `EntryMemoChangedInBb`. Läuft unter der Schreib-Sperre (`WriteGuard`). Die andere Seite eines ganzen Übertrags trägt im
/// selben Anhängen dasselbe Memo (ledger-g6x1m), nur im Paar mit BBs eigener Gegenbuchung (`transferPairOrigin`,
/// ledger-s5ytq); an einer Aufteilung folgt die Gegenbuchung jeder Übertragszeile ohne eigenes Memo
/// (`splitCounterpartMemoEvents`, ledger-s2f8v). Seit ledger-cmd1j ohne Rückschreibung nach YNAB (ADR 0119):
/// `MemoWriteBack` ist immer `MemoNotSent`.
let setEntryMemo (now: DateTime) (entryId: EntryId) (text: string) : Async<Result<MemoOutcome, string>> =
    match normalizeMemo text with
    | Error reason -> async { return Error reason }
    | Ok newMemo ->
        WriteGuard.exclusive (
            async {
                match! Ledger.Persistence.loadEntry entryId with
                | None -> return Error "Buchung nicht gefunden"
                | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                | Some (Removed removal) -> return! refuseRemoved removal
                | Some entry ->
                    let previous = memoKey entry.Memo
                    if newMemo = previous then
                        return
                            Ok {
                                PreviousMemo = previous
                                CurrentMemo = previous
                                MemoChange = MemoUnchanged
                                MemoWriteBack = MemoNotSent
                            }
                    else
                        // ledger-g6x1m: die andere Seite eines Übertrags trägt im selben Schritt dasselbe Memo.
                        let! partner = loadPairPartner entry
                        let! splitMemoEvents = splitCounterpartMemoEvents now entry newMemo
                        // ledger-s5ytq: das Memo folgt nur im Paar mit BBs eigener Gegenbuchung; eine vorhandene Buchung
                        // (verbunden oder ein Import, der ersetzt hat) behält ihr Memo. Ohne bekannte andere Seite plant
                        // `transferPairEvents` ohnehin kein Ereignis.
                        let! origin =
                            match partner with
                            | Some p -> transferPairOriginOf entry p
                            | None -> async.Return WithOwnCounterpart
                        let pairMemoEvents =
                            match origin with
                            | WithOwnCounterpart -> transferPairEvents now entry partner (MemoFollowed newMemo)
                            | WithExistingEntry _ -> []
                        do!
                            Ledger.Persistence.appendAndApply (
                                reviewMarkEvent entryId now UserInBb (
                                    EntryMemoChangedInBb { OldMemo = previous; NewMemo = newMemo }
                                )
                                :: pairMemoEvents
                                @ splitMemoEvents
                            )
                        return
                            Ok {
                                PreviousMemo = previous
                                CurrentMemo = newMemo
                                MemoChange = MemoChanged
                                MemoWriteBack = MemoNotSent
                            }
            }
        )

// ============================================
// Payee ändern (ledger-fxt09, Muster ADR 0062)
// ============================================

/// Warum sich der Payee dieser Buchung nicht ändern lässt (`Shared.Domain.payeeLockReason`): gelöscht oder ein
/// Übertrag. „Wartet auf YNAB“ sperrt seit ledger-cmd1j nicht mehr (ADR 0119).
let payeeNotChangeableReason (entry: Entry) : string option =
    payeeLockReason
        (entry.Removal |> Option.map removalShown)
        (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome)

/// Den Payee einer Buchung ändern (ledger-fxt09) und "Rückgängig" (derselbe Befehl mit dem alten Payee). Das Ziel läuft
/// durch `normalizePayeeTarget`: ein Text wird getrimmt, leer und zu lang werden abgelehnt; `None` entfernt den Payee
/// (ledger-pkrwd, Ziel gleich Ist, wenn die Buchung schon keinen hat). Abgelehnt ohne Ereignis: unbekannte Buchung und
/// was `payeeNotChangeableReason` sperrt (gelöscht, Übertrag). Abgeglichene Buchungen bleiben änderbar. Ziel gleich Ist
/// (getrimmt, ohne Groß- und Kleinschreibung, `payeeKey`): kein Ereignis (`PayeeUnchanged`). Sonst
/// `EntryPayeeChangedInBb`. Läuft unter der Schreib-Sperre (`WriteGuard`). Seit ledger-cmd1j ohne Rückschreibung nach YNAB
/// (ADR 0119): `PayeeWriteBack` ist immer `PayeeNotSent`.
let setEntryPayee (now: DateTime) (entryId: EntryId) (target: string option) : Async<Result<PayeeOutcome, string>> =
    match normalizePayeeTarget target with
    | Error reason -> async { return Error reason }
    | Ok newPayee ->
        WriteGuard.exclusive (
            async {
                match! Ledger.Persistence.loadEntry entryId with
                | None -> return Error "Buchung nicht gefunden"
                | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                | Some entry ->
                    match payeeNotChangeableReason entry with
                    | Some reason -> return Error reason
                    | None ->
                        let previous = entry.Payee
                        if payeeKey newPayee = payeeKey previous then
                            return
                                Ok {
                                    PreviousPayee = previous
                                    CurrentPayee = previous
                                    PayeeChange = PayeeUnchanged
                                    PayeeWriteBack = PayeeNotSent
                                }
                        else
                            do!
                                Ledger.Persistence.appendAndApply [
                                    reviewMarkEvent entryId now UserInBb (
                                        EntryPayeeChangedInBb { OldPayee = previous; NewPayee = newPayee }
                                    )
                                ]
                            return
                                Ok {
                                    PreviousPayee = previous
                                    CurrentPayee = newPayee
                                    PayeeChange = PayeeChanged
                                    PayeeWriteBack = PayeeNotSent
                                }
            }
        )

// ============================================
// Betrag ändern (ADR 0092, ledger-m7mye)
// ============================================

/// Der Grund, wenn eine aufgeteilte Buchung über `setEntryAmount` statt über
/// `setEntrySplitsWithAmount` kommt.
let amountSplitRouteReason =
    "Die Buchung ist aufgeteilt, der Betrag geht nur zusammen mit der Aufteilung"

/// Der Betrag eines ganzen Übertrags (ledger-n2c7d; bis ledger-cmd1j der Zweig ohne YNAB-Ziel), ein eigener Zweig in
/// `setEntryAmount`: dieselben Sperren wie im Lesepfad (`amountNotChangeableReason`), dazu muss BB die andere Seite als
/// Partner führen (`wholeTransferPartner`, sonst `amountTransferUnlinkedReason`). Dann `EntryAmountChangedInBb` an beiden
/// Seiten in einem Anhängen, die andere mit dem Gegenbetrag (I2), `AmountNotSent`.
let private transferAmount (now: DateTime) (entry: Entry) (newAmount: decimal) : Async<Result<AmountOutcome, string>> =
    async {
        let! loaded = loadTransferPartner entry
        match amountNotChangeableReason entry loaded, wholeTransferPartner entry loaded with
        | Some reason, _ -> return Error reason
        | None, None -> return Error amountTransferUnlinkedReason
        | None, Some partner ->
            let previous = entry.Amount
            let target = { previous with Amount = newAmount }
            if target = previous then
                return
                    Ok {
                        PreviousAmount = previous
                        CurrentAmount = previous
                        AmountChange = AmountUnchanged
                        AmountWriteBack = AmountNotSent
                        CounterpartEntryId = None
                    }
            else
                let partnerTarget = { partner.Amount with Amount = -newAmount }
                let partnerEvents =
                    if partnerTarget = partner.Amount then
                        []
                    else
                        [ reviewMarkEvent partner.Id now UserInBb (
                              EntryAmountChangedInBb { OldAmount = partner.Amount; NewAmount = partnerTarget }
                          ) ]
                do!
                    Ledger.Persistence.appendAndApply (
                        reviewMarkEvent entry.Id now UserInBb (EntryAmountChangedInBb { OldAmount = previous; NewAmount = target })
                        :: partnerEvents
                    )
                let (EntryId partnerId) = partner.Id
                return
                    Ok {
                        PreviousAmount = previous
                        CurrentAmount = target
                        AmountChange = AmountChanged
                        AmountWriteBack = AmountNotSent
                        CounterpartEntryId = Some partnerId
                    }
    }

/// Den Betrag einer unaufgeteilten Buchung ändern (ADR 0092 Punkt 3) und "Rückgängig" (derselbe Befehl mit dem alten
/// Betrag). `newAmount` trägt das Vorzeichen (geprüft an der API-Grenze, `Server.Validation.validateAmountChange`).
/// Abgelehnt ohne Ereignis: unbekannte Buchung, was `amountNotChangeableReason` sperrt, und eine aufgeteilte Buchung
/// (ihr Betrag geht mit der Aufteilung, `setEntrySplitsWithAmount`, `amountSplitRouteReason`). Ziel gleich Ist: kein
/// Ereignis (`AmountUnchanged`). Sonst `EntryAmountChangedInBb`. Einen ganzen Übertrag ändert der eigene Zweig
/// `transferAmount` an beiden Seiten (ledger-n2c7d). Läuft unter der Schreib-Sperre (`WriteGuard`). Seit ledger-cmd1j
/// ohne Rückschreibung nach YNAB (ADR 0119): `AmountWriteBack` ist immer `AmountNotSent`.
let private setEntryAmountUnlessValuation (now: DateTime) (entryId: EntryId) (newAmount: decimal) : Async<Result<AmountOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry when isWholeTransfer entry && List.isEmpty entry.Splits -> return! transferAmount now entry newAmount
            | Some entry ->
                let! partner = loadTransferPartner entry
                match amountNotChangeableReason entry partner with
                | Some reason -> return Error reason
                | None when not (List.isEmpty entry.Splits) -> return Error amountSplitRouteReason
                | None ->
                    let previous = entry.Amount
                    let target = { previous with Amount = newAmount }
                    if target = previous then
                        return
                            Ok {
                                PreviousAmount = previous
                                CurrentAmount = previous
                                AmountChange = AmountUnchanged
                                AmountWriteBack = AmountNotSent
                                CounterpartEntryId = None
                            }
                    else
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb (
                                    EntryAmountChangedInBb { OldAmount = previous; NewAmount = target }
                                )
                            ]
                        return
                            Ok {
                                PreviousAmount = previous
                                CurrentAmount = target
                                AmountChange = AmountChanged
                                AmountWriteBack = AmountNotSent
                                CounterpartEntryId = None
                            }
        }
    )

/// `setEntryAmount` mit der Sperre der Bewertungsbuchung (ledger-nwd34): ihr Betrag steht fest.
let setEntryAmount (now: DateTime) (entryId: EntryId) (newAmount: decimal) : Async<Result<AmountOutcome, string>> =
    refuseValuationAmount entryId (fun () -> setEntryAmountUnlessValuation now entryId newAmount)

// ============================================
// Lena fragen für eine ganze Auswahl (ledger-y54gr)
// ============================================

/// Gemeinsamer Ablauf für `setLenaFlagBatch` und `restoreFlagBatch`: prüft jede Buchung wie `changeFlag` (unbekannt oder
/// gelöscht: gescheitert, ohne Ereignis; wartend: zurückgehalten; Ziel gleich Ist: unverändert, ohne Ereignis) und
/// schreibt für jede geänderte Buchung ein eigenes `EntryFlagChangedInBb`, alle in einem Schreiben. Jede geänderte Buchung
/// meldet `FlagNotSent` (ohne Rückschreibung seit ledger-cmd1j, ADR 0119). Läuft unter der Schreib-Sperre.
let private changeFlagBatch
    (now: DateTime)
    (targets: (EntryId * (Entry -> (string option * string option) option)) list)
    : Async<Result<FlagBatchOutcome, string>> =
    WriteGuard.exclusive (
        async {
            let candidates = ResizeArray<Entry * (string option * string option)>()
            let mutable unchanged = 0
            let mutable failed = 0
            let mutable held = 0
            let! entries = Ledger.Persistence.loadEntries (targets |> List.map fst)

            for entryId, resolveTarget in targets do
                match Map.tryFind entryId entries with
                | None -> failed <- failed + 1
                | Some entry when isHeldAsPossibleDuplicate entry -> held <- held + 1
                | Some (Removed _) -> failed <- failed + 1
                | Some entry ->
                    match resolveTarget entry with
                    | None -> unchanged <- unchanged + 1
                    | Some target when target = flagPairOf entry -> unchanged <- unchanged + 1
                    | Some target -> candidates.Add((entry, target))

            let changed = candidates |> Seq.toList

            if not (List.isEmpty changed) then
                do!
                    Ledger.Persistence.appendAndApply [
                        for entry, (newColor, newName) in changed ->
                            reviewMarkEvent entry.Id now UserInBb (
                                EntryFlagChangedInBb {
                                    OldFlagColor = entry.FlagColor
                                    OldFlagName = entry.FlagName
                                    NewFlagColor = newColor
                                    NewFlagName = newName
                                }
                            )
                    ]

            let outcomes : FlagBatchChange list =
                [ for entry, _ in changed ->
                    let (EntryId id) = entry.Id
                    { EntryId = id; Previous = flagStateOf entry; WriteBack = FlagNotSent } ]

            return Ok { Changed = outcomes; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
        }
    )

/// "Lena fragen" bzw. "Rückfrage zurücknehmen" für die ganze Auswahl (ledger-y54gr). Je
/// Buchung gilt die Regel von `setLenaFlag` (`lenaFlagTargetOf`). `AssignLena` ohne gültige
/// Farbe lehnt den ganzen Befehl ab (Fehler, kein Ereignis). `lenaColor` ist die Einstellung
/// `lena_flag_color`.
let setLenaFlagBatch
    (now: DateTime)
    (lenaColor: string option)
    (selection: ReviewMarkBatchSelection)
    (target: LenaFlagTarget)
    : Async<Result<FlagBatchOutcome, string>> =
    async {
        match target, lenaColor with
        | AssignLena, Some color when not (List.contains color ynabFlagColors) -> return Error lenaColorMissingReason
        | AssignLena, None -> return Error lenaColorMissingReason
        | _ ->
            let! ids = resolveReviewMarkBatchSelection selection
            let resolve (entry: Entry) =
                match lenaFlagTargetOf lenaColor target entry with
                | Ok t -> t
                | Error _ -> None
            return! changeFlagBatch now [ for id in ids -> id, resolve ]
    }

/// Ein "Rückgängig" für den ganzen Stapel: stellt für jede genannte Buchung Farbe und Name des Vorzustands wieder her
/// (Logik von `restoreFlag`), je ein Ereignis. Buchungen, die schon im Vorzustand stehen, bleiben unangetastet.
let restoreFlagBatch (now: DateTime) (items: FlagRestoreItem list) : Async<Result<FlagBatchOutcome, string>> =
    changeFlagBatch now [
        for item in items -> EntryId item.EntryId, (fun _ -> Some (item.Previous.Color, item.Previous.Name))
    ]

// ============================================
// Einstellung "Lena fragen": die Flag-Farbe (ADR 0056, Punkt 1)
// ============================================

/// Schlüssel der Einstellung: die YNAB-Flag-Farbe, die Roman "Lena" genannt hat.
let lenaFlagColorSettingKey = "lena_flag_color"

/// Speichert die Farbe für "Lena fragen". `None` löscht die Einstellung. Nur die sechs
/// YNAB-Flag-Farben sind erlaubt (`Server.Validation.validateLenaFlagColor`).
let saveLenaFlagColor (color: string option) : Async<Result<unit, string>> =
    async {
        match Server.Validation.validateLenaFlagColor color with
        | Error message -> return Error message
        | Ok None ->
            do! Core.Settings.deleteSetting lenaFlagColorSettingKey
            return Ok ()
        | Ok (Some valid) ->
            do! Core.Settings.setSetting lenaFlagColorSettingKey valid false
            return Ok ()
    }

// ============================================
// BankstandBeobachten (ADR 0114)
// ============================================

/// BankstandBeobachten (ADR 0114 Punkt 2): legt den Saldo, den die Bank beim Abruf meldet, als Bankstand des
/// Kassenbuch-Kontos ab, mit dem Zeitpunkt des Abrufs. Zustand, kein Ereignis (ADR 0083); ein neuer Stand ersetzt den
/// alten. Aufrufer ist der Abruf (`Server.BankImport.fetchAndBook`).
let recordBankBalance (accountId: LedgerAccountId) (balance: BankBalance) : Async<unit> =
    Ledger.Persistence.saveBankBalance accountId balance

// ============================================
// Depot einrichten und Papier einordnen (ADR 0117 Punkt 2, Nachträge 2026-12-19 und 2026-12-20, ledger-zjh7n)
// ============================================
// Zustand ohne Ereignis (ADR 0083): Depot, Konten (Saldo 0, keine Buchung), Zuordnung und Marke „neu“. Unter der
// Schreib-Sperre, damit zwei Befehle nicht denselben Kontonamen oder dieselbe Depotnummer zugleich vergeben.

/// „Depot einrichten“: legt Depot und Auffangkonto (BB-eigenes Wertpapierkonto außerhalb des Budgets, Name des Depots)
/// an, ohne Buchung. Abgelehnt mit allen Fehlern: leere Depotnummer oder leerer Name, dieselbe Depotnummer derselben
/// Bank ein zweites Mal, Name unter den Konten vergeben. Aufrufer: „Konten speichern“ der Karte ING für ein gewähltes
/// Depot ohne Konto (`IngSettings.saveIngImportAccountsWith`, banking-import-h6qw5).
let setUpDepot (request: Ledger.Depot.DepotSetUpRequest) : Async<Result<Ledger.Depot.Depot, string list>> =
    match Server.Validation.validateDepotSetUp request with
    | Error errors -> async { return Error errors }
    | Ok valid ->
        WriteGuard.exclusive (
            async {
                let! depots = Ledger.Persistence.loadDepots ()
                let! accounts = Ledger.Persistence.loadAccounts ()
                let decision =
                    Ledger.Depot.setUpDepot depots accounts (Ledger.Depot.DepotId (Guid.CreateVersion7())) (newLedgerAccountId ()) valid
                match decision with
                | Error errors -> return Error errors
                | Ok (depot, catchAll) ->
                    do! Ledger.Persistence.saveDepotSetUp depot catchAll
                    return Ok depot
            }
        )

/// Die Kategorie der Art `ReadyToAssign` („Zu verteilen“) aus BBs Kategorienliste, oder `None`. Rein.
let readyToAssignCategoryOf (list: Server.Budgeting.CategoryList.CategoryList) : CategoryRef option =
    (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped
    |> List.tryFind (fun c -> c.Kind = Server.Budgeting.CategoryList.ReadyToAssign && not c.DeletedInYnab)
    |> Option.map (fun c -> { CategoryId = c.Id; CategoryName = c.Name })

/// Die Ports der Bewertung im Depotabruf (`recordDepotHoldingsWith`): Kategorienliste und Kontohistorie lesen. Live
/// `liveDepotValuationPorts`; Tests setzen einen Lesefehler oder eine Ausnahme ein.
type DepotValuationPorts = {
    LoadCategoryList: unit -> Async<Result<Server.Budgeting.CategoryList.CategoryList, string>>
    LoadAccountHistory: LedgerAccountId -> Async<Entry list * (int64 * LedgerEvent) list>
}

let liveDepotValuationPorts : DepotValuationPorts = {
    LoadCategoryList = fun () -> Server.Budgeting.CategoryList.loadWith Core.getConnection
    LoadAccountHistory = Ledger.Persistence.loadAccountHistory
}

/// „Zu verteilen“ aus BBs Kategorienliste (`None`, wenn die Liste sie nicht hat). Ist die Liste nicht lesbar, der feste
/// Satz des Lesers als `Error`; er steht hier im Server-Log, den Typ der Ausnahme loggt der Leser selbst.
let private loadReadyToAssignCategory (ports: DepotValuationPorts) : Async<Result<CategoryRef option, string>> =
    async {
        match! ports.LoadCategoryList () with
        | Ok list -> return Ok (readyToAssignCategoryOf list)
        | Error message ->
            eprintfn "Bewertung: „Zu verteilen“ nicht gelesen (%s)" message
            return Error message
    }

/// *KontoBewerten* für jedes Konto des Depots (ledger-nwd34, `Ledger.Depot.valueAccount`): je Konto Buchungen und
/// Ereignisse laden, rechnen und eine fällige Bewertungsbuchung (`ValuationRecorded`, Actor `DepotFetch`) schreiben.
/// Eine nicht mögliche Bewertung steht mit Grund im Server-Log, eine Ausnahme beim Bewerten eines Kontos mit ihrem Typ;
/// die übrigen Konten laufen weiter. Läuft unter der Schreib-Sperre des Aufrufers.
let private valueDepotAccounts
    (ports: DepotValuationPorts)
    (zone: TimeZoneInfo)
    (now: DateTime)
    (observation: Ledger.Depot.DepotHoldingsObservation)
    (state: Ledger.Depot.DepotState)
    : Async<ValuationRecordedPayload list> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let depotAccounts =
            Ledger.Depot.depotAccountsOf state
            |> List.choose (fun id -> accounts |> List.tryFind (fun a -> a.Id = id))
        let! categoryList =
            if depotAccounts |> List.exists (fun a -> a.BudgetAxis = InBudget) then loadReadyToAssignCategory ports
            else async.Return (Ok None)
        let readyToAssign = categoryList |> Result.defaultValue None
        let mutable written = []
        for account in depotAccounts do
            try
                // Bewusste Ausnahme von „kein N+1“ (query-safety): je Konto des Depots eine Abfrage, ein Depot hat zwei
                // bis drei Konten und der Abruf läuft einmal je Lauf.
                let! entries, events = ports.LoadAccountHistory account.Id
                let valuations, transfers = Ledger.Depot.accountHistory entries events
                let input : Ledger.Depot.ValuationInput =
                    { Account = account
                      Counted = Ledger.Depot.countedPositions state account.Id observation.Positions
                      Valuations = valuations
                      Transfers = transfers
                      Balance = Ledger.Depot.accountBalance entries }
                match Ledger.Depot.valueAccount zone observation readyToAssign input with
                | Ledger.Depot.ValuationDue payload ->
                    do!
                        Ledger.Persistence.appendAndApply [
                            { EntryId = newEntryId (); OccurredAt = now; Actor = DepotFetch; Body = ValuationRecorded payload }
                        ]
                    written <- written @ [ payload ]
                | Ledger.Depot.NotValuable reason ->
                    // Fehlt „Zu verteilen“, weil die Kategorienliste nicht lesbar war, nennt das Log den Lesefehler.
                    let reason =
                        match categoryList with
                        | Error unreadable when reason = Ledger.Depot.readyToAssignMissingReason -> unreadable
                        | _ -> reason
                    eprintfn "Bewertung des Kontos %s ausgelassen: %s" account.Name reason
                | Ledger.Depot.NothingToValue
                | Ledger.Depot.NotDue
                | Ledger.Depot.ZeroAmount -> ()
            with ex ->
                // Nur der Typ, wie beim Abruf: der Text der Ausnahme könnte eine ISIN zitieren.
                eprintfn "Bewertung des Kontos %s ausgelassen (%s)" account.Name (ex.GetType().Name)
        return written
    }

/// „Depotbestand beobachten“ (ADR 0117 Punkt 4, Muster BankstandBeobachten): unter der Schreib-Sperre und in einer
/// Transaktion die Papiere einordnen (unbekannte ISIN ins Auffangkonto mit der Marke „neu“), den **Depotbestand** des
/// Berliner Kalendertags des Abrufs ablegen (ein zweiter Lauf am selben Tag ersetzt ihn, die anderen Tage bleiben) und je
/// Konto des Depots die Summe seiner Positionswerte als **Bankstand** mit dem Stichtag der Bank (ohne Stichtag der
/// Abrufzeitpunkt). Ein Konto ohne Position bekommt 0. Danach, unter derselben Sperre, je Konto des Depots die fällige
/// **Bewertungsbuchung** (*KontoBewerten*, ledger-nwd34, `valueDepotAccounts`); `ObservedAt` ist ihr Ereigniszeitpunkt.
/// `zone` ist Europe/Berlin. Aufrufer ist der ING-Abruf (`Server.Ing.IngImport.runIngFetchWith`) über
/// `recordDepotHoldings`.
let recordDepotHoldingsWith
    (ports: DepotValuationPorts)
    (zone: TimeZoneInfo)
    (observation: Ledger.Depot.DepotHoldingsObservation)
    : Async<Result<Ledger.Depot.DepotHoldingsRecorded, string>> =
    WriteGuard.exclusive (
        async {
            let received =
                observation.Positions |> List.map (fun p -> ({ Isin = p.Isin; Name = p.Name } : Ledger.Depot.ReceivedSecurity))
            match! Ledger.Persistence.loadDepotState observation.DepotId with
            | None -> return Error Ledger.Depot.depotUnknownText
            | Some loaded ->
                let added = Ledger.Depot.assignUnknownSecurities loaded received
                let state = { loaded with Assignments = loaded.Assignments @ added }
                let balances = Ledger.Depot.depotAccountBalances "EUR" state observation.Positions
                let observedAt =
                    observation.StatementTime
                    |> Option.map (Ledger.Depot.holdingTimeToUtc zone)
                    |> Option.defaultValue observation.ObservedAt
                let written =
                    balances
                    |> List.choose (fun b -> b.Balance |> Option.map (fun amount -> b.AccountId, ({ Amount = amount; ObservedAt = observedAt } : BankBalance)))
                // Zuordnungen, Bestand und Bankstände in einer Transaktion.
                do! Ledger.Persistence.saveDepotSnapshot added (Ledger.Depot.depotDayOf zone observation.ObservedAt) observation written
                // Der Bestand ist abgelegt: eine Ausnahme beim Bewerten (etwa beim Laden der Konten) lässt nur die
                // Bewertung aus, der Abruf meldet den Bestand als abgelegt.
                let! valuations =
                    async {
                        try
                            return! valueDepotAccounts ports zone (DateTime.SpecifyKind(observation.ObservedAt, DateTimeKind.Utc)) observation state
                        with ex ->
                            eprintfn "Bewertung des Depots ausgelassen (%s)" (ex.GetType().Name)
                            return []
                    }
                return Ok { NewSecurities = added; Balances = balances; Valuations = valuations }
        }
    )

/// `recordDepotHoldingsWith` mit den Live-Ports (`liveDepotValuationPorts`).
let recordDepotHoldings (zone: TimeZoneInfo) (observation: Ledger.Depot.DepotHoldingsObservation) =
    recordDepotHoldingsWith liveDepotValuationPorts zone observation

/// „Papier einordnen“ für ein Papier mit der Marke „neu“: „Vermögen“ nimmt die Marke weg, „Neues Konto“ legt ein
/// Budget-Konto (BB-eigenes Wertpapierkonto im Budget) an und ordnet ihm das Papier zu, ohne Buchung. Abgelehnt mit
/// allen Fehlern: ungültige ISIN, leerer Name, unbekanntes Depot, Papier unbekannt oder schon eingeordnet, Name
/// vergeben. Aufrufer ist der Endpoint `LedgerApi.classifySecurity` (ledger-be7st), angezeigt erst mit ledger-qj7tk.
let classifySecurity
    (request: Ledger.Depot.SecurityClassificationRequest)
    : Async<Result<Ledger.Depot.SecurityClassification, string list>> =
    match Server.Validation.validateSecurityClassification request with
    | Error errors -> async { return Error errors }
    | Ok valid ->
        WriteGuard.exclusive (
            async {
                match! Ledger.Persistence.loadDepotState valid.DepotId with
                | None -> return Error [ Ledger.Depot.depotUnknownText ]
                | Some state ->
                    let! accounts = Ledger.Persistence.loadAccounts ()
                    match Ledger.Depot.classifySecurity state accounts (newLedgerAccountId ()) valid.Isin valid.Choice with
                    | Error errors -> return Error errors
                    | Ok outcome ->
                        do! Ledger.Persistence.saveSecurityClassification valid.DepotId outcome.OpenedAccount outcome.Assignment
                        return Ok outcome
            }
        )
