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
open Server.YnabObservations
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
// Schattenvergleich der Konten (ADR 0111 Punkt 4 und 11, ledger-a7k4t)
// ============================================

/// Die Klassen des Schattenvergleichs der Konten.
type AccountComparisonClass =
    | AccountMissingInBb
    | AccountMissingInYnab
    | AccountNameDiffers
    | AccountClosedDiffers

/// Eine Zeile des Schattenvergleichs der Konten. Die Werte stehen nur bei Name und geschlossen.
type AccountComparison = {
    Account: YnabAccountId
    Deviation: AccountComparisonClass
    ValueInBb: string option
    ValueInYnab: string option
}

let private accountYesNo (value: bool) = if value then "ja" else "nein"

/// Der Schattenvergleich der Konten (ADR 0111 Punkt 4): YNABs Kontenliste gegen `ledger_accounts`, je Konto eine Zeile
/// je Abweichung (fehlt in BB, fehlt in YNAB, Name, geschlossen). Verglichen werden nur gespiegelte Konten, über die
/// YNAB-Konto-Id; ein BB-eigenes Konto hat kein Gegenstück in YNAB. Ein in YNAB gelöschtes Konto gilt als geschlossen,
/// wie im Spiegel. Gleiche Konten ergeben keine Zeile. Rein.
let compareAccounts (bb: LedgerAccount list) (ynab: YnabAccountObservation list) : AccountComparison list =
    let row id cls bbValue ynabValue = { Account = id; Deviation = cls; ValueInBb = bbValue; ValueInYnab = ynabValue }
    let mirrored =
        bb
        |> List.choose (fun a ->
            match a.Link with
            | YnabMirrored id -> Some (id, a)
            | BbOwned -> None)
    let bbById = Map.ofList mirrored
    let ynabIds = ynab |> List.map (fun a -> a.AccountId) |> Set.ofList
    [ for observed in ynab do
          match Map.tryFind observed.AccountId bbById with
          | None -> row observed.AccountId AccountMissingInBb None None
          | Some own ->
              let ynabClosed = observed.Closed || observed.Deleted
              if own.Name <> observed.Name then
                  row observed.AccountId AccountNameDiffers (Some own.Name) (Some observed.Name)
              if own.Closed <> ynabClosed then
                  row observed.AccountId AccountClosedDiffers (Some (accountYesNo own.Closed)) (Some (accountYesNo ynabClosed))
      for (id, _) in mirrored do
          if not (ynabIds.Contains id) then
              row id AccountMissingInYnab None None ]

/// Die Log-Zeile des Kontenvergleichs: die Zahl je Klasse, ohne Namen, ohne Token, ohne Betrag.
let accountComparisonLogLine (rows: AccountComparison list) : string =
    let count cls = rows |> List.filter (fun r -> r.Deviation = cls) |> List.length
    $"Konten im Schatten: fehlt in BB {count AccountMissingInBb}, fehlt in YNAB {count AccountMissingInYnab}, "
    + $"Name {count AccountNameDiffers}, geschlossen {count AccountClosedDiffers}"

/// Die Texte der Klassen sind das Speicherformat von `ledger_account_comparisons` und ändern sich nicht ohne Migration.
let accountComparisonClassText =
    function
    | AccountMissingInBb -> "fehlt in BB"
    | AccountMissingInYnab -> "fehlt in YNAB"
    | AccountNameDiffers -> "Name weicht ab"
    | AccountClosedDiffers -> "geschlossen weicht ab"

/// Eine Zeile des Kontenvergleichs im Speicherformat von `ledger_account_comparisons`: YNAB-Konto-Id, Klasse, Wert in
/// BB, Wert in YNAB.
type StoredAccountComparison = {
    StoredAccount: string
    StoredDeviation: string
    StoredValueInBb: string option
    StoredValueInYnab: string option
}

let storedAccountComparison (r: AccountComparison) : StoredAccountComparison =
    let (YnabAccountId id) = r.Account
    { StoredAccount = string id
      StoredDeviation = accountComparisonClassText r.Deviation
      StoredValueInBb = r.ValueInBb
      StoredValueInYnab = r.ValueInYnab }

/// Ob die Zeilen eines Laufs festgehalten werden: ohne bisher festgehaltenen Lauf immer, sonst nur, wenn sich ihre
/// Menge von der des zuletzt festgehaltenen Laufs unterscheidet (Muster der Kategorienliste, budgeting-c4t7k).
let accountComparisonsDifferFromLastRecorded
    (lastRecorded: StoredAccountComparison list option)
    (rows: AccountComparison list)
    : bool =
    match lastRecorded with
    | None -> true
    | Some last -> Set.ofList last <> Set.ofList (List.map storedAccountComparison rows)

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
    /// Beim Ersetzen einer Split-Buchung (ADR 0058, Punkt 3): das DELETE ist gelungen, das
    /// POST nicht. Die gelöschte YNAB-Id; "Erneut senden" führt dann nur das POST aus.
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

/// Ein offener Ersatz (ledger-f8bjm): BB hat eine Ersatzbuchung mit `NewImportId` an YNAB
/// geschickt, kennt ihre neue YNAB-Id aber noch nicht. Endet mit `EntryReplacedInYnab` bzw.
/// `EntryRestoredInBb`, aus der POST-Antwort oder vom Spiegel, der die Ersatzbuchung über die
/// `import_id` findet, oder (nur `Replace`) mit `EntryReplacementRejectedByYnab`, wenn YNAB den
/// POST abgelehnt hat. Solange er offen ist, lehnt BB Löschen und jede Änderung von Aufteilung
/// oder Betrag ab.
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

/// Wie BB den Grund nennt (ledger-k2p9w): eine vom Spiegel gesehene Löschung heißt „in YNAB gelöscht“, bis Roman auf
/// „ohne YNAB“ umgeschaltet hat (`without_ynab_since`, ADR 0112), danach „gelöscht“. Eine mit weggenommene Gegenbuchung
/// heißt wie ihr Partner. Rein, der Schalter kommt als Parameter.
let removalShown (withoutYnab: bool) (removal: EntryRemoval) : EntryRemovalView =
    match removal with
    | DeletedInBb -> RemovedDeleted
    | DiscardedInBb -> RemovedDiscarded
    | DiscardedAsDuplicateInBb -> RemovedAsDuplicate
    | MergedIntoOtherInYnab -> RemovedMerged
    | DeletionObservedInYnab -> if withoutYnab then RemovedDeleted else RemovedInYnab
    | CounterpartRemovedInBb PartnerDeleted -> RemovedDeleted
    | CounterpartRemovedInBb PartnerDiscarded -> RemovedDiscarded
    | CounterpartRemovedInBb TransferCleared -> RemovedTransferCleared
    | CounterpartRemovedInBb ReplacedByImport -> RemovedReplacedByImport

