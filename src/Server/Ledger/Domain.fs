/// Das Zustandsmodell des Kassenbuchs und die reine Faltung der Historie darauf.
///
/// Rein, ohne I/O (ADR 0013, Punkt 6): der Zustand ist aus dem Ereignis-Log ableitbar,
/// `apply` ist die einzige Stelle, die diese Ableitung kennt. `Ledger.Persistence`
/// schreibt Log und Zustand mit genau dieser Funktion in einer Transaktion fort, ein
/// Replay faltet dieselbe Funktion ueber das gespeicherte Log.
module Ledger.Domain

open System
open Shared.Domain
open Ledger.Events
open Server.Users
open Server.MemoFormatting
open Server.PayeeFormatting

// ============================================
// Konto (reiner Zustand, keine Historie in v1)
// ============================================

/// Die Art eines Kontos (ADR 0016, ADR 0117 Punkt 1): Bankkonto, Bar, Wertpapierkonto. Orthogonal zur Verknuepfung
/// und zur Budget-Achse; ein Wertpapierkonto kann im Budget oder außerhalb liegen, eine eigene Art „mit Budget-Geld“
/// gibt es nicht. Der Spiegel legt nur `BankAccount` an.
type AccountKind =
    | BankAccount
    | CashAccount
    | SecuritiesAccount

/// Die Budget-Achse eines Kontos (ADR 0117 Punkt 1), orthogonal zu Art und Verknüpfung: im Budget oder außerhalb.
/// Ein Konto außerhalb des Budgets (etwa ein Depot als Vermögen) zählt nicht in die Aktivität der Kategorien.
type BudgetAxis =
    | InBudget
    | OutsideBudget

/// Die Verknuepfung eines Kontos (ADR 0016): gespiegelt aus YNAB oder BB-eigen.
/// "BB-eigen" hat in v1 keine Instanz, bleibt aber Teil des Modells.
type AccountLink =
    | YnabMirrored of YnabAccountId
    | BbOwned

/// Ein Konto im Kassenbuch. Kein Kontostand als Spalte: der Stand ist die Summe der
/// nicht geloeschten Buchungen und damit eine Query.
type LedgerAccount = {
    Id: LedgerAccountId
    Name: string
    Kind: AccountKind
    BudgetAxis: BudgetAxis
    Link: AccountLink
    Closed: bool
}

// ============================================
// Fremd-Ids als Verknuepfungen (ADR 0015)
// ============================================

/// Das Fremdsystem, aus dem eine Verknuepfung stammt.
type LinkSystem =
    /// Die von YNAB vergebene Transaction-Id.
    | YnabSystem
    /// Die von BB erzeugte ImportId (YNAB-Dedup).
    | ImportIdSystem
    /// Die Comdirect-Reference. Wird mitgefuehrt, nie gematcht (ADR 0015).
    | ComdirectSystem
    /// Der `ING:`-Schlüssel einer ING-Buchung (ADR 0102 Punkt 4, ledger-jebte). Wert gleich der
    /// `import_id`; die ING hat keine eigene Referenz. Markiert die Buchung als Bankimport wie
    /// `comdirect`, gematcht wird über `importid`.
    | IngSystem
    /// Eine abgelöste YNAB-Id (ADR 0058, Punkt 5): die Buchung wurde in YNAB ersetzt, die
    /// alte Id zeigt weiter auf sie, damit der Spiegel sie findet, gilt aber nicht mehr als
    /// aktuelle Verknüpfung und ihre Lösch-Beobachtung setzt `Removal` nicht.
    | YnabSupersededSystem

/// Eine Fremd-Id, die auf genau eine Buchung zeigt. Je System und Wert eindeutig.
type EntryLink = {
    EntryId: EntryId
    System: LinkSystem
    Value: string
}

let linkSystemToString =
    function
    | YnabSystem -> "ynab"
    | ImportIdSystem -> "importid"
    | ComdirectSystem -> "comdirect"
    | IngSystem -> "ing"
    | YnabSupersededSystem -> "ynabsuperseded"

let linkSystemFromString =
    function
    | "ynab" -> Ok YnabSystem
    | "importid" -> Ok ImportIdSystem
    | "comdirect" -> Ok ComdirectSystem
    | "ing" -> Ok IngSystem
    | "ynabsuperseded" -> Ok YnabSupersededSystem
    | other -> Error $"Unbekanntes Fremdsystem: {other}"

// ============================================
// Buchung (Zustandsmodell)
// ============================================

/// Der offene Fehlschlag beim Zurückschreiben der Kategorie nach YNAB (ADR 0055, Punkt 4):
/// der Grund für die Zeile und die Baseline, der Stand, den YNAB vermutlich noch hat.
type CategorizationWriteBackFailure = {
    Reason: string
    BaselineCategory: CategoryRef option
    BaselineSplits: TransactionSplit list
    /// Beim Ersetzen einer Split-Buchung (ADR 0058, Punkt 3): das DELETE war gelungen, das
    /// POST nicht. Die gelöschte YNAB-Id; "Erneut senden" führte dann nur das POST aus. Nur
    /// Replay, ohne Wirkung seit ledger-cmd1j (ADR 0119).
    YnabDeletedTransactionId: string option
    /// Das Übertrags-Ziel, das YNAB vermutlich noch hat (ledger-qvjvs), als Kassenbuch-Konto (ADR 0118), `None` ohne
    /// Übertrag.
    BaselineTransferAccountId: LedgerAccountId option
}

/// Der offene Fehlschlag beim Zurückschreiben des Flags nach YNAB (ADR 0056, Punkt 5 und
/// Nachtrag): der Grund für die Zeile und die Baseline, das Flag, das YNAB vermutlich noch hat.
type FlagWriteBackFailure = {
    Reason: string
    BaselineFlagColor: string option
    BaselineFlagName: string option
}

/// Der offene Fehlschlag beim Zurückschreiben des Memos nach YNAB (ADR 0062): der Grund für
/// die Zeile und die Baseline, das Memo, das YNAB vermutlich noch hat.
type MemoWriteBackFailure = {
    Reason: string
    BaselineMemo: string option
}

/// Der offene Fehlschlag beim Zurückschreiben des Payees nach YNAB (ledger-fxt09, Muster ADR 0062):
/// der Grund für die Zeile und die Baseline, der Payee, den YNAB vermutlich noch hat.
type PayeeWriteBackFailure = {
    Reason: string
    BaselinePayee: string option
}

/// Der offene Fehlschlag beim Zurückschreiben des Betrags nach YNAB (ADR 0092, Muster ADR 0062):
/// der Grund für die Zeile und die Baseline, der Betrag, den YNAB vermutlich noch hat.
type AmountWriteBackFailure = {
    Reason: string
    BaselineAmount: Money
}

/// Welcher Weg eine Ersatzbuchung an YNAB geschickt hat (ledger-f8bjm): der Ersatz einer
/// Split-Buchung (DELETE und POST, ADR 0058) oder das Wiederherstellen nach dem Löschen (ADR 0092).
type ReplacementKind =
    | Replace
    | Restore

/// Ein offener Ersatz (ledger-f8bjm): BB hatte eine Ersatzbuchung mit `NewImportId` an YNAB
/// geschickt und kannte ihre neue YNAB-Id noch nicht. Er endete mit `EntryReplacedInYnab` bzw.
/// `EntryRestoredInBb`, aus der POST-Antwort oder vom Spiegel, oder (nur `Replace`) mit
/// `EntryReplacementRejectedByYnab`. Nur Replay, ohne Wirkung seit ledger-cmd1j (ADR 0119): kein
/// Befehl sperrt mehr wegen eines offenen Ersatzes.
type PendingReplacement = {
    Kind: ReplacementKind
    OldYnabTransactionId: string
    NewImportId: string
}

/// Der aktuelle Stand einer Buchung, abgeleitet aus ihrem Ereignis-Log.
/// Warum eine Buchung nicht mehr zählt (ledger-k2p9w): der Grund aus dem Ereignis, das sie weggenommen hat. `apply`
/// setzt ihn, die Rücknahmen (`EntryRestoredInBb`, `EntryDiscardRevokedInBb`, `TransferCounterpartRestoredInBb`) nehmen
/// ihn zurück. Eine spätere Lösch-Beobachtung des Spiegels ändert einen schon gesetzten Grund nicht.
type EntryRemoval =
    /// `EntryDeletedInBb` (ADR 0092).
    | DeletedInBb
    /// `EntryDiscardedInBb`: die Erfassung ist verworfen („Rückgängig“).
    | DiscardedInBb
    /// `EntryDiscardedAsDuplicateInBb` (ADR 0093 Punkt 4).
    | DiscardedAsDuplicateInBb
    /// `EntryMergedIntoOtherObservedInYnab`: YNAB hat sie mit einer anderen zusammengelegt.
    | MergedIntoOtherInYnab
    /// `EntryDeletionObservedInYnab`: der Spiegel hat die Löschung in YNAB gesehen.
    | DeletionObservedInYnab
    /// `TransferCounterpartRemovedInBb`: BB hat die Seite mit ihrem Partner weggenommen.
    | CounterpartRemovedInBb of TransferCounterpartRemovalReason

/// Wie BB den Grund nennt (ledger-k2p9w): eine vom Spiegel gesehene Löschung heißt „gelöscht“ (bis ledger-cmd1j hieß sie
/// vor dem Umschalten auf „ohne YNAB“ „in YNAB gelöscht“; seit dem 14.12.2026 ist umgeschaltet, ADR 0119). Eine mit
/// weggenommene Gegenbuchung heißt wie ihr Partner. Rein.
let removalShown (removal: EntryRemoval) : EntryRemovalView =
    match removal with
    | DeletedInBb -> RemovedDeleted
    | DiscardedInBb -> RemovedDiscarded
    | DiscardedAsDuplicateInBb -> RemovedAsDuplicate
    | MergedIntoOtherInYnab -> RemovedMerged
    | DeletionObservedInYnab -> RemovedDeleted
    | CounterpartRemovedInBb PartnerDeleted -> RemovedDeleted
    | CounterpartRemovedInBb PartnerDiscarded -> RemovedDiscarded
    | CounterpartRemovedInBb TransferCleared -> RemovedTransferCleared
    | CounterpartRemovedInBb ReplacedByImport -> RemovedReplacedByImport

/// Der Ablehnungssatz eines schreibenden Befehls für eine Buchung, die nicht mehr zählt, mit dem Wort ihres Grunds
/// (`Shared.Domain.removedRefusalText`). Rein.
let removedRefusal (removal: EntryRemoval) : string =
    removedRefusalText (removalShown removal)

type Entry = {
    Id: EntryId
    AccountId: LedgerAccountId
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Category: CategoryRef option
    Splits: TransactionSplit list
    Cleared: ClearedState
    /// Die Gegenbuchung eines Uebertrags (Buchung zu Buchung, ADR 0015). Bleibt in v1
    /// leer: der Spiegel sieht nur YNABs `transfer_transaction_id`, das Aufloesen zur
    /// eigenen Buchungs-Id ist Arbeit eines spaeteren Slices.
    TransferEntryId: EntryId option
    /// Das Übertragsziel als Kassenbuch-Konto (ADR 0118): aus `EntryObservedInYnab` (YNABs `transfer_account_id`,
    /// vom Spiegel umgeschlüsselt, ADR 0048) oder aus BBs eigenen Übertrags-Ereignissen. Gesetzt, auch wenn die
    /// Gegenbuchung nicht aufgelöst ist (`TransferEntryId` bleibt dann `None`). Grundlage des Chips "Ohne Kategorie"
    /// im Lesepfad.
    TransferAccountId: LedgerAccountId option
    /// Gegenbuchungen der Übertrags-Split-Zeilen, Schlüssel ist YNABs Subtransaction-Id
    /// (ADR 0046) oder, von BB ohne YNAB-Ziel angelegt, `bb:` und die Id der Gegenbuchung
    /// (`bbSplitCounterpartKey`, ledger-s2f8v). Kardinalität 0..n, unabhängig von `TransferEntryId`.
    SplitTransferCounterparts: Map<string, EntryId>
    /// Warum die Buchung nicht mehr zählt (ledger-k2p9w); `None`, solange sie zählt. Sie bleibt im Kassenbuch stehen.
    Removal: EntryRemoval option
    /// YNABs `approved` (ADR 0032): die eine Hälfte des Prüfvermerks neben
    /// `Cleared`. Bestandsereignisse ohne dieses Feld (Schema-Version 1) gelten als
    /// `true` (`Ledger.Events.Codec.decodeObservedV1` und Geschwister).
    Approved: bool
    /// YNABs `flag_color`/`flag_name`, roh (ADR 0032): *Markiert* oder kein Flag. Ein Flag mit Namen „Lena“ steht hier
    /// nie, `apply` deutet es als Frage (`OpenQuestion`, ledger-p2hd0).
    FlagColor: string option
    FlagName: string option
    /// Die offene Rückfrage an einen Nutzer (ledger-p2hd0), höchstens eine. Sie bleibt auch an einer gelöschten oder
    /// wartenden Buchung stehen, Liste und Zähler blenden sie dort aus.
    OpenQuestion: EntryQuestion option
    /// Grund des offenen Fehlschlags beim Zurückschreiben des Prüfvermerks nach YNAB
    /// (ADR 0050, Punkt 7): "Prüfvermerk nicht in YNAB". `None`, wenn nichts offen ist.
    ReviewMarkWriteBackFailure: string option
    /// Der offene Fehlschlag beim Zurückschreiben der Kategorie nach YNAB samt Baseline
    /// (ADR 0055, Punkt 4). `None`, wenn nichts offen ist.
    CategorizationWriteBackFailure: CategorizationWriteBackFailure option
    /// Der offene Fehlschlag beim Zurückschreiben des Flags nach YNAB samt Baseline
    /// (ADR 0056, Punkt 5). `None`, wenn nichts offen ist.
    FlagWriteBackFailure: FlagWriteBackFailure option
    /// Der offene Fehlschlag beim Zurückschreiben des Memos nach YNAB samt Baseline
    /// (ADR 0062). `None`, wenn nichts offen ist.
    MemoWriteBackFailure: MemoWriteBackFailure option
    /// Der offene Fehlschlag beim Zurückschreiben des Betrags nach YNAB samt Baseline
    /// (ADR 0092). `None`, wenn nichts offen ist.
    AmountWriteBackFailure: AmountWriteBackFailure option
    /// Der offene Fehlschlag beim Zurückschreiben des Payees nach YNAB samt Baseline
    /// (ledger-fxt09). `None`, wenn nichts offen ist.
    PayeeWriteBackFailure: PayeeWriteBackFailure option
    /// Die Buchung trägt eine YNAB-Verknüpfung: von Anfang an bei `EntryObservedInYnab`,
    /// sonst ab `EntryLinkedToYnab` (ADR 0021). Die Verknüpfung selbst liegt in der
    /// Fremd-Id-Tabelle (ADR 0015), das Feld ist ihre Spiegelung im Zustand.
    LinkedToYnab: bool
    /// Der offene Fehlschlag des Push nach YNAB (ADR 0021, Nachtrag ledger-rynk5):
    /// Grund und Zeitpunkt des letzten `EntryPushToYnabFailed`. Nur Replay, ohne Wirkung seit
    /// ledger-cmd1j (ADR 0119): BB pusht nicht mehr.
    PushToYnabFailure: LedgerPushFailure option
    /// Der Payee aus BB, bevor Roman die Buchung in BB zum Übertrag gemacht hat (ledger-qvjvs).
    /// Macht er sie wieder zur normalen Buchung, geht dieser Payee nach YNAB. `None`, solange
    /// die Buchung kein in BB gesetzter Übertrag ist; ein Übertrag aus YNAB hat keinen.
    PayeeBeforeTransfer: string option
    /// Die Buchung wartet als unsicheres Duplikat (ADR 0093 Punkt 3), aus
    /// `EntryHeldAsPossibleDuplicate`. `None`, wenn sie nicht wartet. Solange sie wartet,
    /// lehnt jeder schreibende Kassenbuch-Befehl sie ab.
    PossibleDuplicate: EntryHeldAsPossibleDuplicatePayload option
    /// Der offene Ersatz (ledger-f8bjm), aus `EntryReplacementSentToYnab` bzw.
    /// `EntryRestoreSentToYnab`. `None`, wenn keiner offen ist. Nur Replay, ohne Wirkung seit
    /// ledger-cmd1j.
    PendingReplacement: PendingReplacement option
    /// Die bleibende Buchung, wenn YNAB diese mit ihr zusammengelegt hat (ADR 0015, Nachtrag
    /// 2026-11-13), aus `EntryMergedIntoOtherObservedInYnab`. Die Buchung zählt dann nicht mehr
    /// (`Removal = Some MergedIntoOtherInYnab`). `None`, wenn sie nicht aufgenommen ist.
    MergedIntoEntryId: EntryId option
    /// Die Buchung wartete auf YNABs Gegenbuchung (ledger-g6x1m): BB hat sie als Gegenbuchung eines Übertrags angelegt
    /// (`TransferCounterpartAddedInBb`), mit YNAB verknüpft ist sie nicht. Bis ledger-wy10y verknüpfte der Spiegel sie
    /// mit YNABs Gegenbuchung, `EntryLinkedToYnab` beendete das Warten. Nur Replay, ohne Wirkung seit ledger-cmd1j.
    AwaitsCounterpartLink: bool
}

