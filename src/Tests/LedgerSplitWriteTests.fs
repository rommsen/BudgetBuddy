module LedgerSplitWriteTests

// Split-Schreibweg (ledger-kxme4, ADR 0058).
//
// Gruppen:
//  * reine Domäne: Codec, `apply`, `linksFrom`, `import_id`-Ableitung, Prüfung der Zeilen;
//  * der Befehl `setEntrySplits` gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall,
//    ADR 0030); seit ledger-cmd1j (ADR 0119) ohne Push, Ersatz in YNAB und "Erneut senden";

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Thoth.Json.Net
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers


let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }

let private accountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000c1")
let private ynabAccountGuid = Guid.Parse "0195c000-0000-7000-8000-0000000000d1"
let private ynabAccount = YnabAccountId ynabAccountGuid
let private cashAccountGuid = Guid.Parse "0195c000-0000-7000-8000-0000000000d2"
let private at = DateTime(2026, 10, 24, 10, 0, 0, DateTimeKind.Utc)

let private catRef (id: Guid) (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId id; CategoryName = name }

let private catA = catRef (Guid.Parse "0195c000-0000-7000-8000-00000000ca01") "Lebensmittel"
let private catB = catRef (Guid.Parse "0195c000-0000-7000-8000-00000000ca02") "Drogerie"
let private catC = catRef (Guid.Parse "0195c000-0000-7000-8000-00000000ca03") "Freizeit"

let private line (c: CategoryRef) (amount: decimal) : TransactionSplit =
    { Target = ToCategory (c.CategoryId, c.CategoryName); Amount = eur amount; Memo = None }

let private transferLine (amount: decimal) : TransactionSplit =
    { Target = ToTransfer (LedgerAccountId cashAccountGuid, "Bargeld"); Amount = eur amount; Memo = Some "Bar" }

let private twoLines = [ line catA -5.00m; line catB -7.00m ]

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private observedPayload (ynabTxId: string) (importId: string option) : EntryObservedInYnabPayload = {
    AccountId = accountId
    YnabTransactionId = ynabTxId
    ImportId = importId
    Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -12.00m
    Payee = Some "Rewe"
    Memo = Some "Wocheneinkauf"
    Category = None
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = Some "blue"
    FlagName = None
}

// ============================================
// Reine Domäne
// ============================================