/// Der Ablehnungssatz eines schreibenden Befehls für eine Buchung, die nicht mehr zählt, mit dem Wort ihres Grunds
/// (`Shared.Domain.removedRefusalText`). Rein.
let removedRefusal (withoutYnab: bool) (removal: EntryRemoval) : string =
    removedRefusalText (removalShown withoutYnab removal)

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
    /// YNABs `flag_color`/`flag_name`, roh (ADR 0032). Die Deutung (Rückfrage Lena,
    /// Markiert, kein Flag) ist Sache des Lesepfads (`Ledger.QueryHandlers.ReadModel`).
    FlagColor: string option
    FlagName: string option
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
    /// Grund und Zeitpunkt des letzten `EntryPushToYnabFailed`. `EntryLinkedToYnab`
    /// löst ihn auf, ein zweiter Fehlschlag ersetzt ihn.
    PushToYnabFailure: LedgerPushFailure option
    /// Der Payee aus BB, bevor Roman die Buchung in BB zum Übertrag gemacht hat (ledger-qvjvs).
    /// Macht er sie wieder zur normalen Buchung, geht dieser Payee nach YNAB. `None`, solange
    /// die Buchung kein in BB gesetzter Übertrag ist; ein Übertrag aus YNAB hat keinen.
    PayeeBeforeTransfer: string option
    /// Die Buchung wartet als unsicheres Duplikat (ADR 0093 Punkt 3), aus
    /// `EntryHeldAsPossibleDuplicate`. `None`, wenn sie nicht wartet. Solange sie wartet,
    /// geht sie nicht nach YNAB und jeder schreibende Kassenbuch-Befehl lehnt sie ab.
    PossibleDuplicate: EntryHeldAsPossibleDuplicatePayload option
    /// Der offene Ersatz (ledger-f8bjm), aus `EntryReplacementSentToYnab` bzw.
    /// `EntryRestoreSentToYnab`. `None`, wenn keiner offen ist.
    PendingReplacement: PendingReplacement option
    /// Die bleibende Buchung, wenn YNAB diese mit ihr zusammengelegt hat (ADR 0015, Nachtrag
    /// 2026-11-13), aus `EntryMergedIntoOtherObservedInYnab`. Die Buchung zählt dann nicht mehr
    /// (`Removal = Some MergedIntoOtherInYnab`). `None`, wenn sie nicht aufgenommen ist.
    MergedIntoEntryId: EntryId option
    /// Die Buchung wartet auf YNABs Gegenbuchung (ledger-g6x1m): BB hat sie als Gegenbuchung eines Übertrags angelegt
    /// (`TransferCounterpartAddedInBb`), mit YNAB verknüpft ist sie noch nicht. Sie geht nie selbst nach YNAB; der
    /// Spiegel verknüpft sie mit YNABs Gegenbuchung (Stufe „Gegenbuchung aus BB“), `EntryLinkedToYnab` beendet das Warten.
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
    /// Wartet als unsicheres Duplikat oder ist verworfen: kein Ereignis, kein Push.
    | SkipKnownImport
    /// Schon mit YNAB verknüpft: nicht erneut senden.
    | AlreadyLinkedImport
    /// Unverknüpft mit offenem Fehlschlag oder unbekanntem Ausgang: erneut senden, die feste
    /// `import_id` hält YNAB von einer zweiten Buchung ab.
    | SendImportAgain

/// Die Entscheidung über eine schon bekannte Comdirect-Buchung. Rein. Verworfen heißt hier:
/// gelöscht, ohne je mit YNAB verknüpft gewesen zu sein.
let knownImportDecision (entry: Entry) : KnownImportDecision =
    if isHeldAsPossibleDuplicate entry then SkipKnownImport
    // ADR 0093 Punkt 7, Nachtrag 2026-11-13 (ledger-nkwqb): in YNAB zusammengelegt gilt wie
    // verworfen, obwohl die Buchung mit YNAB verknüpft ist.
    elif entry.MergedIntoEntryId.IsSome then SkipKnownImport
    elif entry.LinkedToYnab then AlreadyLinkedImport
    elif entry.Removal.IsSome then SkipKnownImport
    else SendImportAgain

/// Deutet der rohe Flag-Name als *Rückfrage Lena*? "Lena" nach Trim, ohne Beachtung der
/// Groß-/Kleinschreibung (ADR 0032, Punkt 5). Die eine Stelle dieser Deutung: der Lesepfad
/// (`ReadModel.flagOf`) und die Flag-Befehle (ADR 0056) lesen beide sie.
let isLenaFlagName (flagName: string option) : bool =
    match flagName with
    | Some name -> String.Equals(name.Trim(), "Lena", StringComparison.OrdinalIgnoreCase)
    | None -> false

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

// ============================================
// Übertrag über die Budget-Grenze (budgeting-wbvzn, ADR 0117 Punkt 8)
// ============================================

/// Die Konten außerhalb des Budgets (Budget-Achse, ADR 0117 Punkt 1). Ein Konto ohne Zeile in `accounts` fehlt hier und
/// zählt damit wie eines im Budget. Gemeinsame Grundlage von `BudgetBoundary.ofAccounts`, der Lesesichten der Aktivität
/// und der Salden je Monatsende. Rein.
let outsideBudgetAccountIds (accounts: LedgerAccount list) : Set<LedgerAccountId> =
    accounts |> List.filter (fun a -> a.BudgetAxis = OutsideBudget) |> List.map (fun a -> a.Id) |> Set.ofList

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