/// Zählt die Buchung nicht mehr? Liefert dann den Grund (ledger-k2p9w).
let (|Removed|_|) (entry: Entry) : EntryRemoval option = entry.Removal

/// Wartet die Buchung als unsicheres Duplikat (ADR 0093 Punkt 6)? Erster Zweig jeder Sperre
/// eines schreibenden Kassenbuch-Befehls. Wahr auch für eine als doppelt verworfene Buchung: sie
/// behält die Wartemarke für „Rückgängig“ (ledger-r7h2w) und bleibt so ebenfalls gesperrt.
let isHeldAsPossibleDuplicate (entry: Entry) : bool = entry.PossibleDuplicate.IsSome

/// Ist die Buchung als doppelt verworfen (`EntryDiscardedAsDuplicateInBb`, ledger-r7h2w)? Sie trägt
/// die Wartemarke und gilt als gelöscht; nur „Rückgängig“ (`EntryDiscardRevokedInBb`) geht noch.
let isDiscardedAsDuplicate (entry: Entry) : bool = entry.Removal = Some DiscardedAsDuplicateInBb

/// Wartet die Buchung auf die Entscheidung „Ist neu“ oder „Ist doppelt, verwerfen“: Wartemarke,
/// weder verworfen noch mit YNAB verknüpft (ledger-r7h2w, ADR 0093 Punkt 4).
let isAwaitingDuplicateDecision (entry: Entry) : bool =
    entry.PossibleDuplicate.IsSome && entry.Removal.IsNone && not entry.LinkedToYnab

/// Was ein erneuter Abruf mit einer Comdirect-Buchung tut, deren `import_id` das Kassenbuch
/// schon kennt (ADR 0093 Punkt 7).
type KnownImportDecision =
    /// Schon im Kassenbuch, ohne YNAB-Verknüpfung oder in YNAB zusammengelegt: kein Ereignis.
    | SkipKnownImport
    /// Aus der Zeit mit YNAB und dort verknüpft: kein Ereignis.
    | AlreadyLinkedImport

/// Die Entscheidung über eine schon bekannte Comdirect-Buchung. Rein.
let knownImportDecision (entry: Entry) : KnownImportDecision =
    if isHeldAsPossibleDuplicate entry then SkipKnownImport
    // ADR 0093 Punkt 7, Nachtrag 2026-11-13 (ledger-nkwqb): in YNAB zusammengelegt gilt wie
    // verworfen, obwohl die Buchung mit YNAB verknüpft ist.
    elif entry.MergedIntoEntryId.IsSome then SkipKnownImport
    elif entry.LinkedToYnab then AlreadyLinkedImport
    else SkipKnownImport

/// Steht der rohe Flag-Name für eine Frage an Lena? "Lena" nach Trim, ohne Beachtung der
/// Groß-/Kleinschreibung (ADR 0032, Punkt 5). Nur für Ereignisse von vor ledger-p2hd0: `apply` und die Sätze der
/// Historie lesen beide diese Funktion.
let isLenaFlagName (flagName: string option) : bool =
    match flagName with
    | Some name -> String.Equals(name.Trim(), "Lena", StringComparison.OrdinalIgnoreCase)
    | None -> false

/// Trägt den Flag-Stand eines alten Ereignisses ein (ledger-p2hd0). Der Name „Lena“ ist eine Frage von Roman an Lena, ein
/// anderes Flag bleibt daneben stehen; war Lena schon über das Flag gefragt, gilt die Frage weiter mit ihrem Datum. Jeder
/// andere Stand ist das neue Flag und beendet die Frage aus dem Lena-Flag (`QuestionId` = Id der Buchung).
let private withFlagOfOldEvent (event: LedgerEvent) (color: string option) (name: string option) (entry: Entry) : Entry =
    let (EntryId id) = event.EntryId
    let askedByFlag = entry.OpenQuestion |> Option.exists (fun q -> q.QuestionId = id)
    if not (isLenaFlagName name) then
        { entry with
            FlagColor = color
            FlagName = name
            OpenQuestion = if askedByFlag then None else entry.OpenQuestion }
    elif askedByFlag then
        entry
    else
        { entry with
            OpenQuestion =
                Some {
                    QuestionId = id
                    AskedUserId = lenaUserId
                    AskedByUserId = romanUserId
                    AskedAt = event.OccurredAt
                } }

/// Ist eine Buchung "zu prüfen"? Wahr, wenn sie in YNAB nicht genehmigt ist oder ihr
/// Cleared-Status noch offen ist (ADR 0032): Roman markiert eine Buchung erst als
/// geprüft, wenn beides erledigt ist; `Reconciled` zählt wie `Cleared` als geprüft.
let needsReview (entry: Entry) : bool =
    not entry.Approved || entry.Cleared = Uncleared

// ============================================
// Prüfvermerk setzen (ADR 0050)
// ============================================

/// Der Prüfvermerk einer Buchung als Paar `approved`/`cleared`.
let reviewMarkOf (entry: Entry) : bool * ClearedState = entry.Approved, entry.Cleared

/// Der Übergang für "Geprüft"/"Ungeprüft" (ADR 0050, Punkt 1 und 2). `Reviewed`:
/// `approved = true`, `cleared` von offen auf bestätigt, sonst unverändert.
/// `Unreviewed`: `approved = false`, `cleared` von bestätigt auf offen, sonst
/// unverändert. `Reconciled` bleibt in jedem Fall unberührt. Rein, ohne I/O.
let reviewMarkTarget (target: ReviewMarkTarget) (entry: Entry) : bool * ClearedState =
    match target with
    | Reviewed ->
        true, (if entry.Cleared = Uncleared then Cleared else entry.Cleared)
    | Unreviewed ->
        false, (if entry.Cleared = Cleared then Uncleared else entry.Cleared)

/// Der Übergang für "Rückgängig": `approved` und `cleared` des Vorzustands. Schreibt
/// nie von oder nach `Reconciled`: ist der Ist-Stand oder der Vorzustand Reconciled,
/// bleibt `cleared` wie es ist (ADR 0050, Punkt 2 und 10).
let reviewMarkRestoreTarget (previous: bool * ClearedState) (entry: Entry) : bool * ClearedState =
    let previousApproved, previousCleared = previous
    let cleared =
        if entry.Cleared = Reconciled || previousCleared = Reconciled then entry.Cleared
        else previousCleared
    previousApproved, cleared

/// Die verschiedenen Kategorien, die in den Split-Zeilen einer Buchung stecken
/// (ADR 0038): wählt aus `entry.Splits` die `ToCategory`-Ziele aus und entdoppelt.
/// `ToTransfer`- und `Uncategorized`-Zeilen (ADR 0006, ADR 0019) erzeugen keinen
/// Eintrag, ein Übertrag oder eine unkategorisierte Zeile ist keine Kategorie, nach
/// der ein Kategorie-Filter suchen könnte. Rein, ohne I/O: Grundlage sowohl für den
/// Schreibpfad (`Ledger.Persistence.writeSplitCategoryIndex`) als auch für den
/// Neuaufbau (`Ledger.Persistence.rebuildSplitCategoryIndex`).
let splitCategoryIds (entry: Entry) : Guid list =
    entry.Splits
    |> List.choose (fun s ->
        match s.Target with
        | ToCategory (YnabCategoryId id, _) -> Some id
        | ToTransfer _
        | Uncategorized -> None)
    |> List.distinct

/// Was von einer Buchung auf eine Kategorie fällt (budgeting-m1bce).
type CategoryShare =
    /// Die Buchung gehört ganz zur Kategorie.
    | WholeEntry of Money
    /// Summe der Split-Zeilen dieser Kategorie, nur ein Teil der Buchung.
    | SplitShare of Money

/// Der Anteil einer Buchung an einer Kategorie. `None`: nichts.
let categoryShare (categoryId: YnabCategoryId) (entry: Entry) : CategoryShare option =
    match entry.Splits with
    | [] ->
        entry.Category
        |> Option.filter (fun c -> c.CategoryId = categoryId)
        |> Option.map (fun _ -> WholeEntry entry.Amount)
    | splits ->
        let shares =
            splits
            |> List.filter (fun s ->
                match s.Target with
                | ToCategory (id, _) -> id = categoryId
                | ToTransfer _
                | Uncategorized -> false)
        if List.isEmpty shares then
            None
        else
            Some (SplitShare { entry.Amount with Amount = shares |> List.sumBy (fun s -> s.Amount.Amount) })

/// Der Anteil einer Buchung an einer Kategorie mit dem, was ein Report über die einzelne Buchung sagt (budgeting-cjv3s).
/// Vorzeichen des Kassenbuchs, eine Ausgabe ist negativ. Ohne `CategoryEntryShare.` sind die Felder nicht ansprechbar.
[<RequireQualifiedAccess>]
type CategoryEntryShare = {
    EntryId: EntryId
    Day: DateTime
    Payee: string option
    Amount: Money
}

/// Der unkategorisierte Anteil einer Buchung (ledger-w3n8d, ADR 0107): ohne Split die ganze Buchung, wenn sie
/// weder Kategorie noch Übertrag hat, mit Split die Summe der `Uncategorized`-Zeilen. Überträge und
/// Übertrags-Zeilen zählen nie. `None`: nichts Unkategorisiertes.
let uncategorizedShare (entry: Entry) : Money option =
    match entry.Splits with
    | [] ->
        if entry.Category.IsNone && entry.TransferAccountId.IsNone && entry.TransferEntryId.IsNone then
            Some entry.Amount
        else
            None
    | splits ->
        let lines = splits |> List.filter (fun s -> s.Target = Uncategorized)
        if List.isEmpty lines then
            None
        else
            Some { entry.Amount with Amount = lines |> List.sumBy (fun s -> s.Amount.Amount) }

/// Konto, Kalendertag und Betrag einer nicht gelöschten Buchung, dazu, ob sie heute eine Seite eines Übertrags ist. Eine
/// Bewertungsbuchung ist nie eine. Ohne `DatedAmount.` sind die Felder nicht
/// ansprechbar, `Amount` und `AccountId` tragen viele Typen.
[<RequireQualifiedAccess>]
type DatedAmount = {
    AccountId: LedgerAccountId
    Day: DateTime
    Amount: Money
    IsTransfer: bool
}

/// Was eine gezählte Buchung den Kategorisierungs-Regeln zeigt (categorization-a008q, ADR 0128): Text, Betrag und Tag.
[<RequireQualifiedAccess>]
type RuleCheckEntry = {
    Day: DateTime
    Payee: string option
    Memo: string option
    Amount: Money
}

/// Eine Kategorisierung durch eine Regel, aus dem Ereignis `EntryCategorizedByRule`.
[<RequireQualifiedAccess>]
type RuleCategorization = {
    EntryId: EntryId
    RuleId: RuleId
    /// Die Kategorie, die die Regel gab. `None` bei einer Aufteilung.
    Category: CategoryRef option
    OccurredAt: DateTime
}

// ============================================
// Übertrag über die Budget-Grenze (budgeting-wbvzn, ADR 0117 Punkt 8)
// ============================================

/// Die Konten außerhalb des Budgets (Budget-Achse, ADR 0117 Punkt 1). Ein Konto ohne Zeile in `accounts` fehlt hier und
/// zählt damit wie eines im Budget. Gemeinsame Grundlage von `BudgetBoundary.ofAccounts`, der Lesesichten der Aktivität
/// und der Salden je Monatsende. Rein.
let outsideBudgetAccountIds (accounts: LedgerAccount list) : Set<LedgerAccountId> =
    accounts |> List.filter (fun a -> a.BudgetAxis = OutsideBudget) |> List.map (fun a -> a.Id) |> Set.ofList

/// Die Budget-Achse eines Kontos; ein Konto ohne Zeile in `accounts` zählt wie eines im Budget. Rein.
let budgetAxisOf (accounts: LedgerAccount list) (accountId: LedgerAccountId) : BudgetAxis =
    accounts
    |> List.tryFind (fun a -> a.Id = accountId)
    |> Option.map (fun a -> a.BudgetAxis)
    |> Option.defaultValue InBudget

/// Die Budget-Grenze, wie sie eine Lesesicht der Aktivität braucht: welche Konten außerhalb des Budgets liegen und wie
/// das Konto auf der anderen Seite eines Übertrags gefunden wird. Zuerst über die aufgelöste Gegenbuchung
/// (`PartnerAccounts`, nach Buchungs-Id), sonst über das Übertragsziel der Buchung (`TransferAccountId`, seit ADR 0118 das
/// Kassenbuch-Konto). `loadBudgetBoundary` füllt `PartnerAccounts` nur für Überträge ohne Übertragsziel. Ein Konto, das
/// keiner der beiden Wege kennt, gilt als im Budget.
type BudgetBoundary = {
    Outside: Set<LedgerAccountId>
    PartnerAccounts: Map<EntryId, LedgerAccountId>
}

module BudgetBoundary =
    /// Ohne Konto außerhalb: jeder Übertrag bleibt neutral, wie vor ADR 0117.
    let empty : BudgetBoundary = { Outside = Set.empty; PartnerAccounts = Map.empty }

    /// Die Grenze aus den Konten des Kassenbuchs und den Konten der aufgelösten Gegenbuchungen.
    let ofAccounts (accounts: LedgerAccount list) (partnerAccounts: Map<EntryId, LedgerAccountId>) : BudgetBoundary =
        { Outside = outsideBudgetAccountIds accounts; PartnerAccounts = partnerAccounts }

/// Wie eine Buchung auf einem Konto im Budget die Budget-Grenze kreuzt (ADR 0117 Punkt 8).
type BoundaryCrossing =
    /// Kein Übertrag, ein Übertrag zwischen zwei Budget-Konten oder eine Buchung auf einem Konto außerhalb.
    | WithinBudget
    /// Übertrag auf ein Konto außerhalb: eine Ausgabe in der Kategorie der Buchung, ohne Kategorie „ohne Kategorie“.
    | LeavesBudget
    /// Übertrag von einem Konto außerhalb: eine Einnahme nach „Zu verteilen“, die Kategorie der Buchung zählt nicht.
    | EntersBudget

/// Das Konto auf der anderen Seite eines Übertrags (ganze Buchung), `None` ohne Übertrag oder wenn es unbekannt ist.
/// Kennt die Grenze die Gegenbuchung, gilt deren Konto, sonst das Übertragsziel der Buchung. Aus `loadBudgetBoundary`
/// kennt sie eine Gegenbuchung nur für Überträge ohne Übertragsziel, die beiden Wege überschneiden sich dort also nicht.
let private counterpartAccount (boundary: BudgetBoundary) (entry: Entry) : LedgerAccountId option =
    entry.TransferEntryId
    |> Option.bind (fun id -> Map.tryFind id boundary.PartnerAccounts)
    |> Option.orElse entry.TransferAccountId

/// Wie die Buchung die Budget-Grenze kreuzt. Nur ein Übertrag der ganzen Buchung von einem Konto im Budget auf eines
/// außerhalb kreuzt sie: ein Abgang (Betrag unter 0) verlässt das Budget, ein Zugang kommt hinein. Übertrags-Zeilen
/// eines Splits bleiben neutral. Rein.
let boundaryCrossing (boundary: BudgetBoundary) (entry: Entry) : BoundaryCrossing =
    if boundary.Outside.Contains entry.AccountId || not entry.Splits.IsEmpty then
        WithinBudget
    else
        match counterpartAccount boundary entry with
        | Some other when boundary.Outside.Contains other ->
            if entry.Amount.Amount < 0m then LeavesBudget else EntersBudget
        | _ -> WithinBudget

/// Der unkategorisierte Anteil einer Buchung im Budget: wie `uncategorizedShare`, dazu ein Übertrag aus dem Budget
/// hinaus ohne Kategorie mit seinem ganzen Betrag. Eine Buchung auf einem Konto außerhalb hat keinen Anteil.
let budgetUncategorizedShare (boundary: BudgetBoundary) (entry: Entry) : Money option =
    if boundary.Outside.Contains entry.AccountId then
        None
    else
        match boundaryCrossing boundary entry with
        | LeavesBudget when entry.Category.IsNone -> Some entry.Amount
        | LeavesBudget
        | EntersBudget
        | WithinBudget -> uncategorizedShare entry

/// Der Zufluss einer Buchung nach „Zu verteilen“ über die Budget-Grenze: ein Übertrag von außerhalb ins Budget mit
/// seinem ganzen Betrag, sonst `None`.
let inflowFromOutsideShare (boundary: BudgetBoundary) (entry: Entry) : Money option =
    match boundaryCrossing boundary entry with
    | EntersBudget -> Some entry.Amount
    | LeavesBudget
    | WithinBudget -> None

