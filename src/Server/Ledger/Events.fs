/// Die Sprache der Kassenbuch-Historie (ADR 0013).
///
/// Verbindlicher Ereignis-Katalog, modelliert mit Roman am 2026-09-06 und gepflegt in
/// `.agentheim/knowledge/contexts/ledger/README.md` unter "Ereignisse". Hier stehen ausschliesslich
/// Umschlag, Actor, das Ereignis-DU und die Payload-Records samt JSON-Codecs. Kein I/O.
module Ledger.Events

open System
open System.Globalization
open Thoth.Json.Net
open Shared.Domain
open Server.Users

// ============================================
// Identitaeten (ADR 0015)
// ============================================

/// Die eigene, stabile Id einer Buchung im Kassenbuch. Erzeugt mit
/// `Guid.CreateVersion7()` beim ersten Ereignis, danach nie geaendert (ADR 0015).
type EntryId = EntryId of Guid

// `LedgerAccountId` steht seit ledger-pjqs6 in `Shared.Domain` (die Split-Zeile trägt sie).

/// Erzeugt eine neue, zeitsortierbare Buchungs-Id (ADR 0015).
let newEntryId () = EntryId (Guid.CreateVersion7())

/// Erzeugt eine neue, zeitsortierbare Konto-Id (ADR 0015/0016).
let newLedgerAccountId () = LedgerAccountId (Guid.CreateVersion7())

/// Die Abbildung YNAB-Konto zu Kassenbuch-Konto, mit der der Decoder die Übertragsziele alter Schema-Versionen auflöst
/// (ADR 0118 Punkt 2). Kommt als Parameter hinein, der Decoder bleibt rein; `None` heißt: kein Kassenbuch-Konto trägt
/// diese YNAB-Konto-Id, das Lesen scheitert dann laut.
type YnabAccountResolution = YnabAccountId -> LedgerAccountId option

/// Die Abbildung ohne ein einziges Konto: alte Übertragsziele scheitern, neue Schema-Versionen lesen sich ohne sie.
let noYnabAccountResolution : YnabAccountResolution = fun _ -> None

// ============================================
// Actor (Herkunft jeder Aenderung)
// ============================================

/// Woher eine Aenderung stammt. Pflichtfeld auf jedem Ereignis (ADR 0013, Punkt 3).
type Actor =
    /// Der Spiegel hat die Aenderung in YNAB gesehen.
    | YnabMirror
    /// Die Buchung kam aus dem Comdirect-Import.
    | ComdirectImport
    /// Die Buchung kam aus dem ING-Import (FinTS, ADR 0102). Eigene Herkunft neben
    /// `ComdirectImport`; additiv, alte Ereignisse lesen sich unverändert.
    | IngImport
    /// Eine Kategorisierungs-Regel hat entschieden.
    | Rule of RuleId
    /// Ein Nutzer hat in BB entschieden. Die Id steht in `actor_ref`; ein Ereignis ohne sie ist von Roman.
    | UserInBb of UserId
    /// Die Buchung wurde ueber Quick Add erfasst. Kommt seit ledger-ea70s (Quick Add entfällt)
    /// nur noch in bestehenden Ereignissen vor; neue Erfassungen tragen `UserInBb` oder `Bob`.
    | QuickAdd
    /// Die Buchung hat Bob angelegt (Hermes-Agent, `/bot/`-Schnittstelle, ADR 0066).
    /// Eigene Herkunft, keine Ausprägung von `QuickAdd`; additiv, alte Ereignisse
    /// lesen sich unverändert.
    | Bob
    /// Eine Kategorie stammt aus dem Order-ID-Abgleich beim Abruf (Vorschlag aus der
    /// YNAB-Historie derselben Amazon-Bestellung, `ReviewActor.ByOrderIdMatch`). Kein
    /// Regel-Treffer und keine Entscheidung Romans für DIESE Buchung (Entscheidung
    /// Roman, 2026-09-11, categorization-gdrx8). Anzeigename "Order-ID-Abgleich".
    | OrderIdMatch of orderId: string
    /// Die Buchung hat „Depotbestand beobachten“ aus dem Depotabruf geschrieben: die Bewertungsbuchung (ADR 0117
    /// Punkt 5, ledger-nwd34). Additiv, alte Ereignisse lesen sich unverändert.
    | DepotFetch

// ============================================
// Bausteine der Payloads
// ============================================

/// Der Cleared-Status einer Buchung, wie YNAB ihn fuehrt.
type ClearedState =
    | Uncleared
    | Cleared
    | Reconciled

/// Kategorie zum Beobachtungszeitpunkt: Id und Name (ADR 0014 verlangt den Namen
/// im Snapshot, damit die Historie ohne Nachschlagen lesbar bleibt).
type CategoryRef = {
    CategoryId: YnabCategoryId
    CategoryName: string
}

// ============================================
// Beobachtungs-Familie
// ============================================
// Der Spiegel hat in YNAB etwas gesehen. Dieser Slice definiert die Typen;
// erzeugt werden sie vom Spiegel-Lauf (ledger-m8r2v).

/// Erstbeobachtung: die Buchung wurde zum ersten Mal in YNAB gesehen. Voller Snapshot.
///
/// `Approved`/`FlagColor`/`FlagName` sind Schema-Version 2 (ADR 0032, Punkt 4): ein
/// gespeichertes Ereignis in Version 1 kennt diese Felder nicht und gilt beim Lesen
/// als `Approved = true`, ohne Flag (`Codec.decodeObservedV1`).
type EntryObservedInYnabPayload = {
    AccountId: LedgerAccountId
    YnabTransactionId: string
    ImportId: string option
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Category: CategoryRef option
    Splits: TransactionSplit list
    Cleared: ClearedState
    /// Gegenkonto eines Uebertrags als Kassenbuch-Konto (ADR 0118, Version 3). Der Spiegel schlüsselt YNABs
    /// `transfer_account_id` nach dem Nachziehen der Konten um; Version 1 und 2 trugen die YNAB-Konto-Id, der Decoder
    /// löst sie beim Laden auf.
    TransferAccountId: LedgerAccountId option
    /// Die YNAB-Transaction-Id der Gegenbuchung (`transfer_transaction_id`).
    TransferYnabTransactionId: string option
    /// YNABs `approved` (nie null). Teil des Prüfvermerks neben `Cleared` (ADR 0032).
    Approved: bool
    /// YNABs `flag_color`, roh. Die Deutung passiert im Lesepfad (ADR 0032).
    FlagColor: string option
    /// YNABs `flag_name`, roh.
    FlagName: string option
}

/// Kopfdaten in YNAB geaendert, auch die Verschiebung auf ein anderes Konto.
type EntryDetailsChangeObservedInYnabPayload = {
    OldDate: DateTime
    NewDate: DateTime
    OldAmount: Money
    NewAmount: Money
    OldPayee: string option
    NewPayee: string option
    OldMemo: string option
    NewMemo: string option
    OldAccountId: LedgerAccountId
    NewAccountId: LedgerAccountId
}

/// Kategorie oder Splits in YNAB geaendert.
type EntryCategorizationChangeObservedInYnabPayload = {
    OldCategory: CategoryRef option
    NewCategory: CategoryRef option
    OldSplits: TransactionSplit list
    NewSplits: TransactionSplit list
}

/// Cleared-Status in YNAB geaendert. Eigenes Ereignis, damit die Kassenbuch-Seite
/// dieses Rauschen ausblenden kann.
type EntryClearedStateChangeObservedInYnabPayload = {
    OldCleared: ClearedState
    NewCleared: ClearedState
}

/// `approved` in YNAB geändert (ADR 0032): die eine Hälfte des Prüfvermerks neben
/// `Cleared`. Eigenes Ereignis, analog zu `EntryClearedStateChangeObservedInYnab`.
type EntryApprovalChangeObservedInYnabPayload = {
    OldApproved: bool
    NewApproved: bool
}

/// `flag_color`/`flag_name` in YNAB geändert (ADR 0032). Roh, wie YNAB sie liefert;
/// die Deutung (Name „Lena“ als Frage, sonst Markiert oder kein Flag) macht `Ledger.Domain.apply`.
type EntryFlagChangeObservedInYnabPayload = {
    OldFlagColor: string option
    OldFlagName: string option
    NewFlagColor: string option
    NewFlagName: string option
}

/// Die Gegenbuchung eines Uebertrags ist gefunden. YNAB fuehrt beide Seiten ueber
/// `transfer_transaction_id`; der Spiegel loest diese Fremd-Id auf die eigene
/// Buchungs-Id auf (ADR 0015). Wechselseitig, aber je Seite ein eigenes Ereignis:
/// der Umschlag traegt genau eine Buchungs-Id.
type EntryTransferCounterpartObservedInYnabPayload = {
    /// Die Kassenbuch-Id der Gegenbuchung.
    CounterpartEntryId: EntryId
    /// YNABs `transfer_transaction_id`, ueber die aufgeloest wurde.
    CounterpartYnabTransactionId: string
}

/// Die Gegenbuchung einer Übertrags-Split-Zeile ist gefunden (ADR 0046). Liegt auf der
/// Buchung mit der Split-Zeile; die Zeile wird über YNABs Subtransaction-Id adressiert.
type EntrySplitTransferCounterpartObservedInYnabPayload = {
    /// YNABs Id der Split-Zeile (Subtransaction-`id`).
    YnabSubtransactionId: string
    /// Die Kassenbuch-Id der Gegenbuchung.
    CounterpartEntryId: EntryId
    /// YNABs `transfer_transaction_id` der Zeile, über die aufgelöst wurde.
    CounterpartYnabTransactionId: string
    /// Der Betrag der Split-Zeile (für den Historien-Satz).
    SplitAmount: Money
}

/// YNAB hat diese Buchung mit einer anderen abgeglichen (match), und die andere bleibt
/// sichtbar (ADR 0015, Nachtrag 2026-11-13, ledger-nkwqb). Liegt auf der aufgenommenen Buchung,
/// deren YNAB-Id seitdem verdeckt ist (404, nie als gelöscht im Delta). Geschrieben im selben
/// Anhängen wie `EntryMergedFromOtherObservedInYnab` auf der bleibenden Buchung.
type EntryMergedIntoOtherObservedInYnabPayload = {
    /// Die Kassenbuch-Id der bleibenden Buchung.
    SurvivorEntryId: EntryId
    /// YNABs Id der bleibenden Buchung (die Beobachtung mit `matched_transaction_id`).
    SurvivorYnabTransactionId: string
    /// YNABs Id dieser, jetzt verdeckten Buchung (die `matched_transaction_id`).
    AbsorbedYnabTransactionId: string
    /// Payee der bleibenden Buchung zum Zeitpunkt der Zusammenlegung (für den Historien-Satz).
    SurvivorPayee: string option
    /// Datum der bleibenden Buchung (für den Historien-Satz).
    SurvivorDate: DateTime
}

/// Gegenstück zu `EntryMergedIntoOtherObservedInYnab` auf der bleibenden Buchung (ADR 0015,
/// Nachtrag 2026-11-13, ledger-nkwqb). Nur Historie, ändert keinen Zustand.
type EntryMergedFromOtherObservedInYnabPayload = {
    /// Die Kassenbuch-Id der aufgenommenen Buchung.
    AbsorbedEntryId: EntryId
    /// YNABs Id der aufgenommenen Buchung (die `matched_transaction_id`).
    AbsorbedYnabTransactionId: string
    /// Die `comdirect`-Verknüpfung der aufgenommenen Buchung, falls sie eine hat.
    AbsorbedComdirectReference: string option
    AbsorbedPayee: string option
    AbsorbedDate: DateTime
    AbsorbedAmount: Money
}

// ============================================
// Entscheidungs-Familie
// ============================================
// BB hat selbst etwas festgelegt. Payloads modelliert mit dem tactical-modeler
// (2026-09-11), Reihenfolge und `EntryLinkedToYnab` aus ADR 0021.

/// Comdirect-Buchung beim Push angelegt. Traegt bewusst keine Kategorie: jede Buchung
/// entsteht kategorielos, die Kategorisierung folgt als eigenes Ereignis in derselben
/// Sequenz (Regel oder Roman).
type EntryImportedFromComdirectPayload = {
    AccountId: LedgerAccountId
    ImportId: string
    ComdirectReference: string
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Cleared: ClearedState
    /// Immer `false` beim Schreiben (ADR 0032, Schema-Version 2): der Push sendet
    /// kein `approved`, YNAB legt die Buchung unbestätigt an. Version 1 ohne dieses
    /// Feld gilt beim Lesen als `true` (`Codec.decodeImportedFromComdirectV1`).
    Approved: bool
    /// Bis ADR 0093 konnte eine Buchung mit Flag-Farbe und Flag-Name "Lena" entstehen (ynab-sync-d9e51),
    /// `Ledger.Domain.apply` deutet das als Frage an Lena. Seitdem sind beide `None` = kein Flag. Ein Ereignis ohne diese Felder (jedes bisher
    /// geschriebene) liest sich beim Dekodieren als "kein Flag".
    FlagColor: string option
    FlagName: string option
}

/// ING-Buchung beim Push angelegt (ADR 0102 Punkt 7, ledger-jebte). Eigenes Ereignis statt
/// einer neuen Payload-Version von `EntryImportedFromComdirect`. Form wie dort, aber ohne
/// Comdirect-Reference (die ING hat keine, der Schlüssel `ING:` kommt aus dem Inhalt), ohne
/// Flag-Felder (keine Rückfrage Lena beim Import) und ohne IBAN. Kategorielos wie jede
/// Buchung beim Entstehen.
type EntryImportedFromIngPayload = {
    AccountId: LedgerAccountId
    /// Der `ING:`-Schlüssel, zugleich die `import_id` in YNAB.
    ImportId: string
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    /// Immer `Uncleared` beim Schreiben: der Push sendet nie einen Stand.
    Cleared: ClearedState
    /// Immer `false` beim Schreiben: der Push sendet kein `approved` (ADR 0032).
    Approved: bool
}

/// Eine Kategorisierungs-Regel hat entschieden. Nur auf einer noch unkategorisierten
/// Buchung zulaessig (Invariante in `apply`); der Actor traegt die `RuleId`.
type EntryCategorizedByRulePayload = {
    RuleName: string
    Category: CategoryRef option
    Splits: TransactionSplit list
    PayeeOverride: string option
}

/// Roman hat in BB kategorisiert oder umkategorisiert (Actor `UserInBb`).
type EntryRecategorizedPayload = {
    OldCategory: CategoryRef option
    NewCategory: CategoryRef option
    OldSplits: TransactionSplit list
    NewSplits: TransactionSplit list
    OldPayee: string option
    NewPayee: string option
    /// Version 2 (ledger-s2f8v): die neue Zuordnung Schlüssel zu Gegenbuchung der Übertragszeilen, wenn BB die
    /// Gegenbuchungen ohne YNAB-Ziel selbst führt; `Some` ersetzt `Entry.SplitTransferCounterparts`. `None` mit YNAB-Ziel,
    /// in `setEntryCategory` und `setEntryCategoryBatch` und in Version 1: die Zuordnung bleibt stehen.
    SplitTransferCounterparts: Map<string, EntryId> option
}

/// Barbuchung angelegt, vor dem Push (Actor `QuickAdd` oder `Bob`). Verknüpft wird über die
/// Push-Antwort, sonst über die `ImportId` (ADR 0004 Nachtrag 2026-11-08, ledger-p3vq8).
type CashExpenseAddedPayload = {
    AccountId: LedgerAccountId
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Category: CategoryRef option
    Cleared: ClearedState
    /// Immer `false` beim Schreiben (ADR 0032, Schema-Version 2): Quick Add sendet
    /// kein `approved` an YNAB. Version 1 ohne dieses Feld gilt beim Lesen als `true`
    /// (`Codec.decodeCashExpenseAddedV1`).
    Approved: bool
    /// Die feste `import_id`, mit der der Push hinausgeht: `BB:` und die EntryId ohne
    /// Bindestriche (ADR 0004 Nachtrag, ledger-p3vq8). Stiftet die ImportId-Verknüpfung,
    /// über die der Spiegel die YNAB-Buchung findet, wenn die Push-Antwort verloren ging.
    /// Schema-Version 3; ältere Ereignisse ohne sie lesen sich als `None` und pushen weiter
    /// ohne `import_id`.
    ImportId: string option
}

// ============================================
// Bewertung eines Wertpapierkontos (ADR 0117 Punkt 5 mit den Nachträgen 2026-12-20 und 2026-12-21, ledger-nwd34)
// ============================================

/// Der Ausgleich einer Bewertung: `Full` gleicht den Kontostand auf den Marktwert aus, `PriceEffectOnly` bucht nur die
/// Kursänderung auf die Stückzahl der Basis, weil ein Kauf oder Verkauf im Budget-Konto keinem Übertrag zugeordnet ist.
type ValuationBalancing =
    | Full
    | PriceEffectOnly

/// Die Art eines Kurses im Depotbestand: je Stück als Betrag oder in Prozent vom Nennwert.
type ValuationPriceKind =
    | UnitPrice
    | PercentPrice

/// Ein Kurs in der Bewertung: Art, Zahl und Währung (bei einem Kurs in Prozent die Währung des Positionswerts).
type ValuationPrice = {
    Kind: ValuationPriceKind
    Amount: decimal
    Currency: string
}

/// Ein Zeitpunkt der Bank in der Bewertung (Ortszeit der Bank): Tag mit Uhrzeit oder nur der Tag.
type ValuationTime =
    | ValuedAtTime of DateTime
    | ValuedOnDay of DateOnly

/// Eine gezählte Position der Bewertung, wie der Depotbestand sie trug.
type ValuationPosition = {
    Isin: string
    Name: string
    Quantity: decimal
    Price: ValuationPrice option
    PriceTime: ValuationTime option
    /// Der Positionswert; der Wert je Stück ist `Value / Quantity`.
    Value: Money
}

/// Bewertungsbuchung geschrieben (Actor `DepotFetch`, Schema-Version 1): Entstehungs-Ereignis einer Buchung im Konto
/// mit Datum, Betrag (mit Vorzeichen) und, im Budget-Konto, der Kategorie „Zu verteilen“. Dazu, was die Bewertung
/// gerechnet hat: Marktwert, Kontostand davor, Ausgleich, `PricedAt` (Kurszeitpunkt des Kontos in UTC, Grundlage des
/// Monatstakts), Abrufzeitpunkt (UTC), Stichtag der Bank und je gezählter Position ISIN, Name, Stück, Kurs,
/// Kurszeitpunkt und Positionswert.
type ValuationRecordedPayload = {
    AccountId: LedgerAccountId
    Date: DateTime
    Amount: Money
    Category: CategoryRef option
    MarketValue: Money
    BalanceBefore: Money
    Balancing: ValuationBalancing
    PricedAt: DateTime
    ObservedAt: DateTime
    StatementTime: ValuationTime option
    Positions: ValuationPosition list
}

/// Die YNAB-Id ist bekannt geworden: aus der Push-Antwort (Actor `ComdirectImport`
/// bzw. `QuickAdd`) oder weil der Spiegel eine unverknuepfte Buchung ueber die ImportId
/// gefunden hat (Actor `YnabMirror`). ADR 0021: eigenes Ereignis, sonst koennte Replay
/// die Verknuepfung nicht aus dem Log herleiten.
type EntryLinkedToYnabPayload = { YnabTransactionId: string }

/// Der Prüfvermerk (`approved` und `cleared`) wurde in BB geändert (ADR 0050, Punkt 3).
/// Ein Ereignistyp für Geprüft, Ungeprüft und Rückgängig: die Absicht der Geste steht
/// nicht im Log, nur der Übergang. Actor `UserInBb`.
type EntryReviewMarkChangedInBbPayload = {
    OldApproved: bool
    NewApproved: bool
    OldCleared: ClearedState
    NewCleared: ClearedState
}

/// Das Zurückschreiben des Prüfvermerks nach YNAB ist gescheitert oder war nicht
/// möglich (ADR 0050, Punkt 7). `Reason` ist der Grund für die Zeile.
type EntryReviewMarkWriteBackFailedPayload = { Reason: string }