let private unwrapOk (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"sollte gelingen, war: {e}"

[<Tests>]
let splitDomainTests =
    testList "Ledger Split-Schreibweg (Domäne)" [

        testCase "Codec-Rundreise von EntryReplacedInYnab und des Fehlschlags mit gelöschter Id" <| fun () ->
            let bodies = [
                EntryReplacedInYnab {
                    OldYnabTransactionId = "alt"
                    NewYnabTransactionId = "neu"
                    NewImportId = Some "BB:abc:r1"
                }
                EntryReplacedInYnab { OldYnabTransactionId = "alt"; NewYnabTransactionId = "neu"; NewImportId = None }
                EntryCategorizationWriteBackFailed {
                    Reason = "POST gescheitert"
                    BaselineCategory = None
                    BaselineSplits = twoLines
                    YnabDeletedTransactionId = Some "alt"; BaselineTransferAccountId = None
                }
            ]
            // Der Fehlschlag schreibt seit ADR 0118 Version 2 (Übertragsziel als Kassenbuch-Konto).
            for body in bodies do
                let expected = match body with EntryCategorizationWriteBackFailed _ -> 2 | _ -> 1
                Expect.equal (schemaVersion body) expected $"Version von {eventTypeName body}"
                Expect.equal (decodePayload noYnabAccountResolution (eventTypeName body) expected (encodePayload body)) (Ok body) $"Rundreise {eventTypeName body}"
            Expect.equal (eventTypeName (List.head bodies)) "EntryReplacedInYnab" "Name"

        testCase "Offener Ersatz (ledger-f8bjm): Codec-Rundreise, linksFrom und apply der beiden Sende-Ereignisse" <| fun () ->
            let sent = { OldYnabTransactionId = "alt"; NewImportId = "BB:abc:r1" }
            for body in [ EntryReplacementSentToYnab sent; EntryRestoreSentToYnab sent ] do
                Expect.equal (schemaVersion body) 1 $"Version von {eventTypeName body}"
                Expect.equal (decodePayload noYnabAccountResolution (eventTypeName body) 1 (encodePayload body)) (Ok body) $"Rundreise {eventTypeName body}"
            Expect.equal (eventTypeName (EntryReplacementSentToYnab sent)) "EntryReplacementSentToYnab" "Name Ersatz"
            Expect.equal (eventTypeName (EntryRestoreSentToYnab sent)) "EntryRestoreSentToYnab" "Name Wiederherstellen"
            Expect.equal
                (Ledger.QueryHandlers.ReadModel.describe (EntryReplacementSentToYnab sent))
                "Ersatz an YNAB gesendet"
                "Historie Ersatz"
            Expect.equal
                (Ledger.QueryHandlers.ReadModel.describe (EntryRestoreSentToYnab sent))
                "Wiederherstellen an YNAB gesendet"
                "Historie Wiederherstellen"

            let entryId = newEntryId ()
            Expect.equal
                (linksFrom (eventOn entryId UserInBb (EntryReplacementSentToYnab sent)) |> List.map (fun l -> l.System, l.Value))
                [ ImportIdSystem, "BB:abc:r1" ]
                "nur die Ersatz-import_id, die alte Id gilt noch nicht als abgelöst"

            let observed = apply None (eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload "alt" None)))
            let pending = apply (Some observed) (eventOn entryId UserInBb (EntryReplacementSentToYnab sent))
            Expect.equal
                pending.PendingReplacement
                (Some { Kind = Replace; OldYnabTransactionId = "alt"; NewImportId = "BB:abc:r1" })
                "offener Ersatz"
            Expect.equal
                (apply (Some pending) (eventOn entryId UserInBb (EntryReplacementSentToYnab sent))).PendingReplacement
                pending.PendingReplacement
                "dasselbe Senden noch einmal ändert nichts"
            Expect.throws
                (fun () ->
                    apply (Some pending) (eventOn entryId UserInBb (EntryReplacementSentToYnab { sent with NewImportId = "BB:abc:r2" }))
                    |> ignore)
                "ein zweiter Ersatz mit anderer import_id ist ein kaputter Ablauf"
            let replaced =
                apply (Some pending) (
                    eventOn entryId YnabMirror (
                        EntryReplacedInYnab { OldYnabTransactionId = "alt"; NewYnabTransactionId = "neu"; NewImportId = Some "BB:abc:r1" }
                    )
                )
            Expect.isNone replaced.PendingReplacement "EntryReplacedInYnab schließt ab"
            let restorePending = apply (Some observed) (eventOn entryId UserInBb (EntryRestoreSentToYnab sent))
            Expect.equal (restorePending.PendingReplacement |> Option.map (fun p -> p.Kind)) (Some Restore) "Art Wiederherstellen"
            let restored =
                apply (Some restorePending) (
                    eventOn entryId YnabMirror (
                        EntryRestoredInBb { OldYnabTransactionId = Some "alt"; NewYnabTransactionId = Some "neu"; NewImportId = Some "BB:abc:r1" }
                    )
                )
            Expect.isNone restored.PendingReplacement "EntryRestoredInBb schließt ab"

            // Iteration 2: die Ablehnung durch YNAB beendet nur einen offenen Split-Ersatz derselben import_id.
            let rejected = EntryReplacementRejectedByYnab sent
            Expect.equal (decodePayload noYnabAccountResolution (eventTypeName rejected) (schemaVersion rejected) (encodePayload rejected)) (Ok rejected) "Rundreise Ablehnung"
            Expect.equal (eventTypeName rejected) "EntryReplacementRejectedByYnab" "Name Ablehnung"
            Expect.equal (Ledger.QueryHandlers.ReadModel.describe rejected) "Ersatz von YNAB abgelehnt" "Historie Ablehnung"
            Expect.isEmpty (linksFrom (eventOn entryId UserInBb rejected)) "keine Verknüpfung"
            Expect.isNone (apply (Some pending) (eventOn entryId UserInBb rejected)).PendingReplacement "Ablehnung schließt ab"
            Expect.throws
                (fun () -> apply (Some pending) (eventOn entryId UserInBb (EntryReplacementRejectedByYnab { sent with NewImportId = "BB:abc:r2" })) |> ignore)
                "Ablehnung einer anderen import_id"
            Expect.throws
                (fun () -> apply (Some restorePending) (eventOn entryId UserInBb rejected) |> ignore)
                "kein Ende eines offenen Wiederherstellens"

        testCase "ein gespeicherter Fehlschlag ohne ynabDeletedTransactionId liest sich als None" <| fun () ->
            let legacy = """{"reason":"Timeout","baselineCategory":null,"baselineSplits":[]}"""
            match decodePayload noYnabAccountResolution "EntryCategorizationWriteBackFailed" 1 legacy with
            | Ok (EntryCategorizationWriteBackFailed p) -> Expect.isNone p.YnabDeletedTransactionId "alte Ereignisse bleiben lesbar"
            | other -> failtest $"erwartet Fehlschlag, war {other}"

        testCase "linksFrom stiftet neue YNAB-Id und neue import_id und hält die alte Id als abgelöst fest" <| fun () ->
            let entryId = newEntryId ()
            let links =
                linksFrom (
                    eventOn entryId UserInBb (
                        EntryReplacedInYnab {
                            OldYnabTransactionId = "alt"
                            NewYnabTransactionId = "neu"
                            NewImportId = Some "BB:abc:r1"
                        }
                    )
                )
            let asTriples = links |> List.map (fun l -> l.System, l.Value) |> Set.ofList
            Expect.equal
                asTriples
                (Set.ofList [ YnabSystem, "neu"; YnabSupersededSystem, "alt"; ImportIdSystem, "BB:abc:r1" ])
                "drei Verknüpfungen"

        testCase "apply von EntryReplacedInYnab leert die Zuordnung der Split-Übertrags-Gegenbuchungen" <| fun () ->
            let entryId = newEntryId ()
            let observed = apply None (eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload "alt" None)))
            let withCounterpart =
                { observed with SplitTransferCounterparts = Map.ofList [ "sub-1", newEntryId () ] }
            let after =
                apply
                    (Some withCounterpart)
                    (eventOn entryId UserInBb (EntryReplacedInYnab { OldYnabTransactionId = "alt"; NewYnabTransactionId = "neu"; NewImportId = None }))
            Expect.isEmpty (Map.toList after.SplitTransferCounterparts) "alte Subtransaction-Ids gelten nicht mehr"

        // Ersatz-import_ids aus der Zeit mit YNAB-Ziel (bis ledger-cmd1j) stehen im Bestand, auch mit gekürztem Stamm
        // (ledger-m7k2d): `BB:` plus 30 oder 29 Zeichen und `:r<n>`.
        testCase "currentImportId findet unter gekürzten Stämmen die höchste Ersatz-Zahl" <| fun () ->
            let entryId = newEntryId ()
            let link v = { EntryId = entryId; System = ImportIdSystem; Value = v }
            let stem = "BB:" + String.replicate 32 "c"
            let r1 = "BB:" + String.replicate 30 "c" + ":r1"
            let r2 = "BB:" + String.replicate 30 "c" + ":r2"
            let r10 = "BB:" + String.replicate 29 "c" + ":r10"
            Expect.equal (currentImportId [ link r1; link stem; link r2 ]) (Some r2) "r2 gewinnt"
            Expect.equal (currentImportId [ link r10; link r2; link stem ]) (Some r10) "r10 gewinnt"

        testCase "currentImportId wählt die mit der höchsten Ersatz-Zahl" <| fun () ->
            let entryId = newEntryId ()
            let link v = { EntryId = entryId; System = ImportIdSystem; Value = v }
            Expect.equal (currentImportId [ link "BB:abc:r1"; link "BB:abc"; link "BB:abc:r2" ]) (Some "BB:abc:r2") "r2 gewinnt"
            Expect.equal (currentImportId [ { link "x" with System = YnabSystem } ]) None "nur import_id-Verknüpfungen"

        testCase "classifySplitLines: Prüfung gegen den Buchungsbetrag" <| fun () ->
            let total = eur -12.00m
            let isError r = match r with Error _ -> true | Ok _ -> false
            Expect.isTrue (isError (classifySplitLines total [])) "leere Liste"
            Expect.isTrue (isError (classifySplitLines total [ transferLine -12.00m ])) "einzelne Übertrags-Zeile"
            Expect.isTrue (isError (classifySplitLines total [ line catA -5.00m; line catB -6.00m ])) "Summe ungleich Betrag"
            Expect.isTrue (isError (classifySplitLines total [ line catA -5.00m ])) "eine Zeile mit Teilbetrag"
            Expect.equal (classifySplitLines total [ line catA -12.00m ]) (Ok (SingleLine (Some catA))) "eine Zeile mit Kategorie"
            Expect.equal
                (classifySplitLines total [ { Target = Uncategorized; Amount = total; Memo = None } ])
                (Ok (SingleLine None))
                "eine unkategorisierte Zeile"
            Expect.equal (classifySplitLines total twoLines) (Ok (MultipleLines twoLines)) "zwei Zeilen"
            match classifySplitLines total [ line catA -5.00m; line catB -6.00m ] with
            | Error msg -> Expect.stringContains msg "weicht" "Meldung nennt die Abweichung"
            | Ok _ -> failtest "Summe ungleich Betrag muss abgelehnt werden"

        testCase "Historien-Satz des Ersatzes" <| fun () ->
            Expect.equal
                (Ledger.QueryHandlers.ReadModel.describe (
                    EntryReplacedInYnab { OldYnabTransactionId = "a"; NewYnabTransactionId = "b"; NewImportId = None }
                ))
                "In YNAB neu angelegt (Split-Buchung ersetzt)"
                "Satz"
    ]

