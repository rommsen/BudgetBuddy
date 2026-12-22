module LedgerLinkedPairDiscardMemoTests

// Verwerfen und Memo an einem Übertrag, dessen andere Seite eine vorhandene Buchung ist (ledger-s5ytq, ADR 0113 Nachtrag
// ledger-s5ytq, ohne YNAB-Ziel): verbunden beim Setzen (ledger-g4d0b) oder ein Import, der BBs Gegenbuchung ersetzt hat
// (ledger-xbgv2).
//
//  * reine Domäne: `transferPairOrigin` unterscheidet BBs eigene Gegenbuchung von einer vorhandenen Buchung;
//  * Befehle gegen In-Memory-SQLite: `discardCapturedBooking` löst die Verbindung statt die vorhandene Buchung
//    wegzunehmen, `setEntryMemo` führt das Memo nur im Paar mit BBs eigener Gegenbuchung nach;
//  * Lesesicht: die Liste des Zielkontos zeigt nach dem Verwerfen den neuen Stand der anderen Seite.
// Alle Namen, Beträge und Ids sind künstlich.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open CounterpartTakeoverFixture

let private run (work: Async<'T>) = Async.RunSynchronously work
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 11)

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

/// Eigene Kategorien, sonst nirgends in `src/Tests` (die In-Memory-DB ist geteilt).
let private catBefore : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000005a1"); CategoryName = "Sparen s5ytq" }
let private catOwn : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000005a2"); CategoryName = "Bargeld s5ytq" }

// ============================================
// Rein: BBs eigene Gegenbuchung oder vorhandene Buchung
// ============================================

let private actingId, otherId, importId = newEntryId (), newEntryId (), newEntryId ()
let private ownLedger = LedgerAccountId (Guid.NewGuid())
let private targetYnab = LedgerAccountId (Guid.NewGuid())

/// Übertrag setzen an der handelnden Seite, die noch keiner war, mit der Kategorie davor.
let private targetSet (oldCategory: CategoryRef option) (counterpart: EntryId) : LedgerEventBody =
    EntryTransferTargetSetInBb {
        OldCategory = oldCategory; OldPayee = Some "Roman Beispiel"; OldTransferAccountId = None
        NewTransferAccountId = targetYnab; NewTransferAccountName = "Tagesgeld"; TransferPayeeId = None
        NewPayee = Some "Transfer : Tagesgeld"; CounterpartEntryId = Some counterpart }

let private addedFor (partner: EntryId) : LedgerEventBody =
    TransferCounterpartAddedInBb {
        AccountId = LedgerAccountId (Guid.NewGuid()); PartnerEntryId = partner; PartnerAccountId = Some ownLedger
        PartnerAccountName = "Bargeld"; Date = day; Amount = eur 200m; Payee = None; Memo = None
        Cleared = Uncleared; Approved = true }

let private linkedTo (partner: EntryId) : LedgerEventBody =
    TransferCounterpartLinkedInBb {
        PartnerEntryId = partner; PartnerAccountId = Some ownLedger; PartnerAccountName = "Bargeld"
        PreviousCategory = Some catBefore }

let private tookOver (partner: EntryId) (replaced: EntryId) : LedgerEventBody =
    EntryTookOverTransferCounterpartOnImport {
        PartnerEntryId = partner; PartnerAccountId = Some ownLedger; PartnerAccountName = "Bargeld"
        ReplacedCounterpartEntryId = replaced; ReplacedCounterpartDate = day }

let private replacedBy (oldCounterpart: EntryId) (newCounterpart: EntryId) : LedgerEventBody =
    TransferCounterpartReplacedOnImport { OldCounterpartEntryId = oldCounterpart; NewCounterpartEntryId = newCounterpart }

let private revoked (counterpart: EntryId) (partner: EntryId) : LedgerEventBody =
    CounterpartTakeoverRevokedInBb { ImportEntryId = importId; CounterpartEntryId = counterpart; PartnerEntryId = partner }

let private memo (text: string) : LedgerEventBody = EntryMemoChangedInBb { OldMemo = None; NewMemo = Some text }