/// Das Zurückschreiben der Kategorie nach YNAB ist gescheitert oder war nicht möglich
/// (ADR 0055, Punkt 4). `Reason` ist der Grund für die Zeile. Die Baseline ist der Stand,
/// den YNAB vermutlich noch hat: die `Old*`-Werte der ersten gescheiterten Änderung (bei
/// weiteren Änderungen mit offenem Fehlschlag bleibt die erste Baseline). `observe`
/// vergleicht den beobachteten YNAB-Stand damit.
///
/// `YnabDeletedTransactionId` (ADR 0058, Punkt 3): beim Ersetzen einer Split-Buchung ist
/// das DELETE gelungen und das POST gescheitert. Die Buchung fehlt dann in YNAB ("Neuanlage
/// offen"), das Feld nennt die gelöschte YNAB-Id. "Erneut senden" führt dann nur das POST
/// aus. Fehlt das Feld im gespeicherten JSON (ältere Ereignisse), gilt `None`.
type EntryCategorizationWriteBackFailedPayload = {
    Reason: string
    BaselineCategory: CategoryRef option
    BaselineSplits: TransactionSplit list
    YnabDeletedTransactionId: string option
    /// Das Übertrags-Ziel, das YNAB vermutlich noch hat (ledger-qvjvs): gesetzt, wenn die
    /// gescheiterte Änderung einen Übertrag betraf. Fehlt in älteren Ereignissen und wird nur
    /// geschrieben, wenn es gesetzt ist; Version 1 bleibt lesbar. Seit Version 2 das Kassenbuch-Konto (ADR 0118),
    /// Version 1 trug die YNAB-Konto-Id.
    BaselineTransferAccountId: LedgerAccountId option
}

/// Roman hat in BB eine Buchung zum Übertrag gemacht oder ihr Übertrags-Ziel gewechselt
/// (ledger-qvjvs, Actor `UserInBb`). Trägt, was der Push braucht: das Zielkonto, seinen
/// Namen in YNAB und dessen `transfer_payee_id`. `NewPayee` ist "Transfer : <Kontoname>",
/// so wie YNAB den Payee eines Übertrags nennt, damit der Spiegel danach keine Änderung sieht.
type EntryTransferTargetSetInBbPayload = {
    OldCategory: CategoryRef option
    OldPayee: string option
    /// Altes und neues Ziel als Kassenbuch-Konto (ADR 0118, Version 3); Version 1 und 2 trugen YNAB-Konto-Ids.
    OldTransferAccountId: LedgerAccountId option
    NewTransferAccountId: LedgerAccountId
    NewTransferAccountName: string
    /// YNABs `transfer_payee_id` des Ziels. Version 1 trug sie immer; seit Version 2 (ledger-g6x1m) eine Option, damit
    /// ein Übertrag ohne YNAB-Ziel sie nicht braucht (ohne sie geschrieben seit ledger-n2c7d).
    TransferPayeeId: string option
    NewPayee: string option
    /// Die andere Seite des Übertrags in BB (ledger-g6x1m, Version 2): die von BB im selben Schritt angelegte
    /// Gegenbuchung oder die beim Zielwechsel mit verschobene andere Seite. `None`, wenn BB die andere Seite nicht
    /// kennt, und in jedem Ereignis der Version 1.
    CounterpartEntryId: EntryId option
}

/// Warum BB die andere Seite eines Übertrags weggenommen hat (ledger-g6x1m).
type TransferCounterpartRemovalReason =
    /// Roman hat die Seite gelöscht, an der er gehandelt hat.
    | PartnerDeleted
    /// Roman hat die erfasste Seite verworfen („Rückgängig“).
    | PartnerDiscarded
    /// Roman hat den Übertrag an der Seite aufgehoben, an der er gehandelt hat.
    | TransferCleared
    /// Der Abruf hat den Import der Bank an die Stelle dieser Gegenbuchung gesetzt (ledger-xbgv2, ohne YNAB-Ziel).
    | ReplacedByImport

/// BB hat die Gegenbuchung eines Übertrags selbst angelegt (ledger-g6x1m, ADR 0112 Punkt 5, Actor `UserInBb`):
/// Entstehungs-Ereignis der neuen Seite im Konto des Ziels, im selben Schritt wie `EntryTransferTargetSetInBb` an der
/// Seite, an der Roman gehandelt hat (`PartnerEntryId`). Die Werte folgen YNABs Gegenbuchung (Probelauf ledger-q5p0v):
/// Gegenbetrag, Datum und Memo der Partnerseite, Payee „Transfer : <Konto der Partnerseite>“, `uncleared`, `approved`.
type TransferCounterpartAddedInBbPayload = {
    AccountId: LedgerAccountId
    PartnerEntryId: EntryId
    /// Das Kassenbuch-Konto der Partnerseite, wird `TransferAccountId` der neuen Seite (ADR 0118, Version 2; Version 1
    /// trug die YNAB-Konto-Id). `None`, wenn das Konto der Partnerseite nicht gespiegelt ist.
    PartnerAccountId: LedgerAccountId option
    /// Der Name des Kontos der Partnerseite, für den Payee und die Historie.
    PartnerAccountName: string
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Cleared: ClearedState
    Approved: bool
}

/// BB hat die andere Seite eines Übertrags weggenommen, weil Roman an ihrer Partnerseite gelöscht, verworfen oder den
/// Übertrag aufgehoben hat (ledger-g6x1m, Actor `UserInBb`). Die Seite gilt danach als gelöscht. Betrag und Datum
/// stehen für die Historie im Ereignis.
type TransferCounterpartRemovedInBbPayload = {
    PartnerEntryId: EntryId
    Reason: TransferCounterpartRemovalReason
    Amount: Money
    Date: DateTime
}

/// BB hat die mit weggenommene andere Seite eines Übertrags zurückgeholt, weil Roman ihre Partnerseite wiederhergestellt
/// (ledger-w4r8t) oder den aufgehobenen Übertrag neu gesetzt hat (ledger-w2gaw, Actor `UserInBb`). Die Seite gilt danach nicht mehr als gelöscht und behält
/// Konto, Betrag, Verknüpfungen und Gegenbuchung; welche Seite zurückkam, nennt `PartnerEntryId`. Kein YNAB-Begriff.
type TransferCounterpartRestoredInBbPayload = {
    PartnerEntryId: EntryId
}

/// BB hat die andere Seite eines Übertrags in ein anderes Konto verschoben, weil Roman an ihrer Partnerseite das Ziel
/// gewechselt hat (ledger-g6x1m, Actor `UserInBb`). YNAB verschiebt sie mit derselben Id (Probelauf ledger-q5p0v); sie
/// bleibt dieselbe Buchung mit derselben Verknüpfung.
type TransferCounterpartMovedInBbPayload = {
    PartnerEntryId: EntryId
    OldAccountId: LedgerAccountId
    NewAccountId: LedgerAccountId
    NewAccountName: string
}

/// Der Abruf hat den Umsatz als andere Seite eines Übertrags übernommen (ledger-xbgv2, ohne YNAB-Ziel, Actor des Imports):
/// er trat an die Stelle der Gegenbuchung, die BB beim Setzen des Übertrags angelegt hatte. Die Buchung bekommt
/// Gegenkonto und Partnerseite, keine Kategorie; Payee, Memo, Betrag und Datum der Bank bleiben. Steht im selben Anhängen
/// nach der Entstehung, mit `TransferCounterpartRemovedInBb` (`ReplacedByImport`) an der ersetzten Gegenbuchung und
/// `TransferCounterpartReplacedOnImport` an der Partnerseite.
type EntryTookOverTransferCounterpartOnImportPayload = {
    PartnerEntryId: EntryId
    /// Das Kassenbuch-Konto der Partnerseite (wie `TransferAccountId` der ersetzten Gegenbuchung), wird
    /// `TransferAccountId` (ADR 0118, Version 2; Version 1 trug die YNAB-Konto-Id).
    PartnerAccountId: LedgerAccountId option
    /// Der Name des Kontos der Partnerseite, für die Historie.
    PartnerAccountName: string
    ReplacedCounterpartEntryId: EntryId
    /// Das Datum der ersetzten Gegenbuchung, für den Hinweis „ersetzt die Gegenbuchung vom <Tag>“.
    ReplacedCounterpartDate: DateTime
}

/// Die Partnerseite eines Übertrags zeigt nach dem Ersetzen beim Abruf auf den Import statt auf BBs Gegenbuchung
/// (ledger-xbgv2, Actor des Imports).
type TransferCounterpartReplacedOnImportPayload = {
    OldCounterpartEntryId: EntryId
    NewCounterpartEntryId: EntryId
}

/// Roman hat das Ersetzen beim Abruf zurückgenommen (ledger-xbgv2, Actor `UserInBb`). Dasselbe Ereignis steht im selben
/// Anhängen an allen drei Buchungen: am Import (kein Übertrag mehr, ohne die übernommene Frage), an BBs Gegenbuchung (lebt wieder) und an der
/// Partnerseite (zeigt wieder auf die Gegenbuchung). Am Import folgt `EntryHeldAsPossibleDuplicate` mit der Gegenbuchung
/// als Treffer.
type CounterpartTakeoverRevokedInBbPayload = {
    ImportEntryId: EntryId
    CounterpartEntryId: EntryId
    PartnerEntryId: EntryId
}

/// Roman hat den Übertrag an der Partnerseite aufgehoben, und diese Seite ist ein Bankimport (ledger-xbgv2, ohne YNAB-Ziel,
/// Actor `UserInBb`): BB nimmt sie nicht weg, sondern löst die Verbindung. Sie wird eine normale Buchung ohne Kategorie
/// mit ihrem Payee (`NewPayee`: der Payee vor dem Übertrag, sonst der heutige). Seit ledger-g4d0b löst Aufheben auch ein
/// verbundenes Paar (`TransferCounterpartLinkedInBb`), dann trägt die gelöste Seite die Kategorie von vor dem Verbinden
/// (`NewCategory`); ohne das Feld (ältere Ereignisse) bleibt sie ohne Kategorie.
type TransferCounterpartUnlinkedInBbPayload = {
    PartnerEntryId: EntryId
    /// Der Name des Kontos der Partnerseite, für die Historie.
    PartnerAccountName: string
    /// Das bisherige Ziel als Kassenbuch-Konto (ADR 0118, Version 2; Version 1 trug die YNAB-Konto-Id).
    OldTransferAccountId: LedgerAccountId option
    OldPayee: string option
    NewPayee: string option
    /// Die Kategorie der gelösten Seite danach (ledger-g4d0b): die von vor dem Verbinden, sonst keine.
    NewCategory: CategoryRef option
}

/// Roman hat an der Partnerseite einen Übertrag gesetzt, und BB hat diese vorhandene Buchung im Kassenbuch-Konto des
/// Ziels als andere Seite verbunden, statt eine Gegenbuchung anzulegen (ledger-g4d0b, ohne YNAB-Ziel, Actor `UserInBb`).
/// Steht im selben Anhängen wie `EntryTransferTargetSetInBb` an der Partnerseite. Die Buchung bekommt Gegenkonto und
/// Partnerseite, keine Kategorie; Payee, Betrag, Datum, Memo und Prüfvermerk bleiben, ihr Payee wird der Payee vor dem
/// Übertrag. `PreviousCategory` trägt das Lösen zurück (`TransferCounterpartUnlinkedInBb`).
type TransferCounterpartLinkedInBbPayload = {
    PartnerEntryId: EntryId
    /// Das Kassenbuch-Konto der Partnerseite, wird `TransferAccountId` (ADR 0118, Version 2; Version 1 trug die
    /// YNAB-Konto-Id).
    PartnerAccountId: LedgerAccountId option
    /// Der Name des Kontos der Partnerseite, für die Historie.
    PartnerAccountName: string
    /// Die Kategorie der Buchung vor dem Verbinden.
    PreviousCategory: CategoryRef option
}

/// Roman hat einen Übertrag in BB wieder zur normalen Buchung gemacht (ledger-qvjvs, Actor
/// `UserInBb`): Kategorie (oder ohne Kategorie) und der Payee aus BB vor dem Übertrag.
type EntryTransferTargetClearedInBbPayload = {
    /// Das bisherige Ziel als Kassenbuch-Konto (ADR 0118, Version 2; Version 1 trug die YNAB-Konto-Id).
    OldTransferAccountId: LedgerAccountId
    NewCategory: CategoryRef option
    OldPayee: string option
    NewPayee: string option
}

/// Roman hat eine in BB erfasste Buchung mit "Rückgängig" verworfen (ledger-at63w, Actor
/// `UserInBb`). Mit YNAB-Ziel steht das Ereignis erst im Log, nachdem YNAB sie gelöscht hat; ohne Ziel schreibt BB
/// es allein. Die Buchung gilt danach als gelöscht. Trägt die gelöschte YNAB-Id für die Nachvollziehbarkeit; `None`, wenn BB ohne YNAB-Ziel
/// verworfen hat (ADR 0112 Punkt 4, ledger-t8k2h, Version 2) und YNAB nichts davon erfuhr.
type EntryDiscardedInBbPayload = {
    YnabTransactionId: string option
}

/// Der Treffer, wie er beim Abruf aussah (ADR 0093 Punkt 3): Datum, Betrag, Payee und Kategorie-Name als
/// Schnappschuss. Seit banking-import-rw1j5 eine Buchung des Kassenbuchs, in älteren Ereignissen eine YNAB-Buchung.
type PossibleDuplicateMatch = {
    Date: DateTime
    Amount: Money
    Payee: string option
    CategoryName: string option
}

/// Der Abruf hält eine neu gebuchte Comdirect-Buchung als unsicheres Duplikat zurück
/// (banking-import-d0fey, ADR 0093 Punkt 3, Actor `ComdirectImport`): statt des Pushs nach YNAB
/// folgt dieses Ereignis. Trägt den Grund als Satz, die YNAB-Id des Treffers (leer ohne Verknüpfung), dessen Buchung
/// im Kassenbuch und den Schnappschuss. Seit banking-import-rw1j5 ist der Treffer immer eine Kassenbuch-Buchung; ältere
/// Ereignisse lösten einen Treffer in YNAB über die `ynab`-Verknüpfung auf.
type EntryHeldAsPossibleDuplicatePayload = {
    Reason: string
    MatchYnabTransactionId: string
    MatchEntryId: EntryId option
    Match: PossibleDuplicateMatch
}

/// Roman hat eine wartende Buchung als doppelt verworfen (ledger-r7h2w, ADR 0093 Punkt 4, Actor
/// `UserInBb`). Trägt den Treffer aus `EntryHeldAsPossibleDuplicate` zur Nachvollziehbarkeit: die
/// YNAB-Id (`None`, wenn der Abruf den Treffer nicht wiederfand und die Id leer blieb) und dessen
/// Buchung im Kassenbuch, falls bekannt.
type EntryDiscardedAsDuplicateInBbPayload = {
    MatchedYnabTransactionId: string option
    MatchedEntryId: EntryId option
}

/// Roman hat im Buchungs-Detail "Buchung löschen" gewählt (ledger-z6sya, ADR 0092, Actor
/// `UserInBb`). Mit YNAB-Ziel steht das Ereignis erst im Log, nachdem YNAB die Buchung gelöscht hat; ohne Ziel
/// schreibt BB es allein, ohne YNAB-Id. Die Buchung gilt danach als gelöscht. Trägt die in YNAB gelöschte Id (falls
/// es eine gibt) und den Stand vor dem Löschen, den "Rückgängig" (`EntryRestoredInBb`) für die Neuanlage in YNAB braucht. Das Konto ist das
/// der Buchung, es ändert sich nie.
type EntryDeletedInBbPayload = {
    /// Die in YNAB gelöschte Id; `None`, wenn BB ohne YNAB-Ziel gelöscht hat (ADR 0112 Punkt 4, ledger-t8k2h,
    /// Version 2). Dann hat YNAB die Buchung nie gelöscht. Ausnahme ohne Ziel: ist ein halber Split-Ersatz offen
    /// (YNAB hat die Buchung schon gelöscht, `YnabDeletedTransactionId`), steht die gelöschte Id hier, damit ein
    /// späteres Wiederherstellen mit Ziel sie per POST neu anlegt.
    YnabTransactionId: string option
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Category: CategoryRef option
    Splits: TransactionSplit list
    /// Das Übertrags-Ziel einer Buchung, die selbst ein Übertrag ist, als Kassenbuch-Konto (ADR 0118, Version 3;
    /// Version 1 und 2 trugen die YNAB-Konto-Id); `None` sonst.
    TransferAccountId: LedgerAccountId option
    /// YNABs `flag_color`, roh.
    FlagColor: string option
    Cleared: ClearedState
    Approved: bool
    /// Die `import_id` der Buchung beim Löschen (`currentImportId`); `None`, wenn sie keine hatte.
    ImportId: string option
}

/// Roman hat das Löschen mit "Rückgängig" zurückgenommen (ledger-z6sya, ADR 0092 Punkt 2, Actor
/// `UserInBb`). Das Ereignis hebt die Löschung auf. Hat YNAB die Buchung unter neuer Id neu angelegt, stiftet es
/// die neue YNAB-Id (und die Ersatz-`import_id`) und hält die alte als abgelöst fest (ADR 0058 Punkt 5); ohne
/// neue Id (nur in BB wiederhergestellt) stiftet es nichts.
type EntryRestoredInBbPayload = {
    /// Die im Lösch-Ereignis festgehaltene YNAB-Id; `None`, wenn BB nur in BB wiederhergestellt hat (Version 2).
    OldYnabTransactionId: string option
    /// Die Id der Neuanlage in YNAB; `None`, wenn BB ohne YNAB wiederhergestellt hat (ohne YNAB-Ziel oder nach
    /// einem Löschen ohne YNAB, ledger-t8k2h). Dann stiftet das Ereignis keine Verknüpfung.
    NewYnabTransactionId: string option
    /// Die Ersatz-`import_id` (`replacementImportId`); `None`, wenn die Buchung keine hatte.
    NewImportId: string option
}

/// BB hat eine Ersatzbuchung an YNAB geschickt, deren neue YNAB-Id es noch nicht kennt
/// (ledger-f8bjm, ADR 0058 und 0092 Nachtrag 2026-11-12): geschrieben unter der Schreib-Sperre
/// unmittelbar vor dem POST, nur wenn die Ersatzbuchung eine `import_id` trägt. Die Ersatz-
/// `import_id` steht damit vor dem POST im Kassenbuch (ADR 0021): geht die Antwort verloren,
/// ordnet der Spiegel die Ersatzbuchung über sie der Buchung zu. Gleiche Felder für den
/// Split-Ersatz (`EntryReplacementSentToYnab`) und das Wiederherstellen (`EntryRestoreSentToYnab`).
type EntryReplacementSentPayload = {
    /// Die YNAB-Id, die die Ersatzbuchung ablöst (beim Split-Ersatz schon gelöscht, beim
    /// Wiederherstellen die beim Löschen gelöschte).
    OldYnabTransactionId: string
    /// Die Ersatz-`import_id` (`replacementImportId`), unter der die Ersatzbuchung in YNAB steht.
    NewImportId: string
}

/// Das Flag wurde in BB geändert (ADR 0056, Punkt 2), geschrieben bis ledger-p2hd0: "Lena fragen", "Rückfrage
/// zurücknehmen" und "Rückgängig" erzeugten denselben Typ. Die Absicht steht nicht im Log, nur der Übergang
/// (Alt und Neu, roh wie YNAB sie liefert). Actor `UserInBb`.
type EntryFlagChangedInBbPayload = {
    OldFlagColor: string option
    OldFlagName: string option
    NewFlagColor: string option
    NewFlagName: string option
}

/// Eine Frage an einen Nutzer (ledger-p2hd0). Der Fragende ist der Actor, der Zeitpunkt der des Ereignisses. Eine schon
/// offene Frage der Buchung ist damit ersetzt.
type EntryQuestionAskedPayload = {
    QuestionId: Guid
    AskedUserId: UserId
}