// ============================================
// Befehle (In-Memory-SQLite)
// ============================================

let private seedCategories () =
    upsertCategories [
        for c in [ catA; catB; catC ] ->
            { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false }
    ]
    |> Async.RunSynchronously

let private seedAccount () =
    saveAccount {
        Id = accountId
        Name = "Girokonto"
        Kind = BankAccount
        BudgetAxis = InBudget
        Link = YnabMirrored ynabAccount
        Closed = false
    }
    |> Async.RunSynchronously

let private freshYnabId () = $"ynab-split-{Guid.NewGuid()}"
let private freshImportId () =
    let hex = Guid.NewGuid().ToString("N").Substring(0, 20)
    "BB:" + hex

let private seed (payload: EntryObservedInYnabPayload) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
    entryId

/// Eine unaufgeteilte, mit YNAB verknüpfte Buchung (import_id `BB:…`).
let private seedPlain () : EntryId * string * string =
    let ynabId = freshYnabId ()
    let importId = freshImportId ()
    seed (observedPayload ynabId (Some importId)), ynabId, importId

/// Eine aufgeteilte Buchung (Lebensmittel und Drogerie), import_id `BB:…`.
let private seedSplit () : EntryId * string * string =
    let ynabId = freshYnabId ()
    let importId = freshImportId ()
    seed { observedPayload ynabId (Some importId) with Splits = twoLines }, ynabId, importId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType)