[<Tests>]
let originTests =
    testList "Verbundenes Paar: BBs eigene Gegenbuchung oder vorhandene Buchung (rein)" [

        testCase "von BB angelegte Gegenbuchung: eigene Gegenbuchung, von beiden Seiten aus" <| fun () ->
            let acting = [ targetSet (Some catOwn) otherId; memo "später" ]
            let counterpart = [ addedFor actingId; memo "später" ]
            Expect.equal (transferPairOrigin actingId acting otherId counterpart) WithOwnCounterpart "an der Quelle"
            Expect.equal (transferPairOrigin otherId counterpart actingId acting) WithOwnCounterpart "an der Gegenbuchung"

        testCase "verbunden beim Setzen: vorhandene Buchung, mit der Kategorie von vor dem Verbinden" <| fun () ->
            let acting = [ targetSet (Some catOwn) otherId ]
            let linked = [ linkedTo actingId; memo "später" ]
            Expect.equal (transferPairOrigin actingId acting otherId linked) (WithExistingEntry (Some catBefore)) "von der handelnden Seite"
            Expect.equal (transferPairOrigin otherId linked actingId acting) (WithExistingEntry (Some catOwn)) "von der verbundenen Seite"

        testCase "Import hat die Gegenbuchung ersetzt: vorhandene Buchung, von beiden Seiten aus" <| fun () ->
            let partner = [ targetSet (Some catOwn) otherId; replacedBy otherId importId ]
            let import = [ tookOver actingId otherId; memo "später" ]
            Expect.equal (transferPairOrigin actingId partner importId import) (WithExistingEntry None) "der Import hatte keine Kategorie"
            Expect.equal (transferPairOrigin importId import actingId partner) (WithExistingEntry (Some catOwn)) "vom Import aus"

        testCase "Ersetzen zurückgenommen: das Paar mit der Gegenbuchung ist wieder eins mit eigener Gegenbuchung" <| fun () ->
            // Der Import trägt nach dem Zurücknehmen beide Ereignisse; ohne das Zurücknehmen wäre er die vorhandene Buchung.
            let partner = [ targetSet (Some catOwn) otherId; replacedBy otherId importId; revoked otherId actingId ]
            let importRevoked = [ tookOver actingId otherId; revoked otherId actingId ]
            Expect.equal (transferPairOrigin importId importRevoked actingId partner) WithOwnCounterpart "vom Import aus"
            Expect.equal (transferPairOrigin actingId partner importId importRevoked) WithOwnCounterpart "von der Partnerseite aus"
            let partnerBefore = [ targetSet (Some catOwn) otherId; replacedBy otherId importId ]
            let importBefore = [ tookOver actingId otherId ]
            Expect.equal
                (transferPairOrigin importId importBefore actingId partnerBefore)
                (WithExistingEntry (Some catOwn))
                "ohne das Zurücknehmen ist es ein Paar mit vorhandener Buchung"

        testCase "ein Paar aus der Zeit mit YNAB-Ziel (vom Spiegel beobachtet) gilt wie bisher als eines mit Gegenbuchung" <| fun () ->
            let observed (counterpart: EntryId) =
                EntryTransferCounterpartObservedInYnab { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-s5ytq" }
            let side = [ memo "a"; observed otherId ]
            let other = [ memo "b"; observed actingId ]
            Expect.equal (transferPairOrigin actingId side otherId other) WithOwnCounterpart "von der einen Seite"
            Expect.equal (transferPairOrigin otherId other actingId side) WithOwnCounterpart "von der anderen Seite"
    ]

// ============================================
// Befehle und Lesesicht
// ============================================

/// Zwei Konten (Bargeld und Tagesgeld): auf Bargeld Romans Erfassung über −200 am `day` mit Kategorie, auf Tagesgeld
/// die andere Seite über +200 einen Tag später, als Bankimport oder als Erfassung, mit Kategorie und Memo.
type private Scene = {
    Cash: LedgerAccountId
    CashName: string
    Savings: LedgerAccountId
    SavingsYnab: YnabAccountId
    Captured: EntryId
    Other: EntryId
}

let private bankPayee = "Eigene Überweisung"
let private bankMemo = "Verwendungszweck Bank"

let private sceneOf (otherIsImport: bool) : Scene =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let cash, savings = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    let cashYnab, savingsYnab = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    let cashName = $"Bargeld {suffix}"
    saveAccount cash cashYnab cashName
    saveAccount savings savingsYnab $"Tagesgeld {suffix}"
    let captured, other = newEntryId (), newEntryId ()
    let otherBody =
        if otherIsImport then
            EntryImportedFromComdirect {
                AccountId = savings; ImportId = $"BB:s5ytq-{Guid.NewGuid():N}"; ComdirectReference = $"s5ytq-{Guid.NewGuid():N}"
                Date = day.AddDays 1.0; Amount = eur 200m; Payee = Some bankPayee; Memo = Some bankMemo
                Cleared = Cleared; Approved = false; FlagColor = None; FlagName = None }
        else
            CashExpenseAdded {
                AccountId = savings; Date = day.AddDays 1.0; Amount = eur 200m; Payee = Some bankPayee
                Memo = Some bankMemo; Category = Some catBefore; Cleared = Cleared; Approved = true; ImportId = None }
    appendAndApply [
        { EntryId = captured; OccurredAt = at; Actor = romanInBb
          Body =
            CashExpenseAdded {
                AccountId = cash; Date = day; Amount = eur -200m; Payee = Some "Roman Beispiel"; Memo = Some "Einzahlung"
                Category = Some catOwn; Cleared = Cleared; Approved = true; ImportId = None } }
        { EntryId = other; OccurredAt = at; Actor = (if otherIsImport then ComdirectImport else romanInBb); Body = otherBody }
    ]
    |> run
    if otherIsImport then
        // Der Import bekommt vor dem Verbinden eine Kategorie, damit „Kategorie von davor“ etwas prüft.
        setEntryCategory (romanAt at) other (Some catBefore.CategoryId) |> run |> unwrap |> ignore
    { Cash = cash; CashName = cashName; Savings = savings; SavingsYnab = savingsYnab; Captured = captured; Other = other }

/// Übertrag ohne YNAB-Ziel von der Erfassung auf Tagesgeld: BB verbindet die andere Seite.
let private link (s: Scene) : unit =
    let outcome = setEntryTransfer (romanAt at) s.Captured s.Savings |> run |> unwrap
    Expect.equal outcome.LinkedCounterpartDate (Some (day.AddDays 1.0)) "verbunden, nicht angelegt"

/// Die Szene mit einem Import, der BBs Gegenbuchung ersetzt hat: die Erfassung bekommt zuerst eine Gegenbuchung (kein
/// passender Umsatz), dann kommt der Umsatz und ersetzt sie, wie `pushBankImports` es schreibt.
type private TakeoverScene = { Scene: Scene; Counterpart: EntryId; Imported: EntryId }

let private takeoverScene () : TakeoverScene =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let cash, savings = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    let cashYnab, savingsYnab = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    let cashName = $"Bargeld {suffix}"
    saveAccount cash cashYnab cashName
    saveAccount savings savingsYnab $"Tagesgeld {suffix}"
    let captured = newEntryId ()
    appendAndApply [
        { EntryId = captured; OccurredAt = at; Actor = romanInBb
          Body =
            CashExpenseAdded {
                AccountId = cash; Date = day; Amount = eur -200m; Payee = Some "Roman Beispiel"; Memo = Some "Einzahlung"
                Category = Some catOwn; Cleared = Cleared; Approved = true; ImportId = None } } ]
    |> run
    setEntryTransfer (romanAt at) captured savings |> run |> unwrap |> ignore
    let counterpart = (entryOf captured).TransferEntryId |> Option.get
    let imported = newEntryId ()
    let creation =
        { EntryId = imported; OccurredAt = at; Actor = ComdirectImport
          Body =
            EntryImportedFromComdirect {
                AccountId = savings; ImportId = $"BB:s5ytq-{Guid.NewGuid():N}"; ComdirectReference = $"s5ytq-{Guid.NewGuid():N}"
                Date = day.AddDays 1.0; Amount = eur 200m; Payee = Some bankPayee; Memo = Some bankMemo
                Cleared = Cleared; Approved = false; FlagColor = None; FlagName = None } }
    appendAndApply (
        creation :: counterpartTakeoverEvents at ComdirectImport imported (entryOf counterpart) (entryOf captured) cashName)
    |> run
    { Scene = { Cash = cash; CashName = cashName; Savings = savings; SavingsYnab = savingsYnab; Captured = captured; Other = imported }
      Counterpart = counterpart
      Imported = imported }

let private discard (entryId: EntryId) : Result<unit, string> =
    discardCapturedBooking (romanAt at) loadEntryOrigin entryId |> run

let private memoAt (entryId: EntryId) (text: string) : unit =
    setEntryMemo (romanAt at) entryId text |> run |> unwrap |> ignore

/// Die Prüfung aus den Kriterien zum Verwerfen: an der Erfassung das Verwerfen, an der anderen Seite das Lösen und kein
/// Wegnehmen; sie lebt, ist kein Übertrag, trägt Payee, Memo und Kategorie von davor; der Saldo ihres Kontos bleibt.
let private expectDiscardedAndUnlinked (s: Scene) (category: CategoryRef option) (balanceBefore: decimal) =
    Expect.equal (eventTypesOf s.Captured |> List.last) "EntryDiscardedInBb" "Erfassung verworfen"
    Expect.equal (entryOf s.Captured).Removal (Some DiscardedInBb) "Erfassung weg"
    let types = eventTypesOf s.Other
    Expect.equal (List.last types) "TransferCounterpartUnlinkedInBb" "andere Seite gelöst"
    Expect.isFalse (List.contains "TransferCounterpartRemovedInBb" types) "andere Seite nicht weggenommen"
    let other = entryOf s.Other
    Expect.isNone other.Removal "andere Seite lebt"
    Expect.equal (other.TransferEntryId, other.TransferAccountId) (None, None) "kein Übertrag mehr"
    Expect.equal (other.Payee, other.Memo, other.Category) (Some bankPayee, Some bankMemo, category) "Payee, Memo und Kategorie von davor"
    Expect.equal (balanceOf s.Savings) balanceBefore "Saldo des Zielkontos unverändert"

let private pageQueryOn (account: LedgerAccountId) : LedgerEntryPageQuery =
    let (LedgerAccountId id) = account
    { AccountId = Some id; Scope = EveryAccount; Page = 0; PageSize = 100; LocallyRemoved = 0; IncludeDeleted = false; OnlyNeedsReview = false
      OnlyAskLena = false; WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None; Search = None
      AmountMin = None; AmountMax = None; AmountDirection = AllDirections; Sort = LedgerSort.defaultSort }

[<Tests>]
let handlerTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            upsertCategories [
                for c in [ catBefore; catOwn ] ->
                    { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false } ]
            |> run
            body ())
    // Geteilt: die In-Memory-DB, nacheinander in `TestGroups.InMemoryDb`; jeder Testfall hat eigene Konten und Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Verbundenes Paar: Verwerfen und Memo" [

        // Regression ledger-s5ytq: vor dem Fix schrieb Verwerfen `TransferCounterpartRemovedInBb` am Bankimport.
        testCase "Verwerfen einer Erfassung, verbunden mit einem Bankimport, löst die Verbindung; der Import lebt" <| fun () ->
            let s = sceneOf true
            link s
            let balanceBefore = balanceOf s.Savings
            Expect.equal (discard s.Captured) (Ok ()) "verworfen"
            expectDiscardedAndUnlinked s (Some catBefore) balanceBefore

        // Regression ledger-s5ytq: vor dem Fix schrieb Verwerfen `TransferCounterpartRemovedInBb` an der verbundenen Erfassung.
        testCase "Verwerfen einer Erfassung, verbunden mit einer anderen Erfassung, löst die Verbindung" <| fun () ->
            let s = sceneOf false
            link s
            let balanceBefore = balanceOf s.Savings
            Expect.equal (discard s.Captured) (Ok ()) "verworfen"
            expectDiscardedAndUnlinked s (Some catBefore) balanceBefore

        // Regression ledger-s5ytq: vor dem Fix schrieb Verwerfen der verbundenen Erfassung `TransferCounterpartRemovedInBb`
        // an der handelnden Seite.
        testCase "Verwerfen der verbundenen Erfassung selbst löst die Verbindung; die handelnde Seite lebt mit ihrer Kategorie" <| fun () ->
            let s = sceneOf false
            link s
            let balanceBefore = balanceOf s.Cash
            Expect.equal (discard s.Other) (Ok ()) "verworfen"
            Expect.equal (entryOf s.Other).Removal (Some DiscardedInBb) "verbundene Erfassung weg"
            let types = eventTypesOf s.Captured
            Expect.equal (List.last types) "TransferCounterpartUnlinkedInBb" "handelnde Seite gelöst"
            Expect.isFalse (List.contains "TransferCounterpartRemovedInBb" types) "handelnde Seite nicht weggenommen"
            let captured = entryOf s.Captured
            Expect.isNone captured.Removal "handelnde Seite lebt"
            Expect.equal (captured.TransferEntryId, captured.TransferAccountId) (None, None) "kein Übertrag mehr"
            Expect.equal
                (captured.Payee, captured.Memo, captured.Category)
                (Some "Roman Beispiel", Some "Einzahlung", Some catOwn)
                "Payee, Memo und Kategorie von vor dem Setzen"
            Expect.equal (balanceOf s.Cash) balanceBefore "Saldo des Bargeldkontos unverändert"

        // Regression ledger-s5ytq: vor dem Fix schrieb Verwerfen `TransferCounterpartRemovedInBb` am Import, der die
        // Gegenbuchung ersetzt hatte.
        testCase "Verwerfen einer Erfassung, deren Gegenbuchung ein Import ersetzt hat, löst die Verbindung zum Import" <| fun () ->
            let t = takeoverScene ()
            let balanceBefore = balanceOf t.Scene.Savings
            Expect.equal balanceBefore 200m "nur der Import zählt"
            Expect.equal (discard t.Scene.Captured) (Ok ()) "verworfen"
            expectDiscardedAndUnlinked t.Scene None balanceBefore
            Expect.equal (entryOf t.Counterpart).Removal (Some (CounterpartRemovedInBb ReplacedByImport)) "die Gegenbuchung bleibt ersetzt"

        testCase "Verwerfen einer Erfassung mit BBs eigener Gegenbuchung nimmt sie weiter weg" <| fun () ->
            let t = takeoverScene ()
            // Eine zweite Erfassung ohne passende Buchung: BB legt die Gegenbuchung an.
            let captured = newEntryId ()
            appendAndApply [
                { EntryId = captured; OccurredAt = at; Actor = romanInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = t.Scene.Cash; Date = day.AddDays 20.0; Amount = eur -30m; Payee = None; Memo = None
                        Category = Some catOwn; Cleared = Cleared; Approved = true; ImportId = None } } ]
            |> run
            setEntryTransfer (romanAt at) captured t.Scene.Savings |> run |> unwrap |> ignore
            let counterpart = (entryOf captured).TransferEntryId |> Option.get
            Expect.equal (discard captured) (Ok ()) "verworfen"
            Expect.equal (entryOf counterpart).Removal (Some (CounterpartRemovedInBb PartnerDiscarded)) "Gegenbuchung weggenommen"

        testCase "fehlt das Konto der Erfassung im Kassenbuch, lehnt Verwerfen am verbundenen Paar ohne Ereignis ab" <| fun () ->
            let s = sceneOf true
            let orphan = newEntryId ()
            let created =
                { EntryId = orphan; OccurredAt = at; Actor = romanInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = LedgerAccountId (Guid.NewGuid()); Date = day; Amount = eur -200m; Payee = None
                        Memo = None; Category = Some catOwn; Cleared = Cleared; Approved = true; ImportId = None } }
            let set = { EntryId = orphan; OccurredAt = at; Actor = romanInBb; Body = targetSet (Some catOwn) s.Other }
            let orphanEntry = replay [ created; set ] |> Option.get
            appendAndApply (
                [ created; set ] @ transferPairEvents (romanAt at) orphanEntry (Some (entryOf s.Other)) (CounterpartLinked (None, "Bargeld")))
            |> run
            let before = eventTypesOf orphan, eventTypesOf s.Other
            Expect.equal (discard orphan) (Error discardUnlinkAccountUnknownText) "abgelehnt"
            Expect.equal (eventTypesOf orphan, eventTypesOf s.Other) before "kein Ereignis"

        testCase "Liste des Zielkontos nach dem Verwerfen: die gelöste Seite ohne Übertrag, mit Payee und Kategorie von davor" <| fun () ->
            // Der Client lädt nach dem Verwerfen die Liste neu (`RefreshEntries`, LedgerBackgroundRefreshTests); diese
            // Lesesicht liefert sie.
            let s = sceneOf true
            link s
            discard s.Captured |> unwrap
            let (EntryId other) = s.Other
            let row =
                (Ledger.QueryHandlers.getLedgerEntriesPage (pageQueryOn s.Savings) |> run).Entries
                |> List.find (fun e -> e.Id = other)
            Expect.isNone row.TransferAccountId "kein Übertrag"
            Expect.equal (row.Payee, row.CategoryName) (Some bankPayee, Some catBefore.CategoryName) "Payee und Kategorie"

        // Regression ledger-s5ytq: vor dem Fix trug die verbundene Buchung danach das Memo der handelnden Seite, und nach
        // dem Aufheben kam ihr ursprüngliches Memo nicht zurück.
        testCase "Memo an einer Seite eines verbundenen Paars lässt das Memo der vorhandenen Buchung, von beiden Seiten aus" <| fun () ->
            let s = sceneOf true
            link s
            memoAt s.Captured "Bargeld zur Bank"
            Expect.equal (entryOf s.Other).Memo (Some bankMemo) "von der handelnden Seite aus"
            setEntryCategory (romanAt at) s.Captured None |> run |> unwrap |> ignore
            Expect.isNone (entryOf s.Other).TransferEntryId "gelöst"
            Expect.equal (entryOf s.Other).Memo (Some bankMemo) "nach dem Aufheben ihr ursprüngliches Memo"
            let t = sceneOf true
            link t
            memoAt t.Other "Bankeingang"
            Expect.equal (entryOf t.Captured).Memo (Some "Einzahlung") "von der verbundenen Seite aus"

        // Regression ledger-s5ytq: vor dem Fix trug der Import danach das Memo der Partnerseite statt seines Verwendungszwecks.
        testCase "Memo an der Partnerseite eines Imports, der die Gegenbuchung ersetzt hat: das Memo des Imports bleibt" <| fun () ->
            let t = takeoverScene ()
            memoAt t.Scene.Captured "Bargeld zur Bank"
            Expect.equal (entryOf t.Imported).Memo (Some bankMemo) "Verwendungszweck bleibt"
            memoAt t.Imported "Bankeingang"
            Expect.equal (entryOf t.Scene.Captured).Memo (Some "Bargeld zur Bank") "vom Import aus folgt nichts"

        testCase "Memo an einer Seite mit BBs eigener Gegenbuchung: die Gegenbuchung trägt das neue Memo" <| fun () ->
            let t = takeoverScene ()
            let captured = newEntryId ()
            appendAndApply [
                { EntryId = captured; OccurredAt = at; Actor = romanInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = t.Scene.Cash; Date = day.AddDays 20.0; Amount = eur -30m; Payee = None; Memo = None
                        Category = Some catOwn; Cleared = Cleared; Approved = true; ImportId = None } } ]
            |> run
            setEntryTransfer (romanAt at) captured t.Scene.Savings |> run |> unwrap |> ignore
            let counterpart = (entryOf captured).TransferEntryId |> Option.get
            memoAt captured "Kasse"
            Expect.equal (entryOf counterpart).Memo (Some "Kasse") "Gegenbuchung nachgeführt"
            memoAt counterpart "Kasse 2"
            Expect.equal (entryOf captured).Memo (Some "Kasse 2") "von der Gegenbuchung aus wie bisher"

        // Regression ledger-s5ytq (Review): vor dem Fix zog Ziel wechseln am Import, der die Gegenbuchung ersetzt hat, das
        // Paar ins neue Zielkonto. Danach war das Paar nicht mehr als ersetzt erkennbar, und Verwerfen der Erfassung nahm
        // den Bankimport weg (Roman 2026-12-13: Ziel wechseln an einem Paar mit vorhandener Buchung lehnt ab).
        testCase "Ziel wechseln an einem Paar, dessen Gegenbuchung ein Import ersetzt hat, lehnt von beiden Seiten ohne Ereignis ab" <| fun () ->
            let t = takeoverScene ()
            let third, thirdYnab = LedgerAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            saveAccount third thirdYnab $"Depot {Guid.NewGuid():N}"
            let before () = eventTypesOf t.Imported, eventTypesOf t.Scene.Captured
            let snapshot = before ()
            Expect.equal
                (setEntryTransfer (romanAt at) t.Imported third |> run)
                (Error linkedPairRetargetReason)
                "am Import abgelehnt"
            // An der Partnerseite ist die andere Seite der Bankimport: R1 lehnt schon ab und verweist auf den Import, an dem
            // Aufheben die Verbindung löst.
            Expect.equal
                (setEntryTransfer (romanAt at) t.Scene.Captured third |> run)
                (Error transferPartnerBankImportReason)
                "an der Partnerseite abgelehnt"
            Expect.equal (before ()) snapshot "kein Ereignis"
    ]