/// Die Rückfrage einer Buchung (ledger-p2hd0): Zustand der offenen Frage und zugleich die Payload von
/// `EntryQuestionReopened` („Rückgängig“ oder beim Ersetzen von der Gegenbuchung übernommen, ledger-w2gaw). Nur Ids, den Namen schlägt die Anzeige nach (Nutzer werden nie gelöscht, ADR 0121).
type EntryQuestion = {
    /// Bleibt beim „Rückgängig“ dieselbe. Eine Frage aus einem alten Lena-Flag trägt die Id der Buchung.
    QuestionId: Guid
    AskedUserId: UserId
    AskedByUserId: UserId
    AskedAt: DateTime
}

/// Das Zurückschreiben des Flags nach YNAB ist gescheitert oder war nicht möglich (ADR 0056,
/// Punkt 5 und Nachtrag). `Reason` ist der Grund für die Zeile. Die Baseline ist der Stand,
/// den YNAB vermutlich noch hat: die `Old*`-Werte der ersten gescheiterten Änderung (bei
/// weiteren Gesten mit offenem Fehlschlag bleibt die erste Baseline).
type EntryFlagWriteBackFailedPayload = {
    Reason: string
    BaselineFlagColor: string option
    BaselineFlagName: string option
}

/// Das Memo wurde in BB geändert (ADR 0062): setzen, ändern, leeren und "Rückgängig" erzeugen
/// denselben Typ. Alt und Neu sind das gespeicherte Memo (getrimmt, `None` für "kein Memo").
/// Actor `UserInBb`.
type EntryMemoChangedInBbPayload = {
    OldMemo: string option
    NewMemo: string option
}

/// Das Zurückschreiben des Memos nach YNAB ist gescheitert oder war nicht möglich (ADR 0062).
/// `Reason` ist der Grund für die Zeile. Die Baseline ist das Memo, das YNAB vermutlich noch
/// hat: der `OldMemo`-Wert der ersten gescheiterten Änderung (bei weiteren Gesten mit offenem
/// Fehlschlag bleibt die erste Baseline).
type EntryMemoWriteBackFailedPayload = {
    Reason: string
    BaselineMemo: string option
}

/// Der Payee wurde in BB geändert (ledger-fxt09, Muster ADR 0062): Ändern und "Rückgängig"
/// erzeugen denselben Typ. `OldPayee` ist der Payee davor (`None`, wenn die Buchung keinen trug),
/// `NewPayee` der getrimmte neue, `None` heißt "Payee entfernt" (ledger-pkrwd, Schema-Version 2;
/// Version 1 trug immer einen Text). Actor `UserInBb`.
type EntryPayeeChangedInBbPayload = {
    OldPayee: string option
    NewPayee: string option
}

/// Das Zurückschreiben des Payees nach YNAB ist gescheitert (ledger-fxt09, Muster ADR 0062).
/// `Reason` ist der Grund für die Zeile. Die Baseline ist der Payee, den YNAB vermutlich noch hat:
/// der `OldPayee` der ersten gescheiterten Änderung (bei weiteren Änderungen mit offenem
/// Fehlschlag bleibt die erste Baseline).
type EntryPayeeWriteBackFailedPayload = {
    Reason: string
    BaselinePayee: string option
}

/// Der Betrag wurde in BB geändert (ADR 0092, Punkt 3, ledger-m7mye): Ändern und "Rückgängig"
/// erzeugen denselben Typ. Alt und Neu tragen das Vorzeichen (Ausgabe negativ). Actor `UserInBb`.
type EntryAmountChangedInBbPayload = {
    OldAmount: Money
    NewAmount: Money
}

/// Das Zurückschreiben des Betrags nach YNAB ist gescheitert (ADR 0092, Muster ADR 0062).
/// `Reason` ist der Grund für die Zeile. Die Baseline ist der Betrag, den YNAB vermutlich noch
/// hat: der `OldAmount` der ersten gescheiterten Änderung (bei weiteren Änderungen mit offenem
/// Fehlschlag bleibt die erste Baseline).
type EntryAmountWriteBackFailedPayload = {
    Reason: string
    BaselineAmount: Money
}

/// Eine Split-Buchung wurde in YNAB ersetzt (ADR 0058, Punkt 2 und 5): DELETE und POST sind
/// gelungen, die Buchung trägt dort eine neue YNAB-Id, neue Subtransaction-Ids und eine
/// abgeleitete `import_id` (alte plus `:r<n>`). Die alte YNAB-Id gilt als abgelöst: eine
/// spätere Lösch-Beobachtung des Spiegels zu ihr setzt `Removal` nicht. Actor `UserInBb`.
type EntryReplacedInYnabPayload = {
    OldYnabTransactionId: string
    NewYnabTransactionId: string
    /// Die neue `import_id`; `None`, wenn die Buchung keine hatte.
    NewImportId: string option
}

/// Der Push einer Buchung nach YNAB ist gescheitert (ADR 0021, Punkt 2, Nachtrag
/// ledger-rynk5). `Reason` ist ein kurzer, lesbarer Satz mit der Fehlerart; der
/// Zeitpunkt ist der Ereignis-Zeitstempel. Die Buchung bleibt stehen, kein Rollback.
type EntryPushToYnabFailedPayload = { Reason: string }

/// Der fachliche Inhalt eines Ereignisses.
type LedgerEventBody =
    | EntryObservedInYnab of EntryObservedInYnabPayload
    | EntryDetailsChangeObservedInYnab of EntryDetailsChangeObservedInYnabPayload
    | EntryCategorizationChangeObservedInYnab of EntryCategorizationChangeObservedInYnabPayload
    | EntryClearedStateChangeObservedInYnab of EntryClearedStateChangeObservedInYnabPayload
    | EntryApprovalChangeObservedInYnab of EntryApprovalChangeObservedInYnabPayload
    | EntryFlagChangeObservedInYnab of EntryFlagChangeObservedInYnabPayload
    /// Die Gegenbuchung eines Uebertrags ist gefunden (ADR 0015). Beobachtung, nicht
    /// Entscheidung (ADR 0013): BB uebersetzt nur eine Fremd-Id in die eigene
    /// Buchungs-Id, festgestellt hat YNAB, dass beide Buchungen eine Bewegung sind.
    | EntryTransferCounterpartObservedInYnab of EntryTransferCounterpartObservedInYnabPayload
    /// Die Gegenbuchung einer Übertrags-Split-Zeile ist gefunden (ADR 0046). Beobachtung.
    | EntrySplitTransferCounterpartObservedInYnab of EntrySplitTransferCounterpartObservedInYnabPayload
    /// In YNAB mit einer anderen Buchung zusammengelegt, diese hier ist verdeckt (ADR 0015,
    /// Nachtrag 2026-11-13). Beobachtung, liegt auf der aufgenommenen Buchung.
    | EntryMergedIntoOtherObservedInYnab of EntryMergedIntoOtherObservedInYnabPayload
    /// In YNAB eine andere Buchung hierher zusammengelegt (ADR 0015, Nachtrag 2026-11-13).
    /// Beobachtung, liegt auf der bleibenden Buchung, nur Historie.
    | EntryMergedFromOtherObservedInYnab of EntryMergedFromOtherObservedInYnabPayload
    /// In YNAB geloescht gesehen. Nur Umschlag, keine Payload; der Zustand behaelt die
    /// Buchung und setzt `Removal` auf `DeletionObservedInYnab`.
    | EntryDeletionObservedInYnab
    | EntryImportedFromComdirect of EntryImportedFromComdirectPayload
    /// ING-Buchung beim Push angelegt (ADR 0102 Punkt 7). Entstehung, Actor `IngImport`.
    | EntryImportedFromIng of EntryImportedFromIngPayload
    | EntryCategorizedByRule of EntryCategorizedByRulePayload
    | EntryRecategorized of EntryRecategorizedPayload
    | CashExpenseAdded of CashExpenseAddedPayload
    | EntryLinkedToYnab of EntryLinkedToYnabPayload
    /// Prüfvermerk in BB geändert (ADR 0050). Entscheidung, Actor `UserInBb`.
    | EntryReviewMarkChangedInBb of EntryReviewMarkChangedInBbPayload
    /// Zurückschreiben des Prüfvermerks nach YNAB gescheitert (ADR 0050, Punkt 7).
    | EntryReviewMarkWriteBackFailed of EntryReviewMarkWriteBackFailedPayload
    /// Der offene Fehlschlag ist beendet: der Push hat Erfolg (Actor `UserInBb`) oder
    /// YNAB zeigt den BB-Stand (Actor `YnabMirror`). Kein Payload (ADR 0050, Punkt 8).
    | EntryReviewMarkWrittenBackToYnab
    /// Zurückschreiben der Kategorie nach YNAB gescheitert (ADR 0055, Punkt 4), mit
    /// Baseline.
    | EntryCategorizationWriteBackFailed of EntryCategorizationWriteBackFailedPayload
    /// Der offene Kategorie-Fehlschlag ist beendet: der Push hat Erfolg (Actor `UserInBb`)
    /// oder YNAB zeigt den BB-Stand (Actor `YnabMirror`). Kein Payload (ADR 0055, Punkt 4).
    | EntryCategorizationWrittenBackToYnab
    /// Ein Nutzer hat einen anderen gefragt (ledger-p2hd0). Entscheidung, Actor `UserInBb` ist der Fragende.
    | EntryQuestionAsked of EntryQuestionAskedPayload
    /// Die Frage mit dieser Id ist zurückgenommen. Entscheidung, Actor `UserInBb`.
    | EntryQuestionWithdrawn of questionId: Guid
    /// Der Gefragte hat die Frage mit dieser Id erledigt. Entscheidung, Actor `UserInBb`.
    | EntryQuestionResolved of questionId: Guid
    /// „Rückgängig“: eine frühere Frage gilt wieder, mit Fragendem und Zeitpunkt von damals. Der Actor hat nur das
    /// Rückgängig ausgelöst. Entscheidung, Actor `UserInBb`.
    | EntryQuestionReopened of EntryQuestion
    /// Flag in BB geändert (ADR 0056), geschrieben bis ledger-p2hd0. Entscheidung, Actor `UserInBb`.
    | EntryFlagChangedInBb of EntryFlagChangedInBbPayload
    /// Zurückschreiben des Flags nach YNAB gescheitert (ADR 0056, Punkt 5), mit Baseline.
    | EntryFlagWriteBackFailed of EntryFlagWriteBackFailedPayload
    /// Der offene Flag-Fehlschlag ist beendet: der Push hat Erfolg (Actor `UserInBb`)
    /// oder YNAB zeigt den BB-Stand (Actor `YnabMirror`). Kein Payload (ADR 0056, Punkt 5).
    | EntryFlagWrittenBackToYnab
    /// Memo in BB geändert (ADR 0062). Entscheidung, Actor `UserInBb`.
    | EntryMemoChangedInBb of EntryMemoChangedInBbPayload
    /// Zurückschreiben des Memos nach YNAB gescheitert (ADR 0062), mit Baseline.
    | EntryMemoWriteBackFailed of EntryMemoWriteBackFailedPayload
    /// Der offene Memo-Fehlschlag ist beendet: der Push hat Erfolg (Actor `UserInBb`)
    /// oder YNAB zeigt den BB-Stand (Actor `YnabMirror`). Kein Payload (ADR 0062).
    | EntryMemoWrittenBackToYnab
    /// Betrag in BB geändert (ADR 0092, ledger-m7mye). Entscheidung, Actor `UserInBb`.
    | EntryAmountChangedInBb of EntryAmountChangedInBbPayload
    /// Zurückschreiben des Betrags nach YNAB gescheitert (ADR 0092), mit Baseline.
    | EntryAmountWriteBackFailed of EntryAmountWriteBackFailedPayload
    /// Der offene Betrags-Fehlschlag ist beendet: der Push hat Erfolg (Actor `UserInBb`)
    /// oder YNAB zeigt den BB-Stand (Actor `YnabMirror`). Kein Payload (ADR 0092).
    | EntryAmountWrittenBackToYnab
    /// Payee in BB geändert (ledger-fxt09). Entscheidung, Actor `UserInBb`.
    | EntryPayeeChangedInBb of EntryPayeeChangedInBbPayload
    /// Zurückschreiben des Payees nach YNAB gescheitert (ledger-fxt09), mit Baseline.
    | EntryPayeeWriteBackFailed of EntryPayeeWriteBackFailedPayload
    /// Der offene Payee-Fehlschlag ist beendet: der Push hat Erfolg (Actor `UserInBb`)
    /// oder YNAB zeigt den BB-Stand (Actor `YnabMirror`). Kein Payload (ledger-fxt09).
    | EntryPayeeWrittenBackToYnab
    /// Eine Split-Buchung ist in YNAB gelöscht und unter neuer Id angelegt worden
    /// (ADR 0058). Stiftet die neuen Verknüpfungen (YNAB-Id, ImportId) und hält die alte
    /// YNAB-Id als abgelöst fest.
    | EntryReplacedInYnab of EntryReplacedInYnabPayload
    /// Push der Buchung nach YNAB gescheitert, Grund im Payload. Aufgelöst durch
    /// `EntryLinkedToYnab` (ADR 0021, Nachtrag ledger-rynk5).
    | EntryPushToYnabFailed of EntryPushToYnabFailedPayload
    /// Buchung in BB zum Übertrag gemacht oder Ziel gewechselt (ledger-qvjvs). Entscheidung.
    | EntryTransferTargetSetInBb of EntryTransferTargetSetInBbPayload
    /// Übertrag in BB wieder zur normalen Buchung gemacht (ledger-qvjvs). Entscheidung.
    | EntryTransferTargetClearedInBb of EntryTransferTargetClearedInBbPayload
    /// In BB erfasste Buchung mit "Rückgängig" verworfen, nachdem YNAB sie gelöscht hat
    /// (ledger-at63w). Entscheidung.
    | EntryDiscardedInBb of EntryDiscardedInBbPayload
    /// Buchung im Detail gelöscht, nachdem YNAB sie gelöscht hat (ledger-z6sya). Entscheidung.
    | EntryDeletedInBb of EntryDeletedInBbPayload
    /// Löschen mit "Rückgängig" aufgehoben, nachdem YNAB die Buchung neu angelegt hat
    /// (ledger-z6sya). Entscheidung.
    | EntryRestoredInBb of EntryRestoredInBbPayload
    /// Die Ersatzbuchung eines Split- oder Betrags-Ersatzes ist an YNAB geschickt, ihre neue Id
    /// noch unbekannt (ledger-f8bjm). Abgeschlossen durch `EntryReplacedInYnab`.
    | EntryReplacementSentToYnab of EntryReplacementSentPayload
    /// Die Neuanlage nach "Rückgängig" ist an YNAB geschickt, ihre neue Id noch unbekannt
    /// (ledger-f8bjm). Abgeschlossen durch `EntryRestoredInBb`.
    | EntryRestoreSentToYnab of EntryReplacementSentPayload
    /// YNAB hat die Ersatzbuchung eines offenen Split- oder Betrags-Ersatzes abgelehnt (400 oder
    /// 404, ledger-f8bjm): unter ihrer `import_id` steht dort nichts, der offene Ersatz endet. Der
    /// nächste Versuch nimmt die nächste Ersatz-`import_id`. Geschrieben mit dem Fehlschlag.
    /// Nur für die Art `Replace`: ein abgelehntes Wiederherstellen (`Restore`) bleibt offen, ein
    /// weiteres Rückgängig nimmt dieselbe `import_id` (ADR 0092, Nachtrag 2026-11-12). Die Buchung
    /// bleibt dabei gelöscht, und gesperrt ist nur, was eine gelöschte Buchung ohnehin nicht darf.
    | EntryReplacementRejectedByYnab of EntryReplacementSentPayload
    /// Der Abruf hält eine neue Buchung als unsicheres Duplikat zurück, kein Push nach YNAB
    /// (banking-import-d0fey, ADR 0093 Punkt 3). Entscheidung des Imports.
    | EntryHeldAsPossibleDuplicate of EntryHeldAsPossibleDuplicatePayload
    /// Roman hat eine wartende Buchung mit „Ist neu“ übernommen (ledger-r7h2w, ADR 0093 Punkt 4).
    /// Entscheidung, kein Payload; der Push nach YNAB folgt.
    | EntryConfirmedAsNewInBb
    /// Roman hat eine wartende Buchung als doppelt verworfen (ledger-r7h2w, ADR 0093 Punkt 4).
    /// Entscheidung, kein YNAB-Aufruf; sie zählt danach nirgends.
    | EntryDiscardedAsDuplicateInBb of EntryDiscardedAsDuplicateInBbPayload
    /// Roman hat das Verwerfen zurückgenommen, die Buchung wartet wieder (ledger-r7h2w, ADR 0093
    /// Punkt 4). Entscheidung, kein Payload.
    | EntryDiscardRevokedInBb
    /// BB hat die Gegenbuchung eines Übertrags selbst angelegt (ledger-g6x1m). Entstehung, Entscheidung.
    | TransferCounterpartAddedInBb of TransferCounterpartAddedInBbPayload
    /// BB hat die andere Seite eines Übertrags mit weggenommen (ledger-g6x1m). Entscheidung.
    | TransferCounterpartRemovedInBb of TransferCounterpartRemovedInBbPayload
    /// BB hat die mit weggenommene andere Seite eines Übertrags zurückgeholt (ledger-w4r8t, ohne YNAB-Ziel). Entscheidung.
    | TransferCounterpartRestoredInBb of TransferCounterpartRestoredInBbPayload
    /// BB hat die andere Seite eines Übertrags beim Zielwechsel ins neue Konto verschoben (ledger-g6x1m). Entscheidung.
    | TransferCounterpartMovedInBb of TransferCounterpartMovedInBbPayload
    /// Der Abruf hat den Umsatz als andere Seite eines Übertrags übernommen (ledger-xbgv2). Entscheidung des Imports.
    | EntryTookOverTransferCounterpartOnImport of EntryTookOverTransferCounterpartOnImportPayload
    /// Die Partnerseite zeigt nach dem Ersetzen auf den Import (ledger-xbgv2). Entscheidung des Imports.
    | TransferCounterpartReplacedOnImport of TransferCounterpartReplacedOnImportPayload
    /// Das Ersetzen beim Abruf ist zurückgenommen (ledger-xbgv2), an allen drei Buchungen. Entscheidung.
    | CounterpartTakeoverRevokedInBb of CounterpartTakeoverRevokedInBbPayload
    /// Die Verbindung zu einer Partnerseite, die ein Bankimport ist, ist gelöst (ledger-xbgv2). Entscheidung.
    | TransferCounterpartUnlinkedInBb of TransferCounterpartUnlinkedInBbPayload
    /// Eine vorhandene Buchung ist beim Setzen eines Übertrags als andere Seite verbunden (ledger-g4d0b). Entscheidung.
    | TransferCounterpartLinkedInBb of TransferCounterpartLinkedInBbPayload
    /// Bewertungsbuchung aus dem Depotbestand (ADR 0117 Punkt 5, ledger-nwd34), Entstehungs-Ereignis.
    | ValuationRecorded of ValuationRecordedPayload

// ============================================
// Umschlag
// ============================================

/// Ein Ereignis, wie es geschrieben wird: Buchungs-Id, Zeitpunkt (UTC), Actor, Inhalt.
/// Die laufende Nummer vergibt der Store beim Anhaengen, deshalb steht sie hier nicht;
/// sie gehoert zum gespeicherten Ereignis (`RecordedLedgerEvent`).
type LedgerEvent = {
    EntryId: EntryId
    OccurredAt: DateTime
    Actor: Actor
    Body: LedgerEventBody
}

/// Ein gespeichertes Ereignis: der volle Umschlag aus dem Log, inklusive laufender
/// Nummer je Buchung (ab 1), Ereignistyp-Name und Schema-Version (ADR 0013, Punkt 7).
type RecordedLedgerEvent = {
    Sequence: int
    EventType: string
    SchemaVersion: int
    Event: LedgerEvent
}