let private setSplits (entryId: EntryId) (lines: TransactionSplit list) =
    setEntrySplits at entryId lines |> Async.RunSynchronously

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private expectRejected (entryId: EntryId) (lines: TransactionSplit list) (what: string) =
    let before = eventTypesOf entryId
    match setSplits entryId lines with
    | Error _ -> ()
    | Ok _ -> failtest $"{what} muss abgelehnt werden"
    Expect.equal (eventTypesOf entryId) before $"{what}: kein Ereignis"

[<Tests>]
let splitCommandTests =
    // Schema erst beim Ausführen eines Testfalls anlegen, nie beim Modul-Laden (ADR 0030).
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            seedAccount ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Split-Schreibweg (Befehle)" [

        testCase "Validierung: Summe ungleich Betrag, leere Liste, einzelne Übertrags-Zeile, unbekannte Kategorie" <| fun () ->
            let entryId, _, _ = seedPlain ()
            expectRejected entryId [ line catA -5.00m; line catB -6.00m ] "Summe ungleich Betrag"
            expectRejected entryId [] "leere Liste"
            expectRejected entryId [ transferLine -12.00m ] "einzelne Übertrags-Zeile"
            expectRejected
                entryId
                [ line catA -5.00m; line (catRef (Guid.NewGuid()) "Unbekannt") -7.00m ]
                "unbekannte Kategorie"
            expectRejected entryId [ line (catRef (Guid.NewGuid()) "Unbekannt") -12.00m ] "unbekannte Kategorie (eine Zeile)"
            expectRejected (newEntryId ()) twoLines "unbekannte Buchung"

        testCase "Sperren: vom Spiegel gelöscht, Übertrag zwischen Budget-Konten, abgeglichen" <| fun () ->
            let deletedId, _, _ = seedPlain ()
            appendAndApply [ eventOn deletedId YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            expectRejected deletedId twoLines "gelöschte Buchung"

            let transferId =
                seed {
                    observedPayload (freshYnabId ()) (Some (freshImportId ())) with
                        TransferAccountId = Some (Shared.Domain.LedgerAccountId cashAccountGuid)
                }
            expectRejected transferId twoLines "Übertrag zwischen Budget-Konten"

            let reconciledId = seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Cleared = Reconciled }
            expectRejected reconciledId twoLines "abgeglichene Buchung"

        // ledger-jebte: eine ING-Buchung trägt den BB-eigenen Schlüssel `ING:` (ADR 0102 Punkt 4). Mit dem festen
        // Präfix `BB:` galt er als fremd, Ändern und Aufheben einer aufgeteilten ING-Buchung waren gesperrt.
        testCase "Ändern einer aufgeteilten ING-Buchung ist nicht gesperrt" <| fun () ->
            let key = "ING:" + Guid.NewGuid().ToString("N").Substring(0, 28)
            let ynabId = freshYnabId ()
            let entryId = newEntryId ()
            appendAndApply [
                eventOn entryId IngImport (
                    EntryImportedFromIng {
                        AccountId = accountId
                        ImportId = key
                        Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                        Amount = eur -12.00m
                        Payee = Some "Rewe"
                        Memo = Some "Wocheneinkauf"
                        Cleared = Uncleared
                        Approved = false
                    })
                eventOn entryId IngImport (EntryLinkedToYnab { YnabTransactionId = ynabId })
            ]
            |> Async.RunSynchronously
            setSplits entryId twoLines |> unwrap |> ignore
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let outcome = setSplits entryId newLines |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert, nicht gesperrt"
            Expect.equal (entryOf entryId).Splits newLines "Zustand"

        testCase "eine Split-Buchung ohne import_id lässt sich ändern" <| fun () ->
            let ynabId = freshYnabId ()
            let entryId = seed { observedPayload ynabId None with Splits = twoLines }
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let outcome = setSplits entryId newLines |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal (entryOf entryId).Splits newLines "Zustand"

        testCase "Ziel gleich Ist ergibt CategoryUnchanged ohne Ereignis" <| fun () ->
            let splitId, _, _ = seedSplit ()
            let plainId, _, _ = seedPlain ()
            let sameSplit = setSplits splitId twoLines |> unwrap
            Expect.equal sameSplit.Change CategoryUnchanged "Split unverändert"
            Expect.equal (eventTypesOf splitId) [ "EntryObservedInYnab" ] "kein Ereignis (Split)"
            let sameCategory = setSplits plainId [ { Target = Uncategorized; Amount = eur -12.00m; Memo = None } ] |> unwrap
            Expect.equal sameCategory.Change CategoryUnchanged "ohne Kategorie bleibt ohne Kategorie"
            Expect.equal (eventTypesOf plainId) [ "EntryObservedInYnab" ] "kein Ereignis (Kategorie)"

        testCase "Aufteilen: ein EntryRecategorized mit NewSplits und leerer Zuordnung, die YNAB-Verknüpfungen bleiben" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let linksBefore = linksForEntry entryId |> Async.RunSynchronously
            let outcome = setSplits entryId twoLines |> unwrap

            Expect.equal outcome.Change CategoryChanged "geändert"
            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal (recorded |> List.map (fun r -> r.EventType)) [ "EntryObservedInYnab"; "EntryRecategorized" ] "ein Ereignis"
            let changed = recorded |> List.last
            Expect.equal changed.Event.Actor UserInBb "Actor"
            match changed.Event.Body with
            | EntryRecategorized p ->
                Expect.equal p.NewSplits twoLines "NewSplits"
                Expect.isNone p.NewCategory "keine Kategorie neben den Splits"
                Expect.isEmpty p.OldSplits "vorher kein Split"
                // ledger-s2f8v: BB führt die Zuordnung der Gegenbuchungen; ohne Übertragszeile ist sie leer.
                Expect.equal p.SplitTransferCounterparts (Some Map.empty) "leere Zuordnung im Ereignis"
            | other -> failtest $"erwartet Recategorized, war {other}"
            Expect.equal (entryOf entryId).Splits twoLines "Zustand"
            Expect.equal
                (linksForEntry entryId |> Async.RunSynchronously |> Set.ofList)
                (Set.ofList linksBefore)
                "Verknüpfungen unverändert"

        testCase "Aufheben (eine Zeile): EntryRecategorized mit alten Zeilen und neuer Kategorie, Eintrag trägt die Kategorie" <| fun () ->
            let entryId, _, _ = seedSplit ()
            let outcome = setSplits entryId [ line catC -12.00m ] |> unwrap
            let e = entryOf entryId
            Expect.equal e.Category (Some catC) "Kategorie"
            Expect.isEmpty e.Splits "keine Splits"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryRecategorized" ] "ein Ereignis"
            match (loadEventsForEntry entryId |> Async.RunSynchronously |> List.item 1).Event.Body with
            | EntryRecategorized p ->
                Expect.equal p.OldSplits twoLines "alte Zeilen"
                Expect.equal p.NewCategory (Some catC) "NewCategory"
                Expect.isEmpty p.NewSplits "NewSplits leer"
            | other -> failtest $"erwartet Recategorized, war {other}"

        testCase "Aufheben auf 'ohne Kategorie' (unkategorisierte Zeile)" <| fun () ->
            let entryId, _, _ = seedSplit ()
            setSplits entryId [ { Target = Uncategorized; Amount = eur -12.00m; Memo = None } ] |> unwrap |> ignore
            Expect.isNone (entryOf entryId).Category "ohne Kategorie"
            Expect.isEmpty (entryOf entryId).Splits "keine Splits"

        testCase "Zustand aus der Datenbank gleich Replay des Logs nach dem Ändern einer Aufteilung" <| fun () ->
            let entryId, _, _ = seedSplit ()
            setSplits entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap |> ignore
            let fromDb = entryOf entryId
            let replayed =
                loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.Event) |> replay |> Option.get
            Expect.equal fromDb replayed "gelesener Zustand gleich Replay des Logs"
    ]