/// Die verschiedenen Kassenbuch-Konten, auf die die `ToTransfer`-Zeilen einer Buchung zeigen
/// (ADR 0048, seit ledger-pjqs6 die Kassenbuch-Konto-Id, ADR 0118): Schwesterfunktion zu `splitCategoryIds`,
/// entdoppelt. Grundlage der abgeleiteten Indextabelle `ledger_entry_split_transfers`.
let splitTransferAccountIds (entry: Entry) : Guid list =
    entry.Splits
    |> List.choose (fun s ->
        match s.Target with
        | ToTransfer (LedgerAccountId id, _) -> Some id
        | ToCategory _
        | Uncategorized -> None)
    |> List.distinct

// ============================================
// Faltung
// ============================================

/// Ist dieses Ereignis eines der vier Entstehungs-Ereignisse? Genau eines davon darf
/// die erste Zeile einer Buchung sein (Notes des Katalogs, umgesetzt in `apply`).
let private isCreationEvent (body: LedgerEventBody) : bool =
    match body with
    | EntryObservedInYnab _
    | EntryImportedFromComdirect _
    | EntryImportedFromIng _
    | CashExpenseAdded _
    | TransferCounterpartAddedInBb _
    | ValuationRecorded _ -> true
    | _ -> false

/// Kategorie und Splits schliessen sich aus (ADR 0006/0019 gelten auch fuer die
/// Entscheidungs-Familie): eine Buchung traegt entweder eine Top-Level-Kategorie oder
/// Splits, nie beides gleichzeitig. Gesetzte Splits muessen ausserdem die
/// `mkSplits`-Invarianten aus ADR 0006 erfuellen (mindestens zwei Zeilen,
/// vorzeichenrichtige Summe gleich dem Buchungsbetrag, eine Waehrung); `mkSplits`
/// selbst ist die einzige Stelle, die diese Regeln kennt, `apply` fragt sie nur ab. Bis
/// ledger-p507t speicherte BB auch Aufteilungen mit 1 Cent Abweichung: `apply` nimmt sie
/// weiter an, damit das Log ladbar bleibt.
let private requireCategoryXorSplits
    (eventName: string)
    (total: Money)
    (category: CategoryRef option)
    (splits: TransactionSplit list)
    =
    if category.IsSome && not (List.isEmpty splits) then
        invalidOp $"{eventName}: Kategorie und Splits schliessen sich aus"
    if not (List.isEmpty splits) then
        match mkSplits total splits with
        | Ok _ -> ()
        | Error (SumMismatch (expected, actual)) when abs (expected - actual) <= 0.01m -> ()
        | Error err -> invalidOp $"{eventName}: Splits verletzen die mkSplits-Invarianten ({err})"

/// Die offene Frage mit den heutigen Namen (ledger-p2hd0).
let questionViewOf (names: UserNames) (question: EntryQuestion) : OpenQuestionView =
    let nameOf = nameOrUnknown names
    {
        QuestionId = question.QuestionId
        AskedUserId = question.AskedUserId
        AskedUserName = nameOf question.AskedUserId
        AskedByUserId = question.AskedByUserId
        AskedByUserName = nameOf question.AskedByUserId
        AskedAt = question.AskedAt
    }

/// Der Payee einer Bewertungsbuchung (ledger-nwd34).
[<Literal>]
let valuationPayee = "Bewertung"

/// Die Buchung, die ein Bank-Import (`EntryImportedFromComdirect`, `EntryImportedFromIng`) anlegt: kategorielos,
/// die Kategorisierung folgt als eigenes Ereignis (Regel oder Roman) in derselben Sequenz, noch nicht mit YNAB
/// verknüpft, ohne Flag und ohne Frage.
let private newImportedEntry
    (entryId: EntryId)
    (accountId: LedgerAccountId)
    (date: DateTime)
    (amount: Money)
    (payee: string option)
    (memo: string option)
    (cleared: ClearedState)
    (approved: bool)
    : Entry =
    {
        Id = entryId
        AccountId = accountId
        Date = date
        Amount = amount
        Payee = payee
        Memo = memo
        Category = None
        Splits = []
        Cleared = cleared
        TransferEntryId = None
        TransferAccountId = None
        SplitTransferCounterparts = Map.empty
        Removal = None
        Approved = approved
        FlagColor = None
        FlagName = None
        OpenQuestion = None
        ReviewMarkWriteBackFailure = None
        CategorizationWriteBackFailure = None
        FlagWriteBackFailure = None
        MemoWriteBackFailure = None
        AmountWriteBackFailure = None
        PayeeWriteBackFailure = None
        LinkedToYnab = false
        PushToYnabFailure = None
        PayeeBeforeTransfer = None
        PossibleDuplicate = None
        PendingReplacement = None
        MergedIntoEntryId = None
        AwaitsCounterpartLink = false
    }