/// Der gespeicherte Typname eines Ereignisses. Einmal gespeichert, aendert ein
/// Typname nie mehr seine Bedeutung (ADR 0013, Punkt 7).
let eventTypeName (body: LedgerEventBody) : string =
    match body with
    | EntryObservedInYnab _ -> "EntryObservedInYnab"
    | EntryDetailsChangeObservedInYnab _ -> "EntryDetailsChangeObservedInYnab"
    | EntryCategorizationChangeObservedInYnab _ -> "EntryCategorizationChangeObservedInYnab"
    | EntryClearedStateChangeObservedInYnab _ -> "EntryClearedStateChangeObservedInYnab"
    | EntryApprovalChangeObservedInYnab _ -> "EntryApprovalChangeObservedInYnab"
    | EntryFlagChangeObservedInYnab _ -> "EntryFlagChangeObservedInYnab"
    | EntryTransferCounterpartObservedInYnab _ -> "EntryTransferCounterpartObservedInYnab"
    | EntrySplitTransferCounterpartObservedInYnab _ -> "EntrySplitTransferCounterpartObservedInYnab"
    | EntryMergedIntoOtherObservedInYnab _ -> "EntryMergedIntoOtherObservedInYnab"
    | EntryMergedFromOtherObservedInYnab _ -> "EntryMergedFromOtherObservedInYnab"
    | EntryDeletionObservedInYnab -> "EntryDeletionObservedInYnab"
    | EntryImportedFromComdirect _ -> "EntryImportedFromComdirect"
    | EntryImportedFromIng _ -> "EntryImportedFromIng"
    | EntryCategorizedByRule _ -> "EntryCategorizedByRule"
    | EntryRecategorized _ -> "EntryRecategorized"
    | CashExpenseAdded _ -> "CashExpenseAdded"
    | EntryLinkedToYnab _ -> "EntryLinkedToYnab"
    | EntryReviewMarkChangedInBb _ -> "EntryReviewMarkChangedInBb"
    | EntryReviewMarkWriteBackFailed _ -> "EntryReviewMarkWriteBackFailed"
    | EntryReviewMarkWrittenBackToYnab -> "EntryReviewMarkWrittenBackToYnab"
    | EntryCategorizationWriteBackFailed _ -> "EntryCategorizationWriteBackFailed"
    | EntryCategorizationWrittenBackToYnab -> "EntryCategorizationWrittenBackToYnab"
    | EntryQuestionAsked _ -> "EntryQuestionAsked"
    | EntryQuestionWithdrawn _ -> "EntryQuestionWithdrawn"
    | EntryQuestionResolved _ -> "EntryQuestionResolved"
    | EntryQuestionReopened _ -> "EntryQuestionReopened"
    | EntryFlagChangedInBb _ -> "EntryFlagChangedInBb"
    | EntryFlagWriteBackFailed _ -> "EntryFlagWriteBackFailed"
    | EntryFlagWrittenBackToYnab -> "EntryFlagWrittenBackToYnab"
    | EntryMemoChangedInBb _ -> "EntryMemoChangedInBb"
    | EntryMemoWriteBackFailed _ -> "EntryMemoWriteBackFailed"
    | EntryMemoWrittenBackToYnab -> "EntryMemoWrittenBackToYnab"
    | EntryAmountChangedInBb _ -> "EntryAmountChangedInBb"
    | EntryAmountWriteBackFailed _ -> "EntryAmountWriteBackFailed"
    | EntryAmountWrittenBackToYnab -> "EntryAmountWrittenBackToYnab"
    | EntryPayeeChangedInBb _ -> "EntryPayeeChangedInBb"
    | EntryPayeeWriteBackFailed _ -> "EntryPayeeWriteBackFailed"
    | EntryPayeeWrittenBackToYnab -> "EntryPayeeWrittenBackToYnab"
    | EntryReplacedInYnab _ -> "EntryReplacedInYnab"
    | EntryPushToYnabFailed _ -> "EntryPushToYnabFailed"
    | EntryTransferTargetSetInBb _ -> "EntryTransferTargetSetInBb"
    | EntryTransferTargetClearedInBb _ -> "EntryTransferTargetClearedInBb"
    | EntryDiscardedInBb _ -> "EntryDiscardedInBb"
    | EntryDeletedInBb _ -> "EntryDeletedInBb"
    | EntryRestoredInBb _ -> "EntryRestoredInBb"
    | EntryReplacementSentToYnab _ -> "EntryReplacementSentToYnab"
    | EntryRestoreSentToYnab _ -> "EntryRestoreSentToYnab"
    | EntryReplacementRejectedByYnab _ -> "EntryReplacementRejectedByYnab"
    | EntryHeldAsPossibleDuplicate _ -> "EntryHeldAsPossibleDuplicate"
    | EntryConfirmedAsNewInBb -> "EntryConfirmedAsNewInBb"
    | EntryDiscardedAsDuplicateInBb _ -> "EntryDiscardedAsDuplicateInBb"
    | EntryDiscardRevokedInBb -> "EntryDiscardRevokedInBb"
    | TransferCounterpartAddedInBb _ -> "TransferCounterpartAddedInBb"
    | TransferCounterpartRemovedInBb _ -> "TransferCounterpartRemovedInBb"
    | TransferCounterpartRestoredInBb _ -> "TransferCounterpartRestoredInBb"
    | TransferCounterpartMovedInBb _ -> "TransferCounterpartMovedInBb"
    | EntryTookOverTransferCounterpartOnImport _ -> "EntryTookOverTransferCounterpartOnImport"
    | TransferCounterpartReplacedOnImport _ -> "TransferCounterpartReplacedOnImport"
    | CounterpartTakeoverRevokedInBb _ -> "CounterpartTakeoverRevokedInBb"
    | TransferCounterpartUnlinkedInBb _ -> "TransferCounterpartUnlinkedInBb"
    | TransferCounterpartLinkedInBb _ -> "TransferCounterpartLinkedInBb"
    | ValuationRecorded _ -> "ValuationRecorded"

/// Der Typname der Bewertungsbuchung (`ValuationRecorded`, ledger-nwd34), aus `eventTypeName` abgeleitet wie
/// `categorySettingEventTypes`; die leere Payload wird nie gelesen.
let valuationRecordedEventType : string = eventTypeName (ValuationRecorded Unchecked.defaultof<_>)

/// Die Typnamen der Ereignisse, die Kategorie oder Splits einer Buchung setzen oder ändern
/// (ledger-v6s7c, Lesepfad „aus Bestellnummer“): das jüngste davon nennt, woher die heutige
/// Kategorie kommt. Aus `eventTypeName` abgeleitet, die Payload der Muster bleibt leer und wird
/// nie gelesen. Ein Test schickt jeden Fall durch `apply` und hält die Liste vollständig.
let categorySettingEventTypes : string list =
    [ EntryObservedInYnab Unchecked.defaultof<_>
      EntryCategorizationChangeObservedInYnab Unchecked.defaultof<_>
      EntryImportedFromComdirect Unchecked.defaultof<_>
      EntryImportedFromIng Unchecked.defaultof<_>
      CashExpenseAdded Unchecked.defaultof<_>
      EntryCategorizedByRule Unchecked.defaultof<_>
      EntryRecategorized Unchecked.defaultof<_>
      EntryTransferTargetSetInBb Unchecked.defaultof<_>
      EntryTransferTargetClearedInBb Unchecked.defaultof<_>
      // ledger-g6x1m: Entstehung der Gegenbuchung, legt wie jedes Entstehungs-Ereignis die erste Kategorisierung fest.
      TransferCounterpartAddedInBb Unchecked.defaultof<_>
      // ledger-xbgv2: das Ersetzen beim Abruf und das Lösen nehmen die Kategorie weg.
      EntryTookOverTransferCounterpartOnImport Unchecked.defaultof<_>
      TransferCounterpartUnlinkedInBb Unchecked.defaultof<_>
      // ledger-g4d0b: das Verbinden nimmt die Kategorie weg.
      TransferCounterpartLinkedInBb Unchecked.defaultof<_>
      // ledger-nwd34: die Bewertungsbuchung entsteht im Budget-Konto mit der Kategorie „Zu verteilen“.
      ValuationRecorded Unchecked.defaultof<_> ]
    |> List.map eventTypeName

/// Die Schema-Version, mit der ein Ereignis heute geschrieben wird. Aendert sich die
/// Payload-Form eines Typs, kommt eine neue Version dazu; alte gespeicherte Ereignisse
/// bleiben unangetastet lesbar (ADR 0013, Punkt 7). `EntryObservedInYnab`,
/// `EntryImportedFromComdirect` und `CashExpenseAdded` schreiben seit ADR 0032 Version 2
/// (`approved`, bei `EntryObservedInYnab` zusätzlich Flag); Version 1 bleibt lesbar.
/// `CashExpenseAdded` schreibt seit ledger-p3vq8 Version 3 (`importId`). `EntryPayeeChangedInBb`
/// schreibt seit ledger-pkrwd Version 2 (`newPayee` darf `null` sein, "Payee entfernt"). `EntryDiscardedInBb`,
/// `EntryDeletedInBb` und `EntryRestoredInBb` schreiben seit ledger-t8k2h Version 2 (YNAB-Ids dürfen `null` sein,
/// ohne YNAB-Ziel). `EntryTransferTargetSetInBb` schreibt seit ledger-g6x1m Version 2 (`counterpartEntryId`,
/// `transferPayeeId` darf `null` sein). `EntryRecategorized` schreibt seit ledger-s2f8v Version 2
/// (`splitTransferCounterparts`, darf `null` sein).
let schemaVersion (body: LedgerEventBody) : int =
    match body with
    | EntryObservedInYnab _ -> 3
    | EntryDetailsChangeObservedInYnab _ -> 1
    | EntryCategorizationChangeObservedInYnab _ -> 1
    | EntryClearedStateChangeObservedInYnab _ -> 1
    | EntryApprovalChangeObservedInYnab _ -> 1
    | EntryFlagChangeObservedInYnab _ -> 1
    | EntryTransferCounterpartObservedInYnab _ -> 1
    | EntrySplitTransferCounterpartObservedInYnab _ -> 1
    | EntryMergedIntoOtherObservedInYnab _ -> 1
    | EntryMergedFromOtherObservedInYnab _ -> 1
    | EntryDeletionObservedInYnab -> 1
    | EntryImportedFromComdirect _ -> 2
    | EntryImportedFromIng _ -> 1
    | EntryCategorizedByRule _ -> 1
    | EntryRecategorized _ -> 2
    | CashExpenseAdded _ -> 3
    | EntryLinkedToYnab _ -> 1
    | EntryReviewMarkChangedInBb _ -> 1
    | EntryReviewMarkWriteBackFailed _ -> 1
    | EntryReviewMarkWrittenBackToYnab -> 1
    | EntryCategorizationWriteBackFailed _ -> 2
    | EntryCategorizationWrittenBackToYnab -> 1
    | EntryQuestionAsked _ -> 1
    | EntryQuestionWithdrawn _ -> 1
    | EntryQuestionResolved _ -> 1
    | EntryQuestionReopened _ -> 1
    | EntryFlagChangedInBb _ -> 1
    | EntryFlagWriteBackFailed _ -> 1
    | EntryFlagWrittenBackToYnab -> 1
    | EntryMemoChangedInBb _ -> 1
    | EntryMemoWriteBackFailed _ -> 1
    | EntryMemoWrittenBackToYnab -> 1
    | EntryAmountChangedInBb _ -> 1
    | EntryAmountWriteBackFailed _ -> 1
    | EntryAmountWrittenBackToYnab -> 1
    | EntryPayeeChangedInBb _ -> 2
    | EntryPayeeWriteBackFailed _ -> 1
    | EntryPayeeWrittenBackToYnab -> 1
    | EntryReplacedInYnab _ -> 1
    | EntryPushToYnabFailed _ -> 1
    | EntryTransferTargetSetInBb _ -> 3
    | EntryTransferTargetClearedInBb _ -> 2
    | EntryDiscardedInBb _ -> 2
    | EntryDeletedInBb _ -> 3
    | EntryRestoredInBb _ -> 2
    | EntryReplacementSentToYnab _ -> 1
    | EntryRestoreSentToYnab _ -> 1
    | EntryReplacementRejectedByYnab _ -> 1
    | EntryHeldAsPossibleDuplicate _ -> 1
    | EntryConfirmedAsNewInBb -> 1
    | EntryDiscardedAsDuplicateInBb _ -> 1
    | EntryDiscardRevokedInBb -> 1
    | TransferCounterpartAddedInBb _ -> 2
    | TransferCounterpartRemovedInBb _ -> 1
    | TransferCounterpartRestoredInBb _ -> 1
    | TransferCounterpartMovedInBb _ -> 1
    | EntryTookOverTransferCounterpartOnImport _ -> 2
    | TransferCounterpartReplacedOnImport _ -> 1
    | CounterpartTakeoverRevokedInBb _ -> 1
    | TransferCounterpartUnlinkedInBb _ -> 2
    | TransferCounterpartLinkedInBb _ -> 2
    | ValuationRecorded _ -> 1

// ============================================
// JSON-Codecs
// ============================================
// Payload als JSON-Text (ADR 0013, Punkt 8). Handgeschriebene Codecs statt
// Auto-Codecs, damit die gespeicherte Form stabil bleibt und beim Versionswechsel
// bewusst erweitert wird.

