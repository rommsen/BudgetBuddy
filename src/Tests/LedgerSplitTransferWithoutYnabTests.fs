module LedgerSplitTransferWithoutYnabTests

// Übertragszeilen im Split ohne YNAB-Ziel (ledger-s2f8v, ADR 0112 Punkt 6, ADR 0113 Nachtrag ledger-s2f8v): BB legt je
// Übertragszeile eine Gegenbuchung im Konto des Zeilenziels an und zieht sie beim Speichern der Aufteilung, beim Löschen,
// Verwerfen und Wiederherstellen im selben Anhängen nach. Zeile und Gegenbuchung ordnet BB über Zielkonto und Betrag zu.
//
// Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`). Ohne Ziel bekommen die Befehle `None` statt der
// YNAB-Werkzeuge; ein YNAB-Aufruf ist so nicht möglich. Die Split-Befehle haben ohne Werkzeuge keinen Spiegel-Auslöser
// (`withMirrorAfterArrival` mit `None`), Löschen, Verwerfen und Wiederherstellen zählen ihn. Die Planung selbst
// (`splitCounterpartEvents`) prüft die reine Liste am Ende.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open WithoutYnabFixture

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc)

/// Eigene Kategorie-Id, sonst nirgends in `src/Tests` (geteilte In-Memory-DB).
let private catS : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f8a"); CategoryName = "Lebensmittel ohne YNAB" }

let private run (a: Async<'a>) : 'a = Async.RunSynchronously a

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

/// Die Konten eines Testfalls: A (Giro), B (Bar), C (Tagesgeld) offen, ein geschlossenes; alle ohne Übertrags-Payee.
type private Accounts = {
    A: YnabAccountId
    B: YnabAccountId
    C: YnabAccountId
    Closed: YnabAccountId
    LedgerA: LedgerAccountId
    LedgerB: LedgerAccountId
    LedgerC: LedgerAccountId
    NameA: string
    NameB: string
    NameC: string
}

let private freshAccounts () : Accounts =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let ynab () = YnabAccountId (Guid.NewGuid())
    let ledger () = LedgerAccountId (Guid.NewGuid())
    let a, b, c, closed = ynab (), ynab (), ynab (), ynab ()
    let la, lb, lc = ledger (), ledger (), ledger ()
    let save id acc name isClosed =
        saveMirroredAccount { Id = id; Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored acc; Closed = isClosed } None None
        |> run
    save la a $"Giro {suffix}" false
    save lb b $"Bar {suffix}" false
    save lc c $"Tagesgeld {suffix}" false
    save (ledger ()) closed $"Altes Konto {suffix}" true
    { A = a; B = b; C = c; Closed = closed; LedgerA = la; LedgerB = lb; LedgerC = lc
      NameA = $"Giro {suffix}"; NameB = $"Bar {suffix}"; NameC = $"Tagesgeld {suffix}" }

let private seedCategories () =
    upsertCategories [ { Id = catS.CategoryId; Name = catS.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false } ]
    |> run

let private ledgerOf (accounts: Accounts) (target: YnabAccountId) : LedgerAccountId =
    if target = accounts.A then accounts.LedgerA
    elif target = accounts.B then accounts.LedgerB
    elif target = accounts.C then accounts.LedgerC
    else failtest $"Unbekanntes Testkonto {target}"

let private nameOf (accounts: Accounts) (target: YnabAccountId) : string =
    if target = accounts.A then accounts.NameA
    elif target = accounts.B then accounts.NameB
    elif target = accounts.C then accounts.NameC
    else "Altes Konto"

/// Eine Kategoriezeile.
let private cat (amount: decimal) (memo: string option) : TransactionSplit =
    { Target = ToCategory (catS.CategoryId, catS.CategoryName); Amount = eur amount; Memo = memo }

/// Eine Übertragszeile auf `target`.
let private tr (accounts: Accounts) (target: YnabAccountId) (amount: decimal) (memo: string option) : TransactionSplit =
    { Target = ToTransfer (target, nameOf accounts target); Amount = eur amount; Memo = memo }

/// Kartenzahlung im Giro (A), aus YNAB gespiegelt: −50, Kategorie, Memo „Einkauf“.
let private seedPayment (accounts: Accounts) : EntryId * string =
    let id = newEntryId ()
    let ynabId = $"ynab-s2f8v-{Guid.NewGuid()}"
    appendAndApply [
        { EntryId = id; OccurredAt = at; Actor = YnabMirror
          Body =
            EntryObservedInYnab {
                AccountId = accounts.LedgerA; YnabTransactionId = ynabId; ImportId = None; Date = day
                Amount = eur -50m; Payee = Some "Markt"; Memo = Some "Einkauf"; Category = Some catS; Splits = []
                Cleared = Cleared; TransferAccountId = None; TransferYnabTransactionId = None; Approved = true
                FlagColor = None; FlagName = None } }
    ]
    |> run
    id, ynabId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> run |> Option.get

let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> run |> List.map (fun r -> r.EventType)

let private bodiesOf (entryId: EntryId) : LedgerEventBody list =
    loadEventsForEntry entryId |> run |> List.map (fun r -> r.Event.Body)

let private lastBody (entryId: EntryId) : LedgerEventBody = bodiesOf entryId |> List.last

let private liveIn (account: LedgerAccountId) : Entry list =
    loadEntriesForAccount account |> run |> List.filter (fun e -> e.Removal.IsNone)

let private balanceOf (account: LedgerAccountId) : decimal = liveIn account |> List.sumBy (fun e -> e.Amount.Amount)

let private balances (accounts: Accounts) : decimal * decimal * decimal =
    balanceOf accounts.LedgerA, balanceOf accounts.LedgerB, balanceOf accounts.LedgerC

/// Die lebenden Buchungen in A, B und C, die per `TransferEntryId` auf `split` zeigen.
let private liveCounterpartsOf (accounts: Accounts) (split: EntryId) : Entry list =
    [ accounts.LedgerA; accounts.LedgerB; accounts.LedgerC ]
    |> List.collect liveIn
    |> List.filter (fun e -> e.TransferEntryId = Some split)

/// Die Invariante nach jedem Fall, aus dem gelesenen Zustand und ohne Wissen aus dem Handler: die lebenden Gegenbuchungen
/// der Buchung und ihre Übertragszeilen stimmen als Mehrfachmenge (Konto, minus Betrag) überein, und die Zuordnung der
/// Buchung zeigt genau auf diese Gegenbuchungen. Eine gelöschte Buchung hat keine lebende Gegenbuchung.
let private expectInvariant (label: string) (accounts: Accounts) (split: EntryId) =
    let entry = entryOf split
    let live = liveCounterpartsOf accounts split
    if entry.Removal.IsSome then
        Expect.isEmpty live $"{label}: gelöschte Buchung ohne lebende Gegenbuchung"
    else
        let fromLines =
            entry.Splits
            |> List.choose (fun s ->
                match s.Target with
                | ToTransfer (target, _) -> Some (ledgerOf accounts target, -s.Amount.Amount)
                | _ -> None)
            |> List.sort
        let fromCounterparts = live |> List.map (fun c -> c.AccountId, c.Amount.Amount) |> List.sort
        Expect.equal fromCounterparts fromLines $"{label}: Gegenbuchungen und Übertragszeilen stimmen überein"
        Expect.equal
            (entry.SplitTransferCounterparts |> Map.toList |> List.map snd |> List.sort)
            (live |> List.map (fun c -> c.Id) |> List.sort)
            $"{label}: die Zuordnung zeigt auf genau die lebenden Gegenbuchungen"

/// Kein Fehlschlag und kein Sende-Ereignis an der Buchung.
let private noFailure (label: string) (entryId: EntryId) =
    let entry = entryOf entryId
    Expect.isNone entry.CategorizationWriteBackFailure $"{label}: kein Kategorie-Fehlschlag"
    Expect.isNone entry.AmountWriteBackFailure $"{label}: kein Betrags-Fehlschlag"
    Expect.isNone entry.MemoWriteBackFailure $"{label}: kein Memo-Fehlschlag"
    Expect.isFalse
        (eventTypesOf entryId |> List.exists (fun t -> t.EndsWith "WriteBackFailed" || t.EndsWith "SentToYnab"))
        $"{label}: kein Fehlschlag- und kein Sende-Ereignis"

/// `noFailure` an der Buchung und an jeder Buchung, die je auf sie gezeigt hat.
let private noFailureInGroup (label: string) (accounts: Accounts) (split: EntryId) =
    noFailure label split
    [ accounts.LedgerA; accounts.LedgerB; accounts.LedgerC ]
    |> List.collect (fun a -> loadEntriesForAccount a |> run)
    |> List.filter (fun e -> e.TransferEntryId = Some split)
    |> List.iter (fun e -> noFailure $"{label}, Gegenbuchung" e.Id)

let private splitsWithout (entryId: EntryId) (lines: TransactionSplit list) =
    setEntrySplits at None entryId lines |> run

let private counterpartsOf (split: EntryId) : Map<string, EntryId> = (entryOf split).SplitTransferCounterparts

/// Die eine Gegenbuchung der Aufteilung in `account`.
let private counterpartIn (accounts: Accounts) (split: EntryId) (account: LedgerAccountId) : Entry =
    liveCounterpartsOf accounts split |> List.filter (fun c -> c.AccountId = account) |> List.exactlyOne

let private deleteWithout (triggers: int ref) (entryId: EntryId) =
    deleteEntry at None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> run

let private discardWithout (triggers: int ref) (entryId: EntryId) =
    discardCapturedBooking at loadEntryOrigin None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> run

let private restoreWithout (triggers: int ref) (entryId: EntryId) =
    restoreDeletedEntry at None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> run

let private expectRefused (label: string) (expected: string) (result: Result<'a, string>) =
    Expect.equal (result |> Result.map ignore) (Error expected) label

/// Die Kartenzahlung mit Kategoriezeile (−43) und Übertragszeile nach Bar (−7), ohne Ziel gespeichert.
let private seedCashSplit (accounts: Accounts) : EntryId =
    let split, _ = seedPayment accounts
    splitsWithout split [ cat -43m None; tr accounts accounts.B -7m None ] |> unwrap |> ignore
    split

/// Ein Alt-Split aus YNAB: Aufteilung in A mit Übertragszeile nach B (−7) und YNABs Gegenbuchung in B, vom Spiegel
/// verknüpft (Schlüssel ist die Subtransaction-Id). Liefert Aufteilung, Gegenbuchung und Schlüssel.
let private seedMirroredSplit (accounts: Accounts) : EntryId * EntryId * string =
    let observedIn account amount splits transferAccount =
        let id = newEntryId ()
        let ynabId = $"ynab-s2f8v-{Guid.NewGuid()}"
        appendAndApply [
            { EntryId = id; OccurredAt = at; Actor = YnabMirror
              Body =
                EntryObservedInYnab {
                    AccountId = account; YnabTransactionId = ynabId; ImportId = None; Date = day
                    Amount = eur amount; Payee = Some "Markt"; Memo = None; Category = None; Splits = splits
                    Cleared = Cleared; TransferAccountId = transferAccount; TransferYnabTransactionId = None
                    Approved = true; FlagColor = None; FlagName = None } }
        ]
        |> run
        id, ynabId
    let split, splitYnab = observedIn accounts.LedgerA -50m [ cat -43m None; tr accounts accounts.B -7m None ] None
    let line, lineYnab = observedIn accounts.LedgerB 7m [] (Some accounts.LedgerA)
    let key = $"sub-s2f8v-{Guid.NewGuid()}"
    appendAndApply [
        { EntryId = line; OccurredAt = at; Actor = YnabMirror
          Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = split; CounterpartYnabTransactionId = splitYnab } }
        { EntryId = split; OccurredAt = at; Actor = YnabMirror
          Body =
            EntrySplitTransferCounterpartObservedInYnab {
                YnabSubtransactionId = key; CounterpartEntryId = line
                CounterpartYnabTransactionId = lineYnab; SplitAmount = eur -7m } }
    ]
    |> run
    split, line, key

/// Ein veralteter Zeiger: die Kartenzahlung in A mit Übertragszeile nach B (−7) und ihrer Gegenbuchung in B (`stale`);
/// dann ersetzt YNAB die Aufteilung (`EntryReplacedInYnab` leert die Zuordnung), und der Spiegel verknüpft eine neue
/// Gegenbuchung in B (`fresh`). `stale` zeigt weiter per `TransferEntryId` auf die Aufteilung, steht aber nicht mehr in
/// ihrer Zuordnung; die Zahl der Übertragszeilen ist gleich der Zahl der bekannten Gegenbuchungen. Liefert Aufteilung,
/// `stale` und `fresh`.
let private seedStaleCounterpart (accounts: Accounts) : EntryId * EntryId * EntryId =
    let split, splitYnab = seedPayment accounts
    splitsWithout split [ cat -43m None; tr accounts accounts.B -7m None ] |> unwrap |> ignore
    let stale = (counterpartIn accounts split accounts.LedgerB).Id
    let replacedYnab = $"ynab-s2f8v-{Guid.NewGuid()}"
    let fresh = newEntryId ()
    let freshYnab = $"ynab-s2f8v-{Guid.NewGuid()}"
    let key = $"sub-s2f8v-{Guid.NewGuid()}"
    appendAndApply [
        { EntryId = split; OccurredAt = at; Actor = UserInBb
          Body = EntryReplacedInYnab { OldYnabTransactionId = splitYnab; NewYnabTransactionId = replacedYnab; NewImportId = None } }
        { EntryId = fresh; OccurredAt = at; Actor = YnabMirror
          Body =
            EntryObservedInYnab {
                AccountId = accounts.LedgerB; YnabTransactionId = freshYnab; ImportId = None; Date = day
                Amount = eur 7m; Payee = Some "Markt"; Memo = None; Category = None; Splits = []
                Cleared = Cleared; TransferAccountId = Some accounts.LedgerA; TransferYnabTransactionId = None
                Approved = true; FlagColor = None; FlagName = None } }
        { EntryId = fresh; OccurredAt = at; Actor = YnabMirror
          Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = split; CounterpartYnabTransactionId = replacedYnab } }
        { EntryId = split; OccurredAt = at; Actor = YnabMirror
          Body =
            EntrySplitTransferCounterpartObservedInYnab {
                YnabSubtransactionId = key; CounterpartEntryId = fresh
                CounterpartYnabTransactionId = freshYnab; SplitAmount = eur -7m } }
    ]
    |> run
    split, stale, fresh