/// Faltet ein Ereignis auf den Zustand einer Buchung. Rein, ohne I/O.
///
/// Eine Erstbeobachtung erzeugt die Buchung; jedes andere Ereignis setzt eine
/// vorhandene Buchung voraus. Ein Aenderungs-Ereignis ohne vorherige Buchung ist ein
/// kaputtes Log und wird laut, nicht still, abgelehnt. Genau eines der vier
/// Entstehungs-Ereignisse (`EntryObservedInYnab`, `EntryImportedFromComdirect`,
/// `EntryImportedFromIng`, `CashExpenseAdded`) darf die erste Zeile sein; ein zweites Entstehungs-Ereignis auf
/// derselben Buchung schlaegt ebenso laut fehl.
let apply (existing: Entry option) (event: LedgerEvent) : Entry =
    let requireExisting () =
        match existing with
        | Some e -> e
        | None ->
            let (EntryId id) = event.EntryId
            invalidOp
                $"Ereignis '{eventTypeName event.Body}' fuer Buchung {id} ohne vorangehende Erstbeobachtung"

    // ledger-f8bjm: höchstens ein offener Ersatz je Buchung. Ein zweites Senden mit anderer
    // Ersatz-`import_id` legte in YNAB eine zweite Buchung an und ist ein kaputter Ablauf.
    let sendReplacement (kind: ReplacementKind) (p: EntryReplacementSentPayload) =
        let e = requireExisting ()
        match e.PendingReplacement with
        | Some pending when pending.NewImportId <> p.NewImportId ->
            let (EntryId id) = event.EntryId
            invalidOp
                $"Buchung {id} hat schon einen offenen Ersatz mit import_id {pending.NewImportId}, nicht {p.NewImportId}"
        | _ ->
            { e with
                PendingReplacement =
                    Some { Kind = kind; OldYnabTransactionId = p.OldYnabTransactionId; NewImportId = p.NewImportId } }

    if isCreationEvent event.Body && existing.IsSome then
        let (EntryId id) = event.EntryId
        invalidOp
            $"zweites Entstehungs-Ereignis '{eventTypeName event.Body}' fuer Buchung {id}: eine Buchung entsteht genau einmal"

    match event.Body with
    | EntryObservedInYnab p ->
        {
            Id = event.EntryId
            AccountId = p.AccountId
            Date = p.Date
            Amount = p.Amount
            Payee = p.Payee
            Memo = p.Memo
            Category = p.Category
            Splits = p.Splits
            Cleared = p.Cleared
            TransferEntryId = None
            TransferAccountId = p.TransferAccountId
            SplitTransferCounterparts = Map.empty
            Removal = None
            Approved = p.Approved
            FlagColor = None
            FlagName = None
            OpenQuestion = None
            ReviewMarkWriteBackFailure = None
            CategorizationWriteBackFailure = None
            FlagWriteBackFailure = None
            MemoWriteBackFailure = None
            AmountWriteBackFailure = None
            PayeeWriteBackFailure = None
            LinkedToYnab = true
            PushToYnabFailure = None
            PayeeBeforeTransfer = None
            PossibleDuplicate = None
            PendingReplacement = None
            MergedIntoEntryId = None
            AwaitsCounterpartLink = false
        }
        |> withFlagOfOldEvent event p.FlagColor p.FlagName

    | EntryDetailsChangeObservedInYnab p ->
        let e = requireExisting ()
        { e with
            Date = p.NewDate
            Amount = p.NewAmount
            Payee = p.NewPayee
            Memo = p.NewMemo
            AccountId = p.NewAccountId
            // Ändert YNAB das Memo, gilt YNABs Stand und ein offener Fehlschlag ist beendet
            // (ADR 0062). `observe` lässt das Memo unverändert, wenn YNAB noch die Baseline zeigt.
            MemoWriteBackFailure =
                if p.NewMemo <> p.OldMemo then None else e.MemoWriteBackFailure
            // Dasselbe für den Betrag (ADR 0092): `observe` lässt ihn unverändert, solange YNAB
            // noch die Baseline zeigt.
            AmountWriteBackFailure =
                if p.NewAmount <> p.OldAmount then None else e.AmountWriteBackFailure
            // Dasselbe für den Payee (ledger-fxt09): `observe` lässt ihn unverändert, solange YNAB
            // noch die Baseline zeigt.
            PayeeWriteBackFailure =
                if p.NewPayee <> p.OldPayee then None else e.PayeeWriteBackFailure }

    | EntryCategorizationChangeObservedInYnab p ->
        let e = requireExisting ()
        // Der Stand von YNAB gilt, ein offener Fehlschlag beim Zurückschreiben der
        // Kategorie ist damit beendet (ADR 0055, Punkt 5).
        { e with Category = p.NewCategory; Splits = p.NewSplits; CategorizationWriteBackFailure = None }

    | EntryClearedStateChangeObservedInYnab p ->
        let e = requireExisting ()
        // Der Stand von YNAB gilt, ein offener Fehlschlag beim Zurückschreiben ist damit
        // aufgelöst (ADR 0050, Punkt 8).
        { e with Cleared = p.NewCleared; ReviewMarkWriteBackFailure = None }

    | EntryApprovalChangeObservedInYnab p ->
        let e = requireExisting ()
        { e with Approved = p.NewApproved; ReviewMarkWriteBackFailure = None }

    | EntryFlagChangeObservedInYnab p ->
        let e = requireExisting ()
        // Der Stand von YNAB gilt, ein offener Fehlschlag beim Zurückschreiben des Flags
        // ist damit beendet (ADR 0056, Punkt 5).
        { withFlagOfOldEvent event p.NewFlagColor p.NewFlagName e with FlagWriteBackFailure = None }

    | EntryFlagChangedInBb p ->
        // Eine neue Geste setzt einen offenen Fehlschlag zurück (ADR 0056, Punkt 5).
        let e = requireExisting ()
        { withFlagOfOldEvent event p.NewFlagColor p.NewFlagName e with FlagWriteBackFailure = None }

    | EntryQuestionAsked p ->
        let e = requireExisting ()
        match event.Actor with
        | UserInBb askedBy ->
            { e with
                OpenQuestion =
                    Some {
                        QuestionId = p.QuestionId
                        AskedUserId = p.AskedUserId
                        AskedByUserId = askedBy
                        AskedAt = event.OccurredAt
                    } }
        | _ ->
            let (EntryId id) = event.EntryId
            invalidOp $"EntryQuestionAsked auf Buchung {id} ohne fragenden Nutzer"

    | EntryQuestionWithdrawn questionId
    | EntryQuestionResolved questionId ->
        let e = requireExisting ()
        if e.OpenQuestion |> Option.exists (fun q -> q.QuestionId = questionId) then
            { e with OpenQuestion = None }
        else
            let (EntryId id) = event.EntryId
            invalidOp $"{eventTypeName event.Body} auf Buchung {id}: die Frage {questionId} ist nicht offen"

    | EntryQuestionReopened question ->
        let e = requireExisting ()
        { e with OpenQuestion = Some question }

    | EntryFlagWriteBackFailed p ->
        let e = requireExisting ()
        // Bei einem schon offenen Fehlschlag bleibt die erste Baseline (ADR 0056, Nachtrag).
        let baselineColor, baselineName =
            match e.FlagWriteBackFailure with
            | Some open' -> open'.BaselineFlagColor, open'.BaselineFlagName
            | None -> p.BaselineFlagColor, p.BaselineFlagName
        { e with
            FlagWriteBackFailure =
                Some {
                    Reason = p.Reason
                    BaselineFlagColor = baselineColor
                    BaselineFlagName = baselineName
                } }

    | EntryFlagWrittenBackToYnab ->
        let e = requireExisting ()
        { e with FlagWriteBackFailure = None }

    | EntryMemoChangedInBb p ->
        // Eine neue Geste setzt einen offenen Fehlschlag zurück (ADR 0062).
        let e = requireExisting ()
        { e with Memo = p.NewMemo; MemoWriteBackFailure = None }

    | EntryMemoWriteBackFailed p ->
        let e = requireExisting ()
        // Bei einem schon offenen Fehlschlag bleibt die erste Baseline (ADR 0062).
        let baseline =
            match e.MemoWriteBackFailure with
            | Some open' -> open'.BaselineMemo
            | None -> p.BaselineMemo
        { e with MemoWriteBackFailure = Some { Reason = p.Reason; BaselineMemo = baseline } }

    | EntryMemoWrittenBackToYnab ->
        let e = requireExisting ()
        { e with MemoWriteBackFailure = None }

    | EntryPayeeChangedInBb p ->
        // Eine neue Änderung setzt einen offenen Fehlschlag zurück (ledger-fxt09, wie ADR 0062).
        let e = requireExisting ()
        // `NewPayee = None` heißt "Payee entfernt" (ledger-pkrwd).
        { e with Payee = p.NewPayee; PayeeWriteBackFailure = None }

    | EntryPayeeWriteBackFailed p ->
        let e = requireExisting ()
        // Bei einem schon offenen Fehlschlag bleibt die erste Baseline (wie ADR 0062).
        let baseline =
            match e.PayeeWriteBackFailure with
            | Some open' -> open'.BaselinePayee
            | None -> p.BaselinePayee
        { e with PayeeWriteBackFailure = Some { Reason = p.Reason; BaselinePayee = baseline } }

    | EntryPayeeWrittenBackToYnab ->
        let e = requireExisting ()
        { e with PayeeWriteBackFailure = None }

    | EntryAmountChangedInBb p ->
        // Eine neue Änderung setzt einen offenen Fehlschlag zurück (ADR 0092, wie ADR 0062).
        let e = requireExisting ()
        { e with Amount = p.NewAmount; AmountWriteBackFailure = None }

    | EntryAmountWriteBackFailed p ->
        let e = requireExisting ()
        // Bei einem schon offenen Fehlschlag bleibt die erste Baseline.
        let baseline =
            match e.AmountWriteBackFailure with
            | Some open' -> open'.BaselineAmount
            | None -> p.BaselineAmount
        { e with AmountWriteBackFailure = Some { Reason = p.Reason; BaselineAmount = baseline } }

    | EntryAmountWrittenBackToYnab ->
        let e = requireExisting ()
        { e with AmountWriteBackFailure = None }

    | EntryTransferCounterpartObservedInYnab p ->
        // Kein zweites Entstehungs-Ereignis: eine unbekannte Buchung ist ein kaputtes
        // Log (`requireExisting`). Eine abweichende bestehende Verknuepfung wird NICHT
        // abgelehnt (das letzte Ereignis gewinnt): YNAB kann einen Uebertrag aufheben
        // und neu verbinden. Nur die Selbstverknuepfung ist laut abgelehnt, sie kann
        // nur aus einem Lookup-Fehler stammen. Idempotenz sitzt im Erzeuger (dem
        // Spiegel-Lauf), nicht hier: `apply` bleibt eine reine Faltung ohne
        // Sonderwissen ueber Wiederholungen.
        //
        // ledger-v5hkt: der Erzeuger (`linkTransferCounterpart`,
        // CommandHandlers.fs) fängt den Selbstbezug jetzt VOR dem Bau dieses
        // Ereignisses ab und überspringt ihn still. Trifft der `invalidOp` unten
        // trotzdem, ist das kein Datenfehler mehr, sondern ein Programmierfehler im
        // Erzeuger, und darf laut sein.
        let e = requireExisting ()
        if p.CounterpartEntryId = event.EntryId then
            let (EntryId id) = event.EntryId
            invalidOp $"Uebertrags-Verknuepfung fuer Buchung {id} zeigt auf sich selbst"
        { e with TransferEntryId = Some p.CounterpartEntryId }

    | EntrySplitTransferCounterpartObservedInYnab p ->
        // ADR 0046: wie der Übertrag auf Buchungsebene, aber je Schlüssel einer Map.
        // Letztes Ereignis gewinnt je Schlüssel. Eine Gegenbuchung gehört zu höchstens
        // einer Split-Zeile derselben Buchung: ein anderer Schlüssel mit derselben
        // Gegenbuchung (YNAB hat die Zeile neu angelegt) wird beim Einfügen entfernt.
        let e = requireExisting ()
        if p.CounterpartEntryId = event.EntryId then
            let (EntryId id) = event.EntryId
            invalidOp $"Split-Übertrags-Verknüpfung für Buchung {id} zeigt auf sich selbst"
        let others =
            e.SplitTransferCounterparts
            |> Map.filter (fun _ counterpart -> counterpart <> p.CounterpartEntryId)
        { e with
            SplitTransferCounterparts =
                others |> Map.add p.YnabSubtransactionId p.CounterpartEntryId }

    | EntryDeletionObservedInYnab ->
        // ledger-k2p9w: ein schon gesetzter Grund (in BB gelöscht, verworfen) bleibt.
        let e = requireExisting ()
        { e with Removal = e.Removal |> Option.orElse (Some DeletionObservedInYnab) }

    | EntryMergedIntoOtherObservedInYnab p ->
        // ledger-nkwqb (ADR 0015, Nachtrag 2026-11-13): YNAB hat diese Buchung mit einer anderen
        // abgeglichen, ihre YNAB-Id ist verdeckt. Sie zählt danach nirgends. Jedes Erneut senden
        // bekäme nur noch ein 404, deshalb enden alle offenen Fehlschläge. `LinkedToYnab` bleibt,
        // die Verknüpfungen auch (`linksFrom` liefert keine).
        let e = requireExisting ()
        let (EntryId id) = event.EntryId
        if isHeldAsPossibleDuplicate e then
            invalidOp $"EntryMergedIntoOtherObservedInYnab auf Buchung {id}, die als unsicheres Duplikat wartet"
        if p.SurvivorEntryId = event.EntryId then
            invalidOp $"Zusammenlegung der Buchung {id} zeigt auf sich selbst"
        { e with
            Removal = Some MergedIntoOtherInYnab
            MergedIntoEntryId = Some p.SurvivorEntryId
            CategorizationWriteBackFailure = None
            FlagWriteBackFailure = None
            MemoWriteBackFailure = None
            AmountWriteBackFailure = None
            PayeeWriteBackFailure = None
            ReviewMarkWriteBackFailure = None
            PushToYnabFailure = None }

    | EntryMergedFromOtherObservedInYnab p ->
        // ledger-nkwqb: nur Historie auf der bleibenden Buchung.
        let e = requireExisting ()
        if p.AbsorbedEntryId = event.EntryId then
            let (EntryId id) = event.EntryId
            invalidOp $"Zusammenlegung in die Buchung {id} kommt von ihr selbst"
        e

    | EntryDiscardedInBb _ ->
        // ledger-at63w: mit YNAB-Ziel hat YNAB die Buchung schon gelöscht, BB verwirft sie danach; ohne Ziel
        // (keine YNAB-Id, ledger-t8k2h) verwirft BB sie allein. Sie gilt wie eine in YNAB gelöschte; eine
        // spätere Lösch-Beobachtung des Spiegels ändert nichts mehr.
        let e = requireExisting ()
        { e with Removal = Some DiscardedInBb }

    | EntryDeletedInBb _ ->
        // ledger-z6sya (ADR 0092): mit YNAB-Id hat YNAB die Buchung schon gelöscht, BB hält das Löschen
        // danach fest; ohne Id (ohne YNAB-Ziel, ledger-t8k2h) löscht BB sie allein. Sie gilt wie eine in
        // YNAB gelöschte; eine spätere Lösch-Beobachtung des Spiegels ändert nichts mehr. Der übrige
        // Zustand bleibt, der Stand steht zusätzlich im Ereignis.
        let e = requireExisting ()
        { e with Removal = Some DeletedInBb }

    | EntryRestoredInBb p when p.NewYnabTransactionId.IsNone ->
        // ledger-t8k2h (ADR 0112 Punkt 4): ohne YNAB wiederhergestellt. YNAB hat die Buchung nicht neu angelegt,
        // Gegenbuchung, Split-Zuordnungen und Fehlschläge gelten weiter; `linksFrom` stiftet nichts, die alte
        // `ynab`-Verknüpfung bleibt die aktuelle.
        let e = requireExisting ()
        { e with Removal = None }

    | EntryRestoredInBb _ ->
        // ledger-z6sya (ADR 0092 Punkt 2): YNAB hat die Buchung unter der neuen Id neu angelegt (ohne
        // neue Id der Zweig davor), mit neuen Subtransaction-Ids und neuer Übertrags-Gegenbuchung. Die alten Zuordnungen gelten
        // nicht mehr, der Spiegel verknüpft die neuen (ADR 0046, ADR 0058 Punkt 5). Die
        // Verknüpfungen stiftet `linksFrom`. Die Neuanlage schickt den ganzen BB-Stand, damit ist
        // jeder offene Fehlschlag beim Zurückschreiben beendet; ein stehender Split-Fehlschlag mit
        // gelungenem DELETE legte bei "Erneut senden" sonst eine zweite Buchung in YNAB an.
        let e = requireExisting ()
        { e with
            Removal = None
            TransferEntryId = None
            SplitTransferCounterparts = Map.empty
            CategorizationWriteBackFailure = None
            MemoWriteBackFailure = None
            AmountWriteBackFailure = None
            PayeeWriteBackFailure = None
            FlagWriteBackFailure = None
            ReviewMarkWriteBackFailure = None
            PendingReplacement = None }

    | EntryReplacementSentToYnab p -> sendReplacement Replace p

    | EntryRestoreSentToYnab p -> sendReplacement Restore p

    | EntryReplacementRejectedByYnab p ->
        // ledger-f8bjm: nur der offene Ersatz derselben import_id endet; alles andere ist ein
        // kaputter Ablauf (geschrieben wird es nur direkt nach dem abgelehnten POST).
        let e = requireExisting ()
        match e.PendingReplacement with
        | Some pending when pending.Kind = Replace && pending.NewImportId = p.NewImportId ->
            { e with PendingReplacement = None }
        | _ ->
            let (EntryId id) = event.EntryId
            invalidOp $"Buchung {id} hat keinen offenen Ersatz mit import_id {p.NewImportId}"

    | EntryImportedFromComdirect p ->
        newImportedEntry event.EntryId p.AccountId p.Date p.Amount p.Payee p.Memo p.Cleared p.Approved
        |> withFlagOfOldEvent event p.FlagColor p.FlagName

    | EntryImportedFromIng p ->
        newImportedEntry event.EntryId p.AccountId p.Date p.Amount p.Payee p.Memo p.Cleared p.Approved

    | EntryCategorizedByRule p ->
        let e = requireExisting ()
        if e.Category.IsSome || not (List.isEmpty e.Splits) then
            let (EntryId id) = event.EntryId
            invalidOp $"EntryCategorizedByRule auf bereits kategorisierter Buchung {id}"
        requireCategoryXorSplits "EntryCategorizedByRule" e.Amount p.Category p.Splits
        { e with
            Category = p.Category
            Splits = p.Splits
            Payee = p.PayeeOverride |> Option.orElse e.Payee }

    | EntryRecategorized p ->
        let e = requireExisting ()
        requireCategoryXorSplits "EntryRecategorized" e.Amount p.NewCategory p.NewSplits
        { e with
            Category = p.NewCategory
            Splits = p.NewSplits
            Payee = p.NewPayee
            // ledger-s2f8v: ohne YNAB-Ziel ersetzt die Zuordnung aus dem Ereignis die alte; `None` lässt sie stehen.
            SplitTransferCounterparts = p.SplitTransferCounterparts |> Option.defaultValue e.SplitTransferCounterparts }

    | CashExpenseAdded p ->
        {
            Id = event.EntryId
            AccountId = p.AccountId
            Date = p.Date
            Amount = p.Amount
            Payee = p.Payee
            Memo = p.Memo
            Category = p.Category
            Splits = []
            Cleared = p.Cleared
            TransferEntryId = None
            TransferAccountId = None
            SplitTransferCounterparts = Map.empty
            Removal = None
            Approved = p.Approved
            FlagColor = None
            FlagName = None
            OpenQuestion = None
            ReviewMarkWriteBackFailure = None
            CategorizationWriteBackFailure = None
            FlagWriteBackFailure = None
            MemoWriteBackFailure = None
            AmountWriteBackFailure = None
            PayeeWriteBackFailure = None
            LinkedToYnab = false
            PushToYnabFailure = None
            PayeeBeforeTransfer = None
            PossibleDuplicate = None
            PendingReplacement = None
            MergedIntoEntryId = None
            AwaitsCounterpartLink = false
        }

    | ValuationRecorded p ->
        // ledger-nwd34: die Bewertungsbuchung, Payee „Bewertung“, ohne Memo, ohne Flag; geprüft und ausgeglichen,
        // weil niemand sie nachsehen muss (das `true` ist `approved`). Im Budget-Konto mit der Kategorie „Zu verteilen“.
        { newImportedEntry event.EntryId p.AccountId p.Date p.Amount (Some valuationPayee) None Cleared true with
            Category = p.Category }

    | EntryLinkedToYnab _ when existing |> Option.exists isHeldAsPossibleDuplicate ->
        // ADR 0093 Punkt 6: eine wartende Buchung geht nicht nach YNAB, eine Verknüpfung wäre ein
        // kaputter Ablauf.
        let (EntryId id) = event.EntryId
        invalidOp $"EntryLinkedToYnab auf Buchung {id}, die als unsicheres Duplikat wartet"

    | EntryHeldAsPossibleDuplicate p ->
        let e = requireExisting ()
        if e.LinkedToYnab then
            let (EntryId id) = event.EntryId
            invalidOp $"EntryHeldAsPossibleDuplicate auf Buchung {id}, die schon mit YNAB verknüpft ist"
        { e with PossibleDuplicate = Some p }

    | EntryConfirmedAsNewInBb ->
        // ledger-r7h2w (ADR 0093 Punkt 4): „Ist neu“. Die Buchung wartet nicht mehr; einen Push gibt es seit
        // ledger-cmd1j nicht mehr (ADR 0119).
        let e = requireExisting ()
        if not (isAwaitingDuplicateDecision e) then
            let (EntryId id) = event.EntryId
            invalidOp $"EntryConfirmedAsNewInBb auf Buchung {id}, die nicht als unsicheres Duplikat wartet"
        { e with PossibleDuplicate = None }

    | EntryDiscardedAsDuplicateInBb _ ->
        // ledger-r7h2w (ADR 0093 Punkt 4): „Ist doppelt, verwerfen“. Sie gilt als gelöscht wie nach
        // `EntryDiscardedInBb` und zählt nirgends; die Wartemarke bleibt für „Rückgängig“.
        let e = requireExisting ()
        if not (isAwaitingDuplicateDecision e) then
            let (EntryId id) = event.EntryId
            invalidOp $"EntryDiscardedAsDuplicateInBb auf Buchung {id}, die nicht als unsicheres Duplikat wartet"
        { e with Removal = Some DiscardedAsDuplicateInBb }

    | EntryDiscardRevokedInBb ->
        // ledger-r7h2w (ADR 0093 Punkt 4): Rückgängig des Verwerfens, die Buchung wartet wieder.
        let e = requireExisting ()
        if not (isDiscardedAsDuplicate e) then
            let (EntryId id) = event.EntryId
            invalidOp $"EntryDiscardRevokedInBb auf Buchung {id}, die nicht als doppelt verworfen ist"
        { e with Removal = None }

    | EntryLinkedToYnab _ ->
        // Die YNAB-Verknuepfung lebt in der Fremd-Id-Tabelle (ADR 0015), nicht als Feld
        // auf `Entry`; `linksFrom` stiftet die Verknuepfung. `apply` selbst verlangt nur,
        // dass die Buchung schon entstanden ist.
        // Die Verknüpfung löst einen offenen Push-Fehlschlag auf, gleich ob sie aus der
        // Push-Antwort oder vom Spiegel über die ImportId kommt (ADR 0021, Nachtrag).
        // ledger-g6x1m: eine in BB angelegte Gegenbuchung wartet danach nicht mehr auf YNABs.
        let e = requireExisting ()
        { e with LinkedToYnab = true; PushToYnabFailure = None; AwaitsCounterpartLink = false }

    | EntryPushToYnabFailed p ->
        // Ein zweiter Fehlschlag ersetzt den ersten.
        let e = requireExisting ()
        { e with PushToYnabFailure = Some { Reason = p.Reason; FailedAt = event.OccurredAt } }

    | EntryReviewMarkChangedInBb p ->
        // Eine neue Geste setzt einen offenen Fehlschlag zurück (ADR 0050, Punkt 8).
        let e = requireExisting ()
        { e with
            Approved = p.NewApproved
            Cleared = p.NewCleared
            ReviewMarkWriteBackFailure = None }

    | EntryReviewMarkWriteBackFailed p ->
        let e = requireExisting ()
        { e with ReviewMarkWriteBackFailure = Some p.Reason }

    | EntryReviewMarkWrittenBackToYnab ->
        let e = requireExisting ()
        { e with ReviewMarkWriteBackFailure = None }

    | EntryCategorizationWriteBackFailed p ->
        let e = requireExisting ()
        // Bei einem schon offenen Fehlschlag bleibt die erste Baseline (ADR 0055, Punkt 4):
        // sie ist der Stand, den YNAB vermutlich noch hat. Nur der Grund wird ersetzt.
        let baselineCategory, baselineSplits =
            match e.CategorizationWriteBackFailure with
            | Some open' -> open'.BaselineCategory, open'.BaselineSplits
            | None -> p.BaselineCategory, p.BaselineSplits
        // Die gelöschte YNAB-Id (ADR 0058, Punkt 3) bleibt über weitere Fehlschläge erhalten.
        let deleted =
            p.YnabDeletedTransactionId
            |> Option.orElse (e.CategorizationWriteBackFailure |> Option.bind (fun f -> f.YnabDeletedTransactionId))
        // Das Übertrags-Ziel der Baseline gehört zur ersten Baseline (ledger-qvjvs).
        let baselineTransfer =
            match e.CategorizationWriteBackFailure with
            | Some open' -> open'.BaselineTransferAccountId
            | None -> p.BaselineTransferAccountId
        { e with
            CategorizationWriteBackFailure =
                Some {
                    Reason = p.Reason
                    BaselineCategory = baselineCategory
                    BaselineSplits = baselineSplits
                    YnabDeletedTransactionId = deleted
                    BaselineTransferAccountId = baselineTransfer
                } }

    | EntryCategorizationWrittenBackToYnab ->
        let e = requireExisting ()
        { e with CategorizationWriteBackFailure = None }

    | EntryTransferTargetSetInBb p ->
        // ledger-qvjvs: die Buchung wird ein Übertrag zwischen Budget-Konten, ohne Kategorie
        // und ohne Split. Nur eine Buchung, die noch kein Übertrag ist, liefert einen Payee
        // "davor"; ein Zielwechsel behält ihn. ledger-g6x1m (Version 2): die andere Seite ist die im
        // selben Schritt angelegte oder verschobene Buchung in BB; ohne sie (Version 1, andere Seite
        // unbekannt) bleibt die Seite ohne Gegenbuchung, bis der Spiegel YNABs verknüpft.
        let e = requireExisting ()
        let before = if e.TransferAccountId.IsNone && e.TransferEntryId.IsNone then e.Payee else e.PayeeBeforeTransfer
        { e with
            Category = None
            Splits = []
            TransferAccountId = Some p.NewTransferAccountId
            TransferEntryId = p.CounterpartEntryId
            Payee = p.NewPayee
            PayeeBeforeTransfer = before }

    | TransferCounterpartAddedInBb p ->
        // ledger-g6x1m: die Gegenbuchung, die BB selbst anlegt. Mit der Partnerseite verknüpft, mit YNAB noch nicht;
        // sie wartet auf YNABs Gegenbuchung.
        {
            Id = event.EntryId
            AccountId = p.AccountId
            Date = p.Date
            Amount = p.Amount
            Payee = p.Payee
            Memo = p.Memo
            Category = None
            Splits = []
            Cleared = p.Cleared
            TransferEntryId = Some p.PartnerEntryId
            TransferAccountId = p.PartnerAccountId
            SplitTransferCounterparts = Map.empty
            Removal = None
            Approved = p.Approved
            FlagColor = None
            FlagName = None
            OpenQuestion = None
            ReviewMarkWriteBackFailure = None
            CategorizationWriteBackFailure = None
            FlagWriteBackFailure = None
            MemoWriteBackFailure = None
            AmountWriteBackFailure = None
            PayeeWriteBackFailure = None
            LinkedToYnab = false
            PushToYnabFailure = None
            PayeeBeforeTransfer = None
            PossibleDuplicate = None
            PendingReplacement = None
            MergedIntoEntryId = None
            AwaitsCounterpartLink = true
        }

    | TransferCounterpartRemovedInBb p ->
        // ledger-g6x1m: BB hat die andere Seite mit weggenommen. Sie gilt wie eine gelöschte; eine spätere
        // Lösch-Beobachtung des Spiegels ändert nichts mehr.
        let e = requireExisting ()
        { e with Removal = Some (CounterpartRemovedInBb p.Reason) }

    | TransferCounterpartRestoredInBb _ ->
        // ledger-w4r8t: BB hat die mit weggenommene Seite zurückgeholt (ohne YNAB-Ziel). Konto, Betrag, Gegenbuchung und
        // Verknüpfungen sind beim Wegnehmen stehen geblieben; `linksFrom` stiftet nichts.
        let e = requireExisting ()
        { e with Removal = None }

    | TransferCounterpartMovedInBb p ->
        // ledger-g6x1m: Zielwechsel an der Partnerseite. Dieselbe Buchung im neuen Konto, Verknüpfung und Gegenkonto
        // bleiben (YNAB verschiebt sie mit derselben Id).
        let e = requireExisting ()
        { e with AccountId = p.NewAccountId }

    | EntryTookOverTransferCounterpartOnImport p ->
        // ledger-xbgv2: der Import ist die andere Seite des Übertrags. Gegenkonto und Partnerseite wie die ersetzte
        // Gegenbuchung, keine Kategorie; der Payee der Bank bleibt und ist der Payee vor dem Übertrag (Aufheben, Lösen).
        let e = requireExisting ()
        { e with
            Category = None
            Splits = []
            TransferEntryId = Some p.PartnerEntryId
            TransferAccountId = p.PartnerAccountId
            PayeeBeforeTransfer = e.Payee }

    | TransferCounterpartReplacedOnImport p ->
        // ledger-xbgv2: die Partnerseite zeigt jetzt auf den Import.
        let e = requireExisting ()
        { e with TransferEntryId = Some p.NewCounterpartEntryId }

    | CounterpartTakeoverRevokedInBb p ->
        // ledger-xbgv2: Rückgängig des Ersetzens, an jeder der drei Buchungen ihr Teil.
        let e = requireExisting ()
        if event.EntryId = p.ImportEntryId then
            // ledger-w2gaw: die Frage kam mit dem Ersetzen und steht an der Gegenbuchung noch. Eine andere kann es nicht
            // sein, jede Änderung am Import sperrt das Rückgängig.
            { e with TransferEntryId = None; TransferAccountId = None; PayeeBeforeTransfer = None; OpenQuestion = None }
        elif event.EntryId = p.CounterpartEntryId then
            { e with Removal = None }
        elif event.EntryId = p.PartnerEntryId then
            { e with TransferEntryId = Some p.CounterpartEntryId }
        else
            let (EntryId id) = event.EntryId
            invalidOp $"CounterpartTakeoverRevokedInBb auf Buchung {id}, die keine der drei Buchungen ist"

    | TransferCounterpartUnlinkedInBb p ->
        // ledger-xbgv2: die Verbindung zu einem Bankimport ist gelöst, er bleibt als normale Buchung ohne Kategorie stehen.
        // ledger-g4d0b: nach dem Verbinden trägt die gelöste Seite die Kategorie von vor dem Verbinden.
        let e = requireExisting ()
        { e with
            Category = p.NewCategory
            Splits = []
            TransferAccountId = None
            TransferEntryId = None
            Payee = p.NewPayee
            PayeeBeforeTransfer = None }

    | TransferCounterpartLinkedInBb p ->
        // ledger-g4d0b: die vorhandene Buchung ist die andere Seite des Übertrags. Gegenkonto und Partnerseite, keine
        // Kategorie; ihr Payee bleibt und ist der Payee vor dem Übertrag (Aufheben, Lösen). Betrag, Datum, Memo,
        // Prüfvermerk bleiben.
        let e = requireExisting ()
        { e with
            Category = None
            Splits = []
            TransferEntryId = Some p.PartnerEntryId
            TransferAccountId = p.PartnerAccountId
            PayeeBeforeTransfer = e.Payee }

    | EntryTransferTargetClearedInBb p ->
        // ledger-qvjvs: zurück zur normalen Buchung, mit Kategorie und dem Payee aus BB.
        let e = requireExisting ()
        { e with
            Category = p.NewCategory
            Splits = []
            TransferAccountId = None
            TransferEntryId = None
            Payee = p.NewPayee
            PayeeBeforeTransfer = None }

    | EntryReplacedInYnab _ ->
        // ADR 0058, Punkt 5: YNAB hat die Subtransactions und die Gegenbuchungen neu
        // angelegt, die alten Zuordnungen (Subtransaction-Id zu Gegenbuchung) gelten nicht
        // mehr. Der Spiegel zieht sie nach, sobald er die neuen Gegenbuchungen sieht
        // (ADR 0046). Die Verknüpfungen stiftet `linksFrom`.
        let e = requireExisting ()
        { e with SplitTransferCounterparts = Map.empty; PendingReplacement = None }