module Codec =

    /// Zeitpunkte als ISO-8601-Roundtrip-Text. Bewusst nicht `Encode.datetime` /
    /// `Decode.datetimeUtc`: das Paar verschiebt einen Zeitpunkt ohne Zeitzone um den
    /// lokalen Offset, womit ein Replay andere Ticks liefern wuerde als die
    /// Zustandstabelle. "o" plus `RoundtripKind` ist tickgenau.
    let encodeDate (d: DateTime) =
        Encode.string (d.ToString("o", CultureInfo.InvariantCulture))

    let decodeDate : Decoder<DateTime> =
        Decode.string
        |> Decode.andThen (fun s ->
            match DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) with
            | true, d -> Decode.succeed d
            | false, _ -> Decode.fail $"Kein ISO-8601-Zeitpunkt: {s}")

    let encodeMoney (m: Money) =
        Encode.object [
            "amount", Encode.decimal m.Amount
            "currency", Encode.string m.Currency
        ]

    let decodeMoney : Decoder<Money> =
        Decode.object (fun get -> {
            Amount = get.Required.Field "amount" Decode.decimal
            Currency = get.Required.Field "currency" Decode.string
        })

    let encodeClearedState (c: ClearedState) =
        match c with
        | Uncleared -> Encode.string "Uncleared"
        | Cleared -> Encode.string "Cleared"
        | Reconciled -> Encode.string "Reconciled"

    let decodeClearedState : Decoder<ClearedState> =
        Decode.string
        |> Decode.andThen (function
            | "Uncleared" -> Decode.succeed Uncleared
            | "Cleared" -> Decode.succeed Cleared
            | "Reconciled" -> Decode.succeed Reconciled
            | other -> Decode.fail $"Unbekannter Cleared-Status: {other}")

    let encodeCategory (c: CategoryRef) =
        let (YnabCategoryId id) = c.CategoryId
        Encode.object [
            "categoryId", Encode.guid id
            "categoryName", Encode.string c.CategoryName
        ]

    let decodeCategory : Decoder<CategoryRef> =
        Decode.object (fun get -> {
            CategoryId = get.Required.Field "categoryId" Decode.guid |> YnabCategoryId
            CategoryName = get.Required.Field "categoryName" Decode.string
        })

    /// Ein Übertragsziel alter Schema-Versionen (ADR 0118 Punkt 2): die gespeicherte YNAB-Konto-Id, beim Lesen über
    /// `resolve` zum Kassenbuch-Konto aufgelöst. Ohne Abbildung scheitert das Lesen mit der YNAB-Konto-Id in der
    /// Meldung, nie mit einem stillen Ersatz.
    let ynabTargetVia (resolve: YnabAccountResolution) : Decoder<LedgerAccountId> =
        Decode.guid
        |> Decode.andThen (fun id ->
            match resolve (YnabAccountId id) with
            | Some account -> Decode.succeed account
            | None -> Decode.fail $"Das YNAB-Konto {id} hat kein Kassenbuch-Konto (ADR 0118)")

    let encodeSplitTarget (t: SplitTarget) =
        match t with
        | ToCategory (YnabCategoryId id, name) ->
            Encode.object [
                "kind", Encode.string "category"
                "categoryId", Encode.guid id
                "categoryName", Encode.string name
            ]
        | ToTransfer (LedgerAccountId id, name) ->
            // ADR 0118 Punkt 6: eigener Diskriminator für das Kassenbuch-Konto; `transfer` trug die YNAB-Konto-Id.
            Encode.object [
                "kind", Encode.string "ledgerTransfer"
                "accountId", Encode.guid id
                "accountName", Encode.string name
            ]
        | Uncategorized ->
            // Eine unkategorisierte Split-Zeile, wie YNAB sie kennt. Eigener
            // Diskriminator statt einer leeren Kategorie: die Zeile bedeutet
            // "ohne Ziel", nicht "Ziel unbekannt".
            Encode.object [ "kind", Encode.string "uncategorized" ]

    /// `resolve` löst das Ziel der alten Form `transfer` auf (YNAB-Konto-Id, ADR 0118 Punkt 2 und 6); ohne Abbildung
    /// scheitert das Lesen. `ledgerTransfer` trägt das Kassenbuch-Konto und fragt die Abbildung nie.
    let decodeSplitTarget (resolve: YnabAccountResolution) : Decoder<SplitTarget> =
        Decode.field "kind" Decode.string
        |> Decode.andThen (function
            | "category" ->
                Decode.object (fun get ->
                    ToCategory (
                        get.Required.Field "categoryId" Decode.guid |> YnabCategoryId,
                        get.Required.Field "categoryName" Decode.string))
            | "ledgerTransfer" ->
                Decode.object (fun get ->
                    ToTransfer (
                        get.Required.Field "accountId" Decode.guid |> LedgerAccountId,
                        get.Required.Field "accountName" Decode.string))
            | "transfer" ->
                Decode.object (fun get ->
                    ToTransfer (
                        get.Required.Field "accountId" (ynabTargetVia resolve),
                        get.Required.Field "accountName" Decode.string))
            | "uncategorized" -> Decode.succeed Uncategorized
            | other -> Decode.fail $"Unbekanntes Split-Ziel: {other}")

    let encodeSplit (s: TransactionSplit) =
        Encode.object [
            "target", encodeSplitTarget s.Target
            "amount", encodeMoney s.Amount
            "memo", (match s.Memo with Some m -> Encode.string m | None -> Encode.nil)
        ]

    let decodeSplit (resolve: YnabAccountResolution) : Decoder<TransactionSplit> =
        Decode.object (fun get -> {
            Target = get.Required.Field "target" (decodeSplitTarget resolve)
            Amount = get.Required.Field "amount" decodeMoney
            Memo = get.Optional.Field "memo" Decode.string
        })

    let encodeSplits (splits: TransactionSplit list) =
        splits |> List.map encodeSplit |> Encode.list

    let decodeSplits (resolve: YnabAccountResolution) : Decoder<TransactionSplit list> = Decode.list (decodeSplit resolve)

    let private encodeOption (encoder: 'T -> JsonValue) (value: 'T option) =
        match value with
        | Some v -> encoder v
        | None -> Encode.nil

    let private encodeOptionalString = encodeOption Encode.string

    let private encodeEntryId (EntryId id) = Encode.guid id
    let private decodeEntryId : Decoder<EntryId> = Decode.guid |> Decode.map EntryId
    let private encodeAccountId (LedgerAccountId id) = Encode.guid id
    let private decodeAccountId = Decode.guid |> Decode.map LedgerAccountId

    // --- Payloads ---

    let encodeObserved (p: EntryObservedInYnabPayload) =
        Encode.object [
            "accountId", encodeAccountId p.AccountId
            "ynabTransactionId", Encode.string p.YnabTransactionId
            "importId", encodeOptionalString p.ImportId
            "date", encodeDate p.Date
            "amount", encodeMoney p.Amount
            "payee", encodeOptionalString p.Payee
            "memo", encodeOptionalString p.Memo
            "category", encodeOption encodeCategory p.Category
            "splits", encodeSplits p.Splits
            "cleared", encodeClearedState p.Cleared
            "transferAccountId", encodeOption encodeAccountId p.TransferAccountId
            "transferYnabTransactionId", encodeOptionalString p.TransferYnabTransactionId
            "approved", Encode.bool p.Approved
            "flagColor", encodeOptionalString p.FlagColor
            "flagName", encodeOptionalString p.FlagName
        ]

    /// Schema-Version 2 (ADR 0032) und 3 (ADR 0118): mit `approved`/`flagColor`/`flagName`; sie unterscheiden sich nur
    /// im Übertragsziel (`target`).
    let private decodeObservedWith (resolve: YnabAccountResolution) (target: Decoder<LedgerAccountId>) : Decoder<EntryObservedInYnabPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            YnabTransactionId = get.Required.Field "ynabTransactionId" Decode.string
            ImportId = get.Optional.Field "importId" Decode.string
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Category = get.Optional.Field "category" decodeCategory
            Splits = get.Optional.Field "splits" (decodeSplits resolve) |> Option.defaultValue []
            Cleared = get.Required.Field "cleared" decodeClearedState
            TransferAccountId = get.Optional.Field "transferAccountId" target
            TransferYnabTransactionId =
                get.Optional.Field "transferYnabTransactionId" Decode.string
            Approved = get.Required.Field "approved" Decode.bool
            FlagColor = get.Optional.Field "flagColor" Decode.string
            FlagName = get.Optional.Field "flagName" Decode.string
        })

    /// Schema-Version 3 (ADR 0118): das Übertragsziel als Kassenbuch-Konto.
    let decodeObserved (resolve: YnabAccountResolution) : Decoder<EntryObservedInYnabPayload> =
        decodeObservedWith resolve decodeAccountId

    /// Schema-Version 2 (ADR 0032): das Übertragsziel als YNAB-Konto-Id, aufgelöst über `resolve`.
    let decodeObservedV2 (resolve: YnabAccountResolution) : Decoder<EntryObservedInYnabPayload> =
        decodeObservedWith resolve (ynabTargetVia resolve)

    /// Schema-Version 1 (ADR 0032, Punkt 3): ohne `approved`/`flagColor`/`flagName`.
    /// Ein Bestandsereignis in dieser Form gilt beim Lesen als genehmigt, ohne Flag. Das Übertragsziel ist die
    /// YNAB-Konto-Id, aufgelöst über `resolve` (ADR 0118).
    let decodeObservedV1 (resolve: YnabAccountResolution) : Decoder<EntryObservedInYnabPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            YnabTransactionId = get.Required.Field "ynabTransactionId" Decode.string
            ImportId = get.Optional.Field "importId" Decode.string
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Category = get.Optional.Field "category" decodeCategory
            Splits = get.Optional.Field "splits" (decodeSplits resolve) |> Option.defaultValue []
            Cleared = get.Required.Field "cleared" decodeClearedState
            TransferAccountId = get.Optional.Field "transferAccountId" (ynabTargetVia resolve)
            TransferYnabTransactionId =
                get.Optional.Field "transferYnabTransactionId" Decode.string
            Approved = true
            FlagColor = None
            FlagName = None
        })

    let encodeDetailsChange (p: EntryDetailsChangeObservedInYnabPayload) =
        Encode.object [
            "oldDate", encodeDate p.OldDate
            "newDate", encodeDate p.NewDate
            "oldAmount", encodeMoney p.OldAmount
            "newAmount", encodeMoney p.NewAmount
            "oldPayee", encodeOptionalString p.OldPayee
            "newPayee", encodeOptionalString p.NewPayee
            "oldMemo", encodeOptionalString p.OldMemo
            "newMemo", encodeOptionalString p.NewMemo
            "oldAccountId", encodeAccountId p.OldAccountId
            "newAccountId", encodeAccountId p.NewAccountId
        ]

    let decodeDetailsChange : Decoder<EntryDetailsChangeObservedInYnabPayload> =
        Decode.object (fun get -> {
            OldDate = get.Required.Field "oldDate" decodeDate
            NewDate = get.Required.Field "newDate" decodeDate
            OldAmount = get.Required.Field "oldAmount" decodeMoney
            NewAmount = get.Required.Field "newAmount" decodeMoney
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            NewPayee = get.Optional.Field "newPayee" Decode.string
            OldMemo = get.Optional.Field "oldMemo" Decode.string
            NewMemo = get.Optional.Field "newMemo" Decode.string
            OldAccountId = get.Required.Field "oldAccountId" decodeAccountId
            NewAccountId = get.Required.Field "newAccountId" decodeAccountId
        })

    let encodeCategorizationChange (p: EntryCategorizationChangeObservedInYnabPayload) =
        Encode.object [
            "oldCategory", encodeOption encodeCategory p.OldCategory
            "newCategory", encodeOption encodeCategory p.NewCategory
            "oldSplits", encodeSplits p.OldSplits
            "newSplits", encodeSplits p.NewSplits
        ]

    let decodeCategorizationChange (resolve: YnabAccountResolution) : Decoder<EntryCategorizationChangeObservedInYnabPayload> =
        Decode.object (fun get -> {
            OldCategory = get.Optional.Field "oldCategory" decodeCategory
            NewCategory = get.Optional.Field "newCategory" decodeCategory
            OldSplits = get.Optional.Field "oldSplits" (decodeSplits resolve) |> Option.defaultValue []
            NewSplits = get.Optional.Field "newSplits" (decodeSplits resolve) |> Option.defaultValue []
        })

    let encodeClearedChange (p: EntryClearedStateChangeObservedInYnabPayload) =
        Encode.object [
            "oldCleared", encodeClearedState p.OldCleared
            "newCleared", encodeClearedState p.NewCleared
        ]

    let decodeClearedChange : Decoder<EntryClearedStateChangeObservedInYnabPayload> =
        Decode.object (fun get -> {
            OldCleared = get.Required.Field "oldCleared" decodeClearedState
            NewCleared = get.Required.Field "newCleared" decodeClearedState
        })

    let encodeApprovalChange (p: EntryApprovalChangeObservedInYnabPayload) =
        Encode.object [
            "oldApproved", Encode.bool p.OldApproved
            "newApproved", Encode.bool p.NewApproved
        ]

    let decodeApprovalChange : Decoder<EntryApprovalChangeObservedInYnabPayload> =
        Decode.object (fun get -> {
            OldApproved = get.Required.Field "oldApproved" Decode.bool
            NewApproved = get.Required.Field "newApproved" Decode.bool
        })

    let encodeFlagChange (p: EntryFlagChangeObservedInYnabPayload) =
        Encode.object [
            "oldFlagColor", encodeOptionalString p.OldFlagColor
            "oldFlagName", encodeOptionalString p.OldFlagName
            "newFlagColor", encodeOptionalString p.NewFlagColor
            "newFlagName", encodeOptionalString p.NewFlagName
        ]

    let decodeFlagChange : Decoder<EntryFlagChangeObservedInYnabPayload> =
        Decode.object (fun get -> {
            OldFlagColor = get.Optional.Field "oldFlagColor" Decode.string
            OldFlagName = get.Optional.Field "oldFlagName" Decode.string
            NewFlagColor = get.Optional.Field "newFlagColor" Decode.string
            NewFlagName = get.Optional.Field "newFlagName" Decode.string
        })

    let encodeTransferCounterpart (p: EntryTransferCounterpartObservedInYnabPayload) =
        Encode.object [
            "counterpartEntryId", encodeEntryId p.CounterpartEntryId
            "counterpartYnabTransactionId", Encode.string p.CounterpartYnabTransactionId
        ]

    let decodeTransferCounterpart : Decoder<EntryTransferCounterpartObservedInYnabPayload> =
        Decode.object (fun get -> {
            CounterpartEntryId = get.Required.Field "counterpartEntryId" decodeEntryId
            CounterpartYnabTransactionId = get.Required.Field "counterpartYnabTransactionId" Decode.string
        })

    let encodeSplitTransferCounterpart (p: EntrySplitTransferCounterpartObservedInYnabPayload) =
        Encode.object [
            "ynabSubtransactionId", Encode.string p.YnabSubtransactionId
            "counterpartEntryId", encodeEntryId p.CounterpartEntryId
            "counterpartYnabTransactionId", Encode.string p.CounterpartYnabTransactionId
            "splitAmount", encodeMoney p.SplitAmount
        ]

    let decodeSplitTransferCounterpart : Decoder<EntrySplitTransferCounterpartObservedInYnabPayload> =
        Decode.object (fun get -> {
            YnabSubtransactionId = get.Required.Field "ynabSubtransactionId" Decode.string
            CounterpartEntryId = get.Required.Field "counterpartEntryId" decodeEntryId
            CounterpartYnabTransactionId = get.Required.Field "counterpartYnabTransactionId" Decode.string
            SplitAmount = get.Required.Field "splitAmount" decodeMoney
        })

    let encodeMergedIntoOther (p: EntryMergedIntoOtherObservedInYnabPayload) =
        Encode.object [
            "survivorEntryId", encodeEntryId p.SurvivorEntryId
            "survivorYnabTransactionId", Encode.string p.SurvivorYnabTransactionId
            "absorbedYnabTransactionId", Encode.string p.AbsorbedYnabTransactionId
            "survivorPayee", encodeOptionalString p.SurvivorPayee
            "survivorDate", encodeDate p.SurvivorDate
        ]

    let decodeMergedIntoOther : Decoder<EntryMergedIntoOtherObservedInYnabPayload> =
        Decode.object (fun get -> {
            SurvivorEntryId = get.Required.Field "survivorEntryId" decodeEntryId
            SurvivorYnabTransactionId = get.Required.Field "survivorYnabTransactionId" Decode.string
            AbsorbedYnabTransactionId = get.Required.Field "absorbedYnabTransactionId" Decode.string
            SurvivorPayee = get.Optional.Field "survivorPayee" Decode.string
            SurvivorDate = get.Required.Field "survivorDate" decodeDate
        })

    let encodeMergedFromOther (p: EntryMergedFromOtherObservedInYnabPayload) =
        Encode.object [
            "absorbedEntryId", encodeEntryId p.AbsorbedEntryId
            "absorbedYnabTransactionId", Encode.string p.AbsorbedYnabTransactionId
            "absorbedComdirectReference", encodeOptionalString p.AbsorbedComdirectReference
            "absorbedPayee", encodeOptionalString p.AbsorbedPayee
            "absorbedDate", encodeDate p.AbsorbedDate
            "absorbedAmount", encodeMoney p.AbsorbedAmount
        ]

    let decodeMergedFromOther : Decoder<EntryMergedFromOtherObservedInYnabPayload> =
        Decode.object (fun get -> {
            AbsorbedEntryId = get.Required.Field "absorbedEntryId" decodeEntryId
            AbsorbedYnabTransactionId = get.Required.Field "absorbedYnabTransactionId" Decode.string
            AbsorbedComdirectReference = get.Optional.Field "absorbedComdirectReference" Decode.string
            AbsorbedPayee = get.Optional.Field "absorbedPayee" Decode.string
            AbsorbedDate = get.Required.Field "absorbedDate" decodeDate
            AbsorbedAmount = get.Required.Field "absorbedAmount" decodeMoney
        })

    let encodeImportedFromComdirect (p: EntryImportedFromComdirectPayload) =
        Encode.object [
            "accountId", encodeAccountId p.AccountId
            "importId", Encode.string p.ImportId
            "comdirectReference", Encode.string p.ComdirectReference
            "date", encodeDate p.Date
            "amount", encodeMoney p.Amount
            "payee", encodeOptionalString p.Payee
            "memo", encodeOptionalString p.Memo
            "cleared", encodeClearedState p.Cleared
            "approved", Encode.bool p.Approved
            // Nur bei einer Rückfrage Lena; ohne Flag fehlen die Schlüssel, die
            // gespeicherte Form bleibt wie vor ynab-sync-d9e51.
            match p.FlagColor with
            | Some color -> "flagColor", Encode.string color
            | None -> ()
            match p.FlagName with
            | Some name -> "flagName", Encode.string name
            | None -> ()
        ]

    /// Schema-Version 2 (ADR 0032): mit `approved`.
    let decodeImportedFromComdirect : Decoder<EntryImportedFromComdirectPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            ImportId = get.Required.Field "importId" Decode.string
            ComdirectReference = get.Required.Field "comdirectReference" Decode.string
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = get.Required.Field "approved" Decode.bool
            FlagColor = get.Optional.Field "flagColor" Decode.string
            FlagName = get.Optional.Field "flagName" Decode.string
        })

    /// Schema-Version 1: ohne `approved`. Gilt beim Lesen als genehmigt (ADR 0032).
    let decodeImportedFromComdirectV1 : Decoder<EntryImportedFromComdirectPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            ImportId = get.Required.Field "importId" Decode.string
            ComdirectReference = get.Required.Field "comdirectReference" Decode.string
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = true
            FlagColor = None
            FlagName = None
        })

    let encodeImportedFromIng (p: EntryImportedFromIngPayload) =
        Encode.object [
            "accountId", encodeAccountId p.AccountId
            "importId", Encode.string p.ImportId
            "date", encodeDate p.Date
            "amount", encodeMoney p.Amount
            "payee", encodeOptionalString p.Payee
            "memo", encodeOptionalString p.Memo
            "cleared", encodeClearedState p.Cleared
            "approved", Encode.bool p.Approved
        ]

    /// Schema-Version 1 (ledger-jebte).
    let decodeImportedFromIng : Decoder<EntryImportedFromIngPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            ImportId = get.Required.Field "importId" Decode.string
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = get.Required.Field "approved" Decode.bool
        })

    let encodeCategorizedByRule (p: EntryCategorizedByRulePayload) =
        Encode.object [
            "ruleName", Encode.string p.RuleName
            "category", encodeOption encodeCategory p.Category
            "splits", encodeSplits p.Splits
            "payeeOverride", encodeOptionalString p.PayeeOverride
        ]

    let decodeCategorizedByRule (resolve: YnabAccountResolution) : Decoder<EntryCategorizedByRulePayload> =
        Decode.object (fun get -> {
            RuleName = get.Required.Field "ruleName" Decode.string
            Category = get.Optional.Field "category" decodeCategory
            Splits = get.Optional.Field "splits" (decodeSplits resolve) |> Option.defaultValue []
            PayeeOverride = get.Optional.Field "payeeOverride" Decode.string
        })

    /// Die Zuordnung Schlüssel zu Gegenbuchung als Liste `{ key, counterpartEntryId }` (ledger-s2f8v).
    let private encodeSplitCounterparts (counterparts: Map<string, EntryId>) =
        counterparts
        |> Map.toList
        |> List.map (fun (key, counterpart) ->
            Encode.object [ "key", Encode.string key; "counterpartEntryId", encodeEntryId counterpart ])
        |> Encode.list

    let private decodeSplitCounterparts : Decoder<Map<string, EntryId>> =
        Decode.list (
            Decode.object (fun get ->
                get.Required.Field "key" Decode.string, get.Required.Field "counterpartEntryId" decodeEntryId))
        |> Decode.map Map.ofList

    let encodeRecategorized (p: EntryRecategorizedPayload) =
        Encode.object [
            "oldCategory", encodeOption encodeCategory p.OldCategory
            "newCategory", encodeOption encodeCategory p.NewCategory
            "oldSplits", encodeSplits p.OldSplits
            "newSplits", encodeSplits p.NewSplits
            "oldPayee", encodeOptionalString p.OldPayee
            "newPayee", encodeOptionalString p.NewPayee
            "splitTransferCounterparts", encodeOption encodeSplitCounterparts p.SplitTransferCounterparts
        ]

    /// Version 2 (ledger-s2f8v): die Zuordnung der Gegenbuchungen darf fehlen oder `null` sein (`None`).
    let decodeRecategorized (resolve: YnabAccountResolution) : Decoder<EntryRecategorizedPayload> =
        Decode.object (fun get -> {
            OldCategory = get.Optional.Field "oldCategory" decodeCategory
            NewCategory = get.Optional.Field "newCategory" decodeCategory
            OldSplits = get.Optional.Field "oldSplits" (decodeSplits resolve) |> Option.defaultValue []
            NewSplits = get.Optional.Field "newSplits" (decodeSplits resolve) |> Option.defaultValue []
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            NewPayee = get.Optional.Field "newPayee" Decode.string
            SplitTransferCounterparts = get.Optional.Field "splitTransferCounterparts" decodeSplitCounterparts
        })

    /// Version 1: es gab keine Zuordnung im Ereignis, sie bleibt stehen.
    let decodeRecategorizedV1 (resolve: YnabAccountResolution) : Decoder<EntryRecategorizedPayload> =
        decodeRecategorized resolve |> Decode.map (fun p -> { p with SplitTransferCounterparts = None })

    let encodeCashExpenseAdded (p: CashExpenseAddedPayload) =
        Encode.object [
            "accountId", encodeAccountId p.AccountId
            "date", encodeDate p.Date
            "amount", encodeMoney p.Amount
            "payee", encodeOptionalString p.Payee
            "memo", encodeOptionalString p.Memo
            "category", encodeOption encodeCategory p.Category
            "cleared", encodeClearedState p.Cleared
            "approved", Encode.bool p.Approved
            "importId", encodeOptionalString p.ImportId
        ]

    /// Schema-Version 3 (ledger-p3vq8): mit `importId`.
    let decodeCashExpenseAdded : Decoder<CashExpenseAddedPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Category = get.Optional.Field "category" decodeCategory
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = get.Required.Field "approved" Decode.bool
            ImportId = get.Optional.Field "importId" Decode.string
        })

    /// Schema-Version 2 (ADR 0032): mit `approved`, ohne `importId`.
    let decodeCashExpenseAddedV2 : Decoder<CashExpenseAddedPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Category = get.Optional.Field "category" decodeCategory
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = get.Required.Field "approved" Decode.bool
            ImportId = None
        })

    /// Schema-Version 1: ohne `approved`. Gilt beim Lesen als genehmigt (ADR 0032).
    let decodeCashExpenseAddedV1 : Decoder<CashExpenseAddedPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Category = get.Optional.Field "category" decodeCategory
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = true
            ImportId = None
        })

    let encodeLinkedToYnab (p: EntryLinkedToYnabPayload) =
        Encode.object [ "ynabTransactionId", Encode.string p.YnabTransactionId ]

    let decodeLinkedToYnab : Decoder<EntryLinkedToYnabPayload> =
        Decode.object (fun get -> {
            YnabTransactionId = get.Required.Field "ynabTransactionId" Decode.string
        })

    let encodeReviewMarkChanged (p: EntryReviewMarkChangedInBbPayload) =
        Encode.object [
            "oldApproved", Encode.bool p.OldApproved
            "newApproved", Encode.bool p.NewApproved
            "oldCleared", encodeClearedState p.OldCleared
            "newCleared", encodeClearedState p.NewCleared
        ]

    let decodeReviewMarkChanged : Decoder<EntryReviewMarkChangedInBbPayload> =
        Decode.object (fun get -> {
            OldApproved = get.Required.Field "oldApproved" Decode.bool
            NewApproved = get.Required.Field "newApproved" Decode.bool
            OldCleared = get.Required.Field "oldCleared" decodeClearedState
            NewCleared = get.Required.Field "newCleared" decodeClearedState
        })

    let encodeReviewMarkWriteBackFailed (p: EntryReviewMarkWriteBackFailedPayload) =
        Encode.object [ "reason", Encode.string p.Reason ]

    let decodeReviewMarkWriteBackFailed : Decoder<EntryReviewMarkWriteBackFailedPayload> =
        Decode.object (fun get -> { Reason = get.Required.Field "reason" Decode.string })

    let encodeCategorizationWriteBackFailed (p: EntryCategorizationWriteBackFailedPayload) =
        Encode.object [
            "reason", Encode.string p.Reason
            "baselineCategory", encodeOption encodeCategory p.BaselineCategory
            "baselineSplits", encodeSplits p.BaselineSplits
            match p.YnabDeletedTransactionId with
            | Some id -> "ynabDeletedTransactionId", Encode.string id
            | None -> ()
            match p.BaselineTransferAccountId with
            | Some account -> "baselineTransferAccountId", encodeAccountId account
            | None -> ()
        ]

    /// Version 1 und 2 unterscheiden sich nur im Übertragsziel (`target`, ADR 0118).
    let private decodeCategorizationWriteBackFailedWith
        (resolve: YnabAccountResolution)
        (target: Decoder<LedgerAccountId>)
        : Decoder<EntryCategorizationWriteBackFailedPayload> =
        Decode.object (fun get -> {
            Reason = get.Required.Field "reason" Decode.string
            BaselineCategory = get.Optional.Field "baselineCategory" decodeCategory
            BaselineSplits = get.Optional.Field "baselineSplits" (decodeSplits resolve) |> Option.defaultValue []
            YnabDeletedTransactionId = get.Optional.Field "ynabDeletedTransactionId" Decode.string
            BaselineTransferAccountId = get.Optional.Field "baselineTransferAccountId" target
        })

    /// Version 2 (ADR 0118): das Übertragsziel als Kassenbuch-Konto. Auch die Form der Spalte
    /// `ledger_entries.categorization_write_back_failure`, seit der Umschlüsselung beim Start.
    let decodeCategorizationWriteBackFailed (resolve: YnabAccountResolution) : Decoder<EntryCategorizationWriteBackFailedPayload> =
        decodeCategorizationWriteBackFailedWith resolve decodeAccountId

    /// Version 1 (ledger-qvjvs): das Übertragsziel als YNAB-Konto-Id, aufgelöst über `resolve`.
    let decodeCategorizationWriteBackFailedV1 (resolve: YnabAccountResolution) : Decoder<EntryCategorizationWriteBackFailedPayload> =
        decodeCategorizationWriteBackFailedWith resolve (ynabTargetVia resolve)

    let encodeTransferTargetSetInBb (p: EntryTransferTargetSetInBbPayload) =
        Encode.object [
            "oldCategory", encodeOption encodeCategory p.OldCategory
            "oldPayee", encodeOptionalString p.OldPayee
            "oldTransferAccountId", encodeOption encodeAccountId p.OldTransferAccountId
            "newTransferAccountId", encodeAccountId p.NewTransferAccountId
            "newTransferAccountName", Encode.string p.NewTransferAccountName
            "transferPayeeId", encodeOptionalString p.TransferPayeeId
            "newPayee", encodeOptionalString p.NewPayee
            "counterpartEntryId", encodeOption encodeEntryId p.CounterpartEntryId
        ]

    /// Version 1 (ledger-qvjvs): die Übertrags-Payee ist immer ein Text, eine Gegenbuchung in BB gab es nicht. Die Ziele
    /// sind YNAB-Konto-Ids, aufgelöst über `resolve` (ADR 0118).
    let decodeTransferTargetSetInBbV1 (resolve: YnabAccountResolution) : Decoder<EntryTransferTargetSetInBbPayload> =
        Decode.object (fun get -> {
            OldCategory = get.Optional.Field "oldCategory" decodeCategory
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            OldTransferAccountId = get.Optional.Field "oldTransferAccountId" (ynabTargetVia resolve)
            NewTransferAccountId = get.Required.Field "newTransferAccountId" (ynabTargetVia resolve)
            NewTransferAccountName = get.Required.Field "newTransferAccountName" Decode.string
            TransferPayeeId = Some (get.Required.Field "transferPayeeId" Decode.string)
            NewPayee = get.Optional.Field "newPayee" Decode.string
            CounterpartEntryId = None
        })

    /// Version 2 (ledger-g6x1m): Übertrags-Payee und andere Seite dürfen `null` sein. Version 3 (ADR 0118) hat dieselbe
    /// Form mit Kassenbuch-Konten als Zielen (`target`).
    let private decodeTransferTargetSetInBbWith (target: Decoder<LedgerAccountId>) : Decoder<EntryTransferTargetSetInBbPayload> =
        Decode.object (fun get -> {
            OldCategory = get.Optional.Field "oldCategory" decodeCategory
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            OldTransferAccountId = get.Optional.Field "oldTransferAccountId" target
            NewTransferAccountId = get.Required.Field "newTransferAccountId" target
            NewTransferAccountName = get.Required.Field "newTransferAccountName" Decode.string
            TransferPayeeId = get.Optional.Field "transferPayeeId" Decode.string
            NewPayee = get.Optional.Field "newPayee" Decode.string
            CounterpartEntryId = get.Optional.Field "counterpartEntryId" decodeEntryId
        })

    /// Version 2 (ledger-g6x1m): die Ziele als YNAB-Konto-Ids, aufgelöst über `resolve`.
    let decodeTransferTargetSetInBbV2 (resolve: YnabAccountResolution) : Decoder<EntryTransferTargetSetInBbPayload> =
        decodeTransferTargetSetInBbWith (ynabTargetVia resolve)

    /// Version 3 (ADR 0118): die Ziele als Kassenbuch-Konten.
    let decodeTransferTargetSetInBb : Decoder<EntryTransferTargetSetInBbPayload> =
        decodeTransferTargetSetInBbWith decodeAccountId

    let private encodeRemovalReason (reason: TransferCounterpartRemovalReason) =
        match reason with
        | PartnerDeleted -> "PartnerDeleted"
        | PartnerDiscarded -> "PartnerDiscarded"
        | TransferCleared -> "TransferCleared"
        | ReplacedByImport -> "ReplacedByImport"
        |> Encode.string

    let private decodeRemovalReason : Decoder<TransferCounterpartRemovalReason> =
        Decode.string
        |> Decode.andThen (fun text ->
            match text with
            | "PartnerDeleted" -> Decode.succeed PartnerDeleted
            | "PartnerDiscarded" -> Decode.succeed PartnerDiscarded
            | "TransferCleared" -> Decode.succeed TransferCleared
            | "ReplacedByImport" -> Decode.succeed ReplacedByImport
            | other -> Decode.fail $"Unbekannter Grund für das Wegnehmen: {other}")

    let encodeCounterpartAddedInBb (p: TransferCounterpartAddedInBbPayload) =
        Encode.object [
            "accountId", encodeAccountId p.AccountId
            "partnerEntryId", encodeEntryId p.PartnerEntryId
            "partnerAccountId", encodeOption encodeAccountId p.PartnerAccountId
            "partnerAccountName", Encode.string p.PartnerAccountName
            "date", encodeDate p.Date
            "amount", encodeMoney p.Amount
            "payee", encodeOptionalString p.Payee
            "memo", encodeOptionalString p.Memo
            "cleared", encodeClearedState p.Cleared
            "approved", Encode.bool p.Approved
        ]

    /// Version 1 (`partnerYnabAccountId`, YNAB-Konto-Id) und 2 (`partnerAccountId`, Kassenbuch-Konto, ADR 0118)
    /// unterscheiden sich nur im Konto der Partnerseite.
    let private decodeCounterpartAddedInBbWith
        (partnerField: string)
        (target: Decoder<LedgerAccountId>)
        : Decoder<TransferCounterpartAddedInBbPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId
            PartnerAccountId = get.Optional.Field partnerField target
            PartnerAccountName = get.Required.Field "partnerAccountName" Decode.string
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = get.Required.Field "approved" Decode.bool
        })

    /// Version 2 (ADR 0118): das Konto der Partnerseite als Kassenbuch-Konto.
    let decodeCounterpartAddedInBb : Decoder<TransferCounterpartAddedInBbPayload> =
        decodeCounterpartAddedInBbWith "partnerAccountId" decodeAccountId

    /// Version 1 (ledger-g6x1m): das Konto der Partnerseite als YNAB-Konto-Id, aufgelöst über `resolve`.
    let decodeCounterpartAddedInBbV1 (resolve: YnabAccountResolution) : Decoder<TransferCounterpartAddedInBbPayload> =
        decodeCounterpartAddedInBbWith "partnerYnabAccountId" (ynabTargetVia resolve)

    let encodeCounterpartRemovedInBb (p: TransferCounterpartRemovedInBbPayload) =
        Encode.object [
            "partnerEntryId", encodeEntryId p.PartnerEntryId
            "reason", encodeRemovalReason p.Reason
            "amount", encodeMoney p.Amount
            "date", encodeDate p.Date
        ]

    let decodeCounterpartRemovedInBb : Decoder<TransferCounterpartRemovedInBbPayload> =
        Decode.object (fun get -> {
            PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId
            Reason = get.Required.Field "reason" decodeRemovalReason
            Amount = get.Required.Field "amount" decodeMoney
            Date = get.Required.Field "date" decodeDate
        })

    let encodeCounterpartRestoredInBb (p: TransferCounterpartRestoredInBbPayload) =
        Encode.object [ "partnerEntryId", encodeEntryId p.PartnerEntryId ]

    let decodeCounterpartRestoredInBb : Decoder<TransferCounterpartRestoredInBbPayload> =
        Decode.object (fun get -> { PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId })

    let encodeTookOverCounterpart (p: EntryTookOverTransferCounterpartOnImportPayload) =
        Encode.object [
            "partnerEntryId", encodeEntryId p.PartnerEntryId
            "partnerAccountId", encodeOption encodeAccountId p.PartnerAccountId
            "partnerAccountName", Encode.string p.PartnerAccountName
            "replacedCounterpartEntryId", encodeEntryId p.ReplacedCounterpartEntryId
            "replacedCounterpartDate", encodeDate p.ReplacedCounterpartDate
        ]

    /// Version 1 (`partnerYnabAccountId`) und 2 (`partnerAccountId`, ADR 0118) unterscheiden sich nur im Konto der
    /// Partnerseite.
    let private decodeTookOverCounterpartWith
        (partnerField: string)
        (target: Decoder<LedgerAccountId>)
        : Decoder<EntryTookOverTransferCounterpartOnImportPayload> =
        Decode.object (fun get -> {
            PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId
            PartnerAccountId = get.Optional.Field partnerField target
            PartnerAccountName = get.Required.Field "partnerAccountName" Decode.string
            ReplacedCounterpartEntryId = get.Required.Field "replacedCounterpartEntryId" decodeEntryId
            ReplacedCounterpartDate = get.Required.Field "replacedCounterpartDate" decodeDate
        })

    /// Version 2 (ADR 0118): das Konto der Partnerseite als Kassenbuch-Konto.
    let decodeTookOverCounterpart : Decoder<EntryTookOverTransferCounterpartOnImportPayload> =
        decodeTookOverCounterpartWith "partnerAccountId" decodeAccountId

    /// Version 1 (ledger-xbgv2): das Konto der Partnerseite als YNAB-Konto-Id, aufgelöst über `resolve`.
    let decodeTookOverCounterpartV1 (resolve: YnabAccountResolution) : Decoder<EntryTookOverTransferCounterpartOnImportPayload> =
        decodeTookOverCounterpartWith "partnerYnabAccountId" (ynabTargetVia resolve)

    let encodeCounterpartReplacedOnImport (p: TransferCounterpartReplacedOnImportPayload) =
        Encode.object [
            "oldCounterpartEntryId", encodeEntryId p.OldCounterpartEntryId
            "newCounterpartEntryId", encodeEntryId p.NewCounterpartEntryId
        ]

    let decodeCounterpartReplacedOnImport : Decoder<TransferCounterpartReplacedOnImportPayload> =
        Decode.object (fun get -> {
            OldCounterpartEntryId = get.Required.Field "oldCounterpartEntryId" decodeEntryId
            NewCounterpartEntryId = get.Required.Field "newCounterpartEntryId" decodeEntryId
        })

    let encodeTakeoverRevoked (p: CounterpartTakeoverRevokedInBbPayload) =
        Encode.object [
            "importEntryId", encodeEntryId p.ImportEntryId
            "counterpartEntryId", encodeEntryId p.CounterpartEntryId
            "partnerEntryId", encodeEntryId p.PartnerEntryId
        ]

    let decodeTakeoverRevoked : Decoder<CounterpartTakeoverRevokedInBbPayload> =
        Decode.object (fun get -> {
            ImportEntryId = get.Required.Field "importEntryId" decodeEntryId
            CounterpartEntryId = get.Required.Field "counterpartEntryId" decodeEntryId
            PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId
        })

    let encodeCounterpartUnlinked (p: TransferCounterpartUnlinkedInBbPayload) =
        Encode.object [
            "partnerEntryId", encodeEntryId p.PartnerEntryId
            "partnerAccountName", Encode.string p.PartnerAccountName
            "oldTransferAccountId", encodeOption encodeAccountId p.OldTransferAccountId
            "oldPayee", encodeOptionalString p.OldPayee
            "newPayee", encodeOptionalString p.NewPayee
            "newCategory", encodeOption encodeCategory p.NewCategory
        ]

    // `newCategory` fehlt in Ereignissen vor ledger-g4d0b: dann ohne Kategorie, wie `apply` es damals setzte.
    // Version 1 und 2 (ADR 0118) unterscheiden sich nur im bisherigen Ziel (`target`).
    let private decodeCounterpartUnlinkedWith (target: Decoder<LedgerAccountId>) : Decoder<TransferCounterpartUnlinkedInBbPayload> =
        Decode.object (fun get -> {
            PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId
            PartnerAccountName = get.Required.Field "partnerAccountName" Decode.string
            OldTransferAccountId = get.Optional.Field "oldTransferAccountId" target
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            NewPayee = get.Optional.Field "newPayee" Decode.string
            NewCategory = get.Optional.Field "newCategory" decodeCategory
        })

    /// Version 2 (ADR 0118): das bisherige Ziel als Kassenbuch-Konto.
    let decodeCounterpartUnlinked : Decoder<TransferCounterpartUnlinkedInBbPayload> =
        decodeCounterpartUnlinkedWith decodeAccountId

    /// Version 1 (ledger-xbgv2): das bisherige Ziel als YNAB-Konto-Id, aufgelöst über `resolve`.
    let decodeCounterpartUnlinkedV1 (resolve: YnabAccountResolution) : Decoder<TransferCounterpartUnlinkedInBbPayload> =
        decodeCounterpartUnlinkedWith (ynabTargetVia resolve)

    let encodeCounterpartLinked (p: TransferCounterpartLinkedInBbPayload) =
        Encode.object [
            "partnerEntryId", encodeEntryId p.PartnerEntryId
            "partnerAccountId", encodeOption encodeAccountId p.PartnerAccountId
            "partnerAccountName", Encode.string p.PartnerAccountName
            "previousCategory", encodeOption encodeCategory p.PreviousCategory
        ]

    /// Version 1 (`partnerYnabAccountId`) und 2 (`partnerAccountId`, ADR 0118) unterscheiden sich nur im Konto der
    /// Partnerseite.
    let private decodeCounterpartLinkedWith
        (partnerField: string)
        (target: Decoder<LedgerAccountId>)
        : Decoder<TransferCounterpartLinkedInBbPayload> =
        Decode.object (fun get -> {
            PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId
            PartnerAccountId = get.Optional.Field partnerField target
            PartnerAccountName = get.Required.Field "partnerAccountName" Decode.string
            PreviousCategory = get.Optional.Field "previousCategory" decodeCategory
        })

    /// Version 2 (ADR 0118): das Konto der Partnerseite als Kassenbuch-Konto.
    let decodeCounterpartLinked : Decoder<TransferCounterpartLinkedInBbPayload> =
        decodeCounterpartLinkedWith "partnerAccountId" decodeAccountId

    /// Version 1 (ledger-g4d0b): das Konto der Partnerseite als YNAB-Konto-Id, aufgelöst über `resolve`.
    let decodeCounterpartLinkedV1 (resolve: YnabAccountResolution) : Decoder<TransferCounterpartLinkedInBbPayload> =
        decodeCounterpartLinkedWith "partnerYnabAccountId" (ynabTargetVia resolve)

    // --- Bewertung (ledger-nwd34) ---

    let private encodeBalancing =
        function
        | Full -> Encode.string "Full"
        | PriceEffectOnly -> Encode.string "PriceEffectOnly"

    let private decodeBalancing : Decoder<ValuationBalancing> =
        Decode.string
        |> Decode.andThen (function
            | "Full" -> Decode.succeed Full
            | "PriceEffectOnly" -> Decode.succeed PriceEffectOnly
            | other -> Decode.fail $"Unbekannter Ausgleich: {other}")

    let private encodePrice (price: ValuationPrice) =
        Encode.object [
            "kind",
            (match price.Kind with
             | UnitPrice -> Encode.string "unit"
             | PercentPrice -> Encode.string "percent")
            "amount", Encode.decimal price.Amount
            "currency", Encode.string price.Currency
        ]

    let private decodePrice : Decoder<ValuationPrice> =
        Decode.object (fun get -> {
            Kind =
                get.Required.Field "kind" (
                    Decode.string
                    |> Decode.andThen (function
                        | "unit" -> Decode.succeed UnitPrice
                        | "percent" -> Decode.succeed PercentPrice
                        | other -> Decode.fail $"Unbekannte Kursart: {other}")
                )
            Amount = get.Required.Field "amount" Decode.decimal
            Currency = get.Required.Field "currency" Decode.string
        })

    /// Ein Zeitpunkt der Bank: `{ "at": "<Ortszeit>" }` oder `{ "on": "yyyy-MM-dd" }`.
    let private encodeValuationTime =
        function
        | ValuedAtTime at -> Encode.object [ "at", encodeDate at ]
        | ValuedOnDay day -> Encode.object [ "on", Encode.string (day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) ]

    let private decodeValuationTime : Decoder<ValuationTime> =
        Decode.oneOf [
            Decode.field "at" decodeDate |> Decode.map ValuedAtTime
            Decode.field "on" Decode.string
            |> Decode.andThen (fun text ->
                match DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None) with
                | true, day -> Decode.succeed (ValuedOnDay day)
                | false, _ -> Decode.fail $"Kein Tag: {text}")
        ]

    let private encodeValuationPosition (p: ValuationPosition) =
        Encode.object [
            "isin", Encode.string p.Isin
            "name", Encode.string p.Name
            "quantity", Encode.decimal p.Quantity
            "price", encodeOption encodePrice p.Price
            "priceTime", encodeOption encodeValuationTime p.PriceTime
            "value", encodeMoney p.Value
        ]

    let private decodeValuationPosition : Decoder<ValuationPosition> =
        Decode.object (fun get -> {
            Isin = get.Required.Field "isin" Decode.string
            Name = get.Required.Field "name" Decode.string
            Quantity = get.Required.Field "quantity" Decode.decimal
            Price = get.Optional.Field "price" decodePrice
            PriceTime = get.Optional.Field "priceTime" decodeValuationTime
            Value = get.Required.Field "value" decodeMoney
        })

    let encodeValuationRecorded (p: ValuationRecordedPayload) =
        Encode.object [
            "accountId", encodeAccountId p.AccountId
            "date", encodeDate p.Date
            "amount", encodeMoney p.Amount
            "category", encodeOption encodeCategory p.Category
            "marketValue", encodeMoney p.MarketValue
            "balanceBefore", encodeMoney p.BalanceBefore
            "balancing", encodeBalancing p.Balancing
            "pricedAt", encodeDate p.PricedAt
            "observedAt", encodeDate p.ObservedAt
            "statementTime", encodeOption encodeValuationTime p.StatementTime
            "positions", p.Positions |> List.map encodeValuationPosition |> Encode.list
        ]

    /// Schema-Version 1 (ledger-nwd34).
    let decodeValuationRecorded : Decoder<ValuationRecordedPayload> =
        Decode.object (fun get -> {
            AccountId = get.Required.Field "accountId" decodeAccountId
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Category = get.Optional.Field "category" decodeCategory
            MarketValue = get.Required.Field "marketValue" decodeMoney
            BalanceBefore = get.Required.Field "balanceBefore" decodeMoney
            Balancing = get.Required.Field "balancing" decodeBalancing
            PricedAt = get.Required.Field "pricedAt" decodeDate
            ObservedAt = get.Required.Field "observedAt" decodeDate
            StatementTime = get.Optional.Field "statementTime" decodeValuationTime
            Positions = get.Required.Field "positions" (Decode.list decodeValuationPosition)
        })

    let encodeCounterpartMovedInBb (p: TransferCounterpartMovedInBbPayload) =
        Encode.object [
            "partnerEntryId", encodeEntryId p.PartnerEntryId
            "oldAccountId", encodeAccountId p.OldAccountId
            "newAccountId", encodeAccountId p.NewAccountId
            "newAccountName", Encode.string p.NewAccountName
        ]

    let decodeCounterpartMovedInBb : Decoder<TransferCounterpartMovedInBbPayload> =
        Decode.object (fun get -> {
            PartnerEntryId = get.Required.Field "partnerEntryId" decodeEntryId
            OldAccountId = get.Required.Field "oldAccountId" decodeAccountId
            NewAccountId = get.Required.Field "newAccountId" decodeAccountId
            NewAccountName = get.Required.Field "newAccountName" Decode.string
        })

    let encodeTransferTargetClearedInBb (p: EntryTransferTargetClearedInBbPayload) =
        Encode.object [
            "oldTransferAccountId", encodeAccountId p.OldTransferAccountId
            "newCategory", encodeOption encodeCategory p.NewCategory
            "oldPayee", encodeOptionalString p.OldPayee
            "newPayee", encodeOptionalString p.NewPayee
        ]

    /// Version 1 und 2 (ADR 0118) unterscheiden sich nur im bisherigen Ziel (`target`).
    let private decodeTransferTargetClearedInBbWith
        (target: Decoder<LedgerAccountId>)
        : Decoder<EntryTransferTargetClearedInBbPayload> =
        Decode.object (fun get -> {
            OldTransferAccountId = get.Required.Field "oldTransferAccountId" target
            NewCategory = get.Optional.Field "newCategory" decodeCategory
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            NewPayee = get.Optional.Field "newPayee" Decode.string
        })

    /// Version 2 (ADR 0118): das bisherige Ziel als Kassenbuch-Konto.
    let decodeTransferTargetClearedInBb : Decoder<EntryTransferTargetClearedInBbPayload> =
        decodeTransferTargetClearedInBbWith decodeAccountId

    /// Version 1 (ledger-qvjvs): das bisherige Ziel als YNAB-Konto-Id, aufgelöst über `resolve`.
    let decodeTransferTargetClearedInBbV1 (resolve: YnabAccountResolution) : Decoder<EntryTransferTargetClearedInBbPayload> =
        decodeTransferTargetClearedInBbWith (ynabTargetVia resolve)

    let encodeDiscardedInBb (p: EntryDiscardedInBbPayload) =
        Encode.object [ "ynabTransactionId", encodeOptionalString p.YnabTransactionId ]

    /// Version 1 (ledger-at63w): die YNAB-Id ist immer ein Text.
    let decodeDiscardedInBbV1 : Decoder<EntryDiscardedInBbPayload> =
        Decode.object (fun get -> { YnabTransactionId = Some (get.Required.Field "ynabTransactionId" Decode.string) })

    /// Version 2 (ledger-t8k2h): `null` ohne YNAB-Ziel. Das Feld ist Pflicht, wie bei `decodePayeeChangedInBb`.
    let decodeDiscardedInBb : Decoder<EntryDiscardedInBbPayload> =
        Decode.object (fun get ->
            { YnabTransactionId = get.Required.Field "ynabTransactionId" (Decode.option Decode.string) })

    let encodeHeldAsPossibleDuplicate (p: EntryHeldAsPossibleDuplicatePayload) =
        Encode.object [
            "reason", Encode.string p.Reason
            "matchYnabTransactionId", Encode.string p.MatchYnabTransactionId
            "matchEntryId", encodeOption encodeEntryId p.MatchEntryId
            "matchDate", encodeDate p.Match.Date
            "matchAmount", encodeMoney p.Match.Amount
            "matchPayee", encodeOptionalString p.Match.Payee
            "matchCategoryName", encodeOptionalString p.Match.CategoryName
        ]

    let decodeHeldAsPossibleDuplicate : Decoder<EntryHeldAsPossibleDuplicatePayload> =
        Decode.object (fun get -> {
            Reason = get.Required.Field "reason" Decode.string
            MatchYnabTransactionId = get.Required.Field "matchYnabTransactionId" Decode.string
            MatchEntryId = get.Optional.Field "matchEntryId" decodeEntryId
            Match = {
                Date = get.Required.Field "matchDate" decodeDate
                Amount = get.Required.Field "matchAmount" decodeMoney
                Payee = get.Optional.Field "matchPayee" Decode.string
                CategoryName = get.Optional.Field "matchCategoryName" Decode.string
            }
        })

    let encodeDiscardedAsDuplicateInBb (p: EntryDiscardedAsDuplicateInBbPayload) =
        Encode.object [
            "matchedYnabTransactionId", encodeOptionalString p.MatchedYnabTransactionId
            "matchedEntryId", encodeOption encodeEntryId p.MatchedEntryId
        ]

    let decodeDiscardedAsDuplicateInBb : Decoder<EntryDiscardedAsDuplicateInBbPayload> =
        Decode.object (fun get -> {
            MatchedYnabTransactionId = get.Optional.Field "matchedYnabTransactionId" Decode.string
            MatchedEntryId = get.Optional.Field "matchedEntryId" decodeEntryId
        })

    let encodeDeletedInBb (p: EntryDeletedInBbPayload) =
        Encode.object [
            "ynabTransactionId", encodeOptionalString p.YnabTransactionId
            "date", encodeDate p.Date
            "amount", encodeMoney p.Amount
            "payee", encodeOptionalString p.Payee
            "memo", encodeOptionalString p.Memo
            "category", encodeOption encodeCategory p.Category
            "splits", encodeSplits p.Splits
            "transferAccountId", encodeOption encodeAccountId p.TransferAccountId
            "flagColor", encodeOptionalString p.FlagColor
            "cleared", encodeClearedState p.Cleared
            "approved", Encode.bool p.Approved
            "importId", encodeOptionalString p.ImportId
        ]

    /// Version 1 und 2 unterscheiden sich nur in der YNAB-Id (Version 2: `null` ohne YNAB-Ziel, ledger-t8k2h), Version 2
    /// und 3 nur im Übertragsziel (`target`, Version 3 das Kassenbuch-Konto, ADR 0118).
    let private decodeDeletedInBbWith
        (resolve: YnabAccountResolution)
        (ynabTransactionId: Decoder<string option>)
        (target: Decoder<LedgerAccountId>)
        : Decoder<EntryDeletedInBbPayload> =
        Decode.object (fun get -> {
            YnabTransactionId = get.Required.Field "ynabTransactionId" ynabTransactionId
            Date = get.Required.Field "date" decodeDate
            Amount = get.Required.Field "amount" decodeMoney
            Payee = get.Optional.Field "payee" Decode.string
            Memo = get.Optional.Field "memo" Decode.string
            Category = get.Optional.Field "category" decodeCategory
            Splits = get.Optional.Field "splits" (decodeSplits resolve) |> Option.defaultValue []
            TransferAccountId = get.Optional.Field "transferAccountId" target
            FlagColor = get.Optional.Field "flagColor" Decode.string
            Cleared = get.Required.Field "cleared" decodeClearedState
            Approved = get.Required.Field "approved" Decode.bool
            ImportId = get.Optional.Field "importId" Decode.string
        })

    /// Version 1 (ledger-z6sya): die YNAB-Id ist immer ein Text, das Übertragsziel eine YNAB-Konto-Id.
    let decodeDeletedInBbV1 (resolve: YnabAccountResolution) : Decoder<EntryDeletedInBbPayload> =
        decodeDeletedInBbWith resolve (Decode.map Some Decode.string) (ynabTargetVia resolve)

    /// Version 2 (ledger-t8k2h): `null` ohne YNAB-Ziel, das Übertragsziel eine YNAB-Konto-Id.
    let decodeDeletedInBbV2 (resolve: YnabAccountResolution) : Decoder<EntryDeletedInBbPayload> =
        decodeDeletedInBbWith resolve (Decode.option Decode.string) (ynabTargetVia resolve)

    /// Version 3 (ADR 0118): das Übertragsziel als Kassenbuch-Konto.
    let decodeDeletedInBb (resolve: YnabAccountResolution) : Decoder<EntryDeletedInBbPayload> =
        decodeDeletedInBbWith resolve (Decode.option Decode.string) decodeAccountId

    let encodeRestoredInBb (p: EntryRestoredInBbPayload) =
        Encode.object [
            "oldYnabTransactionId", encodeOptionalString p.OldYnabTransactionId
            "newYnabTransactionId", encodeOptionalString p.NewYnabTransactionId
            "newImportId", encodeOptionalString p.NewImportId
        ]

    /// Version 1 und 2 unterscheiden sich nur in den YNAB-Ids (Version 2: `null` ohne YNAB, ledger-t8k2h).
    let private decodeRestoredInBbWith (ynabTransactionId: Decoder<string option>) : Decoder<EntryRestoredInBbPayload> =
        Decode.object (fun get -> {
            OldYnabTransactionId = get.Required.Field "oldYnabTransactionId" ynabTransactionId
            NewYnabTransactionId = get.Required.Field "newYnabTransactionId" ynabTransactionId
            NewImportId = get.Optional.Field "newImportId" Decode.string
        })

    /// Version 1 (ledger-z6sya): beide YNAB-Ids sind immer Text.
    let decodeRestoredInBbV1 : Decoder<EntryRestoredInBbPayload> = decodeRestoredInBbWith (Decode.map Some Decode.string)

    /// Version 2 (ledger-t8k2h): `null` ohne YNAB.
    let decodeRestoredInBb : Decoder<EntryRestoredInBbPayload> = decodeRestoredInBbWith (Decode.option Decode.string)

    let encodeReplacementSent (p: EntryReplacementSentPayload) =
        Encode.object [
            "oldYnabTransactionId", Encode.string p.OldYnabTransactionId
            "newImportId", Encode.string p.NewImportId
        ]

    let decodeReplacementSent : Decoder<EntryReplacementSentPayload> =
        Decode.object (fun get -> {
            OldYnabTransactionId = get.Required.Field "oldYnabTransactionId" Decode.string
            NewImportId = get.Required.Field "newImportId" Decode.string
        })

    let private encodeUserId (UserId id) = Encode.guid id
    let private decodeUserId : Decoder<UserId> = Decode.guid |> Decode.map UserId

    let encodeQuestionAsked (p: EntryQuestionAskedPayload) =
        Encode.object [
            "questionId", Encode.guid p.QuestionId
            "askedUserId", encodeUserId p.AskedUserId
        ]

    let decodeQuestionAsked : Decoder<EntryQuestionAskedPayload> =
        Decode.object (fun get -> {
            QuestionId = get.Required.Field "questionId" Decode.guid
            AskedUserId = get.Required.Field "askedUserId" decodeUserId
        })

    let encodeQuestionId (questionId: Guid) = Encode.object [ "questionId", Encode.guid questionId ]

    let decodeQuestionId : Decoder<Guid> = Decode.field "questionId" Decode.guid

    let encodeQuestionReopened (p: EntryQuestion) =
        Encode.object [
            "questionId", Encode.guid p.QuestionId
            "askedUserId", encodeUserId p.AskedUserId
            "askedByUserId", encodeUserId p.AskedByUserId
            "askedAt", encodeDate p.AskedAt
        ]

    let decodeQuestionReopened : Decoder<EntryQuestion> =
        Decode.object (fun get -> {
            QuestionId = get.Required.Field "questionId" Decode.guid
            AskedUserId = get.Required.Field "askedUserId" decodeUserId
            AskedByUserId = get.Required.Field "askedByUserId" decodeUserId
            AskedAt = get.Required.Field "askedAt" decodeDate
        })

    let encodeFlagChangedInBb (p: EntryFlagChangedInBbPayload) =
        Encode.object [
            "oldFlagColor", encodeOptionalString p.OldFlagColor
            "oldFlagName", encodeOptionalString p.OldFlagName
            "newFlagColor", encodeOptionalString p.NewFlagColor
            "newFlagName", encodeOptionalString p.NewFlagName
        ]

    let decodeFlagChangedInBb : Decoder<EntryFlagChangedInBbPayload> =
        Decode.object (fun get -> {
            OldFlagColor = get.Optional.Field "oldFlagColor" Decode.string
            OldFlagName = get.Optional.Field "oldFlagName" Decode.string
            NewFlagColor = get.Optional.Field "newFlagColor" Decode.string
            NewFlagName = get.Optional.Field "newFlagName" Decode.string
        })

    let encodeFlagWriteBackFailed (p: EntryFlagWriteBackFailedPayload) =
        Encode.object [
            "reason", Encode.string p.Reason
            "baselineFlagColor", encodeOptionalString p.BaselineFlagColor
            "baselineFlagName", encodeOptionalString p.BaselineFlagName
        ]

    let decodeFlagWriteBackFailed : Decoder<EntryFlagWriteBackFailedPayload> =
        Decode.object (fun get -> {
            Reason = get.Required.Field "reason" Decode.string
            BaselineFlagColor = get.Optional.Field "baselineFlagColor" Decode.string
            BaselineFlagName = get.Optional.Field "baselineFlagName" Decode.string
        })

    let encodeMemoChangedInBb (p: EntryMemoChangedInBbPayload) =
        Encode.object [
            "oldMemo", encodeOptionalString p.OldMemo
            "newMemo", encodeOptionalString p.NewMemo
        ]

    let decodeMemoChangedInBb : Decoder<EntryMemoChangedInBbPayload> =
        Decode.object (fun get -> {
            OldMemo = get.Optional.Field "oldMemo" Decode.string
            NewMemo = get.Optional.Field "newMemo" Decode.string
        })

    let encodeMemoWriteBackFailed (p: EntryMemoWriteBackFailedPayload) =
        Encode.object [
            "reason", Encode.string p.Reason
            "baselineMemo", encodeOptionalString p.BaselineMemo
        ]

    let decodeMemoWriteBackFailed : Decoder<EntryMemoWriteBackFailedPayload> =
        Decode.object (fun get -> {
            Reason = get.Required.Field "reason" Decode.string
            BaselineMemo = get.Optional.Field "baselineMemo" Decode.string
        })

    let encodeAmountChangedInBb (p: EntryAmountChangedInBbPayload) =
        Encode.object [
            "oldAmount", encodeMoney p.OldAmount
            "newAmount", encodeMoney p.NewAmount
        ]

    let decodeAmountChangedInBb : Decoder<EntryAmountChangedInBbPayload> =
        Decode.object (fun get -> {
            OldAmount = get.Required.Field "oldAmount" decodeMoney
            NewAmount = get.Required.Field "newAmount" decodeMoney
        })

    let encodeAmountWriteBackFailed (p: EntryAmountWriteBackFailedPayload) =
        Encode.object [
            "reason", Encode.string p.Reason
            "baselineAmount", encodeMoney p.BaselineAmount
        ]

    let decodeAmountWriteBackFailed : Decoder<EntryAmountWriteBackFailedPayload> =
        Decode.object (fun get -> {
            Reason = get.Required.Field "reason" Decode.string
            BaselineAmount = get.Required.Field "baselineAmount" decodeMoney
        })

    let encodePayeeChangedInBb (p: EntryPayeeChangedInBbPayload) =
        Encode.object [
            "oldPayee", encodeOptionalString p.OldPayee
            "newPayee", encodeOptionalString p.NewPayee
        ]

    /// Version 1 (ledger-fxt09): `newPayee` ist immer ein Text.
    let decodePayeeChangedInBbV1 : Decoder<EntryPayeeChangedInBbPayload> =
        Decode.object (fun get -> {
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            NewPayee = Some (get.Required.Field "newPayee" Decode.string)
        })

    /// Version 2 (ledger-pkrwd): `newPayee` ist `null`, wenn der Payee entfernt wurde. Das Feld selbst ist
    /// Pflicht: der Encoder schreibt `null` immer aus, ein fehlendes Feld wäre sonst still „Payee entfernt“.
    let decodePayeeChangedInBb : Decoder<EntryPayeeChangedInBbPayload> =
        Decode.object (fun get -> {
            OldPayee = get.Optional.Field "oldPayee" Decode.string
            NewPayee = get.Required.Field "newPayee" (Decode.option Decode.string)
        })

    let encodePayeeWriteBackFailed (p: EntryPayeeWriteBackFailedPayload) =
        Encode.object [
            "reason", Encode.string p.Reason
            "baselinePayee", encodeOptionalString p.BaselinePayee
        ]

    let decodePayeeWriteBackFailed : Decoder<EntryPayeeWriteBackFailedPayload> =
        Decode.object (fun get -> {
            Reason = get.Required.Field "reason" Decode.string
            BaselinePayee = get.Optional.Field "baselinePayee" Decode.string
        })

    let encodeReplacedInYnab (p: EntryReplacedInYnabPayload) =
        Encode.object [
            "oldYnabTransactionId", Encode.string p.OldYnabTransactionId
            "newYnabTransactionId", Encode.string p.NewYnabTransactionId
            "newImportId", encodeOption Encode.string p.NewImportId
        ]

    let decodeReplacedInYnab : Decoder<EntryReplacedInYnabPayload> =
        Decode.object (fun get -> {
            OldYnabTransactionId = get.Required.Field "oldYnabTransactionId" Decode.string
            NewYnabTransactionId = get.Required.Field "newYnabTransactionId" Decode.string
            NewImportId = get.Optional.Field "newImportId" Decode.string
        })

    let encodePushToYnabFailed (p: EntryPushToYnabFailedPayload) =
        Encode.object [ "reason", Encode.string p.Reason ]

    let decodePushToYnabFailed : Decoder<EntryPushToYnabFailedPayload> =
        Decode.object (fun get -> { Reason = get.Required.Field "reason" Decode.string })