// ============================================
// Split ohne YNAB-Ziel (ledger-h5d2n, ADR 0112 Punkt 3 und 4)
// ============================================
//
// Kein Push, kein Fehlschlag; seit ledger-cmd1j (ADR 0119) der einzige Weg. Vor ledger-h5d2n scheiterte eine nicht
// verknüpfte Buchung am Verknüpfungszwang und eine verknüpfte auf einem gespiegelten Konto an der Prüfung auf ein
// Tracking-Konto.

/// Eine nicht verknüpfte Buchung über 12 € auf `account` (in BB erfasst, ohne `import_id`).
let private seedUnlinkedOn (account: LedgerAccountId) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        eventOn entryId UserInBb (
            CashExpenseAdded {
                AccountId = account
                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -12.00m
                Payee = Some "Kiosk"
                Memo = None
                Category = None
                Cleared = Uncleared
                Approved = false
                ImportId = None
            }
        )
    ]
    |> Async.RunSynchronously
    entryId

/// Ein BB-eigenes Konto ohne YNAB-Konto (`BbOwned`), je Aufruf neu.
let private seedBbOwnedAccount () : LedgerAccountId =
    let id = LedgerAccountId (Guid.NewGuid())
    saveAccount { Id = id; Name = "Haushaltskasse"; Kind = BankAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false }
    |> Async.RunSynchronously
    id