/// Die Fremd-Ids, die ein Ereignis mitbringt. Rein: der Store schreibt sie beim
/// Anhaengen mit, ohne selbst zu wissen, welches Ereignis welche Verknuepfung stiftet.
let linksFrom (event: LedgerEvent) : EntryLink list =
    match event.Body with
    | EntryObservedInYnab p ->
        [
            { EntryId = event.EntryId; System = YnabSystem; Value = p.YnabTransactionId }
            match p.ImportId with
            | Some importId ->
                { EntryId = event.EntryId; System = ImportIdSystem; Value = importId }
            | None -> ()
        ]
    | EntryImportedFromComdirect p ->
        [
            { EntryId = event.EntryId; System = ImportIdSystem; Value = p.ImportId }
            { EntryId = event.EntryId; System = ComdirectSystem; Value = p.ComdirectReference }
        ]
    | EntryImportedFromIng p ->
        [
            // Ohne `importid` fände `knownImports` die Buchung nicht, und jeder Abruf buchte sie neu.
            { EntryId = event.EntryId; System = ImportIdSystem; Value = p.ImportId }
            { EntryId = event.EntryId; System = IngSystem; Value = p.ImportId }
        ]
    | CashExpenseAdded p ->
        [
            // Die feste `import_id` einer Barbuchung (ADR 0004 Nachtrag, ledger-p3vq8): über
            // sie findet der Spiegel die YNAB-Buchung, wenn die Push-Antwort verloren ging.
            match p.ImportId with
            | Some importId -> { EntryId = event.EntryId; System = ImportIdSystem; Value = importId }
            | None -> ()
        ]
    | EntryLinkedToYnab p ->
        [ { EntryId = event.EntryId; System = YnabSystem; Value = p.YnabTransactionId } ]
    | EntryReplacedInYnab p ->
        [
            { EntryId = event.EntryId; System = YnabSystem; Value = p.NewYnabTransactionId }
            { EntryId = event.EntryId; System = YnabSupersededSystem; Value = p.OldYnabTransactionId }
            match p.NewImportId with
            | Some importId -> { EntryId = event.EntryId; System = ImportIdSystem; Value = importId }
            | None -> ()
        ]
    | EntryReplacementSentToYnab p
    | EntryRestoreSentToYnab p ->
        // ledger-f8bjm: nur die Ersatz-`import_id`; neue YNAB-Id und abgelöste alte kommen mit dem
        // Ergebnis-Ereignis.
        [ { EntryId = event.EntryId; System = ImportIdSystem; Value = p.NewImportId } ]
    | EntryRestoredInBb p ->
        [
            // Ohne neue Id (ohne YNAB wiederhergestellt, ledger-t8k2h) stiftet das Ereignis nichts.
            match p.NewYnabTransactionId with
            | Some newId ->
                { EntryId = event.EntryId; System = YnabSystem; Value = newId }
                match p.OldYnabTransactionId with
                | Some oldId -> { EntryId = event.EntryId; System = YnabSupersededSystem; Value = oldId }
                | None -> ()
                match p.NewImportId with
                | Some importId -> { EntryId = event.EntryId; System = ImportIdSystem; Value = importId }
                | None -> ()
            | None -> ()
        ]
    | _ -> []

/// Faltet eine ganze Historie zu einem Zustand. Die Ereignisse muessen in ihrer
/// gespeicherten Reihenfolge kommen.
let replay (events: LedgerEvent list) : Entry option =
    events |> List.fold (fun state ev -> Some (apply state ev)) None

// ============================================
// Übertrag als Paar (ledger-g6x1m, ADR 0112 Punkt 5)
// ============================================

/// Der Payee, den YNAB einem Übertrag gibt: "Transfer : <Kontoname>". Rein.
let transferPayeeOf (accountName: string) : string = $"Transfer : {accountName}"

/// Die andere Seite eines ganzen Übertrags, auch eine gelöschte (ledger-w4r8t): beide Seiten zeigen per
/// `TransferEntryId` aufeinander, keine ist aufgeteilt (die Gegenbuchung einer Split-Zeile ist kein Partner). Beim
/// Wiederherstellen ohne YNAB-Ziel zählt, ob sie gelöscht ist, nicht der Weg, auf dem sie gelöscht wurde. Rein.
let wholeTransferPartnerEvenIfDeleted (entry: Entry) (partner: Entry option) : Entry option =
    partner
    |> Option.filter (fun p ->
        p.Id <> entry.Id
        && List.isEmpty entry.Splits
        && List.isEmpty p.Splits
        && entry.TransferEntryId = Some p.Id
        && p.TransferEntryId = Some entry.Id)

/// Die andere Seite eines ganzen Übertrags, wenn BB sie als Partner führt (`wholeTransferPartnerEvenIfDeleted`) und
/// sie nicht gelöscht ist. Sonst `None`, dann behandelt BB die Seite wie vor ledger-g6x1m (andere Seite unbekannt). Rein.
let wholeTransferPartner (entry: Entry) (partner: Entry option) : Entry option =
    wholeTransferPartnerEvenIfDeleted entry partner |> Option.filter (fun p -> p.Removal.IsNone)

/// Ist die Buchung ein Bankimport (Comdirect oder ING)? An ihren Verknüpfungen erkannt (ADR 0015, ADR 0102). Rein.
let isBankImport (links: EntryLink list) : bool =
    links |> List.exists (fun l -> l.System = ComdirectSystem || l.System = IngSystem)

/// Was eine Handlung an einer Seite eines Übertrags an der anderen Seite ändert (ledger-g6x1m).
type TransferPairChange =
    /// Übertrag gesetzt: BB legt die Gegenbuchung neu an, im Kassenbuch-Konto des Ziels. Dazu das Übertragsziel der
    /// Gegenbuchung (das Kassenbuch-Konto der Seite, an der Roman handelt, `None`, wenn es nicht gespiegelt ist) und der
    /// Name dieses Kontos.
    | CounterpartAdded of
        counterpartId: EntryId *
        account: LedgerAccountId *
        partnerAccount: LedgerAccountId option *
        partnerAccountName: string
    /// Ziel gewechselt: die andere Seite zieht ins Kassenbuch-Konto des neuen Ziels.
    | CounterpartMoved of account: LedgerAccountId * accountName: string
    /// Gelöscht, verworfen oder aufgehoben: die andere Seite fällt weg.
    | CounterpartRemoved of TransferCounterpartRemovalReason
    /// Memo geändert: die andere Seite trägt dasselbe Memo (YNAB führt es ebenso nach, Probelauf ledger-q5p0v).
    | MemoFollowed of memo: string option
    /// Wiederhergestellt (ledger-w4r8t) oder nach dem Aufheben auf dasselbe Ziel neu gesetzt (ledger-w2gaw): die mit
    /// weggenommene andere Seite kommt zurück, eine lebende bleibt, wie sie ist.
    | CounterpartRestored
    /// Übertrag ohne YNAB-Ziel gesetzt, und im Kassenbuch-Konto des Ziels steht schon eine passende Buchung
    /// (`transferLinkFor`, ledger-g4d0b): sie wird die andere Seite. Dazu das Übertragsziel der anderen Seite (wie bei
    /// `CounterpartAdded`) und der Name des Kontos der Seite, an der Roman handelt.
    | CounterpartLinked of partnerAccount: LedgerAccountId option * partnerAccountName: string
    /// Aufgehoben, und die andere Seite bleibt als normale Buchung stehen (ledger-xbgv2, ledger-g4d0b): mit dem Namen
    /// des Kontos der Seite, an der Roman handelt, und der Kategorie, die die andere Seite danach trägt.
    | CounterpartUnlinked of partnerAccountName: string * newCategory: CategoryRef option

/// Die Ereignisse an der anderen Seite eines Übertrags, wenn Roman an `side` handelt (ledger-g6x1m). Die Regel ist
/// symmetrisch: `side` kann die ursprünglich gesetzte Seite oder die Gegenbuchung sein. `other` ist die andere Seite
/// (`wholeTransferPartner`, beim Wiederherstellen `wholeTransferPartnerEvenIfDeleted`); beim Anlegen gibt es sie noch
/// nicht. Ändert die Handlung an ihr nichts (gleiches Konto, gleiches Memo) oder fehlt sie, entsteht kein Ereignis.
/// Actor `UserInBb`. Rein.
let transferPairEvents (by: Decision) (side: Entry) (other: Entry option) (change: TransferPairChange) : LedgerEvent list =
    let on (entryId: EntryId) (body: LedgerEventBody) =
        { EntryId = entryId; OccurredAt = by.At; Actor = UserInBb by.User; Body = body }
    match change, other with
    | CounterpartAdded (counterpartId, account, partnerAccount, partnerAccountName), _ ->
        [ on counterpartId (
              TransferCounterpartAddedInBb {
                  AccountId = account
                  PartnerEntryId = side.Id
                  PartnerAccountId = partnerAccount
                  PartnerAccountName = partnerAccountName
                  Date = side.Date
                  Amount = { side.Amount with Amount = -side.Amount.Amount }
                  Payee = Some (transferPayeeOf partnerAccountName)
                  Memo = side.Memo
                  // Wie YNABs Gegenbuchung (Probelauf ledger-q5p0v): ungeprüft über `uncleared`, `approved`.
                  Cleared = Uncleared
                  Approved = true
              }) ]
    | CounterpartMoved (account, accountName), Some o when o.AccountId <> account ->
        [ on o.Id (
              TransferCounterpartMovedInBb {
                  PartnerEntryId = side.Id
                  OldAccountId = o.AccountId
                  NewAccountId = account
                  NewAccountName = accountName
              }) ]
    | CounterpartRemoved reason, Some o ->
        [ on o.Id (TransferCounterpartRemovedInBb { PartnerEntryId = side.Id; Reason = reason; Amount = o.Amount; Date = o.Date }) ]
    | MemoFollowed memo, Some o when o.Memo <> memo ->
        [ on o.Id (EntryMemoChangedInBb { OldMemo = o.Memo; NewMemo = memo }) ]
    | CounterpartRestored, Some o when o.Removal.IsSome ->
        [ on o.Id (TransferCounterpartRestoredInBb { PartnerEntryId = side.Id }) ]
    | CounterpartLinked (partnerAccount, partnerAccountName), Some o ->
        [ on o.Id (
              TransferCounterpartLinkedInBb {
                  PartnerEntryId = side.Id
                  PartnerAccountId = partnerAccount
                  PartnerAccountName = partnerAccountName
                  PreviousCategory = o.Category
              }) ]
    | CounterpartUnlinked (partnerAccountName, newCategory), Some o ->
        [ on o.Id (
              TransferCounterpartUnlinkedInBb {
                  PartnerEntryId = side.Id
                  PartnerAccountName = partnerAccountName
                  OldTransferAccountId = o.TransferAccountId
                  OldPayee = o.Payee
                  NewPayee = o.PayeeBeforeTransfer |> Option.orElse o.Payee
                  NewCategory = newCategory
              }) ]
    | _ -> []

// ============================================
// Übertrag mit einer vorhandenen Buchung verbinden (ledger-g4d0b, ADR 0113 Nachtrag ledger-g4d0b)
// ============================================

/// Höchstens so viele Kalendertage liegen die beiden Seiten auseinander, damit BB beim Setzen verbindet (Roman,
/// 2026-12-13: Überweisung Freitag, Eingang Dienstag).
let transferLinkMaxDays = 4

/// Eine Buchung des Zielkontos, die BB beim Setzen eines Übertrags vielleicht verbindet, mit der Stelle ihres ersten
/// Ereignisses im Log (kleiner heißt früher angelegt).
type TransferLinkCandidate = {
    Entry: Entry
    CreatedAt: int64
}

/// Die passende Buchung, die BB beim Setzen eines Übertrags an `side` als andere Seite verbindet, statt eine
/// Gegenbuchung anzulegen: im Kassenbuch-Konto des Ziels (`targetAccount`), genau der Gegenbetrag, höchstens
/// `transferLinkMaxDays` Tage davor oder danach, nicht weggenommen (gelöscht, verworfen, zusammengelegt), kein Übertrag
/// (weder Gegenkonto noch Gegenbuchung), nicht aufgeteilt, keine Wartemarke „doppelt?“ (auch nicht als doppelt
/// verworfen), nicht `side` selbst. Bei mehreren der kleinste Abstand, bei Gleichstand die früher angelegte. Rein.
let transferLinkFor (side: Entry) (targetAccount: LedgerAccountId) (candidates: TransferLinkCandidate list) : Entry option =
    let distance (e: Entry) = abs (e.Date.Date - side.Date.Date).TotalDays
    candidates
    |> List.filter (fun c ->
        let e = c.Entry
        e.Id <> side.Id
        && e.AccountId = targetAccount
        && e.Amount.Currency = side.Amount.Currency
        && e.Amount.Amount = -side.Amount.Amount
        && distance e <= float transferLinkMaxDays
        && e.Removal.IsNone
        && e.MergedIntoEntryId.IsNone
        && e.TransferAccountId.IsNone
        && e.TransferEntryId.IsNone
        && List.isEmpty e.Splits
        && e.SplitTransferCounterparts.IsEmpty
        && e.PossibleDuplicate.IsNone)
    |> List.sortBy (fun c -> distance c.Entry, c.CreatedAt)
    |> List.tryHead
    |> Option.map (fun c -> c.Entry)