/// Serialisiert die Payload eines Ereignisses als JSON-Text.
let encodePayload (body: LedgerEventBody) : string =
    let json =
        match body with
        | EntryObservedInYnab p -> Codec.encodeObserved p
        | EntryDetailsChangeObservedInYnab p -> Codec.encodeDetailsChange p
        | EntryCategorizationChangeObservedInYnab p -> Codec.encodeCategorizationChange p
        | EntryClearedStateChangeObservedInYnab p -> Codec.encodeClearedChange p
        | EntryApprovalChangeObservedInYnab p -> Codec.encodeApprovalChange p
        | EntryFlagChangeObservedInYnab p -> Codec.encodeFlagChange p
        | EntryTransferCounterpartObservedInYnab p -> Codec.encodeTransferCounterpart p
        | EntryMergedIntoOtherObservedInYnab p -> Codec.encodeMergedIntoOther p
        | EntryMergedFromOtherObservedInYnab p -> Codec.encodeMergedFromOther p
        | EntrySplitTransferCounterpartObservedInYnab p -> Codec.encodeSplitTransferCounterpart p
        | EntryDeletionObservedInYnab -> Encode.object []
        | EntryImportedFromComdirect p -> Codec.encodeImportedFromComdirect p
        | EntryImportedFromIng p -> Codec.encodeImportedFromIng p
        | EntryCategorizedByRule p -> Codec.encodeCategorizedByRule p
        | EntryRecategorized p -> Codec.encodeRecategorized p
        | CashExpenseAdded p -> Codec.encodeCashExpenseAdded p
        | EntryLinkedToYnab p -> Codec.encodeLinkedToYnab p
        | EntryReviewMarkChangedInBb p -> Codec.encodeReviewMarkChanged p
        | EntryReviewMarkWriteBackFailed p -> Codec.encodeReviewMarkWriteBackFailed p
        | EntryReviewMarkWrittenBackToYnab -> Encode.object []
        | EntryCategorizationWriteBackFailed p -> Codec.encodeCategorizationWriteBackFailed p
        | EntryCategorizationWrittenBackToYnab -> Encode.object []
        | EntryQuestionAsked p -> Codec.encodeQuestionAsked p
        | EntryQuestionWithdrawn questionId -> Codec.encodeQuestionId questionId
        | EntryQuestionResolved questionId -> Codec.encodeQuestionId questionId
        | EntryQuestionReopened p -> Codec.encodeQuestionReopened p
        | EntryFlagChangedInBb p -> Codec.encodeFlagChangedInBb p
        | EntryFlagWriteBackFailed p -> Codec.encodeFlagWriteBackFailed p
        | EntryFlagWrittenBackToYnab -> Encode.object []
        | EntryMemoChangedInBb p -> Codec.encodeMemoChangedInBb p
        | EntryMemoWriteBackFailed p -> Codec.encodeMemoWriteBackFailed p
        | EntryMemoWrittenBackToYnab -> Encode.object []
        | EntryAmountChangedInBb p -> Codec.encodeAmountChangedInBb p
        | EntryAmountWriteBackFailed p -> Codec.encodeAmountWriteBackFailed p
        | EntryAmountWrittenBackToYnab -> Encode.object []
        | EntryPayeeChangedInBb p -> Codec.encodePayeeChangedInBb p
        | EntryPayeeWriteBackFailed p -> Codec.encodePayeeWriteBackFailed p
        | EntryPayeeWrittenBackToYnab -> Encode.object []
        | EntryReplacedInYnab p -> Codec.encodeReplacedInYnab p
        | EntryPushToYnabFailed p -> Codec.encodePushToYnabFailed p
        | EntryTransferTargetSetInBb p -> Codec.encodeTransferTargetSetInBb p
        | EntryTransferTargetClearedInBb p -> Codec.encodeTransferTargetClearedInBb p
        | EntryDiscardedInBb p -> Codec.encodeDiscardedInBb p
        | EntryDeletedInBb p -> Codec.encodeDeletedInBb p
        | EntryRestoredInBb p -> Codec.encodeRestoredInBb p
        | EntryReplacementSentToYnab p -> Codec.encodeReplacementSent p
        | EntryRestoreSentToYnab p -> Codec.encodeReplacementSent p
        | EntryReplacementRejectedByYnab p -> Codec.encodeReplacementSent p
        | EntryHeldAsPossibleDuplicate p -> Codec.encodeHeldAsPossibleDuplicate p
        | EntryConfirmedAsNewInBb -> Encode.object []
        | EntryDiscardedAsDuplicateInBb p -> Codec.encodeDiscardedAsDuplicateInBb p
        | EntryDiscardRevokedInBb -> Encode.object []
        | TransferCounterpartAddedInBb p -> Codec.encodeCounterpartAddedInBb p
        | TransferCounterpartRemovedInBb p -> Codec.encodeCounterpartRemovedInBb p
        | TransferCounterpartRestoredInBb p -> Codec.encodeCounterpartRestoredInBb p
        | TransferCounterpartMovedInBb p -> Codec.encodeCounterpartMovedInBb p
        | EntryTookOverTransferCounterpartOnImport p -> Codec.encodeTookOverCounterpart p
        | TransferCounterpartReplacedOnImport p -> Codec.encodeCounterpartReplacedOnImport p
        | CounterpartTakeoverRevokedInBb p -> Codec.encodeTakeoverRevoked p
        | TransferCounterpartUnlinkedInBb p -> Codec.encodeCounterpartUnlinked p
        | TransferCounterpartLinkedInBb p -> Codec.encodeCounterpartLinked p
        | ValuationRecorded p -> Codec.encodeValuationRecorded p
    Encode.toString 0 json