/// Die verschiedenen Konten, auf die die `ToTransfer`-Zeilen einer Buchung zeigen
/// (ADR 0048): Schwesterfunktion zu `splitCategoryIds`, entdoppelt. Grundlage der
/// abgeleiteten Indextabelle `ledger_entry_split_transfers`.
let splitTransferAccountIds (entry: Entry) : Guid list =
    entry.Splits
    |> List.choose (fun s ->
        match s.Target with
        | ToTransfer (YnabAccountId id, _) -> Some id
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
    | TransferCounterpartAddedInBb _ -> true
    | _ -> false

/// Kategorie und Splits schliessen sich aus (ADR 0006/0019 gelten auch fuer die
/// Entscheidungs-Familie): eine Buchung traegt entweder eine Top-Level-Kategorie oder
/// Splits, nie beides gleichzeitig. Gesetzte Splits muessen ausserdem die
/// `mkSplits`-Invarianten aus ADR 0006 erfuellen (mindestens zwei Zeilen,
/// vorzeichenrichtige Summe gleich dem Buchungsbetrag, eine Waehrung); `mkSplits`
/// selbst ist die einzige Stelle, die diese Regeln kennt, `apply` fragt sie nur ab.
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
        | Error err -> invalidOp $"{eventName}: Splits verletzen die mkSplits-Invarianten ({err})"

/// Die Buchung, die ein Bank-Import (`EntryImportedFromComdirect`, `EntryImportedFromIng`) anlegt: kategorielos,
/// die Kategorisierung folgt als eigenes Ereignis (Regel oder Roman) in derselben Sequenz, noch nicht mit YNAB
/// verknüpft. Die Zweige in `apply` unterscheiden sich nur im Flag.
let private newImportedEntry
    (entryId: EntryId)
    (accountId: LedgerAccountId)
    (date: DateTime)
    (amount: Money)
    (payee: string option)
    (memo: string option)
    (cleared: ClearedState)
    (approved: bool)
    (flagColor: string option)
    (flagName: string option)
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
        FlagColor = flagColor
        FlagName = flagName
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
            FlagColor = p.FlagColor
            FlagName = p.FlagName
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
        { e with FlagColor = p.NewFlagColor; FlagName = p.NewFlagName; FlagWriteBackFailure = None }

    | EntryFlagChangedInBb p ->
        // Eine neue Geste setzt einen offenen Fehlschlag zurück (ADR 0056, Punkt 5).
        let e = requireExisting ()
        { e with FlagColor = p.NewFlagColor; FlagName = p.NewFlagName; FlagWriteBackFailure = None }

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
        // Rückfrage Lena beim Import (ynab-sync-d9e51): sofort als Flag im Zustand.
        newImportedEntry
            event.EntryId p.AccountId p.Date p.Amount p.Payee p.Memo p.Cleared p.Approved p.FlagColor p.FlagName

    | EntryImportedFromIng p ->
        // Keine Rückfrage Lena beim ING-Import: die Buchung entsteht ohne Flag.
        newImportedEntry event.EntryId p.AccountId p.Date p.Amount p.Payee p.Memo p.Cleared p.Approved None None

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
        // ledger-r7h2w (ADR 0093 Punkt 4): „Ist neu“. Die Buchung wartet nicht mehr, der Push folgt.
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
            { e with TransferEntryId = None; TransferAccountId = None; PayeeBeforeTransfer = None }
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

/// Betrifft der offene Kategorie-Fehlschlag einen Übertrag (ledger-qvjvs, Review ledger-g6x1m)? Ja, wenn YNAB laut
/// Baseline einen Übertrag hat, wenn BB den Payee vor einem in BB gesetzten Übertrag kennt, oder wenn die Buchung in BB
/// ein Übertrag zwischen Budget-Konten ist (mit Ziel, ohne Kategorie, ohne Split). Der letzte Fall deckt den in BB
/// gesetzten Übertrag an einer Buchung ohne Payee: dort bleiben die ersten beiden leer. Ein Übertrag ins Tracking-Konto
/// trägt eine Kategorie und bleibt beim Kategorie-Vergleich. „Erneut senden“ und `observe` fragen beide hier. Rein.
let categorizationFailureConcernsTransfer (failure: CategorizationWriteBackFailure) (entry: Entry) : bool =
    failure.BaselineTransferAccountId.IsSome
    || entry.PayeeBeforeTransfer.IsSome
    || (entry.TransferAccountId.IsSome && entry.Category.IsNone && List.isEmpty entry.Splits)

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
    /// Ohne YNAB-Ziel wiederhergestellt (ledger-w4r8t): die mit weggenommene andere Seite kommt zurück, eine lebende
    /// bleibt, wie sie ist.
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
let transferPairEvents (now: DateTime) (side: Entry) (other: Entry option) (change: TransferPairChange) : LedgerEvent list =
    let on (entryId: EntryId) (body: LedgerEventBody) =
        { EntryId = entryId; OccurredAt = now; Actor = UserInBb; Body = body }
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

/// Die YNAB-Konto-Id je gespiegeltem Kassenbuch-Konto (ADR 0118): an der Remoting-Grenze trägt ein Übertragsziel bis
/// ledger-fb961 noch die YNAB-Konto-Id, die Lesesicht rechnet das Kassenbuch-Konto damit zurück. Ein BB-eigenes Konto
/// fehlt. Rein.
let ynabAccountIdsOf (accounts: LedgerAccount list) : Map<LedgerAccountId, YnabAccountId> =
    accounts
    |> List.choose (fun a ->
        match a.Link with
        | YnabMirrored ynabId -> Some (a.Id, ynabId)
        | BbOwned -> None)
    |> Map.ofList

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
/// (`ReplacedByImport`), an der Partnerseite `TransferCounterpartReplacedOnImport`. Actor der des Imports. Rein.
let counterpartTakeoverEvents
    (now: DateTime)
    (actor: Actor)
    (importId: EntryId)
    (counterpart: Entry)
    (partner: Entry)
    (partnerAccountName: string)
    : LedgerEvent list =
    let on (entryId: EntryId) (body: LedgerEventBody) = { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body }
    [ on importId (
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
let counterpartTakeoverRevokedEvents (now: DateTime) (importId: EntryId) (counterpart: Entry) (partnerId: EntryId) : LedgerEvent list =
    let on (entryId: EntryId) (body: LedgerEventBody) = { EntryId = entryId; OccurredAt = now; Actor = UserInBb; Body = body }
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
let splitTransferLines (splits: TransactionSplit list) : (YnabAccountId * TransactionSplit) list =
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

/// Das Memo der Gegenbuchung einer Übertragszeile: das der Zeile, ohne Zeilen-Memo das der Buchung (Roman, 2026-12-09). Rein.
let splitCounterpartMemo (split: Entry) (line: TransactionSplit) : string option =
    line.Memo |> Option.orElse split.Memo

/// Plant die Gegenbuchungen der Übertragszeilen einer Aufteilung ohne YNAB-Ziel (ledger-s2f8v). Eine Split-Zeile hat
/// keine Id; Zeile und Gegenbuchung ordnet die Funktion über Zielkonto und Betrag zu: zuerst je Konto bei gleichem
/// Betrag (minus Zeilenbetrag), dann je Konto in Reihenfolge, dann der Rest in Reihenfolge (Zielwechsel). Eine Zeile ohne
/// Gegenbuchung bekommt eine neue (`TransferCounterpartAddedInBb` mit der nächsten Id aus `newIds`), eine Gegenbuchung ohne
/// Zeile fällt weg (`TransferCounterpartRemovedInBb`, `TransferCleared`). An einer zugeordneten Gegenbuchung folgen Konto
/// (`TransferCounterpartMovedInBb`), Betrag (`EntryAmountChangedInBb`) und Memo (`EntryMemoChangedInBb`), nur wenn sie
/// abweichen.
///
/// `split`: die aufgeteilte Buchung (Id, Datum, Memo). `ownTransferAccount` und `ownAccountName`: ihr Konto, für Payee und
/// Gegenkonto einer neuen Gegenbuchung (das Kassenbuch-Konto, `None`, wenn es nicht gespiegelt ist). `counterparts`: die lebenden Gegenbuchungen, die BB zu ihr kennt, mit Schlüssel,
/// in der Reihenfolge der Schlüssel. `lines`: die neuen Zeilen. `targets`: das Kassenbuch-Konto jedes Zeilenziels (vom
/// Befehl geprüft, `Validation.checkTransferTargetInLedger`). `newIds`: frische Ids, mindestens eine je Übertragszeile.
/// Actor `UserInBb`. Rein.
let splitCounterpartEvents
    (now: DateTime)
    (split: Entry)
    (ownTransferAccount: LedgerAccountId option)
    (ownAccountName: string)
    (counterparts: (string * Entry) list)
    (lines: TransactionSplit list)
    (targets: Map<YnabAccountId, SplitLineTarget>)
    (newIds: EntryId list)
    : SplitCounterpartPlan =
    let targetOf (account: YnabAccountId) =
        match Map.tryFind account targets with
        | Some target -> target
        // Der Befehl prüft jedes Zeilenziel vor der Planung; ein fehlendes ist ein Programmierfehler.
        | None -> invalidOp $"Kein Kassenbuch-Konto für das Ziel {account} einer Übertragszeile"
    let wanted (line: TransactionSplit) = { line.Amount with Amount = -line.Amount.Amount }
    // Je Übertragszeile ihre Stelle, ihr Ziel und die Zeile.
    let lineItems =
        splitTransferLines lines |> List.mapi (fun index (account, line) -> index, targetOf account, line)

    // Ordnet jeder offenen Zeile (in Reihenfolge) die erste noch freie Gegenbuchung zu, die `fits` erfüllt.
    let pairUp fits (open': (int * SplitLineTarget * TransactionSplit) list) (free: (string * Entry) list) =
        let folder (pairs, rest, free) ((_, target, line) as item) =
            match free |> List.tryFind (fun (_, cp) -> fits target line cp) with
            | Some found -> (pairs @ [ item, found ]), rest, (free |> List.filter (fun f -> fst f <> fst found))
            | None -> pairs, rest @ [ item ], free
        open' |> List.fold folder ([], [], free)

    let sameAmount, open1, free1 =
        pairUp (fun t l (cp: Entry) -> cp.AccountId = t.Account && cp.Amount = wanted l) lineItems counterparts
    let sameAccount, open2, free2 = pairUp (fun t _ (cp: Entry) -> cp.AccountId = t.Account) open1 free1
    let moved, toAdd, toRemove = pairUp (fun _ _ _ -> true) open2 free2
    // In der Reihenfolge der Zeilen, damit die Ereignisse der Aufteilung folgen.
    let paired =
        (sameAmount @ sameAccount @ moved)
        |> List.sortBy (fun ((index, _, _), _) -> index)
        |> List.map (fun ((_, target, line), found) -> (target, line), found)
    let toAdd = toAdd |> List.map (fun (_, target, line) -> target, line)

    let pairEvents ((target: SplitLineTarget, line: TransactionSplit), (_, cp: Entry)) =
        let moveEvents = transferPairEvents now split (Some cp) (CounterpartMoved (target.Account, target.AccountName))
        let amountEvents =
            if cp.Amount = wanted line then []
            else
                [ { EntryId = cp.Id; OccurredAt = now; Actor = UserInBb
                    Body = EntryAmountChangedInBb { OldAmount = cp.Amount; NewAmount = wanted line } } ]
        let memoEvents = transferPairEvents now split (Some cp) (MemoFollowed (splitCounterpartMemo split line))
        moveEvents @ amountEvents @ memoEvents

    if List.length newIds < List.length toAdd then
        invalidOp $"Zu wenige neue Ids für die Gegenbuchungen der Übertragszeilen ({List.length newIds} für {List.length toAdd})"
    let added = List.zip toAdd (List.truncate (List.length toAdd) newIds)
    let addEvents ((target: SplitLineTarget, line: TransactionSplit), counterpartId: EntryId) =
        // Wie beim ganzen Übertrag (`CounterpartAdded`), mit Betrag und Memo der Zeile statt der Buchung.
        let side = { split with Amount = line.Amount; Memo = splitCounterpartMemo split line }
        transferPairEvents now side None (CounterpartAdded (counterpartId, target.Account, ownTransferAccount, ownAccountName))

    let removeEvents (_, cp: Entry) = transferPairEvents now split (Some cp) (CounterpartRemoved TransferCleared)

    let kept = paired |> List.map (fun (_, (key, cp: Entry)) -> key, cp.Id)
    let fresh = added |> List.map (fun (_, id) -> bbSplitCounterpartKey id, id)
    { Events = (paired |> List.collect pairEvents) @ (added |> List.collect addEvents) @ (toRemove |> List.collect removeEvents)
      Counterparts = Map.ofList (kept @ fresh) }

/// Die Ereignisse an den Gegenbuchungen der Übertragszeilen, wenn die aufgeteilte Buchung gelöscht oder verworfen wird
/// (`CounterpartRemoved`) oder zurückkommt (`CounterpartRestored`, nur an gelöschten) (ledger-s2f8v). `PartnerEntryId`
/// ist immer die aufgeteilte Buchung, auch wenn Roman an einer Gegenbuchung handelt. Rein.
let splitGroupEvents (now: DateTime) (split: Entry) (counterparts: Entry list) (change: TransferPairChange) : LedgerEvent list =
    counterparts |> List.collect (fun cp -> transferPairEvents now split (Some cp) change)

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

/// Ist diese `import_id` BB-eigen? `BB:` (Comdirect-Import, Barbuchung, erzwungener Import) und `ING:`
/// (ING-Import, ADR 0102 Punkt 4) vergibt BB selbst, jede andere (etwa `YNAB:`) stammt aus YNAB. Nur eine
/// BB-eigene darf der Split-Schreibweg löschen und mit Ersatz-`import_id` neu anlegen (ADR 0058). Rein.
let isBbOwnImportId (importId: string) : bool =
    importId.StartsWith($"{ImportIdPrefix}:", StringComparison.Ordinal)
    || importId.StartsWith(IngImportIdPrefix, StringComparison.Ordinal)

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
    /// Die Lena-Flag-Farbe, mit der die Buchung gesendet wird (Rückfrage beim Import,
    /// ynab-sync-d9e51). `Some` schreibt Farbe und Name "Lena" in die Entstehung.
    LenaFlagColor: string option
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
/// (`Server.MemoFormatting.truncateSplitMemo`), die `YnabClient` beim Senden
/// tatsächlich anwendet, sonst zeigt das Ereignis ein ungekürztes Memo, das YNAB nie
/// bekommen hat. Kategorie-Namen kommen zuerst vom injizierten `resolveCategoryName`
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
                FlagColor = input.LenaFlagColor
                FlagName = input.LenaFlagColor |> Option.map (fun _ -> lenaFlagName)
            }
        | FromIng ->
            // Keine Rückfrage Lena beim ING-Import (Task-Notes ledger-jebte): `LenaFlagColor` bleibt hier ungelesen.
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
    // (bis banking-import-h71zn in `YnabClient.fs`) sandte in diesem Fall nur die Splits, nie eine `category_id` auf
    // der Buchung selbst. Dieselbe Regel gilt hier: die Kassenbuch-Ereignisse müssen zu
    // dem passen, was YNAB tatsächlich bekommt, sonst lehnt `apply`s Kategorie/Splits-
    // Ausschluss (ADR 0006/0019) das Ereignis ab, obwohl genau dieser Zustand gepusht
    // wird (Verifier-Fund, Iteration 3).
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
            | ByUser -> recategorizedBody UserInBb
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
// Zusammenlegung in YNAB (ADR 0015, Nachtrag 2026-11-13, ledger-nkwqb)
// ============================================

/// Die Buchung, auf die eine `matched_transaction_id` zeigen könnte, samt ihren Verknüpfungen.
/// Der Spiegel-Lauf findet sie über die `ynab`-Verknüpfung; die Verknüpfungen braucht die Regel
/// für die Prüfung „aktuelle `ynab`-Verknüpfung“ und für die Comdirect-Reference.
type MergeCandidate = {
    Entry: Entry
    Links: EntryLink list
}

/// Kann die Buchung in eine Zusammenlegung eingehen? Nicht, wenn sie schon gelöscht ist (in YNAB,
/// in BB, verworfen), schon aufgenommen oder als unsicheres Duplikat wartet.
let private canTakePartInMerge (entry: Entry) : bool =
    entry.Removal.IsNone
    && entry.MergedIntoEntryId.IsNone
    && not (isHeldAsPossibleDuplicate entry)

/// Warum BB einen Abgleich aus YNAB nicht zusammenlegt (ADR 0015, Nachtrag 2026-11-13, Punkte 1
/// und 5).
type MergeRejection =
    /// Die Beobachtung ist gelöscht oder trägt keine Matched-Id: kein Abgleich.
    | NoMatchObserved
    /// BB kennt keine Buchung mit der Matched-Id als aktueller `ynab`-Verknüpfung, etwa ein alter
    /// Abgleich innerhalb von YNAB oder die alte Id nach einem Ersatz.
    | MatchedIdUnknown
    /// Mehrere Beobachtungen zeigen auf dieselbe Id, oder die bleibende ist selbst Ziel einer
    /// anderen (zwei, die gegenseitig aufeinander zeigen, oder eine Kette).
    | MutualOrMany
    /// Die Beobachtung ist kein Übertrag oder die andere Buchung kein Bankimport, also weder Comdirect- noch
    /// ING-Import (ledger-nnd2f, ledger-jebte).
    | NotTransferIntoBankImport
    /// Die andere Buchung ist schon in genau diese bleibende aufgenommen (ein früherer Lauf).
    | AlreadyMerged
    /// Die andere Buchung ist gelöscht, schon aufgenommen, wartet als unsicheres Duplikat oder hat
    /// einen offenen Ersatz.
    | AbsorbedNotEligible
    /// Die Beobachtung gehört zu derselben Buchung, auf die die Matched-Id zeigt.
    | SameEntry
    /// Die bleibende Buchung ist gelöscht, schon aufgenommen oder wartet als unsicheres Duplikat.
    | SurvivorNotEligible

/// Die bleibende Buchung, wie die Regel sie sieht: schon im Kassenbuch (im Stand vor ihrem
/// `observe`, den eine ungelöschte Beobachtung für die Regel nicht ändert) oder erst in diesem
/// Lauf angelegt (dann neu, mit eigener Id, und teilnahmefähig).
type MergeSurvivor =
    | ExistingSurvivor of Entry
    | NewSurvivor

/// Die eine Regel der Zusammenlegung (ADR 0015, Nachtrag 2026-11-13, Punkt 1). Rein. `None` heißt
/// zusammenlegen. Die Paarbildung (`planMergesObservedInYnab`) und `mergeObservedInYnab` fragen
/// beide hier.
let mergeRejection
    (obs: YnabObservation)
    (survivor: MergeSurvivor)
    (absorbed: MergeCandidate option)
    : MergeRejection option =
    match obs.Deleted, obs.MatchedYnabTransactionId, absorbed with
    | true, _, _
    | _, None, _ -> Some NoMatchObserved
    | _, _, None -> Some MatchedIdUnknown
    | false, Some matchedId, Some candidate ->
        let absorbedEntry = candidate.Entry
        // Die aktuelle `ynab`-Verknüpfung, nicht die abgelöste (ADR 0058 Punkt 5): nach einem Ersatz
        // trägt die Buchung die alte Id als `ynab` und als `ynabsuperseded`.
        let hasLink system =
            candidate.Links
            |> List.exists (fun l -> l.System = system && l.Value = matchedId && l.EntryId = absorbedEntry.Id)
        let isCurrentYnabLink = hasLink YnabSystem && not (hasLink YnabSupersededSystem)
        // Bankimport heißt Comdirect- oder ING-Import (ledger-jebte).
        let isBankImport =
            candidate.Links
            |> List.exists (fun l -> (l.System = ComdirectSystem || l.System = IngSystem) && l.EntryId = absorbedEntry.Id)
        if not isCurrentYnabLink then
            Some MatchedIdUnknown
        // Zusammengelegt wird nur ein Bankimport in einen Übertrag (ledger-nnd2f): YNAB gleicht
        // jede Buchung mit `import_id` gegen von Hand erfasste ab, auch BBs Barbuchungen, und
        // verschluckt dabei echte Zahlungen.
        elif obs.TransferAccountId.IsNone || not isBankImport then
            Some NotTransferIntoBankImport
        elif
            (match survivor with
             | ExistingSurvivor survivorEntry -> absorbedEntry.MergedIntoEntryId = Some survivorEntry.Id
             | NewSurvivor -> false)
        then
            Some AlreadyMerged
        // Ein offener Ersatz wartet auf seine neue YNAB-Id, die alte Id ist nicht mehr maßgeblich.
        elif not (canTakePartInMerge absorbedEntry) || absorbedEntry.PendingReplacement.IsSome then
            Some AbsorbedNotEligible
        else
            match survivor with
            | NewSurvivor -> None
            | ExistingSurvivor survivorEntry when survivorEntry.Id = absorbedEntry.Id -> Some SameEntry
            | ExistingSurvivor survivorEntry when not (canTakePartInMerge survivorEntry) -> Some SurvivorNotEligible
            | ExistingSurvivor _ -> None

/// Ein Abgleich aus YNAB im Lauf: die YNAB-Id der bleibenden Beobachtung, die Matched-Id und, falls
/// BB nicht zusammenlegt, der Grund.
type MergeDecision = {
    SurvivorYnabTransactionId: string
    MatchedYnabTransactionId: string
    Rejection: MergeRejection option
}

/// Die Abgleiche eines Batches (ADR 0015, Nachtrag 2026-11-13), vor der Schleife des Spiegel-Laufs.
/// Rein. Je ungelöschter Beobachtung mit Matched-Id eine Entscheidung. `survivorOf` löst die
/// bleibende Buchung so auf wie der Lauf (`resolveEntry`), `candidateOf` die Matched-Id.
let planMergesObservedInYnab
    (observations: YnabObservation list)
    (survivorOf: YnabObservation -> MergeSurvivor)
    (candidateOf: string -> MergeCandidate option)
    : MergeDecision list =
    let pointing =
        observations
        |> List.filter (fun obs -> not obs.Deleted)
        |> List.choose (fun obs -> obs.MatchedYnabTransactionId |> Option.map (fun m -> obs, m))
    let targets = pointing |> List.countBy snd |> Map.ofList
    [
        for obs, matchedId in pointing do
            let rejection =
                if Map.find matchedId targets > 1 || targets.ContainsKey obs.YnabTransactionId then
                    Some MutualOrMany
                else
                    mergeRejection obs (survivorOf obs) (candidateOf matchedId)
            {
                SurvivorYnabTransactionId = obs.YnabTransactionId
                MatchedYnabTransactionId = matchedId
                Rejection = rejection
            }
    ]

/// Die YNAB-Ids der Buchungen, die der Lauf aufnimmt: nur die Ziele zugelassener Abgleiche. Auf
/// ihnen entfällt `observe`, das Ziel eines abgelehnten läuft normal durch (Punkt 5).
let absorbedYnabIdsOf (decisions: MergeDecision list) : Set<string> =
    decisions
    |> List.filter (fun d -> d.Rejection.IsNone)
    |> List.map (fun d -> d.MatchedYnabTransactionId)
    |> Set.ofList

/// Die Zusammenlegung aus einer Beobachtung (ADR 0015, Nachtrag 2026-11-13). Rein. `survivor` ist
/// die Buchung der Beobachtung im Stand nach ihrem `observe`, `absorbed` die Buchung, auf die die
/// `matched_transaction_id` zeigt (falls BB eine kennt). Ergibt die beiden Ereignisse, erst das der
/// aufgenommenen, dann das der bleibenden Buchung, oder den Grund der Ablehnung (`mergeRejection`).
let mergeObservedInYnab
    (observedAt: DateTime)
    (obs: YnabObservation)
    (survivor: Entry)
    (absorbed: MergeCandidate option)
    : Result<LedgerEvent list, MergeRejection> =
    let event entryId body = { EntryId = entryId; OccurredAt = observedAt; Actor = YnabMirror; Body = body }
    match mergeRejection obs (ExistingSurvivor survivor) absorbed, obs.MatchedYnabTransactionId, absorbed with
    | None, Some matchedId, Some candidate ->
        let absorbedEntry = candidate.Entry
        let comdirectReference =
            candidate.Links
            |> List.tryFind (fun l -> l.System = ComdirectSystem)
            |> Option.map (fun l -> l.Value)
        Ok [
            event absorbedEntry.Id (
                EntryMergedIntoOtherObservedInYnab {
                    SurvivorEntryId = survivor.Id
                    SurvivorYnabTransactionId = obs.YnabTransactionId
                    AbsorbedYnabTransactionId = matchedId
                    SurvivorPayee = survivor.Payee
                    SurvivorDate = survivor.Date
                })
            event survivor.Id (
                EntryMergedFromOtherObservedInYnab {
                    AbsorbedEntryId = absorbedEntry.Id
                    AbsorbedYnabTransactionId = matchedId
                    AbsorbedComdirectReference = comdirectReference
                    AbsorbedPayee = absorbedEntry.Payee
                    AbsorbedDate = absorbedEntry.Date
                    AbsorbedAmount = absorbedEntry.Amount
                })
        ]
    | Some rejection, _, _ -> Error rejection
    // Ohne Ablehnung gibt es Matched-Id und Kandidatin; der Fall bleibt nur für den Compiler.
    | None, _, _ -> Error NoMatchObserved

// ============================================
// In BB erfasst und offene Erfassung (ledger-ay81j, ADR 0004 und 0021 Nachtrag 2026-11-13)
// ============================================

/// Actor und Körper des ersten Ereignisses einer Buchung, ihre Herkunft. `None` ohne Ereignis. Rein.
let originOf (events: LedgerEvent list) : (Actor * LedgerEventBody) option =
    events |> List.tryHead |> Option.map (fun e -> e.Actor, e.Body)

/// Ist die Buchung in BB erfasst (Quick Add, Bob, Neue Buchung, jeder Actor)? Ja, wenn ihr erstes
/// Ereignis `CashExpenseAdded` ist (`originOf`). Eine erfasste Buchung geht beim ersten Push und beim
/// Erneut senden ohne `import_id` an YNAB, weil YNAB jede Buchung mit `import_id` wie einen
/// Bankimport gegen Handbuchungen abgleicht. Ersatz und Wiederherstellen gehen mit Ersatz-`import_id`
/// (`replacementBaseImportId`). Rein.
let isCapturedInBb (origin: (Actor * LedgerEventBody) option) : bool =
    match origin with
    | Some (_, CashExpenseAdded _) -> true
    | _ -> false

/// Ist die Buchung offen (nicht verknüpft, nicht in YNAB gelöscht, kein Duplikat-Halt)? Ein offener
/// Fehlschlag schließt sie nicht aus, eine Zeitüberschreitung steht als Fehlschlag im Log. Eine
/// offene Erfassung ist eine offene Buchung, die in BB erfasst ist (`isCapturedInBb`). Rein.
let isOpenCapture (entry: Entry) : bool =
    not entry.LinkedToYnab && entry.Removal.IsNone && entry.PossibleDuplicate.IsNone

/// Darf der Spiegel diese Beobachtung mit einer offenen Erfassung verknüpfen? Nur ungelöscht, ohne
/// `import_id`, ohne Abgleich in YNAB und mit einer YNAB-Id, die BB weder als `ynab` noch als
/// `ynabsuperseded` kennt (`knownYnabIds`). Rein.
let isOpenCaptureLinkCandidate (knownYnabIds: Set<string>) (obs: YnabObservation) : bool =
    not obs.Deleted
    && obs.ImportId.IsNone
    && obs.MatchedYnabTransactionId.IsNone
    && not (knownYnabIds.Contains obs.YnabTransactionId)

/// Passt eine offene Erfassung zu einer Beobachtung? Konto, Tag und Betrag (ohne Währung) gleich,
/// dazu der Payee über `payeeKey`, wenn keine von beiden ein Übertrag ist, bei einem Übertrag
/// stattdessen dasselbe Zielkonto (`observedTransfer`, YNABs Ziel als Kassenbuch-Konto). Kategorie und Memo zählen
/// nicht. Rein.
let matchesOpenCapture
    (observedAccount: LedgerAccountId)
    (observedTransfer: LedgerAccountId option)
    (obs: YnabObservation)
    (entry: Entry)
    : bool =
    let counterpartMatches =
        match entry.TransferAccountId, observedTransfer with
        | None, None -> payeeKey entry.Payee = payeeKey obs.Payee
        | Some ours, Some theirs -> ours = theirs
        | _ -> false
    entry.AccountId = observedAccount
    && entry.Date.Date = obs.Date.Date
    && entry.Amount.Amount = obs.Amount.Amount
    && counterpartMatches

/// Die Verknüpfungen offener Erfassungen eines Spiegel-Laufs, vor der Schleife geplant.
type OpenCaptureLinkPlan = {
    /// YNAB-Id der Beobachtung auf die Buchung, die sie verknüpft.
    Links: Map<string, EntryId>
    /// Beobachtungen mit mehr als einer passenden Buchung, keine Verknüpfung.
    ObservationsWithManyCaptures: string list
    /// Buchungen mit mehr als einer passenden Beobachtung, keine Verknüpfung.
    CapturesWithManyObservations: EntryId list
}

module OpenCaptureLinkPlan =
    /// Der Plan ohne Verknüpfung und ohne Mehrdeutigkeit, etwa ohne offene Erfassung.
    let empty : OpenCaptureLinkPlan =
        { Links = Map.empty; ObservationsWithManyCaptures = []; CapturesWithManyObservations = [] }

/// Plant die dritte Match-Stufe des Spiegels (ADR 0015 Nachtrag 2026-11-13, ledger-ay81j): je
/// zulässiger Beobachtung (`isOpenCaptureLinkCandidate`) die offenen Erfassungen, die passen
/// (`matchesOpenCapture`). Verknüpft wird nur ein eindeutiges Paar: die Beobachtung hat genau eine
/// Kandidatin, und die Buchung passt zu genau einer Beobachtung des Laufs. `resolution` löst das
/// YNAB-Konto und das Übertragsziel auf, eine Beobachtung auf einem unbekannten Konto oder mit unbekanntem Ziel bleibt
/// außen vor. `openCaptures`
/// sind schon gefiltert (`isCapturedInBb`, `isOpenCapture`). Rein.
let planOpenCaptureLinks
    (observations: YnabObservation list)
    (resolution: Map<YnabAccountId, LedgerAccountId>)
    (knownYnabIds: Set<string>)
    (openCaptures: Entry list)
    : OpenCaptureLinkPlan =
    if List.isEmpty openCaptures then
        OpenCaptureLinkPlan.empty
    else
        let candidatesOf =
            observations
            |> List.filter (isOpenCaptureLinkCandidate knownYnabIds)
            |> List.distinctBy (fun obs -> obs.YnabTransactionId)
            |> List.choose (fun obs ->
                let transfer =
                    match obs.TransferAccountId with
                    | None -> Some None
                    | Some target -> Map.tryFind target resolution |> Option.map Some
                match Map.tryFind obs.AccountId resolution, transfer with
                | Some account, Some observedTransfer ->
                    Some (
                        obs.YnabTransactionId,
                        openCaptures
                        |> List.filter (matchesOpenCapture account observedTransfer obs)
                        |> List.map (fun e -> e.Id)
                    )
                | _ -> None)
            |> List.filter (fun (_, candidates) -> not (List.isEmpty candidates))
        let observationsPerCapture =
            candidatesOf
            |> List.collect (fun (ynabId, candidates) -> candidates |> List.map (fun entryId -> entryId, ynabId))
            |> List.groupBy fst
            |> List.map (fun (entryId, pairs) -> entryId, pairs |> List.map snd)
            |> Map.ofList
        {
            Links =
                candidatesOf
                |> List.choose (fun (ynabId, candidates) ->
                    match candidates with
                    | [ entryId ] when Map.find entryId observationsPerCapture = [ ynabId ] -> Some (ynabId, entryId)
                    | _ -> None)
                |> Map.ofList
            ObservationsWithManyCaptures =
                candidatesOf |> List.filter (fun (_, candidates) -> List.length candidates > 1) |> List.map fst
            CapturesWithManyObservations =
                observationsPerCapture
                |> Map.toList
                |> List.filter (fun (_, ynabIds) -> List.length ynabIds > 1)
                |> List.map fst
        }

// ============================================
// Beobachtung: Snapshot gegen Zustand (ADR 0013, Punkt 4)
// ============================================

/// Was der Spiegel dem reinen Vergleich mitgeben muss: welche Buchung gemeint ist,
/// auf welchem Kassenbuch-Konto sie liegt, welches Kassenbuch-Konto das Übertragsziel ist und wann beobachtet wurde.
/// Das Suchen der Buchung (Fremd-Id, ADR 0015), das Aufloesen der Konten (auch YNABs `transfer_account_id`, ADR 0118)
/// und die Uhr sind Arbeit des Spiegel-Laufs; `observe` selbst bleibt rein.
type ObservationContext = {
    EntryId: EntryId
    AccountId: LedgerAccountId
    /// YNABs `transfer_account_id` der Beobachtung, umgeschlüsselt aufs Kassenbuch-Konto; `None` ohne Übertrag.
    TransferAccountId: LedgerAccountId option
    ObservedAt: DateTime
}

let private splitTargetIdentity (target: SplitTarget) : SplitTarget =
    match target with
    | ToCategory (categoryId, _) -> ToCategory (categoryId, "")
    | other -> other

/// Die Kategorie-Identität einer Buchung für den Vergleich in `observe` (ADR 0044):
/// Kopf nur über die `CategoryId`, `ToCategory`-Ziele ohne Namen. Eine reine
/// Umbenennung in YNAB ist damit keine Umkategorisierung. `ToTransfer` und
/// `Uncategorized` bleiben unverändert.
let categorizationIdentity (category: CategoryRef option) (splits: TransactionSplit list) =
    category |> Option.map (fun c -> c.CategoryId),
    splits |> List.map (fun s -> { s with Target = splitTargetIdentity s.Target })

/// Vergleicht einen YNAB-Snapshot mit dem Zustand der Buchung und sagt, welche
/// Ereignisse daraus folgen. Rein, ohne I/O.
///
/// Die Trennlinie aus ADR 0013, Punkt 4: `ynab-sync` liefert Beobachtungen, der
/// `ledger` macht daraus semantische Delta-Ereignisse. Unveraenderte Daten ergeben
/// **kein** Ereignis (ADR 0015, Idempotenz); mehrere geaenderte Gruppen ergeben mehrere
/// Ereignisse, in der Reihenfolge Kopfdaten, Kategorisierung, Cleared.
let observe (ctx: ObservationContext) (existing: Entry option) (obs: YnabObservation) : LedgerEvent list =
    let event body = {
        EntryId = ctx.EntryId
        OccurredAt = ctx.ObservedAt
        Actor = YnabMirror
        Body = body
    }

    match existing, obs.Deleted with
    // In YNAB geloescht und im Kassenbuch nie gesehen: es gibt nichts zu erzaehlen.
    // Eine Buchung nur anzulegen, um sie sofort als geloescht zu markieren, waere
    // Rauschen ohne Aussage.
    | None, true -> []

    | Some entry, true ->
        if entry.Removal.IsSome then [] else [ event EntryDeletionObservedInYnab ]

    | None, false ->
        [
            event (
                EntryObservedInYnab {
                    AccountId = ctx.AccountId
                    YnabTransactionId = obs.YnabTransactionId
                    ImportId = obs.ImportId
                    Date = obs.Date
                    Amount = obs.Amount
                    Payee = obs.Payee
                    Memo = obs.Memo
                    Category = obs.Category
                    Splits = obs.Splits
                    Cleared = obs.Cleared
                    TransferAccountId = ctx.TransferAccountId
                    TransferYnabTransactionId = obs.TransferYnabTransactionId
                    Approved = obs.Approved
                    FlagColor = obs.FlagColor
                    FlagName = obs.FlagName
                })
        ]

    | Some entry, false ->
        // ADR 0062: dieselbe Regel für das Memo. Mit offenem Fehlschlag heißt der BB-Stand
        // "angekommen", die Baseline "YNAB hat den Push nie gesehen" (das Memo bleibt, kein
        // Ereignis, Fehlschlag bleibt), jeder andere Stand ist eine echte Änderung in YNAB.
        let memoChanged, memoWrittenBack =
            match entry.MemoWriteBackFailure with
            | None -> entry.Memo <> obs.Memo, false
            | Some failure ->
                if obs.Memo = entry.Memo then false, true
                elif obs.Memo = failure.BaselineMemo then false, false
                else true, false

        // ADR 0092: dieselbe Regel für den Betrag. Mit offenem Fehlschlag heißt der BB-Stand
        // "angekommen", die Baseline "YNAB hat den Push nie gesehen" (der Betrag bleibt), jeder
        // andere Stand ist eine echte Änderung in YNAB.
        let amountChanged, amountWrittenBack =
            match entry.AmountWriteBackFailure with
            | None -> entry.Amount <> obs.Amount, false
            | Some failure ->
                if obs.Amount = entry.Amount then false, true
                elif obs.Amount = failure.BaselineAmount then false, false
                else true, false

        // ledger-fxt09: dieselbe Regel für den Payee. Mit offenem Fehlschlag heißt der BB-Stand
        // "angekommen", die Baseline "YNAB hat den Push nie gesehen" (der Payee bleibt), jeder
        // andere Stand ist eine echte Änderung in YNAB, auch wenn YNAB "Rewe" auf einen
        // vorhandenen Payee "REWE" abbildet.
        let payeeChanged, payeeWrittenBack =
            match entry.PayeeWriteBackFailure with
            | None -> entry.Payee <> obs.Payee, false
            | Some failure ->
                if obs.Payee = entry.Payee then false, true
                elif obs.Payee = failure.BaselinePayee then false, false
                else true, false

        let detailsChanged =
            entry.Date <> obs.Date
            || amountChanged
            || payeeChanged
            || memoChanged
            || entry.AccountId <> ctx.AccountId

        // Das Memo des Ereignisses: bei einer Änderung in YNAB das beobachtete, sonst bleibt
        // der BB-Stand (Baseline-Fall, sonst würde das Ereignis das BB-Memo überschreiben).
        let newMemo = if memoChanged then obs.Memo else entry.Memo

        // Der Betrag des Ereignisses: wie das Memo, im Baseline-Fall bleibt der BB-Stand.
        let newAmount = if amountChanged then obs.Amount else entry.Amount

        // Der Payee des Ereignisses: wie das Memo, im Baseline-Fall bleibt der BB-Stand.
        let newPayee = if payeeChanged then obs.Payee else entry.Payee

        // ADR 0055, Punkt 5: Ohne offenen Fehlschlag gewinnt YNAB (jeder abweichende Stand
        // ist eine Beobachtung). Mit offenem Fehlschlag: gleich dem BB-Stand heißt
        // "angekommen", gleich der Baseline heißt "YNAB hat unseren Push nie gesehen"
        // (kein Ereignis, Fehlschlag bleibt), jeder andere Stand ist eine echte Änderung in
        // YNAB, die den Fehlschlag in `apply` beendet.
        let current = categorizationIdentity entry.Category entry.Splits
        let observed = categorizationIdentity obs.Category obs.Splits

        // ledger-qvjvs: mit offenem Fehlschlag zählt auch das Übertrags-Ziel. Ein Zielwechsel A
        // nach B lässt Kategorie und Split auf beiden Seiten leer; ohne das Ziel läse sich YNABs
        // alter Stand A als "angekommen". Ohne offenen Fehlschlag bleibt der Vergleich, wie er
        // war: `TransferAccountId` zieht `observe` auf bestehenden Buchungen nicht nach.
        let categorizationChanged, categorizationWrittenBack =
            match entry.CategorizationWriteBackFailure with
            | None -> current <> observed, false
            | Some failure ->
                // Das Ziel zählt nur, wenn der Fehlschlag einen Übertrag betrifft
                // (`categorizationFailureConcernsTransfer`, dieselbe Frage wie „Erneut senden“). Sonst
                // (etwa ein Übertrag ins Tracking-Konto mit Kategorie) bleibt es beim Kategorie-Vergleich.
                let withTransfer = categorizationFailureConcernsTransfer failure entry
                let transferOf (account: LedgerAccountId option) = if withTransfer then account else None
                let observedFull = observed, transferOf ctx.TransferAccountId
                let baseline =
                    categorizationIdentity failure.BaselineCategory failure.BaselineSplits,
                    transferOf failure.BaselineTransferAccountId
                if observedFull = (current, transferOf entry.TransferAccountId) then false, true
                elif observedFull = baseline then false, false
                else true, false

        let clearedChanged = entry.Cleared <> obs.Cleared

        let approvalChanged = entry.Approved <> obs.Approved

        // ADR 0056, Nachtrag: dieselbe Regel für das Flag. Mit offenem Fehlschlag heißt der
        // BB-Stand "angekommen", die Baseline "YNAB hat den Push nie gesehen" (kein Ereignis,
        // Fehlschlag bleibt), jeder andere Stand ist eine echte Änderung in YNAB.
        let currentFlag = entry.FlagColor, entry.FlagName
        let observedFlag = obs.FlagColor, obs.FlagName

        let flagChanged, flagWrittenBack =
            match entry.FlagWriteBackFailure with
            | None -> currentFlag <> observedFlag, false
            | Some failure ->
                if observedFlag = currentFlag then false, true
                elif observedFlag = (failure.BaselineFlagColor, failure.BaselineFlagName) then false, false
                else true, false

        [
            if detailsChanged then
                event (
                    EntryDetailsChangeObservedInYnab {
                        OldDate = entry.Date
                        NewDate = obs.Date
                        OldAmount = entry.Amount
                        NewAmount = newAmount
                        OldPayee = entry.Payee
                        NewPayee = newPayee
                        OldMemo = entry.Memo
                        NewMemo = newMemo
                        OldAccountId = entry.AccountId
                        NewAccountId = ctx.AccountId
                    })

            if categorizationChanged then
                event (
                    EntryCategorizationChangeObservedInYnab {
                        OldCategory = entry.Category
                        NewCategory = obs.Category
                        OldSplits = entry.Splits
                        NewSplits = obs.Splits
                    })

            if clearedChanged then
                event (
                    EntryClearedStateChangeObservedInYnab {
                        OldCleared = entry.Cleared
                        NewCleared = obs.Cleared
                    })

            if approvalChanged then
                event (
                    EntryApprovalChangeObservedInYnab {
                        OldApproved = entry.Approved
                        NewApproved = obs.Approved
                    })

            if flagChanged then
                event (
                    EntryFlagChangeObservedInYnab {
                        OldFlagColor = entry.FlagColor
                        OldFlagName = entry.FlagName
                        NewFlagColor = obs.FlagColor
                        NewFlagName = obs.FlagName
                    })

            // ADR 0050, Punkt 8: YNAB zeigt den BB-Stand (kein Beobachtungs-Ereignis
            // für Approval/Cleared), der offene Fehlschlag endet. Zeigt YNAB einen
            // anderen Stand, löst schon das Beobachtungs-Ereignis ihn in `apply` auf.
            if entry.ReviewMarkWriteBackFailure.IsSome && not clearedChanged && not approvalChanged then
                event EntryReviewMarkWrittenBackToYnab

            // ADR 0055, Punkt 5: dasselbe für die Kategorie.
            if categorizationWrittenBack then
                event EntryCategorizationWrittenBackToYnab

            // ADR 0056, Punkt 5: dasselbe für das Flag.
            if flagWrittenBack then
                event EntryFlagWrittenBackToYnab

            // ADR 0062: dasselbe für das Memo.
            if memoWrittenBack then
                event EntryMemoWrittenBackToYnab

            // ADR 0092: dasselbe für den Betrag.
            if amountWrittenBack then
                event EntryAmountWrittenBackToYnab

            // ledger-fxt09: dasselbe für den Payee.
            if payeeWrittenBack then
                event EntryPayeeWrittenBackToYnab
        ]