/// Die andere Seite, die durch das Aufheben an einer Buchung wegfiel und beim erneuten Setzen zurückkommt (ledger-w2gaw).
type RevivedCounterpart = {
    Entry: Entry
    /// Hat sich das Memo der Buchung seit dem Aufheben geändert? Dann folgt die andere Seite ihm wieder.
    MemoChangedSince: bool
}

/// Die andere Seite, die BB beim erneuten Setzen eines Übertrags an `side` zurückholt, statt eine neue anzulegen
/// (ledger-w2gaw): sie fiel durch das Aufheben an `side` weg (nicht als Zeile einer Aufteilung), trägt seitdem kein
/// weiteres Ereignis, steht im Konto des Ziels, zeigt auf `side` und ihr Konto und trägt noch den Gegenbetrag. Bei mehreren
/// die zuletzt weggenommene. `removed`: weggenommene Buchungen, je mit ihren Ereignissen in Reihenfolge. Rein.
let revivableCounterpart
    (side: Entry)
    (sideEvents: LedgerEvent list)
    (targetAccount: LedgerAccountId)
    (removed: (Entry * LedgerEvent list) list)
    : RevivedCounterpart option =
    // Aufheben und Wegnehmen stehen in einem Anhängen und tragen denselben Zeitpunkt.
    let clearedAt (removedAt: DateTime) =
        sideEvents
        |> List.tryFindIndexBack (fun e ->
            match e.Body with
            | EntryTransferTargetClearedInBb _ -> e.OccurredAt = removedAt
            | _ -> false)
    removed
    |> List.choose (fun (entry, events) ->
        match List.tryLast events with
        | Some { Body = TransferCounterpartRemovedInBb p; OccurredAt = removedAt } when
            p.Reason = TransferCleared
            && p.PartnerEntryId = side.Id
            && entry.TransferEntryId = Some side.Id
            && entry.TransferAccountId = Some side.AccountId
            && entry.AccountId = targetAccount
            && entry.Amount = { side.Amount with Amount = -side.Amount.Amount } ->
            clearedAt removedAt |> Option.map (fun index -> index, entry)
        | _ -> None)
    |> List.sortByDescending fst
    |> List.tryHead
    |> Option.map (fun (index, entry) ->
        { Entry = entry
          MemoChangedSince =
            sideEvents
            |> List.skip (index + 1)
            |> List.exists (fun e -> match e.Body with EntryMemoChangedInBb _ -> true | _ -> false) })

/// Formt das Ereignis, wer an einem Übertrag die andere Seite ist? Das jüngste solche Ereignis einer Buchung sagt, wie
/// sie heute zu ihrer anderen Seite kam (ledger-g4d0b).
let private shapesTransferPair (body: LedgerEventBody) : bool =
    match body with
    | EntryTransferTargetSetInBb _
    | EntryTransferTargetClearedInBb _
    | TransferCounterpartAddedInBb _
    | TransferCounterpartLinkedInBb _
    | TransferCounterpartUnlinkedInBb _
    | EntryTookOverTransferCounterpartOnImport _
    | TransferCounterpartReplacedOnImport _
    | CounterpartTakeoverRevokedInBb _
    | EntryTransferCounterpartObservedInYnab _ -> true
    | _ -> false

/// Das jüngste paarbildende Ereignis einer Buchung (`shapesTransferPair`). Rein.
let private lastTransferPairShaping (events: LedgerEventBody list) : LedgerEventBody option =
    events |> List.filter shapesTransferPair |> List.tryLast

/// Die Kategorie einer Buchung vor dem Setzen, das sie zum Übertrag machte (`OldCategory` des jüngsten
/// `EntryTransferTargetSetInBb` aus keinem Übertrag), oder `None`, wenn es keins gibt. Rein.
let private categoryBeforeTransferSet (events: LedgerEventBody list) : CategoryRef option option =
    events
    |> List.choose (fun body ->
        match body with
        | EntryTransferTargetSetInBb t when t.OldTransferAccountId.IsNone -> Some t.OldCategory
        | _ -> None)
    |> List.tryLast

/// Ist das Paar aus `side` und `other` durch Verbinden entstanden (ledger-g4d0b), und welche Kategorie trägt `other`
/// dann nach dem Lösen? `Some`, wenn das jüngste paarbildende Ereignis einer der beiden Seiten
/// `TransferCounterpartLinkedInBb` auf die andere ist: ist `other` die verbundene Seite, ihre Kategorie von vor dem
/// Verbinden (`PreviousCategory`); ist `other` die Seite, an der Roman damals den Übertrag gesetzt hat, ihre Kategorie
/// davor (`OldCategory` des Setzens, das sie zum Übertrag machte). `None`, wenn das Paar anders entstand. Die Ereignisse
/// je Buchung in ihrer Reihenfolge. Rein.
let linkedPairCategoryOnUnlink
    (side: EntryId)
    (sideEvents: LedgerEventBody list)
    (other: EntryId)
    (otherEvents: LedgerEventBody list)
    : CategoryRef option option =
    match lastTransferPairShaping otherEvents, lastTransferPairShaping sideEvents with
    | Some (TransferCounterpartLinkedInBb p), _ when p.PartnerEntryId = side -> Some p.PreviousCategory
    | _, Some (TransferCounterpartLinkedInBb p) when p.PartnerEntryId = other ->
        categoryBeforeTransferSet otherEvents
        // Nicht erreichbar: BB schreibt `TransferCounterpartLinkedInBb` nur im selben Anhängen wie das Setzen an der
        // anderen Seite, und das trägt `OldTransferAccountId = None` (verbunden wird nur, was noch kein Übertrag ist).
        // Fehlte es doch, bleibt die andere Seite ohne Kategorie statt als „nicht verbunden“ zu gelten.
        |> Option.orElse (Some None)
    | _ -> None

// ============================================
// Verwerfen und Memo an einem Paar mit vorhandener Buchung (ledger-s5ytq, ADR 0113 Nachtrag ledger-s5ytq)
// ============================================

/// Ist die andere Seite eines Übertrags ohne YNAB-Ziel BBs eigene Gegenbuchung oder eine vorhandene Buchung
/// (ledger-s5ytq)? Davon hängen Verwerfen und Memo-Folge ab.
type TransferPairOrigin =
    /// BB hat eine Seite als Gegenbuchung angelegt (`TransferCounterpartAddedInBb`), auch nach einem zurückgenommenen
    /// Ersetzen, oder das Paar stammt aus der Zeit mit YNAB-Ziel: Verwerfen nimmt die andere Seite weg, das Memo folgt.
    | WithOwnCounterpart
    /// Das Paar hat eine vorhandene Buchung: beim Setzen verbunden (`TransferCounterpartLinkedInBb`, ledger-g4d0b) oder
    /// ein Import, der BBs Gegenbuchung ersetzt hat (`EntryTookOverTransferCounterpartOnImport`, ledger-xbgv2). Verwerfen
    /// löst die Verbindung, die andere Seite trägt danach `categoryOnUnlink`; das Memo folgt in keine Richtung.
    | WithExistingEntry of categoryOnUnlink: CategoryRef option

/// Wie kam das Paar aus `side` und `other` zustande (ledger-s5ytq)? Verbunden, wenn `linkedPairCategoryOnUnlink` es
/// erkennt, dann mit deren Kategorie. Ersetzt, wenn das jüngste paarbildende Ereignis einer Seite das Ersetzen durch den
/// Import ist, das auf die andere zeigt: ist `other` der Import, ohne Kategorie (ein Import entsteht ohne); ist `other`
/// die Partnerseite, ihre Kategorie vor dem Setzen. Sonst `WithOwnCounterpart`. Die Ereignisse je Buchung in ihrer
/// Reihenfolge. Rein.
let transferPairOrigin
    (side: EntryId)
    (sideEvents: LedgerEventBody list)
    (other: EntryId)
    (otherEvents: LedgerEventBody list)
    : TransferPairOrigin =
    match linkedPairCategoryOnUnlink side sideEvents other otherEvents with
    | Some category -> WithExistingEntry category
    | None ->
        match lastTransferPairShaping otherEvents, lastTransferPairShaping sideEvents with
        | Some (EntryTookOverTransferCounterpartOnImport p), _ when p.PartnerEntryId = side -> WithExistingEntry None
        | _, Some (EntryTookOverTransferCounterpartOnImport p) when p.PartnerEntryId = other ->
            WithExistingEntry (
                categoryBeforeTransferSet otherEvents
                // Nicht erreichbar: der Import ersetzt nur eine Gegenbuchung, die BB angelegt hat
                // (`isOpenCounterpart`), und BB legt sie nur im selben Anhängen wie das Setzen an der Partnerseite an
                // (Übertrag setzen, Erfassung mit Übertrag), das `OldTransferAccountId = None` trägt. Fehlte es doch,
                // bleibt die Partnerseite nach dem Lösen ohne Kategorie.
                |> Option.defaultValue None
            )
        | _ -> WithOwnCounterpart

/// Der Satz, wenn Verwerfen die Verbindung zu einer vorhandenen Buchung lösen soll, das Konto der Erfassung aber nicht
/// im Kassenbuch steht (ledger-s5ytq): ohne den Namen fehlt der Historie der anderen Seite das Konto.
let discardUnlinkAccountUnknownText =
    "Das Konto dieser Buchung fehlt im Kassenbuch. Die Buchung lässt sich so nicht verwerfen."

// ============================================
// Der Import ersetzt die Gegenbuchung eines Übertrags (ledger-xbgv2, ADR 0113 Nachtrag ledger-xbgv2)
// ============================================

/// Höchstens so viele Kalendertage liegen Umsatz und Gegenbuchung auseinander, damit der Abruf ersetzt (Roman,
/// 2026-12-13).
let counterpartTakeoverMaxDays = 4

/// Eine Buchung des Zielkontos, die der Abruf vielleicht ersetzt, mit dem, was die Prüfung über sie wissen muss.
type CounterpartCandidate = {
    Entry: Entry
    /// Ihr erstes Ereignis ist `TransferCounterpartAddedInBb`: BB hat sie beim Setzen eines Übertrags angelegt.
    CreatedAsCounterpartInBb: bool
    /// Sie ist ein Bankimport (`isBankImport`).
    IsBankImport: bool
    /// Die Buchung, auf die sie per `TransferEntryId` zeigt.
    Partner: Entry option
    /// Die Stelle ihres ersten Ereignisses im Log: kleiner heißt früher angelegt.
    CreatedAt: int64
}

/// Ist die Buchung eine offene Gegenbuchung: von BB angelegt, kein Bankimport, lebt und ist ganzer Partner einer
/// lebenden Buchung (`wholeTransferPartner`; die Gegenbuchung einer Split-Zeile ist das nie)? Rein.
let isOpenCounterpart (candidate: CounterpartCandidate) : bool =
    candidate.CreatedAsCounterpartInBb
    && not candidate.IsBankImport
    && candidate.Entry.Removal.IsNone
    && (wholeTransferPartner candidate.Entry candidate.Partner).IsSome

/// Ein neuer Umsatz, wie die Prüfung ihn sieht: Schlüssel, Kassenbuch-Konto des Ziels, Betrag, Buchungstag.
type TakeoverImport<'Key> = {
    Key: 'Key
    AccountId: LedgerAccountId
    Amount: Money
    Date: DateTime
}

let private daysBetween (a: DateTime) (b: DateTime) : float = abs (a.Date - b.Date).TotalDays

/// Die offene Gegenbuchung, die ein Umsatz ersetzt: dasselbe Kassenbuch-Konto, genau derselbe Betrag, höchstens
/// `counterpartTakeoverMaxDays` Tage davor oder danach. Bei mehreren der kleinste Abstand, bei Gleichstand die früher
/// angelegte. Rein.
let counterpartFor (candidates: CounterpartCandidate list) (account: LedgerAccountId) (amount: Money) (date: DateTime) : CounterpartCandidate option =
    candidates
    |> List.filter (fun c ->
        isOpenCounterpart c
        && c.Entry.AccountId = account
        && c.Entry.Amount = amount
        && daysBetween c.Entry.Date date <= float counterpartTakeoverMaxDays)
    |> List.sortBy (fun c -> daysBetween c.Entry.Date date, c.CreatedAt)
    |> List.tryHead