/// Liest eine gespeicherte Payload zurueck. Typname und Schema-Version zusammen
/// bestimmen den Decoder; unbekannte Kombinationen sind ein Fehler, nie ein Rateversuch.
/// `resolve` löst die Übertragsziele alter Schema-Versionen auf, die noch die YNAB-Konto-Id tragen (ADR 0118 Punkt 2);
/// fehlt die Abbildung für ein solches Ziel, ist das Ergebnis `Error`.
let decodePayload
    (resolve: YnabAccountResolution)
    (eventType: string)
    (version: int)
    (payload: string)
    : Result<LedgerEventBody, string> =
    match eventType, version with
    | "EntryObservedInYnab", 1 ->
        Decode.fromString (Codec.decodeObservedV1 resolve) payload |> Result.map EntryObservedInYnab
    | "EntryObservedInYnab", 2 ->
        Decode.fromString (Codec.decodeObservedV2 resolve) payload |> Result.map EntryObservedInYnab
    | "EntryObservedInYnab", 3 ->
        Decode.fromString (Codec.decodeObserved resolve) payload |> Result.map EntryObservedInYnab
    | "EntryDetailsChangeObservedInYnab", 1 ->
        Decode.fromString Codec.decodeDetailsChange payload |> Result.map EntryDetailsChangeObservedInYnab
    | "EntryCategorizationChangeObservedInYnab", 1 ->
        Decode.fromString (Codec.decodeCategorizationChange resolve) payload |> Result.map EntryCategorizationChangeObservedInYnab
    | "EntryClearedStateChangeObservedInYnab", 1 ->
        Decode.fromString Codec.decodeClearedChange payload |> Result.map EntryClearedStateChangeObservedInYnab
    | "EntryApprovalChangeObservedInYnab", 1 ->
        Decode.fromString Codec.decodeApprovalChange payload |> Result.map EntryApprovalChangeObservedInYnab
    | "EntryFlagChangeObservedInYnab", 1 ->
        Decode.fromString Codec.decodeFlagChange payload |> Result.map EntryFlagChangeObservedInYnab
    | "EntryMergedIntoOtherObservedInYnab", 1 ->
        Decode.fromString Codec.decodeMergedIntoOther payload |> Result.map EntryMergedIntoOtherObservedInYnab
    | "EntryMergedFromOtherObservedInYnab", 1 ->
        Decode.fromString Codec.decodeMergedFromOther payload |> Result.map EntryMergedFromOtherObservedInYnab
    | "EntryTransferCounterpartObservedInYnab", 1 ->
        Decode.fromString Codec.decodeTransferCounterpart payload |> Result.map EntryTransferCounterpartObservedInYnab
    | "EntrySplitTransferCounterpartObservedInYnab", 1 ->
        Decode.fromString Codec.decodeSplitTransferCounterpart payload
        |> Result.map EntrySplitTransferCounterpartObservedInYnab
    | "EntryDeletionObservedInYnab", 1 -> Ok EntryDeletionObservedInYnab
    | "EntryImportedFromComdirect", 1 ->
        Decode.fromString Codec.decodeImportedFromComdirectV1 payload |> Result.map EntryImportedFromComdirect
    | "EntryImportedFromComdirect", 2 ->
        Decode.fromString Codec.decodeImportedFromComdirect payload |> Result.map EntryImportedFromComdirect
    | "EntryImportedFromIng", 1 ->
        Decode.fromString Codec.decodeImportedFromIng payload |> Result.map EntryImportedFromIng
    | "EntryCategorizedByRule", 1 ->
        Decode.fromString (Codec.decodeCategorizedByRule resolve) payload |> Result.map EntryCategorizedByRule
    | "EntryRecategorized", 1 ->
        Decode.fromString (Codec.decodeRecategorizedV1 resolve) payload |> Result.map EntryRecategorized
    | "EntryRecategorized", 2 ->
        Decode.fromString (Codec.decodeRecategorized resolve) payload |> Result.map EntryRecategorized
    | "CashExpenseAdded", 1 ->
        Decode.fromString Codec.decodeCashExpenseAddedV1 payload |> Result.map CashExpenseAdded
    | "CashExpenseAdded", 2 ->
        Decode.fromString Codec.decodeCashExpenseAddedV2 payload |> Result.map CashExpenseAdded
    | "CashExpenseAdded", 3 ->
        Decode.fromString Codec.decodeCashExpenseAdded payload |> Result.map CashExpenseAdded
    | "EntryLinkedToYnab", 1 ->
        Decode.fromString Codec.decodeLinkedToYnab payload |> Result.map EntryLinkedToYnab
    | "EntryReviewMarkChangedInBb", 1 ->
        Decode.fromString Codec.decodeReviewMarkChanged payload |> Result.map EntryReviewMarkChangedInBb
    | "EntryReviewMarkWriteBackFailed", 1 ->
        Decode.fromString Codec.decodeReviewMarkWriteBackFailed payload
        |> Result.map EntryReviewMarkWriteBackFailed
    | "EntryReviewMarkWrittenBackToYnab", 1 -> Ok EntryReviewMarkWrittenBackToYnab
    | "EntryCategorizationWriteBackFailed", 1 ->
        Decode.fromString (Codec.decodeCategorizationWriteBackFailedV1 resolve) payload
        |> Result.map EntryCategorizationWriteBackFailed
    | "EntryCategorizationWriteBackFailed", 2 ->
        Decode.fromString (Codec.decodeCategorizationWriteBackFailed resolve) payload
        |> Result.map EntryCategorizationWriteBackFailed
    | "EntryCategorizationWrittenBackToYnab", 1 -> Ok EntryCategorizationWrittenBackToYnab
    | "EntryQuestionAsked", 1 ->
        Decode.fromString Codec.decodeQuestionAsked payload |> Result.map EntryQuestionAsked
    | "EntryQuestionWithdrawn", 1 ->
        Decode.fromString Codec.decodeQuestionId payload |> Result.map EntryQuestionWithdrawn
    | "EntryQuestionResolved", 1 ->
        Decode.fromString Codec.decodeQuestionId payload |> Result.map EntryQuestionResolved
    | "EntryQuestionReopened", 1 ->
        Decode.fromString Codec.decodeQuestionReopened payload |> Result.map EntryQuestionReopened
    | "EntryFlagChangedInBb", 1 ->
        Decode.fromString Codec.decodeFlagChangedInBb payload |> Result.map EntryFlagChangedInBb
    | "EntryFlagWriteBackFailed", 1 ->
        Decode.fromString Codec.decodeFlagWriteBackFailed payload |> Result.map EntryFlagWriteBackFailed
    | "EntryFlagWrittenBackToYnab", 1 -> Ok EntryFlagWrittenBackToYnab
    | "EntryMemoChangedInBb", 1 ->
        Decode.fromString Codec.decodeMemoChangedInBb payload |> Result.map EntryMemoChangedInBb
    | "EntryMemoWriteBackFailed", 1 ->
        Decode.fromString Codec.decodeMemoWriteBackFailed payload |> Result.map EntryMemoWriteBackFailed
    | "EntryMemoWrittenBackToYnab", 1 -> Ok EntryMemoWrittenBackToYnab
    | "EntryAmountChangedInBb", 1 ->
        Decode.fromString Codec.decodeAmountChangedInBb payload |> Result.map EntryAmountChangedInBb
    | "EntryAmountWriteBackFailed", 1 ->
        Decode.fromString Codec.decodeAmountWriteBackFailed payload |> Result.map EntryAmountWriteBackFailed
    | "EntryAmountWrittenBackToYnab", 1 -> Ok EntryAmountWrittenBackToYnab
    | "EntryPayeeChangedInBb", 1 ->
        Decode.fromString Codec.decodePayeeChangedInBbV1 payload |> Result.map EntryPayeeChangedInBb
    | "EntryPayeeChangedInBb", 2 ->
        Decode.fromString Codec.decodePayeeChangedInBb payload |> Result.map EntryPayeeChangedInBb
    | "EntryPayeeWriteBackFailed", 1 ->
        Decode.fromString Codec.decodePayeeWriteBackFailed payload |> Result.map EntryPayeeWriteBackFailed
    | "EntryPayeeWrittenBackToYnab", 1 -> Ok EntryPayeeWrittenBackToYnab
    | "EntryReplacedInYnab", 1 ->
        Decode.fromString Codec.decodeReplacedInYnab payload |> Result.map EntryReplacedInYnab
    | "EntryPushToYnabFailed", 1 ->
        Decode.fromString Codec.decodePushToYnabFailed payload |> Result.map EntryPushToYnabFailed
    | "EntryTransferTargetSetInBb", 1 ->
        Decode.fromString (Codec.decodeTransferTargetSetInBbV1 resolve) payload |> Result.map EntryTransferTargetSetInBb
    | "EntryTransferTargetSetInBb", 2 ->
        Decode.fromString (Codec.decodeTransferTargetSetInBbV2 resolve) payload |> Result.map EntryTransferTargetSetInBb
    | "EntryTransferTargetSetInBb", 3 ->
        Decode.fromString Codec.decodeTransferTargetSetInBb payload |> Result.map EntryTransferTargetSetInBb
    | "TransferCounterpartAddedInBb", 1 ->
        Decode.fromString (Codec.decodeCounterpartAddedInBbV1 resolve) payload |> Result.map TransferCounterpartAddedInBb
    | "TransferCounterpartAddedInBb", 2 ->
        Decode.fromString Codec.decodeCounterpartAddedInBb payload |> Result.map TransferCounterpartAddedInBb
    | "TransferCounterpartRemovedInBb", 1 ->
        Decode.fromString Codec.decodeCounterpartRemovedInBb payload |> Result.map TransferCounterpartRemovedInBb
    | "TransferCounterpartRestoredInBb", 1 ->
        Decode.fromString Codec.decodeCounterpartRestoredInBb payload |> Result.map TransferCounterpartRestoredInBb
    | "TransferCounterpartMovedInBb", 1 ->
        Decode.fromString Codec.decodeCounterpartMovedInBb payload |> Result.map TransferCounterpartMovedInBb
    | "EntryTookOverTransferCounterpartOnImport", 1 ->
        Decode.fromString (Codec.decodeTookOverCounterpartV1 resolve) payload
        |> Result.map EntryTookOverTransferCounterpartOnImport
    | "EntryTookOverTransferCounterpartOnImport", 2 ->
        Decode.fromString Codec.decodeTookOverCounterpart payload |> Result.map EntryTookOverTransferCounterpartOnImport
    | "TransferCounterpartReplacedOnImport", 1 ->
        Decode.fromString Codec.decodeCounterpartReplacedOnImport payload |> Result.map TransferCounterpartReplacedOnImport
    | "CounterpartTakeoverRevokedInBb", 1 ->
        Decode.fromString Codec.decodeTakeoverRevoked payload |> Result.map CounterpartTakeoverRevokedInBb
    | "TransferCounterpartUnlinkedInBb", 1 ->
        Decode.fromString (Codec.decodeCounterpartUnlinkedV1 resolve) payload |> Result.map TransferCounterpartUnlinkedInBb
    | "TransferCounterpartUnlinkedInBb", 2 ->
        Decode.fromString Codec.decodeCounterpartUnlinked payload |> Result.map TransferCounterpartUnlinkedInBb
    | "TransferCounterpartLinkedInBb", 1 ->
        Decode.fromString (Codec.decodeCounterpartLinkedV1 resolve) payload |> Result.map TransferCounterpartLinkedInBb
    | "TransferCounterpartLinkedInBb", 2 ->
        Decode.fromString Codec.decodeCounterpartLinked payload |> Result.map TransferCounterpartLinkedInBb
    | "ValuationRecorded", 1 ->
        Decode.fromString Codec.decodeValuationRecorded payload |> Result.map ValuationRecorded
    | "EntryTransferTargetClearedInBb", 1 ->
        Decode.fromString (Codec.decodeTransferTargetClearedInBbV1 resolve) payload
        |> Result.map EntryTransferTargetClearedInBb
    | "EntryTransferTargetClearedInBb", 2 ->
        Decode.fromString Codec.decodeTransferTargetClearedInBb payload |> Result.map EntryTransferTargetClearedInBb
    | "EntryDiscardedInBb", 1 ->
        Decode.fromString Codec.decodeDiscardedInBbV1 payload |> Result.map EntryDiscardedInBb
    | "EntryDiscardedInBb", 2 ->
        Decode.fromString Codec.decodeDiscardedInBb payload |> Result.map EntryDiscardedInBb
    | "EntryDeletedInBb", 1 ->
        Decode.fromString (Codec.decodeDeletedInBbV1 resolve) payload |> Result.map EntryDeletedInBb
    | "EntryDeletedInBb", 2 ->
        Decode.fromString (Codec.decodeDeletedInBbV2 resolve) payload |> Result.map EntryDeletedInBb
    | "EntryDeletedInBb", 3 ->
        Decode.fromString (Codec.decodeDeletedInBb resolve) payload |> Result.map EntryDeletedInBb
    | "EntryRestoredInBb", 1 ->
        Decode.fromString Codec.decodeRestoredInBbV1 payload |> Result.map EntryRestoredInBb
    | "EntryRestoredInBb", 2 ->
        Decode.fromString Codec.decodeRestoredInBb payload |> Result.map EntryRestoredInBb
    | "EntryReplacementSentToYnab", 1 ->
        Decode.fromString Codec.decodeReplacementSent payload |> Result.map EntryReplacementSentToYnab
    | "EntryRestoreSentToYnab", 1 ->
        Decode.fromString Codec.decodeReplacementSent payload |> Result.map EntryRestoreSentToYnab
    | "EntryReplacementRejectedByYnab", 1 ->
        Decode.fromString Codec.decodeReplacementSent payload |> Result.map EntryReplacementRejectedByYnab
    | "EntryHeldAsPossibleDuplicate", 1 ->
        Decode.fromString Codec.decodeHeldAsPossibleDuplicate payload |> Result.map EntryHeldAsPossibleDuplicate
    | "EntryConfirmedAsNewInBb", 1 -> Ok EntryConfirmedAsNewInBb
    | "EntryDiscardedAsDuplicateInBb", 1 ->
        Decode.fromString Codec.decodeDiscardedAsDuplicateInBb payload |> Result.map EntryDiscardedAsDuplicateInBb
    | "EntryDiscardRevokedInBb", 1 -> Ok EntryDiscardRevokedInBb
    | t, v -> Error $"Unbekannter Ereignistyp '{t}' in Schema-Version {v}"