/// Die Sätze einer Sperre je nach gesperrter Buchung: die, an der Roman handelt (`Own`), eine Gegenbuchung der Aufteilung
/// (`Counterpart`) oder die aufgeteilte Ursprungsbuchung (`Origin`).
type private LockTexts = { Own: string; Counterpart: string; Origin: string }

/// Sperr-Ereignisse, je Durchlauf neu gebaut (die Ersatz-import_id darf nur an einer Buchung hängen). Seit dem Review zu
/// ledger-s2f8v (Roman, 2026-12-09) nennen die Sätze für eine andere Buchung der Gruppe die gesperrte Buchung; vorher
/// galten auch dort die Sätze der Buchung selbst. Gewollte Änderung.
let private locks : (string * (unit -> LedgerEventBody) * LockTexts) list =
    [ "zurückgehalten",
      (fun () -> EntryHeldAsPossibleDuplicate {
          Reason = "In YNAB steht eine Buchung mit gleichem Betrag."; MatchYnabTransactionId = "ynab-s2f8v-match"
          MatchEntryId = None; Match = { Date = day; Amount = eur 7m; Payee = None; CategoryName = None } }),
      { Own = possibleDuplicateLockedText; Counterpart = splitCounterpartHeldReason; Origin = splitOriginHeldReason }
      "offener Ersatz",
      (fun () -> EntryReplacementSentToYnab { OldYnabTransactionId = "ynab-s2f8v-alt"; NewImportId = $"BB:s2f8v-{Guid.NewGuid():N}:r1" }),
      { Own = replacementPendingWithoutYnabReason
        Counterpart = splitCounterpartReplacementPendingReason
        Origin = splitOriginReplacementPendingReason } ]

let private mergedBody () =
    EntryMergedIntoOtherObservedInYnab {
        SurvivorEntryId = newEntryId (); SurvivorYnabTransactionId = "ynab-s2f8v-bleibt"
        AbsorbedYnabTransactionId = "ynab-s2f8v-weg"; SurvivorPayee = None; SurvivorDate = day }

/// Zusammengelegt, mit denselben Rollen wie `locks`.
let private merged : string * (unit -> LedgerEventBody) * LockTexts =
    "zusammengelegt",
    mergedBody,
    { Own = entryRestoreMergedText; Counterpart = splitCounterpartMergedReason; Origin = splitOriginMergedReason }

/// Eine in BB erfasste Aufteilung im Giro (−50): Kategorie (−30), Übertragszeilen nach Bar (−7) und Tagesgeld (−13).
let private seedCapturedSplit (accounts: Accounts) : EntryId =
    let captured = newEntryId ()
    appendAndApply [
        { EntryId = captured; OccurredAt = at; Actor = UserInBb
          Body =
            CashExpenseAdded {
                AccountId = accounts.LedgerA; Date = day; Amount = eur -50m; Payee = Some "Markt"; Memo = None
                Category = Some catS; Cleared = Uncleared; Approved = false; ImportId = None } } ]
    |> run
    splitsWithout captured [ cat -30m None; tr accounts accounts.B -7m None; tr accounts accounts.C -13m None ] |> unwrap |> ignore
    captured