/// Ordnet den Umsätzen eines Abrufs in ihrer Reihenfolge die Gegenbuchung zu, die sie ersetzen (`counterpartFor`), als
/// Paar aus Gegenbuchung und Partnerseite. Treffen zwei dieselbe, ersetzt der erste; der zweite fehlt in der Map und läuft
/// durch die Duplikatprüfung. Eine Gegenbuchung ohne ganzen Partner kommt nicht vor (`isOpenCounterpart`), sie fiele
/// heraus. Rein.
let assignCounterpartTakeovers
    (candidates: CounterpartCandidate list)
    (imports: TakeoverImport<'Key> list)
    : Map<'Key, Entry * Entry> =
    let openPair (c: CounterpartCandidate) =
        wholeTransferPartner c.Entry c.Partner |> Option.map (fun partner -> c.Entry, partner)
    imports
    |> List.fold
        (fun (taken: Set<EntryId>, found: Map<'Key, Entry * Entry>) import ->
            let free = candidates |> List.filter (fun c -> not (taken.Contains c.Entry.Id))
            match counterpartFor free import.AccountId import.Amount import.Date |> Option.bind openPair with
            | Some (counterpart, partner) -> taken.Add counterpart.Id, found.Add (import.Key, (counterpart, partner))
            | None -> taken, found)
        (Set.empty, Map.empty)
    |> snd

/// Der Name eines Kassenbuch-Kontos, für die Historie eines Übertrags (ledger-xbgv2). `None`, wenn das Konto fehlt. Rein.
let ledgerAccountNameIn (accounts: LedgerAccount list) (accountId: LedgerAccountId) : string option =
    accounts |> List.tryFind (fun a -> a.Id = accountId) |> Option.map (fun a -> a.Name)


/// Der Satz, wenn Aufheben die Verbindung zu einem Bankimport lösen soll, das Konto der handelnden Seite aber nicht im
/// Kassenbuch steht (ledger-xbgv2): ohne den Namen fehlt der Historie der anderen Seite das Konto.
let transferUnlinkAccountUnknownText =
    "Das Konto dieser Buchung fehlt im Kassenbuch. Der Übertrag lässt sich so nicht aufheben."

/// Der Satz, wenn Übertrag setzen ohne YNAB-Ziel eine andere Seite verbinden oder anlegen soll, das Konto der handelnden
/// Seite aber nicht im Kassenbuch steht (ledger-g4d0b): ohne seinen Namen fehlte der anderen Seite Payee und Historie.
let transferSetAccountUnknownText =
    "Das Konto dieser Buchung fehlt im Kassenbuch. Der Übertrag lässt sich so nicht setzen."

/// Ziel wechseln an einer Seite eines Paars, das BB durch Verbinden gebildet hat (ledger-g4d0b, Roman 2026-12-13): die
/// verbundene Buchung ist eine echte Buchung ihres Kontos und zöge sonst ins neue Zielkonto. Ablehnung ohne Ereignis.
let linkedPairRetargetReason =
    "Diese Buchung ist mit einer vorhandenen Buchung verbunden. Erst den Übertrag aufheben, dann neu setzen."

/// Der Grund einer Wartemarke, deren Treffer ein Übertrag ist (Wortlaut seit banking-import-rw1j5). Rein.
let transferDuplicateReason (day: DateTime) : string =
    let text = day.ToString("dd.MM.yyyy")
    $"Im Kassenbuch steht ein Übertrag mit gleichem Betrag am {text}."

/// Die Ereignisse, mit denen ein Import die offene Gegenbuchung ersetzt (ledger-xbgv2), im selben Anhängen nach seiner
/// Entstehung: am Import `EntryTookOverTransferCounterpartOnImport`, an der Gegenbuchung `TransferCounterpartRemovedInBb`
/// (`ReplacedByImport`), an der Partnerseite `TransferCounterpartReplacedOnImport`. Trägt die Gegenbuchung eine offene
/// Frage, steht sie mit derselben Id davor am Import (`EntryQuestionReopened`, ledger-w2gaw); dahinter sperrte sie das
/// Rückgängig (`counterpartTakeoverUndo`). Actor der des Imports. Rein.
let counterpartTakeoverEvents
    (now: DateTime)
    (actor: Actor)
    (importId: EntryId)
    (counterpart: Entry)
    (partner: Entry)
    (partnerAccountName: string)
    : LedgerEvent list =
    let on (entryId: EntryId) (body: LedgerEventBody) = { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body }
    [ match counterpart.OpenQuestion with
      | Some question -> on importId (EntryQuestionReopened question)
      | None -> ()
      on importId (
          EntryTookOverTransferCounterpartOnImport {
              PartnerEntryId = partner.Id
              PartnerAccountId = counterpart.TransferAccountId
              PartnerAccountName = partnerAccountName
              ReplacedCounterpartEntryId = counterpart.Id
              ReplacedCounterpartDate = counterpart.Date
          })
      on counterpart.Id (
          TransferCounterpartRemovedInBb {
              PartnerEntryId = partner.Id
              Reason = ReplacedByImport
              Amount = counterpart.Amount
              Date = counterpart.Date
          })
      on partner.Id (
          TransferCounterpartReplacedOnImport { OldCounterpartEntryId = counterpart.Id; NewCounterpartEntryId = importId }) ]

/// Der Satz, wenn eine Buchung nie eine Gegenbuchung ersetzt hat.
let counterpartTakeoverMissingText = "Die Buchung hat keine Gegenbuchung ersetzt."

/// Der Satz, wenn sich seit dem Ersetzen am Import, an der Partnerseite oder an der Gegenbuchung etwas geändert hat. Der
/// Client stellt „Rückgängig geht nicht mehr“ voran.
let counterpartTakeoverChangedText =
    "An der Buchung oder an der anderen Seite des Übertrags hat sich seit dem Abruf etwas geändert."

/// Das Ersetzen beim Abruf unter den Ereignissen einer Buchung (ledger-xbgv2), oder `None`, wenn sie nie eine
/// Gegenbuchung ersetzt hat. Rein.
let counterpartTakeoverOf (events: LedgerEventBody list) : EntryTookOverTransferCounterpartOnImportPayload option =
    events
    |> List.tryPick (function
        | EntryTookOverTransferCounterpartOnImport p -> Some p
        | _ -> None)

/// Ist Rückgängig des Ersetzens frei (ledger-xbgv2)? Nur solange das Ersetzen das jüngste Ereignis am Import ist, die
/// Partnerseite als jüngstes noch auf den Import zeigt und die Gegenbuchung noch durch den Import ersetzt ist. Liefert
/// das Ereignis des Ersetzens mit der Gegenbuchung oder den Satz der Ablehnung. Rein.
let counterpartTakeoverUndo
    (importId: EntryId)
    (importEvents: LedgerEventBody list)
    (partnerLast: LedgerEventBody option)
    (counterpart: Entry option)
    : Result<EntryTookOverTransferCounterpartOnImportPayload * Entry, string> =
    match counterpartTakeoverOf importEvents, List.tryLast importEvents with
    | None, _ -> Error counterpartTakeoverMissingText
    | Some p, Some (EntryTookOverTransferCounterpartOnImport last) when last = p ->
        let partnerStill =
            partnerLast = Some (TransferCounterpartReplacedOnImport { OldCounterpartEntryId = p.ReplacedCounterpartEntryId; NewCounterpartEntryId = importId })
        let stillReplaced =
            counterpart
            |> Option.filter (fun c -> c.Id = p.ReplacedCounterpartEntryId && c.Removal = Some (CounterpartRemovedInBb ReplacedByImport))
        match stillReplaced with
        | Some c when partnerStill -> Ok (p, c)
        | _ -> Error counterpartTakeoverChangedText
    | Some _, _ -> Error counterpartTakeoverChangedText

/// Die Ereignisse des Rückgängig (ledger-xbgv2, Actor `UserInBb`): `CounterpartTakeoverRevokedInBb` an Import,
/// Gegenbuchung und Partnerseite, danach am Import `EntryHeldAsPossibleDuplicate` mit der Gegenbuchung als Treffer
/// (Übertrags-Satz, ohne YNAB-Id). Rein.
let counterpartTakeoverRevokedEvents (by: Decision) (importId: EntryId) (counterpart: Entry) (partnerId: EntryId) : LedgerEvent list =
    let on (entryId: EntryId) (body: LedgerEventBody) = { EntryId = entryId; OccurredAt = by.At; Actor = UserInBb by.User; Body = body }
    let revoked = CounterpartTakeoverRevokedInBb { ImportEntryId = importId; CounterpartEntryId = counterpart.Id; PartnerEntryId = partnerId }
    [ on importId revoked
      on counterpart.Id revoked
      on partnerId revoked
      on importId (
          EntryHeldAsPossibleDuplicate {
              Reason = transferDuplicateReason counterpart.Date
              MatchYnabTransactionId = ""
              MatchEntryId = Some counterpart.Id
              Match = { Date = counterpart.Date; Amount = counterpart.Amount; Payee = counterpart.Payee; CategoryName = None }
          }) ]

// ============================================
// Übertragszeilen im Split ohne YNAB-Ziel (ledger-s2f8v, ADR 0113 Nachtrag ledger-s2f8v)
// ============================================

/// Der Schlüssel, unter dem eine aufgeteilte Buchung die Gegenbuchung einer Übertragszeile führt, wenn BB sie angelegt hat:
/// `bb:` und die Id der Gegenbuchung. YNABs Subtransaction-Ids beginnen nie so (ledger-s2f8v). Rein.
let bbSplitCounterpartKey (EntryId id) : string = $"bb:{id}"

/// Die Übertragszeilen einer Aufteilung in ihrer Reihenfolge, mit Zielkonto. Rein.
let splitTransferLines (splits: TransactionSplit list) : (LedgerAccountId * TransactionSplit) list =
    splits
    |> List.choose (fun split ->
        match split.Target with
        | ToTransfer (account, _) -> Some (account, split)
        | _ -> None)

/// Wo die Gegenbuchung einer Übertragszeile liegt: das Kassenbuch-Konto des Zeilenziels und sein Name.
type SplitLineTarget = { Account: LedgerAccountId; AccountName: string }

/// Was das Speichern einer Aufteilung an den Gegenbuchungen ihrer Übertragszeilen ändert: die Ereignisse an den
/// Gegenbuchungen und die neue Zuordnung Schlüssel zu Gegenbuchung (`EntryRecategorized.SplitTransferCounterparts`).
type SplitCounterpartPlan = {
    Events: LedgerEvent list
    Counterparts: Map<string, EntryId>
}

/// Das Memo der Gegenbuchung einer Übertragszeile: das der Zeile, ohne Zeilen-Memo das der aufgeteilten Buchung
/// (`splitMemo`; Roman, 2026-12-09). Rein.
let splitCounterpartMemo (splitMemo: string option) (line: TransactionSplit) : string option =
    line.Memo |> Option.orElse splitMemo

/// Plant die Gegenbuchungen der Übertragszeilen einer Aufteilung ohne YNAB-Ziel (ledger-s2f8v). Eine Split-Zeile hat
/// keine Id; Zeile und Gegenbuchung ordnet die Funktion über Zielkonto und Betrag zu: zuerst je Konto bei gleichem
/// Betrag (minus Zeilenbetrag), dann je Konto in Reihenfolge, dann der Rest in Reihenfolge (Zielwechsel). In den beiden
/// ersten Schritten geht die Gegenbuchung vor, deren alte Zeile dasselbe Zeilen-Memo trug, und Reihenfolge heißt die der
/// alten Zeilen (ledger-k5g7c). Eine Zeile ohne Gegenbuchung bekommt eine neue (`TransferCounterpartAddedInBb` mit der nächsten Id aus `newIds`), eine Gegenbuchung ohne
/// Zeile fällt weg (`TransferCounterpartRemovedInBb`, `TransferCleared`). An einer zugeordneten Gegenbuchung folgen Konto
/// (`TransferCounterpartMovedInBb`), Betrag (`EntryAmountChangedInBb`) und Memo (`EntryMemoChangedInBb`), nur wenn sie
/// abweichen.
///
/// Das Memo folgt nur, solange die Gegenbuchung das ihrer alten Zeile trägt (`splitCounterpartMemo`). Ein eigenes bleibt
/// stehen (ledger-k5g7c), ebenso das Memo einer Gegenbuchung, zu der sich keine alte Zeile bestimmen lässt (Altbestand).
///
/// `split`: die aufgeteilte Buchung vor dem Befehl (Id, Datum, alte Zeilen, altes Memo). `newMemo`: ihr Memo nach dem
/// Befehl. `ownTransferAccount` und `ownAccountName`: ihr Konto, für Payee und
/// Gegenkonto einer neuen Gegenbuchung (das Kassenbuch-Konto, `None`, wenn es nicht gespiegelt ist). `counterparts`: die lebenden Gegenbuchungen, die BB zu ihr kennt, mit Schlüssel,
/// in der Reihenfolge der Schlüssel. `lines`: die neuen Zeilen. `targets`: das Kassenbuch-Konto jedes Zeilenziels (vom
/// Befehl geprüft, `Validation.checkTransferTargetInLedger`). `newIds`: frische Ids, mindestens eine je Übertragszeile.
/// Actor `UserInBb`. Rein.
let splitCounterpartEvents
    (by: Decision)
    (split: Entry)
    (newMemo: string option)
    (ownTransferAccount: LedgerAccountId option)
    (ownAccountName: string)
    (counterparts: (string * Entry) list)
    (lines: TransactionSplit list)
    (targets: Map<LedgerAccountId, SplitLineTarget>)
    (newIds: EntryId list)
    : SplitCounterpartPlan =
    let targetOf (account: LedgerAccountId) =
        match Map.tryFind account targets with
        | Some target -> target
        // Der Befehl prüft jedes Zeilenziel vor der Planung; ein fehlendes ist ein Programmierfehler.
        | None -> invalidOp $"Kein Kassenbuch-Konto für das Ziel {account} einer Übertragszeile"
    let wanted (line: TransactionSplit) = { line.Amount with Amount = -line.Amount.Amount }
    // Je Übertragszeile ihre Stelle, ihr Zielkonto und die Zeile.
    let itemsOf splits = splitTransferLines splits |> List.mapi (fun index (account, line) -> index, account, line)

    // Ordnet jeder offenen Zeile (in Reihenfolge) die erste noch freie Gegenbuchung zu, die `fits` erfüllt.
    let pairUp fits (open': (int * LedgerAccountId * TransactionSplit) list) (free: (string * Entry) list) =
        let folder (pairs, rest, free) ((_, account, line) as item) =
            match free |> List.tryFind (fun (_, cp) -> fits account line cp) with
            | Some found -> (pairs @ [ item, found ]), rest, (free |> List.filter (fun f -> fst f <> fst found))
            | None -> pairs, rest @ [ item ], free
        open' |> List.fold folder ([], [], free)

    let sameAccount account _ (cp: Entry) = cp.AccountId = account
    let sameAccountAndAmount account line (cp: Entry) = sameAccount account line cp && cp.Amount = wanted line

    // Die alte Zeile jeder Gegenbuchung: zuerst die, deren Memo sie noch trägt, dann über Konto und Betrag (eigenes Memo).
    let carriesLineMemo line (cp: Entry) = memoKey cp.Memo = memoKey (splitCounterpartMemo split.Memo line)
    let withLineMemo, oldLinesLeft, counterpartsLeft =
        pairUp (fun account line cp -> sameAccountAndAmount account line cp && carriesLineMemo line cp) (itemsOf split.Splits) counterparts
    let withOwnMemo, _, withoutOldLine = pairUp sameAccountAndAmount oldLinesLeft counterpartsLeft
    let knownOldLines = withLineMemo @ withOwnMemo |> List.sortBy (fun ((index, _, _), _) -> index)
    let oldLineMemos = knownOldLines |> List.map (fun ((_, _, line), (_, cp)) -> cp.Id, line.Memo) |> Map.ofList
    let followsMemo = withLineMemo |> List.map (fun (_, (_, cp)) -> cp.Id) |> Set.ofList
    let sameLineMemo (line: TransactionSplit) (cp: Entry) = Map.tryFind cp.Id oldLineMemos = Some line.Memo

    let paired, toAdd, toRemove =
        [ // Konto und Betrag gleich, zuerst mit demselben Zeilen-Memo.
          fun account line cp -> sameAccountAndAmount account line cp && sameLineMemo line cp
          sameAccountAndAmount
          // Nur das Konto gleich (neuer Betrag), zuerst mit demselben Zeilen-Memo.
          fun account line cp -> sameAccount account line cp && sameLineMemo line cp
          sameAccount
          // Der Rest in Reihenfolge: Zielwechsel.
          fun _ _ _ -> true ]
        |> List.fold
            (fun (pairs, open', free) fits ->
                let found, open', free = pairUp fits open' free
                pairs @ found, open', free)
            ([], itemsOf lines, (knownOldLines |> List.map snd) @ withoutOldLine)
    // In der Reihenfolge der Zeilen, damit die Ereignisse der Aufteilung folgen.
    let paired =
        paired
        |> List.sortBy (fun ((index, _, _), _) -> index)
        |> List.map (fun ((_, account, line), found) -> (targetOf account, line), found)
    let toAdd = toAdd |> List.map (fun (_, account, line) -> targetOf account, line)

    let pairEvents ((target: SplitLineTarget, line: TransactionSplit), (_, cp: Entry)) =
        let moveEvents = transferPairEvents by split (Some cp) (CounterpartMoved (target.Account, target.AccountName))
        let amountEvents =
            if cp.Amount = wanted line then []
            else
                [ { EntryId = cp.Id; OccurredAt = by.At; Actor = UserInBb by.User
                    Body = EntryAmountChangedInBb { OldAmount = cp.Amount; NewAmount = wanted line } } ]
        let memoEvents =
            if followsMemo.Contains cp.Id then
                transferPairEvents by split (Some cp) (MemoFollowed (splitCounterpartMemo newMemo line))
            else
                []
        moveEvents @ amountEvents @ memoEvents

    if List.length newIds < List.length toAdd then
        invalidOp $"Zu wenige neue Ids für die Gegenbuchungen der Übertragszeilen ({List.length newIds} für {List.length toAdd})"
    let added = List.zip toAdd (List.truncate (List.length toAdd) newIds)
    let addEvents ((target: SplitLineTarget, line: TransactionSplit), counterpartId: EntryId) =
        // Wie beim ganzen Übertrag (`CounterpartAdded`), mit Betrag und Memo der Zeile statt der Buchung.
        let side = { split with Amount = line.Amount; Memo = splitCounterpartMemo newMemo line }
        transferPairEvents by side None (CounterpartAdded (counterpartId, target.Account, ownTransferAccount, ownAccountName))

    let removeEvents (_, cp: Entry) = transferPairEvents by split (Some cp) (CounterpartRemoved TransferCleared)

    let kept = paired |> List.map (fun (_, (key, cp: Entry)) -> key, cp.Id)
    let fresh = added |> List.map (fun (_, id) -> bbSplitCounterpartKey id, id)
    { Events = (paired |> List.collect pairEvents) @ (added |> List.collect addEvents) @ (toRemove |> List.collect removeEvents)
      Counterparts = Map.ofList (kept @ fresh) }

/// Die Ereignisse an den Gegenbuchungen der Übertragszeilen, wenn die aufgeteilte Buchung gelöscht oder verworfen wird
/// (`CounterpartRemoved`) oder zurückkommt (`CounterpartRestored`, nur an gelöschten) (ledger-s2f8v). `PartnerEntryId`
/// ist immer die aufgeteilte Buchung, auch wenn Roman an einer Gegenbuchung handelt. Rein.
let splitGroupEvents (by: Decision) (split: Entry) (counterparts: Entry list) (change: TransferPairChange) : LedgerEvent list =
    counterparts |> List.collect (fun cp -> transferPairEvents by split (Some cp) change)

// ============================================
// Bankstand (ADR 0114)
// ============================================

/// Der Bankstand eines Kassenbuch-Kontos (ADR 0114 Punkt 2): der gebuchte Saldo, den die Bank beim Abruf meldet, mit
/// dem Zeitpunkt des Abrufs. Zustand, kein Ereignis (ADR 0083): eine Beobachtung, keine Geldbewegung. Je Konto gilt
/// der zuletzt beobachtete Stand.
type BankBalance = {
    Amount: Money
    ObservedAt: DateTime
}

/// Was der **Bankvergleich** je Buchung braucht (ledger-bvw57): Konto, Betrag, ob sie zählt (dieselbe Auswahl wie
/// `ledgerBalancesByAccount`: nicht `Removed`), ob sie aus einem Bankimport stammt (Verknüpfung `comdirect` oder
/// `ing`) und ihr `cleared`.
type BankComparisonInput = {
    AccountId: LedgerAccountId
    Amount: Money
    Removed: bool
    FromBankImport: bool
    Cleared: ClearedState
}

/// Von der Bank bestätigt (ADR 0114 Punkt 3, ledger-bvw57): aus einem Bankimport (`comdirect`, `ing`), auch ungeprüft,
/// oder `Cleared`/`Reconciled`. Eine `importid`-Verknüpfung allein zählt nicht: sie tragen auch Barbuchungen (`BB:`),
/// Ersatz-`import_id`s und jede YNAB-Buchung mit `import_id`. Ob die Buchung zählt, entscheidet der Aufrufer. Rein.
let isConfirmedByBank (input: BankComparisonInput) : bool =
    input.FromBankImport || input.Cleared <> Uncleared

/// Der Bankvergleich je Konto mit Bankstand, in der Reihenfolge von `accounts` (ADR 0114 Punkt 3). Konten ohne
/// Bankstand fehlen. Summiert in F# (ADR 0017) über die zählenden Buchungen (nicht `Removed`, wie
/// `ledgerBalancesByAccount`), getrennt nach bestätigt und noch nicht bei der Bank. Bankstand und Buchungen eines Kontos
/// haben dieselbe Währung; weicht eine Buchung ab, scheitert der Vergleich mit dem Konto, statt still eine falsche
/// Differenz zu rechnen. Rein.
let bankComparisons
    (fallbackCurrency: string)
    (accounts: LedgerAccountId list)
    (bankBalances: Map<LedgerAccountId, BankBalance>)
    (inputs: BankComparisonInput list)
    : BankComparisonView list =
    let counting = inputs |> List.filter (fun i -> not i.Removed) |> List.groupBy (fun i -> i.AccountId) |> Map.ofList
    accounts
    |> List.choose (fun account ->
        bankBalances
        |> Map.tryFind account
        |> Option.map (fun bank ->
            let entries = counting |> Map.tryFind account |> Option.defaultValue []
            let (LedgerAccountId id) = account
            match entries |> List.tryFind (fun i -> i.Amount.Currency <> bank.Amount.Currency) with
            | Some odd ->
                failwith $"Bankvergleich für Konto {id}: Bankstand in {bank.Amount.Currency}, eine Buchung in {odd.Amount.Currency}."
            | None -> ()
            let confirmed, pending = entries |> List.partition isConfirmedByBank
            let sum (part: BankComparisonInput list) = sumMoney fallbackCurrency (part |> List.map (fun i -> i.Amount))
            let confirmedBalance = sum confirmed
            { AccountId = id
              ConfirmedBalance = confirmedBalance
              NotYetAtBank = sum pending
              BankBalance = bank.Amount
              BankBalanceObservedAt = bank.ObservedAt
              Difference = { Amount = bank.Amount.Amount - confirmedBalance.Amount; Currency = bank.Amount.Currency } }))

// ============================================
// Monatssummen (ledger-rd7gb)
// ============================================

/// Die Anteile einer Buchung, die in die Monatssummen zählen: ohne Split die ganze Buchung, mit Split jede Zeile
/// einzeln. Ein Übertrag (`TransferAccountId` oder `TransferEntryId`) und eine Split-Zeile mit Ziel `ToTransfer`
/// zählen nie, eine gelöschte Buchung (`Removal`) auch nicht. Rein.
let monthFlowShares (entry: Entry) : decimal list =
    if entry.Removal.IsSome then
        []
    else
        match entry.Splits with
        | [] ->
            if entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome then [] else [ entry.Amount.Amount ]
        | splits ->
            splits
            |> List.choose (fun s ->
                match s.Target with
                | ToTransfer _ -> None
                | ToCategory _
                | Uncategorized -> Some s.Amount.Amount)

/// Die **Monatssummen** über die Buchungen eines Monats (ledger-rd7gb): positive Anteile in Eingänge, negative in
/// Ausgaben, brutto (eine Erstattung ist ein Eingang). Welche Buchungen zum Monat und zum Konto gehören, entscheidet der
/// Aufrufer. Summiert in F# (ADR 0017). Rein.
let monthFlow (currency: string) (entries: Entry list) : LedgerMonthFlow =
    let shares = entries |> List.collect monthFlowShares
    { Inflow = { Amount = shares |> List.filter (fun a -> a > 0m) |> List.sum; Currency = currency }
      Outflow = { Amount = shares |> List.filter (fun a -> a < 0m) |> List.sum; Currency = currency } }

// ============================================
// Import-Push: Kassenbuch-Ereignisse aus einer Bank-Buchung und ihrer
// Review-Spur bauen (ADR 0021, ledger-qvt84, ADR 0102 Punkt 7)
// ============================================

/// Woher eine importierte Buchung kommt. Die Herkunft bestimmt das Entstehungs-Ereignis und den
/// Actor (`importActorOf`): Comdirect mit ihrer Reference oder die ING (ADR 0102, ohne Referenz der Bank,
/// der `ING:`-Schlüssel steht in `ImportPushInput.ImportId`).
type ImportOrigin =
    | FromComdirect of reference: string
    | FromIng

/// Der Actor, den der Import-Push für eine Buchung dieser Herkunft an Entstehung, Wartemarke, Verknüpfung und
/// Push-Fehlschlag schreibt. Die Ereignisse der Review-Schritte behalten ihren eigenen Actor (`Rule`, `UserInBb`,
/// `OrderIdMatch`).
let importActorOf (origin: ImportOrigin) : Actor =
    match origin with
    | FromComdirect _ -> ComdirectImport
    | FromIng -> IngImport

/// Was `recordImportPush` braucht, um die Ereignisfolge einer Bank-Buchung zu
/// bauen: die Rohdaten der Bank-Buchung (Kassenbuch-Konto, ImportId, Herkunft
/// samt Comdirect-Reference, Datum, Betrag, Payee/Memo wie tatsächlich im YNAB-Request, plus der rohe
/// Bank-Payee als eigenes Feld, `RawPayee`, ledger-jkb0f) plus die Review-Spur
/// (`Shared.Domain.ReviewStep list`, categorization-gdrx8), älteste zuerst. `PushedAt`
/// ist der Zeitpunkt der Entstehung (`EntryImportedFromComdirect` oder `EntryImportedFromIng`); jeder Review-Schritt
/// behält seinen eigenen, ursprünglichen Zeitpunkt (`ReviewStep.At`), nicht `PushedAt`.
type ImportPushInput = {
    EntryId: EntryId
    AccountId: LedgerAccountId
    ImportId: string
    Origin: ImportOrigin
    Date: DateTime
    Amount: Money
    /// Der Payee, wie ihn der Import vorbereitet hat (`ImportPreparation.PreparedImport.PayeeName`,
    /// also mit einem zu diesem Zeitpunkt schon aktiven Override, falls einer gesetzt
    /// war). Das ist die Entstehung, kein roher Bankwert (ledger-jkb0f: dieser
    /// Kommentar behauptete das bisher fälschlich, siehe `RawPayee` für den echten
    /// Rohwert).
    Payee: string option
    /// Der rohe, von der Bank gelieferte Payee, unabhängig von jedem Override
    /// (`BankTransaction.Payee`). Fallback für `toEvent`, wenn ein Review-Schritt
    /// keinen Override (mehr) trägt: ohne diesen rohen Wert würde ein entfernter
    /// Override fälschlich auf den vorherigen Override zurückfallen statt auf die
    /// eigentliche Bankangabe (ledger-jkb0f).
    RawPayee: string option
    /// Das Memo, wie es tatsächlich im YNAB-Request steht.
    Memo: string option
    PushedAt: DateTime
    ReviewSteps: ReviewStep list
}

/// Baut aus einer Bank-Buchung und ihrer Review-Spur die geordnete Ereignisfolge,
/// mit der sie im Kassenbuch entsteht (Task-Notes, Schritt 6): für `FromComdirect`
/// `EntryImportedFromComdirect`, für `FromIng` `EntryImportedFromIng` (ohne Flag) (Actor `importActorOf`, also
/// `ComdirectImport` oder `IngImport`, immer `Uncleared`: der Push selbst sendet nie einen
/// anderen Cleared-Status), danach je Review-Schritt ein Kategorisierungs-Ereignis mit
/// dem ursprünglichen Zeitpunkt aus `ReviewStep.At`:
///   - `ByRule` -> `EntryCategorizedByRule` (Actor `Rule`), RuleName kommt direkt aus
///     dem Schritt (`ReviewStep.By`), kein Nachschlagen nötig.
///   - `ByUser` -> `EntryRecategorized` (Actor `UserInBb`).
///   - `ByOrderIdMatch orderId` -> `EntryRecategorized` (Actor `OrderIdMatch orderId`):
///     dieselbe Kategorisierungs-Semantik wie eine Umkategorisierung, nur mit einem
///     anderen Urheber (Entscheidung Roman, 2026-09-11, siehe Task-Notes).
/// `Old*`-Felder der Recategorized-Ereignisse verfolgen den Stand des jeweils
/// vorherigen Schritts (leer/`None` für den ersten); `NewPayee` kommt aus
/// `Server.PayeeFormatting.resolvePayeeName`, derselben Funktion, die
/// `ImportPreparation.prepareImport` für `PayeeName` benutzt: `PayeeOverride`,
/// sonst der rohe Bank-Payee (`input.RawPayee`), sonst der feste YNAB-Text "Unknown",
/// nie der Override des vorherigen Schritts (ledger-jkb0f: sonst bliebe ein entfernter
/// Override fälschlich stehen, statt auf die Bankangabe zurückzufallen, und ohne den
/// gemeinsamen "Unknown"-Fallback wiche `NewPayee = None` von dem ab, was YNAB
/// tatsächlich sendet, sobald weder Override noch Bank-Payee existieren). Splits
/// übernehmen dieselbe Memo-Kürzung
/// (`Server.MemoFormatting.truncateSplitMemo`) wie die übrigen Split-Wege des
/// Kassenbuchs. Kategorie-Namen kommen zuerst vom injizierten `resolveCategoryName`
/// (Muster wie die injizierten Ports der Befehle), erst wenn
/// der keinen Namen kennt, fällt `categoryRefOf` auf `step.CategoryName` zurück; so
/// bekommt eine Buchung auch dann eine vollständige `CategoryRef`, wenn der
/// Review-Schritt selbst keinen (mehr aktuellen) Namen trägt.
/// Rein: kein I/O, keine Uhr, `resolveCategoryName` ist ein reiner Lookup gegen eine
/// vom Aufrufer schon geladene Map. Ob eine ImportId schon verknüpft ist (kein
/// zweites Entstehen) und das eigentliche Schreiben ist Sache des Aufrufers
/// (`Ledger.CommandHandlers`, ADR 0021 Punkt 3).
let recordImportPush
    (resolveCategoryName: YnabCategoryId -> string option)
    (input: ImportPushInput)
    : LedgerEvent list =
    // Das Entstehungs-Ereignis je Herkunft. Ein explizites `match`: eine neue Herkunft bricht hier den Build
    // (FS0025 ist im Server ein Fehler), statt zur Laufzeit zu werfen.
    let creationBody =
        match input.Origin with
        | FromComdirect reference ->
            EntryImportedFromComdirect {
                AccountId = input.AccountId
                ImportId = input.ImportId
                ComdirectReference = reference
                Date = input.Date
                Amount = input.Amount
                Payee = input.Payee
                Memo = input.Memo
                Cleared = Uncleared
                // Der Push sendet kein `approved`; YNAB legt die Buchung unbestätigt
                // an (ADR 0032).
                Approved = false
                // Kein Flag beim Import (ADR 0093).
                FlagColor = None
                FlagName = None
            }
        | FromIng ->
            EntryImportedFromIng {
                AccountId = input.AccountId
                ImportId = input.ImportId
                Date = input.Date
                Amount = input.Amount
                Payee = input.Payee
                Memo = input.Memo
                Cleared = Uncleared
                Approved = false
            }
    let creation = {
        EntryId = input.EntryId
        OccurredAt = input.PushedAt
        Actor = importActorOf input.Origin
        Body = creationBody
    }

    let categoryRefOf (step: ReviewStep) : CategoryRef option =
        match step.Category with
        | Some catId ->
            match resolveCategoryName catId |> Option.orElse step.CategoryName with
            | Some name -> Some { CategoryId = catId; CategoryName = name }
            | None -> None
        | None -> None

    // Roman kann eine Buchung erst aufteilen und danach über den Kategorie-Chip
    // "Aufgeteilt" eine Kategorie wählen; `categorizeTransaction` setzt dann `CategoryId`,
    // lässt `Splits` aber stehen (`src/Server/Api.fs`). Ein Review-Schritt kann also
    // Kategorie UND mindestens zwei Split-Zeilen zugleich tragen. `buildTransactionRequest`
    // (bis banking-import-h71zn im YNAB-Client) sandte in diesem Fall nur die Splits, nie eine `category_id` auf
    // der Buchung selbst. Dieselbe Regel gilt hier, sonst lehnt `apply`s Kategorie/Splits-
    // Ausschluss (ADR 0006/0019) das Ereignis ab (Verifier-Fund, Iteration 3).
    let resolveCategoryVsSplits (category: CategoryRef option) (splits: TransactionSplit list) =
        if splits.Length >= 2 then None, splits else category, splits

    let toEvent (prevCategory, prevSplits, prevPayee) (step: ReviewStep) =
        let rawSplits =
            step.Splits
            |> Option.defaultValue []
            |> List.map (fun split -> { split with Memo = split.Memo |> Option.map truncateSplitMemo })
        let category, splits = resolveCategoryVsSplits (categoryRefOf step) rawSplits
        // Dieselbe Auflösung wie `ImportPreparation.prepareImport` (`Server.PayeeFormatting.resolvePayeeName`),
        // nicht auf `prevPayee`: `step.PayeeOverride = None` heißt, DIESER Schritt hat
        // (mehr) keinen Override, nicht "unverändert gegenüber dem letzten Schritt"
        // (ledger-jkb0f). Der gemeinsame Resolver liefert auch den Fallback auf den
        // festen YNAB-Text "Unknown", wenn weder Override noch Bank-Payee existieren,
        // sonst würde ein Review-Schritt ohne Override und ohne Bank-Payee `NewPayee =
        // None` schreiben, obwohl YNAB tatsächlich "Unknown" bekommt (Verifier-Fund,
        // Iteration 1).
        let newPayee = Some (resolvePayeeName step.PayeeOverride input.RawPayee)

        let recategorizedBody actor =
            actor,
            EntryRecategorized {
                OldCategory = prevCategory
                NewCategory = category
                OldSplits = prevSplits
                NewSplits = splits
                OldPayee = prevPayee
                NewPayee = newPayee
                SplitTransferCounterparts = None
            }

        let actor, body =
            match step.By with
            | ByRule (ruleId, ruleName) ->
                Rule ruleId,
                EntryCategorizedByRule {
                    RuleName = ruleName
                    Category = category
                    Splits = splits
                    PayeeOverride = step.PayeeOverride
                }
            // `ByUser` trägt keinen Nutzer. In der Produktion erzeugt ihn niemand mehr.
            | ByUser -> recategorizedBody (UserInBb romanUserId)
            | ByOrderIdMatch orderId -> recategorizedBody (OrderIdMatch orderId)

        let event = { EntryId = input.EntryId; OccurredAt = step.At; Actor = actor; Body = body }
        event, (category, splits, newPayee)

    let stepEvents, _ =
        input.ReviewSteps
        |> List.fold
            (fun (events, state) step ->
                let event, newState = toEvent state step
                events @ [ event ], newState)
            ([], (None, [], input.Payee))

    creation :: stepEvents

// ============================================
// In BB erfasst (ledger-ay81j, ADR 0004 und 0021 Nachtrag 2026-11-13)
// ============================================

/// Actor und Körper des ersten Ereignisses einer Buchung, ihre Herkunft. `None` ohne Ereignis. Rein.
let originOf (events: LedgerEvent list) : (Actor * LedgerEventBody) option =
    events |> List.tryHead |> Option.map (fun e -> e.Actor, e.Body)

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

let private splitTargetIdentity (target: SplitTarget) : SplitTarget =
    match target with
    | ToCategory (categoryId, _) -> ToCategory (categoryId, "")
    | other -> other

/// Die Kategorie-Identität einer Buchung (ADR 0044), bis ledger-wy10y auch für den Vergleich des Spiegels:
/// Kopf nur über die `CategoryId`, `ToCategory`-Ziele ohne Namen. Eine reine
/// Umbenennung in YNAB ist damit keine Umkategorisierung. `ToTransfer` und
/// `Uncategorized` bleiben unverändert.
let categorizationIdentity (category: CategoryRef option) (splits: TransactionSplit list) =
    category |> Option.map (fun c -> c.CategoryId),
    splits |> List.map (fun s -> { s with Target = splitTargetIdentity s.Target })

/// Die Frage mit dieser Id, wie sie im Log der Buchung zuletzt offen war (ledger-p2hd0), Grundlage von „Rückgängig“. Rein.
let questionInLog (questionId: Guid) (events: LedgerEvent list) : EntryQuestion option =
    events
    |> List.scan (fun state event -> Some (apply state event)) None
    |> List.choose (Option.bind (fun entry -> entry.OpenQuestion))
    |> List.filter (fun q -> q.QuestionId = questionId)
    |> List.tryLast