// ============================================
// Actor: Persistenzform
// ============================================

/// Der Actor wird in zwei Spalten gespeichert (Art und optionale Referenz), damit sich
/// spaeter ohne JSON-Funktionen nach Herkunft filtern laesst (ADR 0013, Punkt 8).
let actorToColumns (actor: Actor) : string * string option =
    match actor with
    | YnabMirror -> "YnabMirror", None
    | ComdirectImport -> "ComdirectImport", None
    | IngImport -> "IngImport", None
    | Rule (RuleId id) -> "Rule", Some (id.ToString())
    | UserInBb userId -> "UserInBb", Some (userIdText userId)
    | QuickAdd -> "QuickAdd", None
    | Bob -> "Bob", None
    // Die zweite Spalte ist frei benutzbares Text, kein reiner Guid-Slot: der
    // Order-ID-Abgleich legt hier die Bestell-Id ab statt einer RuleId.
    | OrderIdMatch orderId -> "OrderIdMatch", Some orderId
    | DepotFetch -> "DepotFetch", None

let actorFromColumns (kind: string) (actorRef: string option) : Result<Actor, string> =
    match kind, actorRef with
    | "YnabMirror", _ -> Ok YnabMirror
    | "ComdirectImport", _ -> Ok ComdirectImport
    | "IngImport", _ -> Ok IngImport
    | "Rule", Some id -> Ok (Rule (RuleId (Guid.Parse id)))
    | "Rule", None -> Error "Actor 'Rule' ohne RuleId gespeichert"
    // Bis infrastructure-dt2ta schrieb BB keine Referenz; alle diese Ereignisse sind von Roman.
    | "UserInBb", reference -> userOfReference reference |> Result.map UserInBb
    | "QuickAdd", _ -> Ok QuickAdd
    | "Bob", _ -> Ok Bob
    | "OrderIdMatch", Some orderId -> Ok (OrderIdMatch orderId)
    | "OrderIdMatch", None -> Error "Actor 'OrderIdMatch' ohne OrderId gespeichert"
    | "DepotFetch", _ -> Ok DepotFetch
    | other, _ -> Error $"Unbekannter Actor: {other}"