[<Tests>]
let splitTransferWithoutTargetTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`); jeder Fall legt eigene Konten und Buchungen mit eindeutigen
    // Ids an.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertragszeilen im Split ohne YNAB-Ziel (ledger-s2f8v)" [

        // --- Anlegen und Nachziehen ---

        testCase "Kartenzahlung mit Übertragszeile nach Bar: genau eine Gegenbuchung im Barkonto, unter einem Schlüssel mit bb:" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            let outcome = splitsWithout split [ cat -43m None; tr accounts accounts.B -7m None ] |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
            let counterpart = counterpartIn accounts split accounts.LedgerB
            match bodiesOf counterpart.Id with
            | [ TransferCounterpartAddedInBb p ] ->
                Expect.equal p.PartnerEntryId split "zeigt auf die Kartenzahlung"
                Expect.equal p.Amount (eur 7m) "minus Zeilenbetrag"
                Expect.equal p.Date day "Datum der Buchung"
                Expect.equal p.Payee (Some $"Transfer : {accounts.NameA}") "Payee Transfer : Girokonto"
                Expect.equal p.AccountId accounts.LedgerB "im Barkonto"
            | other -> failtest $"genau ein TransferCounterpartAddedInBb erwartet, war {other}"
            let map = counterpartsOf split
            Expect.equal (map |> Map.toList |> List.map snd) [ counterpart.Id ] "genau diese Gegenbuchung in der Zuordnung"
            Expect.isTrue (map |> Map.forall (fun key _ -> key.StartsWith "bb:")) "Schlüssel mit bb:"
            match lastBody split with
            | EntryRecategorized p -> Expect.equal p.SplitTransferCounterparts (Some map) "die Zuordnung steht im Ereignis"
            | other -> failtest $"EntryRecategorized erwartet, war {other}"
            Expect.equal (balances accounts) (-50m, 7m, 0m) "Salden A, B, C"
            expectInvariant "angelegt" accounts split
            noFailureInGroup "angelegt" accounts split

        testCase "zwei Übertragszeilen auf zwei Konten und eine Kategoriezeile: je Zielkonto genau eine Gegenbuchung" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            splitsWithout split [ tr accounts accounts.B -7m None; cat -30m None; tr accounts accounts.C -13m None ]
            |> unwrap |> ignore
            Expect.equal (counterpartIn accounts split accounts.LedgerB).Amount (eur 7m) "Bar: Gegenbetrag"
            Expect.equal (counterpartIn accounts split accounts.LedgerC).Amount (eur 13m) "Tagesgeld: Gegenbetrag"
            Expect.equal (balances accounts) (-50m, 7m, 13m) "Salden"
            expectInvariant "zwei Konten" accounts split
            noFailureInGroup "zwei Konten" accounts split

        testCase "zwei Übertragszeilen auf dasselbe Konto: zwei Gegenbuchungen; erneutes Speichern ohne Änderung schreibt nichts" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            let lines = [ tr accounts accounts.B -7m None; tr accounts accounts.B -7m None; cat -36m None ]
            splitsWithout split lines |> unwrap |> ignore
            let live = liveCounterpartsOf accounts split
            Expect.equal (live |> List.map (fun c -> c.AccountId, c.Amount.Amount)) [ accounts.LedgerB, 7m; accounts.LedgerB, 7m ] "zwei in Bar"
            let before = live |> List.map (fun c -> eventTypesOf c.Id)
            let splitBefore = eventTypesOf split
            let again = splitsWithout split lines |> unwrap
            Expect.equal again.Change CategoryUnchanged "unverändert"
            Expect.equal (live |> List.map (fun c -> eventTypesOf c.Id)) before "kein Ereignis an einer Gegenbuchung"
            Expect.equal (eventTypesOf split) splitBefore "kein Ereignis an der Buchung"
            Expect.equal (balances accounts) (-50m, 14m, 0m) "Salden"
            expectInvariant "dasselbe Konto" accounts split

        testCase "Betrag einer Übertragszeile geändert: EntryAmountChangedInBb an derselben Gegenbuchung" <| fun () ->
            let accounts = freshAccounts ()
            let split = seedCashSplit accounts
            let before = counterpartIn accounts split accounts.LedgerB
            let mapBefore = counterpartsOf split
            splitsWithout split [ cat -40m None; tr accounts accounts.B -10m None ] |> unwrap |> ignore
            let after = counterpartIn accounts split accounts.LedgerB
            Expect.equal after.Id before.Id "dieselbe Gegenbuchung"
            Expect.equal (lastBody after.Id) (EntryAmountChangedInBb { OldAmount = eur 7m; NewAmount = eur 10m }) "Betrag folgt"
            Expect.equal (counterpartsOf split) mapBefore "Zuordnung bleibt, Schlüssel und Gegenbuchung"
            Expect.equal (balances accounts) (-50m, 10m, 0m) "Salden"
            expectInvariant "Betrag" accounts split
            noFailureInGroup "Betrag" accounts split

        testCase "Ziel einer Zeile gewechselt: TransferCounterpartMovedInBb an derselben Gegenbuchung, bei neuem Betrag auch der Betrag" <| fun () ->
            let accounts = freshAccounts ()
            let split = seedCashSplit accounts
            let first = counterpartIn accounts split accounts.LedgerB
            splitsWithout split [ cat -43m None; tr accounts accounts.C -7m None ] |> unwrap |> ignore
            match bodiesOf first.Id |> List.skip 1 with
            | [ TransferCounterpartMovedInBb p ] ->
                Expect.equal (p.OldAccountId, p.NewAccountId, p.PartnerEntryId) (accounts.LedgerB, accounts.LedgerC, split) "von Bar nach Tagesgeld"
            | other -> failtest $"nur das Verschieben erwartet, war {other}"
            Expect.equal (balances accounts) (-50m, 0m, 7m) "Salden nach dem Zielwechsel"
            splitsWithout split [ cat -38m None; tr accounts accounts.B -12m None ] |> unwrap |> ignore
            Expect.equal
                (bodiesOf first.Id |> List.skip 2 |> List.map eventTypeName)
                [ "TransferCounterpartMovedInBb"; "EntryAmountChangedInBb" ]
                "Zielwechsel mit Betrag"
            Expect.equal (counterpartIn accounts split accounts.LedgerB).Id first.Id "dieselbe Gegenbuchung"
            Expect.equal (balances accounts) (-50m, 12m, 0m) "Salden"
            expectInvariant "Ziel" accounts split
            noFailureInGroup "Ziel" accounts split

        testCase "Zeilenziel unbekannt, geschlossen oder das eigene Konto: fester Satz, kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let split = seedCashSplit accounts
            let counterpart = counterpartIn accounts split accounts.LedgerB
            let before = eventTypesOf split @ eventTypesOf counterpart.Id
            let unknown = YnabAccountId (Guid.NewGuid())
            for target, expected, label in
                [ unknown, "Das Zielkonto ist kein offenes Budget-Konto", "unbekannt"
                  accounts.Closed, "Das Zielkonto ist kein offenes Budget-Konto", "geschlossen"
                  accounts.A, "Ein Übertrag auf das eigene Konto geht nicht", "eigenes Konto" ] do
                expectRefused label expected (splitsWithout split [ cat -43m None; tr accounts target -7m None ])
            Expect.equal (eventTypesOf split @ eventTypesOf counterpart.Id) before "kein Ereignis"
            Expect.equal (balances accounts) (-50m, 7m, 0m) "Salden unverändert"
            expectInvariant "abgelehnt" accounts split

        testCase "Übertragszeile entfernt oder zur Kategorie: Gegenbuchung weggenommen; Kategorie zur Übertragszeile legt neu an" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            splitsWithout split [ cat -30m None; tr accounts accounts.B -7m None; tr accounts accounts.C -13m None ] |> unwrap |> ignore
            let toBar = counterpartIn accounts split accounts.LedgerB
            let toDay = counterpartIn accounts split accounts.LedgerC
            // Die Zeile nach Tagesgeld fällt weg.
            splitsWithout split [ cat -43m None; tr accounts accounts.B -7m None ] |> unwrap |> ignore
            match lastBody toDay.Id with
            | TransferCounterpartRemovedInBb p ->
                Expect.equal (p.Reason, p.PartnerEntryId) (TransferCleared, split) "weggenommen, Grund TransferCleared"
            | other -> failtest $"{other}"
            Expect.isFalse (counterpartsOf split |> Map.exists (fun _ id -> id = toDay.Id)) "Schlüssel fehlt"
            // Die Zeile nach Bar wird zur Kategoriezeile.
            splitsWithout split [ cat -43m None; cat -7m None ] |> unwrap |> ignore
            Expect.equal (eventTypeName (lastBody toBar.Id)) "TransferCounterpartRemovedInBb" "Bar weggenommen"
            Expect.isEmpty (counterpartsOf split) "keine Zuordnung mehr"
            // Eine Kategoriezeile wird wieder zur Übertragszeile: wie eine neue Zeile.
            splitsWithout split [ cat -43m None; tr accounts accounts.B -7m None ] |> unwrap |> ignore
            let fresh = counterpartIn accounts split accounts.LedgerB
            Expect.notEqual fresh.Id toBar.Id "neue Gegenbuchung"
            Expect.equal (eventTypesOf fresh.Id) [ "TransferCounterpartAddedInBb" ] "angelegt"
            Expect.equal (balances accounts) (-50m, 7m, 0m) "Salden"
            expectInvariant "entfernt" accounts split
            noFailureInGroup "entfernt" accounts split

        testCase "Split aufgelöst: alle Gegenbuchungen weggenommen, die Zuordnung ist leer" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            splitsWithout split [ tr accounts accounts.B -20m None; tr accounts accounts.C -30m None ] |> unwrap |> ignore
            splitsWithout split [ cat -50m None ] |> unwrap |> ignore
            Expect.isEmpty (entryOf split).Splits "keine Zeilen"
            Expect.isEmpty (counterpartsOf split) "Zuordnung leer"
            match lastBody split with
            | EntryRecategorized p -> Expect.equal p.SplitTransferCounterparts (Some Map.empty) "leere Zuordnung im Ereignis"
            | other -> failtest $"{other}"
            Expect.isEmpty (liveCounterpartsOf accounts split) "keine lebende Gegenbuchung"
            Expect.equal (balances accounts) (-50m, 0m, 0m) "Salden"
            expectInvariant "aufgelöst" accounts split

        testCase "Betrag und Zeilen zusammen: die Gegenbuchungen folgen Zeile für Zeile" <| fun () ->
            let accounts = freshAccounts ()
            let split = seedCashSplit accounts
            let bar = counterpartIn accounts split accounts.LedgerB
            setEntrySplitsWithAmount at None split [ cat -40m None; tr accounts accounts.B -15m None; tr accounts accounts.C -5m None ] -60m
            |> run |> unwrap |> ignore
            Expect.equal (entryOf split).Amount (eur -60m) "neuer Gesamtbetrag"
            Expect.equal (counterpartIn accounts split accounts.LedgerB).Id bar.Id "Bar: dieselbe"
            Expect.equal (lastBody bar.Id) (EntryAmountChangedInBb { OldAmount = eur 7m; NewAmount = eur 15m }) "Bar: Betrag"
            Expect.equal (counterpartIn accounts split accounts.LedgerC).Amount (eur 5m) "Tagesgeld: neu"
            Expect.equal (balances accounts) (-60m, 15m, 5m) "Salden"
            expectInvariant "mit Betrag" accounts split
            noFailureInGroup "mit Betrag" accounts split

        testCase "Memo: das der Zeile, ohne Zeilen-Memo das der Buchung; beide folgen" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            splitsWithout split [ cat -30m None; tr accounts accounts.B -7m (Some "Pfand"); tr accounts accounts.C -13m None ]
            |> unwrap |> ignore
            let bar = counterpartIn accounts split accounts.LedgerB
            let dayAcc = counterpartIn accounts split accounts.LedgerC
            Expect.equal bar.Memo (Some "Pfand") "Memo der Zeile"
            Expect.equal dayAcc.Memo (Some "Einkauf") "ohne Zeilen-Memo das der Buchung"
            // Zeilen-Memo beim Speichern geändert.
            splitsWithout split [ cat -30m None; tr accounts accounts.B -7m (Some "Leergut"); tr accounts accounts.C -13m None ]
            |> unwrap |> ignore
            Expect.equal (lastBody bar.Id) (EntryMemoChangedInBb { OldMemo = Some "Pfand"; NewMemo = Some "Leergut" }) "Zeilen-Memo folgt"
            let dayEvents = eventTypesOf dayAcc.Id
            // Memo der Buchung geändert: nur die Gegenbuchung der Zeile ohne Memo folgt.
            setEntryMemo at None split "Wocheneinkauf" |> run |> unwrap |> ignore
            Expect.equal
                (lastBody dayAcc.Id)
                (EntryMemoChangedInBb { OldMemo = Some "Einkauf"; NewMemo = Some "Wocheneinkauf" })
                "Memo der Buchung folgt an der Zeile ohne Memo"
            Expect.equal (eventTypesOf dayAcc.Id |> List.length) (List.length dayEvents + 1) "genau ein Ereignis"
            Expect.equal (entryOf bar.Id).Memo (Some "Leergut") "Zeile mit Memo behält ihres"
            expectInvariant "Memo" accounts split
            noFailureInGroup "Memo" accounts split

        testCase "Memo der Buchung: mit YNAB-Ziel folgt keine Gegenbuchung, ohne Ziel wird eine gesperrte übersprungen" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            splitsWithout split [ cat -30m None; tr accounts accounts.B -7m None; tr accounts accounts.C -13m None ]
            |> unwrap |> ignore
            let bar = counterpartIn accounts split accounts.LedgerB
            let dayAcc = counterpartIn accounts split accounts.LedgerC
            let eventsOfCounterparts () = eventTypesOf bar.Id @ eventTypesOf dayAcc.Id
            // Mit Ziel legt YNAB die Gegenbuchungen an und führt ihr Memo; BB schreibt dort nichts.
            let before = eventsOfCounterparts ()
            setEntryMemo at (Some (fun _ _ -> async.Return (Ok ()))) split "Mit Ziel" |> run |> unwrap |> ignore
            Expect.equal (entryOf split).Memo (Some "Mit Ziel") "das Memo der Buchung ist gesetzt"
            Expect.equal (eventsOfCounterparts ()) before "mit Ziel kein Ereignis an den Gegenbuchungen"
            // Ohne Ziel: die gesperrte Gegenbuchung (Bar) folgt nicht, die andere schon.
            appendAndApply [
                { EntryId = bar.Id; OccurredAt = at; Actor = YnabMirror
                  Body =
                    EntryHeldAsPossibleDuplicate {
                        Reason = "In YNAB steht eine Buchung mit gleichem Betrag."; MatchYnabTransactionId = "ynab-s2f8v-match"
                        MatchEntryId = None; Match = { Date = day; Amount = eur 7m; Payee = None; CategoryName = None } } } ]
            |> run
            let barBefore = eventTypesOf bar.Id
            setEntryMemo at None split "Ohne Ziel" |> run |> unwrap |> ignore
            Expect.equal (eventTypesOf bar.Id) barBefore "die gesperrte Gegenbuchung bekommt kein Ereignis"
            Expect.equal
                (lastBody dayAcc.Id)
                (EntryMemoChangedInBb { OldMemo = Some "Einkauf"; NewMemo = Some "Ohne Ziel" })
                "die nicht gesperrte folgt (mit Ziel blieb ihr Memo das alte)"
            Expect.equal (balances accounts) (-50m, 7m, 13m) "Salden"

        // --- Ereignis und Codec, Weg mit Kategorie ---

        testCase "Kategorie setzen schreibt EntryRecategorized ohne Zuordnung, einzeln und im Stapel" <| fun () ->
            let accounts = freshAccounts ()
            let single, _ = seedPayment accounts
            let batch, _ = seedPayment accounts
            setEntryCategory at None None single None |> run |> unwrap |> ignore
            let (EntryId batchGuid) = batch
            setEntryCategoryBatch at None (BatchPicked [ batchGuid ]) None |> run |> unwrap |> ignore
            for entryId, label in [ single, "einzeln"; batch, "Stapel" ] do
                match lastBody entryId with
                | EntryRecategorized p -> Expect.isNone p.SplitTransferCounterparts $"{label}: None"
                | other -> failtest $"{label}: {other}"

        // --- Löschen, Verwerfen, Wiederherstellen ---

        testCase "Löschen an der Aufteilung nimmt jede Gegenbuchung mit (PartnerDeleted)" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            splitsWithout split [ cat -30m None; tr accounts accounts.B -7m None; tr accounts accounts.C -13m None ] |> unwrap |> ignore
            let live = liveCounterpartsOf accounts split
            let triggers = ref 0
            deleteWithout triggers split |> unwrap
            Expect.equal (eventTypeName (lastBody split)) "EntryDeletedInBb" "Aufteilung gelöscht"
            for c in live do
                match lastBody c.Id with
                | TransferCounterpartRemovedInBb p ->
                    Expect.equal (p.Reason, p.PartnerEntryId) (PartnerDeleted, split) "weggenommen"
                | other -> failtest $"{other}"
            Expect.equal (balances accounts) (0m, 0m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"
            expectInvariant "gelöscht" accounts split
            noFailureInGroup "gelöscht" accounts split

        testCase "Verwerfen einer erfassten Aufteilung nimmt jede Gegenbuchung mit (PartnerDiscarded)" <| fun () ->
            let accounts = freshAccounts ()
            let captured = newEntryId ()
            appendAndApply [
                { EntryId = captured; OccurredAt = at; Actor = UserInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = accounts.LedgerA; Date = day; Amount = eur -20m; Payee = Some "Markt"; Memo = None
                        Category = Some catS; Cleared = Uncleared; Approved = false; ImportId = None } } ]
            |> run
            splitsWithout captured [ cat -15m None; tr accounts accounts.B -5m None ] |> unwrap |> ignore
            let bar = counterpartIn accounts captured accounts.LedgerB
            let triggers = ref 0
            discardWithout triggers captured |> unwrap
            Expect.equal (eventTypeName (lastBody captured)) "EntryDiscardedInBb" "verworfen"
            match lastBody bar.Id with
            | TransferCounterpartRemovedInBb p -> Expect.equal (p.Reason, p.PartnerEntryId) (PartnerDiscarded, captured) "weggenommen"
            | other -> failtest $"{other}"
            Expect.equal (balances accounts) (0m, 0m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"
            expectInvariant "verworfen" accounts captured
            noFailureInGroup "verworfen" accounts captured

        testCase "Löschen an der Gegenbuchung einer Zeile nimmt die Aufteilung samt aller Gegenbuchungen mit, auch einen Bankimport" <| fun () ->
            let accounts = freshAccounts ()
            let import = newEntryId ()
            appendAndApply [
                { EntryId = import; OccurredAt = at; Actor = ComdirectImport
                  Body =
                    EntryImportedFromComdirect {
                        AccountId = accounts.LedgerA; ImportId = $"comdirect-s2f8v-{Guid.NewGuid()}"; ComdirectReference = $"ref-{Guid.NewGuid()}"
                        Date = day; Amount = eur -50m; Payee = Some "Markt"; Memo = None; Cleared = Uncleared
                        Approved = false; FlagColor = None; FlagName = None } } ]
            |> run
            let observed = seedCashSplit accounts
            splitsWithout import [ cat -30m None; tr accounts accounts.B -7m None; tr accounts accounts.C -13m None ] |> unwrap |> ignore
            for split, label in [ observed, "aus YNAB"; import, "Bankimport" ] do
                let bar = counterpartIn accounts split accounts.LedgerB
                let others = liveCounterpartsOf accounts split |> List.filter (fun c -> c.Id <> bar.Id)
                let triggers = ref 0
                deleteWithout triggers bar.Id |> unwrap
                Expect.equal (eventTypeName (lastBody split)) "EntryDeletedInBb" $"{label}: Aufteilung gelöscht"
                for c in bar :: others do
                    match lastBody c.Id with
                    | TransferCounterpartRemovedInBb p ->
                        Expect.equal (p.Reason, p.PartnerEntryId) (PartnerDeleted, split) $"{label}: Gegenbuchung weggenommen"
                    | other -> failtest $"{label}: {other}"
                Expect.equal triggers.Value 0 $"{label}: kein Spiegel"
                expectInvariant label accounts split
                noFailureInGroup label accounts split
            Expect.equal (balances accounts) (0m, 0m, 0m) "Salden"

        testCase "Wiederherstellen an der Aufteilung oder an einer Gegenbuchung holt die ganze Gruppe wie vor dem Löschen zurück" <| fun () ->
            let accounts = freshAccounts ()
            for actAtCounterpart in [ false; true ] do
                let label = if actAtCounterpart then "an der Gegenbuchung" else "an der Aufteilung"
                let split, _ = seedPayment accounts
                splitsWithout split [ cat -30m (Some "Obst"); tr accounts accounts.B -7m None; tr accounts accounts.C -13m None ]
                |> unwrap |> ignore
                setReviewMark at None split Reviewed |> run |> unwrap |> ignore
                let group () =
                    split :: (liveCounterpartsOf accounts split |> List.map (fun c -> c.Id))
                    |> List.map (fun id -> entryOf id, linksForEntry id |> run)
                let ids = split :: (liveCounterpartsOf accounts split |> List.map (fun c -> c.Id))
                let before = group ()
                let balancesBefore = balances accounts
                let actOn = if actAtCounterpart then (counterpartIn accounts split accounts.LedgerC).Id else split
                let triggers = ref 0
                deleteWithout triggers actOn |> unwrap
                Expect.equal (restoreWithout triggers actOn) (Ok ()) $"{label}: Wiederherstellen"
                Expect.equal
                    (lastBody split)
                    (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                    $"{label}: ohne YNAB-Ids"
                for c in List.tail ids do
                    Expect.equal (lastBody c) (TransferCounterpartRestoredInBb { PartnerEntryId = split }) $"{label}: Gegenbuchung zurück"
                Expect.equal (ids |> List.map (fun id -> entryOf id, linksForEntry id |> run)) before $"{label}: ganzer Zustand wie vorher"
                Expect.equal (balances accounts) balancesBefore $"{label}: Salden"
                Expect.equal triggers.Value 0 $"{label}: kein Spiegel"
                expectInvariant label accounts split
                noFailureInGroup label accounts split

        // ynab-sync-hvgyk: dieselbe Aufzählung auch nach dem Umschalten auf „ohne YNAB“; dann nennt der eigene Satz der
        // Gegenbuchung beim offenen Ersatz YNAB nicht.
        testCase "ist eine Gegenbuchung zurückgehalten, zusammengelegt oder hat einen offenen Ersatz, lehnt Wiederherstellen ab, alle bleiben gelöscht" <| fun () ->
            for switched in [ false; true ] do
                let underSwitch body = if switched then withWithoutYnab body else body ()
                underSwitch (fun () ->
                    for label, body, texts in locks @ [ merged ] do
                        let label = if switched then $"{label}, nach dem Umschalten" else label
                        let own =
                            if switched && texts.Own = replacementPendingWithoutYnabReason then
                                "Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht."
                            else texts.Own
                        let accounts = freshAccounts ()
                        let split = seedCashSplit accounts
                        let bar = counterpartIn accounts split accounts.LedgerB
                        deleteWithout (ref 0) split |> unwrap
                        appendAndApply [ { EntryId = bar.Id; OccurredAt = at; Actor = YnabMirror; Body = body () } ] |> run
                        let before = eventTypesOf split @ eventTypesOf bar.Id
                        // An der Aufteilung nennt der Satz die Gegenbuchung; an der gesperrten Gegenbuchung selbst gilt ihr Satz.
                        for actOn, where, expected in
                            [ split, "an der Aufteilung", texts.Counterpart; bar.Id, "an der Gegenbuchung", own ] do
                            expectRefused $"{label}, {where}" expected (restoreWithout (ref 0) actOn)
                        Expect.equal (eventTypesOf split @ eventTypesOf bar.Id) before $"{label}: kein Ereignis"
                        Expect.isTrue (entryOf split).Removal.IsSome $"{label}: Aufteilung bleibt gelöscht"
                        Expect.isTrue (entryOf bar.Id).Removal.IsSome $"{label}: Gegenbuchung bleibt gelöscht"
                        Expect.equal (balances accounts) (0m, 0m, 0m) $"{label}: Salden")

        testCase "Rückgängig an einer Gegenbuchung, deren Zeile beim Speichern wegfiel, lehnt ab, solange die Aufteilung lebt" <| fun () ->
            let accounts = freshAccounts ()
            let split, _ = seedPayment accounts
            splitsWithout split [ cat -30m None; tr accounts accounts.B -7m None; tr accounts accounts.C -13m None ] |> unwrap |> ignore
            let toDay = counterpartIn accounts split accounts.LedgerC
            splitsWithout split [ cat -43m None; tr accounts accounts.B -7m None ] |> unwrap |> ignore
            let ids = toDay.Id :: (liveCounterpartsOf accounts split |> List.map (fun c -> c.Id)) @ [ split ]
            let before = ids |> List.map eventTypesOf
            let triggers = ref 0
            expectRefused "weggenommen" entryRestoreNotDeletedInBbText (restoreWithout triggers toDay.Id)
            Expect.equal (ids |> List.map eventTypesOf) before "kein Ereignis"
            Expect.isTrue (entryOf toDay.Id).Removal.IsSome "bleibt weggenommen"
            Expect.equal (balances accounts) (-50m, 7m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"
            expectInvariant "weggenommen" accounts split

        // Löschen mit YNAB-Ziel nimmt die Gruppe nicht mit (YNAB löscht, der Spiegel zieht nach). Die Fälle zeigen, was
        // „Rückgängig“ ohne Ziel danach tut.
        testCase "Gegenbuchung mit YNAB-Ziel gelöscht, Aufteilung lebt: Rückgängig ohne Ziel lehnt ab" <| fun () ->
            // Die Gegenbuchung hat ein eigenes Löschen, die Aufteilung keins: `restoreSplitGroupWithoutYnab` holt nur eine
            // gelöschte Aufteilung zurück und lehnt dann mit `splitCounterpartUnknownReason` ab, statt eine Seite allein
            // zurückzuholen.
            let accounts = freshAccounts ()
            let split, line, _ = seedMirroredSplit accounts
            deleteEntry at (Some (fun _ -> async.Return (Ok ()))) ignore line |> run |> unwrap
            Expect.isFalse (entryOf split).Removal.IsSome "die Aufteilung lebt"
            let before = eventTypesOf split @ eventTypesOf line
            let triggers = ref 0
            expectRefused "Rückgängig" splitCounterpartUnknownReason (restoreWithout triggers line)
            Expect.equal (eventTypesOf split @ eventTypesOf line) before "kein Ereignis"
            Expect.isTrue (entryOf line).Removal.IsSome "bleibt gelöscht"
            Expect.equal (balances accounts) (-50m, 0m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"

        testCase "Aufteilung mit YNAB-Ziel gelöscht, Gegenbuchung lebt: Rückgängig ohne Ziel holt nur die Aufteilung zurück" <| fun () ->
            // Die Gruppe kennt die lebende Gegenbuchung; `splitGroupEvents` mit `CounterpartRestored` schreibt nur an
            // gelöschten, deshalb steht an ihr nichts.
            let accounts = freshAccounts ()
            let split, line, _ = seedMirroredSplit accounts
            deleteEntry at (Some (fun _ -> async.Return (Ok ()))) ignore split |> run |> unwrap
            Expect.isFalse (entryOf line).Removal.IsSome "die Gegenbuchung lebt"
            let lineBefore = eventTypesOf line
            let triggers = ref 0
            Expect.equal (restoreWithout triggers split) (Ok ()) "Rückgängig"
            Expect.equal
                (lastBody split)
                (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                "nur EntryRestoredInBb an der Aufteilung"
            Expect.equal (eventTypesOf line) lineBefore "an der lebenden Gegenbuchung kein Ereignis"
            Expect.equal (balances accounts) (-50m, 7m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"
            expectInvariant "Aufteilung zurück" accounts split

        testCase "Buchung mit Zuordnung ohne Übertragszeile, mit YNAB-Ziel gelöscht: Rückgängig ohne Ziel stellt sie allein wieder her" <| fun () ->
            // Die Zuordnung zeigt auf keine bekannte Gegenbuchung, und ohne Übertragszeile fehlt keine: die Gruppe ist leer,
            // `restoreSplitGroupWithoutYnab` schreibt nur `EntryRestoredInBb` (wie das Löschen in LedgerEntryDeletionTests).
            let accounts = freshAccounts ()
            let entryId, _ = seedPayment accounts
            appendAndApply [
                { EntryId = entryId; OccurredAt = at; Actor = YnabMirror
                  Body =
                    EntrySplitTransferCounterpartObservedInYnab {
                        YnabSubtransactionId = $"sub-s2f8v-{Guid.NewGuid()}"; CounterpartEntryId = newEntryId ()
                        CounterpartYnabTransactionId = $"ynab-s2f8v-{Guid.NewGuid()}"; SplitAmount = eur -10m } } ]
            |> run
            deleteEntry at (Some (fun _ -> async.Return (Ok ()))) ignore entryId |> run |> unwrap
            let triggers = ref 0
            Expect.equal (restoreWithout triggers entryId) (Ok ()) "Rückgängig"
            Expect.equal
                (lastBody entryId)
                (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                "EntryRestoredInBb ohne YNAB-Ids"
            Expect.isFalse (entryOf entryId).Removal.IsSome "lebt wieder"
            Expect.equal (balances accounts) (-50m, 0m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"

        // --- An der Gegenbuchung einer Zeile ---

        testCase "an der Gegenbuchung einer Zeile: Ziel wechseln, Aufheben und Betrag lehnen ab; Memo, Prüfvermerk und Flag gehen" <| fun () ->
            let accounts = freshAccounts ()
            let split = seedCashSplit accounts
            let bar = (counterpartIn accounts split accounts.LedgerB).Id
            let before = eventTypesOf split @ eventTypesOf bar
            expectRefused "Ziel wechseln" splitCounterpartTransferReason (setEntryTransfer at None ignore bar accounts.C |> run)
            expectRefused "Aufheben" splitCounterpartTransferReason (setEntryCategory at None None bar (Some catS.CategoryId) |> run)
            expectRefused "Betrag" amountSplitCounterpartReason (setEntryAmount at None None bar 9m |> run)
            Expect.equal (eventTypesOf split @ eventTypesOf bar) before "kein Ereignis"
            setEntryMemo at None bar "Kleingeld" |> run |> unwrap |> ignore
            Expect.equal (entryOf bar).Memo (Some "Kleingeld") "Memo"
            Expect.equal (entryOf split).Memo (Some "Einkauf") "die Aufteilung behält ihr Memo"
            setReviewMark at None bar Reviewed |> run |> unwrap |> ignore
            Expect.isFalse (needsReview (entryOf bar)) "Prüfvermerk"
            setLenaFlag at None (Some "purple") bar AssignLena |> run |> unwrap |> ignore
            Expect.equal (entryOf bar).FlagColor (Some "purple") "Flag"
            Expect.equal (balances accounts) (-50m, 7m, 0m) "Salden"
            expectInvariant "an der Gegenbuchung" accounts split
            noFailureInGroup "an der Gegenbuchung" accounts split

        // --- Sperren ---

        // Bis zum Review zu ledger-s2f8v galt hier der Satz der Buchung selbst (zusammengelegt: „Die Buchung ist in YNAB
        // gelöscht“); jetzt nennt er die Gegenbuchung. Gewollte Änderung (Roman, 2026-12-09).
        testCase "müsste die Aufteilung eine gesperrte Gegenbuchung ändern, lehnt sie mit dem Satz für die Gegenbuchung ab, ohne Ereignis" <| fun () ->
            for label, body, texts in locks @ [ merged ] do
                let expected = texts.Counterpart
                let accounts = freshAccounts ()
                let split = seedCashSplit accounts
                let bar = counterpartIn accounts split accounts.LedgerB
                appendAndApply [ { EntryId = bar.Id; OccurredAt = at; Actor = YnabMirror; Body = body () } ] |> run
                let before = eventTypesOf split @ eventTypesOf bar.Id
                for lines, what in
                    [ [ cat -50m None ], "wegnehmen"
                      [ cat -43m None; tr accounts accounts.C -7m None ], "verschieben"
                      [ cat -40m None; tr accounts accounts.B -10m None ], "Betrag" ] do
                    expectRefused $"{label}, {what}" expected (splitsWithout split lines)
                Expect.equal (eventTypesOf split @ eventTypesOf bar.Id) before $"{label}: kein Ereignis"
                // Eine zusammengelegte Gegenbuchung zählt wie eine gelöschte nicht mehr im Saldo.
                let bar' = if label = "zusammengelegt" then 0m else 7m
                Expect.equal (balances accounts) (-50m, bar', 0m) $"{label}: Salden unverändert"

        testCase "Löschen und Verwerfen mit gesperrter anderer Buchung der Gruppe lehnen mit dem Satz für diese Buchung ab" <| fun () ->
            for label, body, texts in locks @ [ merged ] do
                // Eine Gegenbuchung (Tagesgeld) gesperrt: an der Aufteilung und an der anderen Gegenbuchung (Bar).
                let accounts = freshAccounts ()
                let split = seedCapturedSplit accounts
                let bar = counterpartIn accounts split accounts.LedgerB
                let dayAcc = counterpartIn accounts split accounts.LedgerC
                appendAndApply [ { EntryId = dayAcc.Id; OccurredAt = at; Actor = YnabMirror; Body = body () } ] |> run
                let ids = [ split; bar.Id; dayAcc.Id ]
                let before = ids |> List.map eventTypesOf
                let triggers = ref 0
                expectRefused $"{label}, Löschen an der Aufteilung" texts.Counterpart (deleteWithout triggers split)
                expectRefused $"{label}, Verwerfen" texts.Counterpart (discardWithout triggers split)
                expectRefused $"{label}, Löschen an der anderen Gegenbuchung" texts.Counterpart (deleteWithout triggers bar.Id)
                Expect.equal (ids |> List.map eventTypesOf) before $"{label}: kein Ereignis"
                let dayBalance = if label = "zusammengelegt" then 0m else 13m
                Expect.equal (balances accounts) (-50m, 7m, dayBalance) $"{label}: Salden unverändert"
                Expect.equal triggers.Value 0 $"{label}: kein Spiegel"
                // Die Aufteilung gesperrt: an einer Gegenbuchung.
                let accounts = freshAccounts ()
                let split = seedCapturedSplit accounts
                let bar = counterpartIn accounts split accounts.LedgerB
                appendAndApply [ { EntryId = split; OccurredAt = at; Actor = YnabMirror; Body = body () } ] |> run
                let ids = split :: (liveCounterpartsOf accounts split |> List.map (fun c -> c.Id))
                let before = ids |> List.map eventTypesOf
                expectRefused $"{label}, Aufteilung gesperrt, Löschen an der Gegenbuchung" texts.Origin (deleteWithout triggers bar.Id)
                Expect.equal (ids |> List.map eventTypesOf) before $"{label}, Aufteilung gesperrt: kein Ereignis"
                Expect.isFalse (entryOf bar.Id).Removal.IsSome $"{label}, Aufteilung gesperrt: die Gegenbuchung lebt"
                Expect.equal triggers.Value 0 $"{label}, Aufteilung gesperrt: kein Spiegel"

        testCase "Löschen an der Gegenbuchung einer schon gelöschten Aufteilung lehnt ab" <| fun () ->
            let accounts = freshAccounts ()
            let split = seedCashSplit accounts
            let bar = counterpartIn accounts split accounts.LedgerB
            // YNAB hat die Aufteilung gelöscht, der Spiegel sieht es; die Gegenbuchung lebt noch.
            appendAndApply [ { EntryId = split; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ] |> run
            let before = eventTypesOf split @ eventTypesOf bar.Id
            let triggers = ref 0
            expectRefused "Aufteilung gelöscht" entryDeleteDeletedText (deleteWithout triggers bar.Id)
            Expect.equal (eventTypesOf split @ eventTypesOf bar.Id) before "kein Ereignis"
            Expect.isFalse (entryOf bar.Id).Removal.IsSome "die Gegenbuchung lebt"
            Expect.equal (balances accounts) (0m, 7m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"

        // --- Alt-Splits ---

        testCase "Alt-Split mit vom Spiegel verknüpfter Gegenbuchung: sie folgt wie eine neue, ihr Schlüssel bleibt" <| fun () ->
            let accounts = freshAccounts ()
            let split, line, key = seedMirroredSplit accounts
            splitsWithout split [ cat -40m None; tr accounts accounts.B -10m None ] |> unwrap |> ignore
            Expect.equal (lastBody line) (EntryAmountChangedInBb { OldAmount = eur 7m; NewAmount = eur 10m }) "Betrag folgt"
            Expect.equal (counterpartsOf split) (Map.ofList [ key, line ]) "Schlüssel bleibt"
            Expect.equal (balances accounts) (-50m, 10m, 0m) "Salden"
            expectInvariant "Alt-Split" accounts split
            let triggers = ref 0
            deleteWithout triggers line |> unwrap
            Expect.isTrue (entryOf split).Removal.IsSome "Löschen an der Gegenbuchung nimmt die Aufteilung mit"
            Expect.equal (restoreWithout triggers split) (Ok ()) "und holt sie zurück"
            Expect.isFalse (entryOf line).Removal.IsSome "Gegenbuchung zurück"
            Expect.equal triggers.Value 0 "kein Spiegel"
            expectInvariant "Alt-Split, zurück" accounts split

        testCase "Alt-Split mit mehr Übertragszeilen als bekannten Gegenbuchungen: Ändern, Löschen, Verwerfen und Wiederherstellen lehnen ab" <| fun () ->
            let accounts = freshAccounts ()
            // Aus YNAB, ohne verknüpfte Gegenbuchung.
            let split, _ = seedPayment accounts
            appendAndApply [
                { EntryId = split; OccurredAt = at; Actor = YnabMirror
                  Body =
                    EntryCategorizationChangeObservedInYnab {
                        OldCategory = Some catS; NewCategory = None; OldSplits = []
                        NewSplits = [ cat -43m None; tr accounts accounts.B -7m None ] } } ]
            |> run
            // In BB erfasst und als Aufteilung gespeichert, dann ist eine Gegenbuchung weg (vom Spiegel gelöscht gesehen).
            let captured = newEntryId ()
            appendAndApply [
                { EntryId = captured; OccurredAt = at; Actor = UserInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = accounts.LedgerA; Date = day; Amount = eur -20m; Payee = Some "Markt"; Memo = None
                        Category = Some catS; Cleared = Uncleared; Approved = false; ImportId = None } } ]
            |> run
            splitsWithout captured [ cat -15m None; tr accounts accounts.B -5m None ] |> unwrap |> ignore
            let gone = counterpartIn accounts captured accounts.LedgerB
            appendAndApply [ { EntryId = gone.Id; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ] |> run
            let sentence = "BB kennt die Gegenbuchung dieser Übertragszeile nicht."
            for entryId, label, changed in
                [ split, "aus YNAB", [ cat -40m None; tr accounts accounts.B -10m None ]
                  captured, "Gegenbuchung weg", [ cat -10m None; tr accounts accounts.B -10m None ] ] do
                let before = eventTypesOf entryId
                expectRefused $"{label}: ändern" sentence (splitsWithout entryId changed)
                expectRefused $"{label}: auflösen" sentence (splitsWithout entryId [ cat (entryOf entryId).Amount.Amount None ])
                expectRefused $"{label}: löschen" sentence (deleteWithout (ref 0) entryId)
                Expect.equal (eventTypesOf entryId) before $"{label}: kein Ereignis"
            expectRefused "verwerfen" sentence (discardWithout (ref 0) captured)
            Expect.equal (balances accounts) (-70m, 0m, 0m) "Salden unverändert"
            // Mit YNAB-Ziel gelöscht, ohne Ziel wiederhergestellt.
            deleteEntry at (Some (fun _ -> async.Return (Ok ()))) ignore split |> run |> unwrap
            let before = eventTypesOf split
            expectRefused "wiederherstellen" sentence (restoreWithout (ref 0) split)
            Expect.equal (eventTypesOf split) before "kein Ereignis beim Wiederherstellen"
            Expect.isTrue (entryOf split).Removal.IsSome "bleibt gelöscht"

        // --- Zugehörigkeit zur Gruppe ---

        // Regression (Review-Fund A zu ledger-s2f8v): von einer Gegenbuchung aus reichte `TransferEntryId` auf eine
        // Aufteilung, damit sie als Gruppe galt. Mit veraltetem Zeiger (nach `EntryReplacedInYnab`) löschte `deleteEntry`
        // an ihr die Aufteilung samt deren Gegenbuchungen, und sie selbst blieb leben.
        testCase "Gegenbuchung außerhalb der Zuordnung der Aufteilung: Löschen lehnt ab und lässt die Aufteilung stehen" <| fun () ->
            let accounts = freshAccounts ()
            let split, stale, fresh = seedStaleCounterpart accounts
            let ids = [ split; stale; fresh ]
            let before = ids |> List.map eventTypesOf
            let triggers = ref 0
            expectRefused "Löschen am veralteten Zeiger" splitCounterpartUnknownReason (deleteWithout triggers stale)
            Expect.equal (ids |> List.map eventTypesOf) before "kein Ereignis an Aufteilung und Gegenbuchungen"
            Expect.isFalse (entryOf split).Removal.IsSome "die Aufteilung lebt"
            Expect.equal (balances accounts) (-50m, 14m, 0m) "Salden unverändert"
            // Intakt: an der Gegenbuchung aus der Zuordnung nimmt Löschen die Aufteilung mit, die veraltete bleibt unberührt.
            deleteWithout triggers fresh |> unwrap
            Expect.isTrue (entryOf split).Removal.IsSome "an der zugeordneten Gegenbuchung gelöscht"
            Expect.isTrue (entryOf fresh).Removal.IsSome "die zugeordnete Gegenbuchung ist weggenommen"
            Expect.equal (eventTypesOf stale) (before |> List.item 1) "an der veralteten kein Ereignis"
            Expect.equal triggers.Value 0 "kein Spiegel"

        // Regression (Review-Fund A zu ledger-s2f8v): „Rückgängig“ an einer gelöschten Gegenbuchung mit veraltetem Zeiger
        // holte die Aufteilung, zu der sie nicht mehr gehört, samt deren Gegenbuchung zurück.
        testCase "Gegenbuchung außerhalb der Zuordnung der Aufteilung: Rückgängig holt die fremde Aufteilung nicht zurück" <| fun () ->
            let accounts = freshAccounts ()
            let split, stale, fresh = seedStaleCounterpart accounts
            // YNAB hat die alte Gegenbuchung beim Ersatz gelöscht, der Spiegel sieht es.
            appendAndApply [ { EntryId = stale; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ] |> run
            deleteWithout (ref 0) split |> unwrap
            let ids = [ split; stale; fresh ]
            let before = ids |> List.map eventTypesOf
            let triggers = ref 0
            expectRefused "Rückgängig am veralteten Zeiger" entryRestoreNotDeletedInBbText (restoreWithout triggers stale)
            Expect.equal (ids |> List.map eventTypesOf) before "kein Ereignis"
            Expect.isTrue (entryOf split).Removal.IsSome "die Aufteilung bleibt gelöscht"
            Expect.isTrue (entryOf fresh).Removal.IsSome "ihre Gegenbuchung bleibt gelöscht"
            Expect.equal (balances accounts) (0m, 0m, 0m) "Salden"
            Expect.equal triggers.Value 0 "kein Spiegel"
    ]

// ============================================
// Die Planung pur: `splitCounterpartEvents` (ledger-s2f8v)
// ============================================

let private planTests =
    let ownLedger = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f01")
    let ynabB = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f02")
    let ynabC = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f03")
    let ledgerB = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f12")
    let ledgerC = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f13")
    let targets =
        Map.ofList [ ynabB, { Account = ledgerB; AccountName = "Bar" }; ynabC, { Account = ledgerC; AccountName = "Tagesgeld" } ]
    let splitId = EntryId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f20")
    let split : Entry =
        let created =
            apply None {
                EntryId = splitId; OccurredAt = at; Actor = UserInBb
                Body =
                    CashExpenseAdded {
                        AccountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000b5f11"); Date = day
                        Amount = eur -50m; Payee = Some "Markt"; Memo = Some "Einkauf"; Category = Some catS
                        Cleared = Uncleared; Approved = true; ImportId = None } }
        created
    let counterpart (n: int) (account: LedgerAccountId) (amount: decimal) (memo: string option) : string * Entry =
        let id = EntryId (Guid.Parse $"0195c000-0000-7000-8000-0000000b5f{30 + n}")
        $"k{n}",
        { split with
            Id = id; AccountId = account; Amount = eur amount; Memo = memo; Category = None
            TransferEntryId = Some splitId; TransferAccountId = Some ownLedger }
    let line target amount memo = { Target = ToTransfer (target, "x"); Amount = eur amount; Memo = memo }
    let newIds = [ for n in 1..4 -> EntryId (Guid.Parse $"0195c000-0000-7000-8000-0000000b5f{50 + n}") ]
    let plan counterparts lines = splitCounterpartEvents at split (Some ownLedger) "Giro" counterparts lines targets newIds
    let shape (p: SplitCounterpartPlan) = p.Events |> List.map (fun e -> e.EntryId, eventTypeName e.Body)

    testList "Planung der Gegenbuchungen einer Aufteilung (ledger-s2f8v)" [
        test "gleicher Betrag geht vor der Reihenfolge: nur die geänderte Zeile ändert ihre Gegenbuchung" {
            let k1, c1 = counterpart 1 ledgerB 7m (Some "Einkauf")
            let k2, c2 = counterpart 2 ledgerB 5m (Some "Einkauf")
            let p = plan [ k1, c1; k2, c2 ] [ line ynabB -9m None; line ynabB -7m None ]
            Expect.equal (shape p) [ c2.Id, "EntryAmountChangedInBb" ] "nur die zweite Gegenbuchung"
            Expect.equal p.Counterparts (Map.ofList [ k1, c1.Id; k2, c2.Id ]) "Schlüssel bleiben"
        }
        test "je Konto in Reihenfolge vor dem Zielwechsel: nur Beträge ändern sich, nichts wird verschoben" {
            // Phase 2 der Zuordnung (je Konto in Reihenfolge). Ohne sie paarte Phase 3 in Reihenfolge über die Konten und
            // verschöbe beide Gegenbuchungen.
            let k1, c1 = counterpart 1 ledgerB 7m (Some "Einkauf")
            let k2, c2 = counterpart 2 ledgerC 5m (Some "Einkauf")
            let p = plan [ k1, c1; k2, c2 ] [ line ynabC -9m None; line ynabB -8m None ]
            Expect.equal
                (shape p)
                [ c2.Id, "EntryAmountChangedInBb"; c1.Id, "EntryAmountChangedInBb" ]
                "nur zwei Betragsänderungen, in der Reihenfolge der Zeilen"
            Expect.equal p.Counterparts (Map.ofList [ k1, c1.Id; k2, c2.Id ]) "Schlüssel bleiben"
        }
        test "ohne passendes Konto wird in Reihenfolge verschoben, der Rest neu angelegt oder weggenommen" {
            let k1, c1 = counterpart 1 ledgerB 7m (Some "Einkauf")
            let p = plan [ k1, c1 ] [ line ynabC -7m None; line ynabC -3m (Some "Rest") ]
            Expect.equal
                (shape p)
                [ c1.Id, "TransferCounterpartMovedInBb"; newIds.Head, "TransferCounterpartAddedInBb" ]
                "verschoben und neu"
            match (p.Events |> List.last).Body with
            | TransferCounterpartAddedInBb a ->
                Expect.equal (a.AccountId, a.Amount, a.Memo, a.PartnerEntryId) (ledgerC, eur 3m, Some "Rest", splitId) "neue Gegenbuchung"
                Expect.equal (a.Payee, a.PartnerAccountId, a.Date) (Some "Transfer : Giro", Some ownLedger, day) "Payee, Gegenkonto, Datum"
            | other -> failtest $"{other}"
            Expect.equal p.Counterparts (Map.ofList [ k1, c1.Id; bbSplitCounterpartKey newIds.Head, newIds.Head ]) "Zuordnung"
            let removed = plan [ k1, c1 ] [ ]
            Expect.equal (shape removed) [ c1.Id, "TransferCounterpartRemovedInBb" ] "ohne Zeile weggenommen"
            Expect.isEmpty removed.Counterparts "leer"
        }
        test "das Memo folgt der Zeile, ohne Zeilen-Memo der Buchung; gleich ergibt kein Ereignis" {
            let k1, c1 = counterpart 1 ledgerB 7m (Some "Einkauf")
            Expect.isEmpty (plan [ k1, c1 ] [ line ynabB -7m None ]).Events "Memo der Buchung schon da"
            Expect.equal
                (plan [ k1, c1 ] [ line ynabB -7m (Some "Pfand") ]).Events
                [ { EntryId = c1.Id; OccurredAt = at; Actor = UserInBb
                    Body = EntryMemoChangedInBb { OldMemo = Some "Einkauf"; NewMemo = Some "Pfand" } } ]
                "Zeilen-Memo"
        }
    ]

// ============================================
// EntryRecategorized Version 2 (ledger-s2f8v)
// ============================================

let private codecTests =
    let body counterparts =
        EntryRecategorized {
            OldCategory = Some catS; NewCategory = None; OldSplits = []
            NewSplits = [ { Target = ToCategory (catS.CategoryId, catS.CategoryName); Amount = eur -1m; Memo = None }
                          { Target = ToTransfer (YnabAccountId (Guid.NewGuid()), "Bar"); Amount = eur -1m; Memo = None } ]
            OldPayee = Some "Markt"; NewPayee = Some "Markt"; SplitTransferCounterparts = counterparts }
    testList "EntryRecategorized Version 2 (ledger-s2f8v)" [
        test "Version 2 mit und ohne Zuordnung kommt unverändert zurück, Version 1 liest sich ohne" {
            let some = body (Some (Map.ofList [ "bb:x", newEntryId (); "sub-1", newEntryId () ]))
            for b in [ some; body (Some Map.empty); body None ] do
                Expect.equal (schemaVersion b) 2 "Version 2"
                Expect.equal (decodePayload noYnabAccountResolution (eventTypeName b) 2 (encodePayload b)) (Ok b) "Rundlauf"
            let v1 = """{"oldCategory":null,"newCategory":null,"oldSplits":[],"newSplits":[],"oldPayee":"Markt","newPayee":"Markt","splitTransferCounterparts":[{"key":"bb:x","counterpartEntryId":"0195c000-0000-7000-8000-0000000b5f99"}]}"""
            match decodePayload noYnabAccountResolution "EntryRecategorized" 1 v1 with
            | Ok (EntryRecategorized p) -> Expect.isNone p.SplitTransferCounterparts "Version 1 ohne Zuordnung"
            | other -> failtest $"{other}"
        }
        test "apply: Some ersetzt die Zuordnung, None lässt sie stehen" {
            let id = newEntryId ()
            let created =
                apply None {
                    EntryId = id; OccurredAt = at; Actor = UserInBb
                    Body =
                        CashExpenseAdded {
                            AccountId = LedgerAccountId (Guid.NewGuid()); Date = day; Amount = eur -2m; Payee = None; Memo = None
                            Category = Some catS; Cleared = Uncleared; Approved = true; ImportId = None } }
            let existing = { created with SplitTransferCounterparts = Map.ofList [ "sub-alt", newEntryId () ] }
            let replaced = Map.ofList [ "bb:neu", newEntryId () ]
            let on b = apply (Some existing) { EntryId = id; OccurredAt = at; Actor = UserInBb; Body = b }
            Expect.equal (on (body (Some replaced))).SplitTransferCounterparts replaced "Some ersetzt"
            Expect.equal (on (body None)).SplitTransferCounterparts existing.SplitTransferCounterparts "None lässt stehen"
        }
    ]

[<Tests>]
let pureSplitTransferTests = testList "Übertragszeilen im Split, rein (ledger-s2f8v)" [ planTests; codecTests ]