let private splitsWithoutTarget (entryId: EntryId) (lines: TransactionSplit list) = setSplits entryId lines

/// Ein Schritt ohne Ziel: geändert, genau ein `EntryRecategorized` dazu, kein Fehlschlag.
let private expectWrittenOnlyInBb (entryId: EntryId) (lines: TransactionSplit list) (what: string) =
    let before = eventTypesOf entryId
    let outcome = splitsWithoutTarget entryId lines |> unwrap
    Expect.equal outcome.Change CategoryChanged $"{what}: geändert"
    Expect.equal (eventTypesOf entryId) (before @ [ "EntryRecategorized" ]) $"{what}: nur das Entscheidungs-Ereignis"
    Expect.isNone (entryOf entryId).CategorizationWriteBackFailure $"{what}: kein Fehlschlag"

/// Abgelehnt mit genau `reason`, ohne Ereignis.
let private expectRejectedWithoutTarget (entryId: EntryId) (lines: TransactionSplit list) (reason: string) (what: string) =
    let before = eventTypesOf entryId
    Expect.equal (splitsWithoutTarget entryId lines) (Error reason) $"{what}: abgelehnt mit dem Satz"
    Expect.equal (eventTypesOf entryId) before $"{what}: kein Ereignis"

[<Tests>]
let splitWithoutYnabTests =
    // Schema erst beim Ausführen eines Testfalls anlegen, nie beim Modul-Laden (ADR 0030).
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            seedAccount ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Split-Schreibweg ohne YNAB-Ziel (ledger-h5d2n)" [

        // Review-Hinweis 1 aus ledger-p4n7c: ohne Ziel entstand beim Split ein Fehlschlag oder eine Ablehnung.
        testCase "aufteilen, ändern und aufheben auf einem gespiegelten Konto, verknüpft und nicht verknüpft: nur EntryRecategorized" <| fun () ->
            let linked, _, _ = seedPlain ()
            let unlinked = seedUnlinkedOn accountId
            for entryId, name in [ linked, "verknüpft"; unlinked, "nicht verknüpft" ] do
                expectWrittenOnlyInBb entryId twoLines $"{name}, aufteilen"
                Expect.equal (entryOf entryId).Splits twoLines $"{name}: Zeilen in BB"
                expectWrittenOnlyInBb entryId [ line catA -4.00m; line catC -8.00m ] $"{name}, ändern"
                expectWrittenOnlyInBb entryId [ line catB -12.00m ] $"{name}, aufheben"
                Expect.equal (entryOf entryId).Category (Some catB) $"{name}: Kategorie in BB"
                Expect.isEmpty (entryOf entryId).Splits $"{name}: keine Zeilen mehr"

        testCase "aufteilen auf einem BB-eigenen Konto ohne YNAB-Konto: nur EntryRecategorized" <| fun () ->
            let entryId = seedUnlinkedOn (seedBbOwnedAccount ())
            expectWrittenOnlyInBb entryId twoLines "aufteilen"
            expectWrittenOnlyInBb entryId [ line catA -12.00m ] "aufheben"

        testCase "Betrag und Aufteilung zusammen, verknüpft und nicht verknüpft: EntryAmountChangedInBb und EntryRecategorized" <| fun () ->
            let linked, _, _ = seedSplit ()
            let unlinked = seedUnlinkedOn accountId
            expectWrittenOnlyInBb unlinked twoLines "nicht verknüpft, aufteilen"
            for entryId, name in [ linked, "verknüpft"; unlinked, "nicht verknüpft" ] do
                let before = eventTypesOf entryId
                let outcome =
                    setEntrySplitsWithAmount at entryId [ line catA -5.00m; line catC -10.00m ] -15.00m
                    |> Async.RunSynchronously
                    |> unwrap
                Expect.equal
                    (eventTypesOf entryId)
                    (before @ [ "EntryAmountChangedInBb"; "EntryRecategorized" ])
                    $"{name}: Betrag und Aufteilung, kein EntryAmountWriteBackFailed"
                let entry = entryOf entryId
                Expect.equal entry.Amount (eur -15.00m) $"{name}: Betrag in BB"
                Expect.isNone entry.AmountWriteBackFailure $"{name}: kein Betrags-Fehlschlag"
                Expect.isNone entry.CategorizationWriteBackFailure $"{name}: kein Fehlschlag"

        // Bis ledger-s2f8v lehnte jede Übertragszeile ohne Ziel ab. Seit BB die Gegenbuchungen selbst führt
        // (LedgerSplitTransferWithoutYnabTests), lehnt nur ab, was BB nicht mitführen kann: ein Zeilenziel außerhalb der
        // Kassenbuch-Konten, eine vorhandene Übertragszeile ohne bekannte Gegenbuchung (Alt-Split).
        testCase "ein Zeilenziel außerhalb der Kassenbuch-Konten und eine Übertragszeile ohne bekannte Gegenbuchung werden abgelehnt" <| fun () ->
            let sentence = "BB kennt die Gegenbuchung dieser Übertragszeile nicht."
            let plain, _, _ = seedPlain ()
            expectRejectedWithoutTarget
                plain [ line catA -5.00m; transferLine -7.00m ] "Das Zielkonto ist kein offenes Budget-Konto." "neue Übertragszeile"
            let unlinked = seedUnlinkedOn (seedBbOwnedAccount ())
            expectRejectedWithoutTarget
                unlinked [ line catA -5.00m; transferLine -7.00m ] "Das Zielkonto ist kein offenes Budget-Konto."
                "neue Übertragszeile, BB-eigenes Konto"
            let withTransfer =
                seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Splits = [ line catA -5.00m; transferLine -7.00m ] }
            expectRejectedWithoutTarget withTransfer twoLines sentence "vorhandene Übertragszeile, ändern"
            expectRejectedWithoutTarget withTransfer [ line catA -12.00m ] sentence "vorhandene Übertragszeile, aufheben"
            let result =
                setEntrySplitsWithAmount at withTransfer [ line catA -5.00m; line catB -10.00m ] -15.00m
                |> Async.RunSynchronously
            Expect.equal result (Error sentence) "mit Betrag: abgelehnt mit dem Satz"

        testCase "es bleibt gesperrt: abgeglichen" <| fun () ->
            let reconciled = seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Cleared = Reconciled }
            expectRejectedWithoutTarget reconciled twoLines "Abgeglichene Buchungen lassen sich nicht aufteilen" "abgeglichen"

        // Bug ledger-p507t: eine Aufteilung mit einer import_id aus YNAB war gesperrt, obwohl BB seit ADR 0119 nicht mehr
        // nach YNAB schreibt. Rückgängig nach dem Aufteilen ist derselbe Befehl mit einer Zeile.
        testCase "eine Buchung mit import_id aus YNAB lässt sich aufteilen, ändern und aufheben" <| fun () ->
            let foreignImportId () = Some $"YNAB:-12000:2026-10-01:{Guid.NewGuid():N}"
            let split = seed { observedPayload (freshYnabId ()) (foreignImportId ()) with Splits = twoLines }
            expectWrittenOnlyInBb split [ line catA -4.00m; line catC -8.00m ] "ändern"
            expectWrittenOnlyInBb split [ line catB -12.00m ] "aufheben"
            Expect.equal (entryOf split).Category (Some catB) "Kategorie nach dem Aufheben"
            let plain = seed (observedPayload (freshYnabId ()) (foreignImportId ()))
            expectWrittenOnlyInBb plain twoLines "aufteilen"
            expectWrittenOnlyInBb plain [ { Target = Uncategorized; Amount = eur -12.00m; Memo = None } ] "Rückgängig nach dem Aufteilen"
            Expect.isEmpty (entryOf plain).Splits "wieder unaufgeteilt"

        // Bug ledger-p507t: 1 Cent Abweichung ging durch, danach passten Kontostand und Kategorien nicht zusammen.
        testCase "1 Cent Abweichung wird beim Speichern abgelehnt, die genaue Summe geht" <| fun () ->
            let hundred () = seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Amount = eur -100.00m }
            let entryId = hundred ()
            expectRejectedWithoutTarget
                entryId [ line catA -60.00m; line catB -39.99m ]
                "Die Summe der Zeilen (-99.99) weicht vom Betrag (-100.00) ab" "1 Cent zu wenig"
            expectRejected entryId [ line catA -60.00m; line catB -40.01m ] "1 Cent zu viel"
            expectRejectedWithoutTarget
                entryId [ line catA -99.99m ] "Eine einzelne Zeile muss den ganzen Buchungsbetrag tragen" "einzelne Zeile"
            expectWrittenOnlyInBb entryId [ line catA -60.00m; line catB -40.00m ] "genaue Summe"

        testCase "Betrag und Aufteilung zusammen: 1 Cent Abweichung vom neuen Betrag wird abgelehnt" <| fun () ->
            let entryId, _, _ = seedSplit ()
            let before = eventTypesOf entryId
            for lines, what in
                [ [ line catA -60.00m; line catB -39.99m ], "zwei Zeilen"
                  [ line catA -99.99m ], "einzelne Zeile" ] do
                Expect.isError (setEntrySplitsWithAmount at entryId lines -100.00m |> Async.RunSynchronously) what
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"
            setEntrySplitsWithAmount at entryId [ line catA -60.00m; line catB -40.00m ] -100.00m
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            Expect.equal (entryOf entryId).Amount (eur -100.00m) "die genaue Summe geht"

        // Bis ledger-p507t ließ BB 1 Cent Abweichung zu: ein solches Ereignis im Log bleibt anwendbar und ladbar.
        testCase "ein gespeichertes Ereignis mit 1 Cent Abweichung lässt sich anwenden, laden und berichtigen" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let stored = [ line catA -5.00m; line catB -6.99m ]
            appendAndApply [
                eventOn entryId UserInBb (
                    EntryRecategorized {
                        OldCategory = None
                        NewCategory = None
                        OldSplits = []
                        NewSplits = stored
                        OldPayee = Some "Rewe"
                        NewPayee = Some "Rewe"
                        SplitTransferCounterparts = None
                    }
                )
            ]
            |> Async.RunSynchronously
            Expect.equal (entryOf entryId).Splits stored "geladen"
            let replayed = replayAll () |> Async.RunSynchronously |> List.find (fun e -> e.Id = entryId)
            Expect.equal replayed.Splits stored "aus dem Log neu aufgebaut"
            expectWrittenOnlyInBb entryId twoLines "mit genauer Summe geändert"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================
//
// ledger-kfd5m: die Sperre an `setEntrySplits` war ungetestet.

[<Tests>]
let splitWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            seedAccount ()
            body ())

    let waitsForWriteGuard (entryId: EntryId) (command: Async<'a>) : 'a =
        let before = eventTypesOf entryId
        LedgerWriteGuardProbe.commandWaitsForWriteGuard
            (fun () -> Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während der Sperre")
            command

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Split-Schreibweg (Schreib-Sperre)" [

        testCase "Aufteilen während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let entryId, _, _ = seedPlain ()
            waitsForWriteGuard entryId (setEntrySplits at entryId twoLines) |> unwrap |> ignore
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryRecategorized" ] "Ereignis erst nach der Freigabe"
    ]
