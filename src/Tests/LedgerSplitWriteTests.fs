module LedgerSplitWriteTests

// Split-Schreibweg (ledger-kxme4, ADR 0058).
//
// Gruppen:
//  * reine Domäne: Codec, `apply`, `linksFrom`, `import_id`-Ableitung, Prüfung der Zeilen;
//  * der Befehl `setEntrySplits` gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall,
//    ADR 0030); seit ledger-cmd1j (ADR 0119) ohne Push, Ersatz in YNAB und "Erneut senden";
//  * die JSON-Verträge und HTTP-Wege des YnabClient gegen einen Fake-`HttpMessageHandler`.

open System
open System.Net
open System.Net.Http

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Thoth.Json.Net
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

module Ynab = Server.YnabClient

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
    { Target = ToTransfer (YnabAccountId cashAccountGuid, "Bargeld"); Amount = eur amount; Memo = Some "Bar" }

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

type private FakeHandler(status: HttpStatusCode, responseBody: string) =
    inherit HttpMessageHandler()
    member val Method : HttpMethod = null with get, set
    member val Url : string = "" with get, set
    member val Body : string = "" with get, set
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            this.Method <- request.Method
            this.Url <- request.RequestUri.ToString()
            let! body = if isNull request.Content then task { return "" } else request.Content.ReadAsStringAsync()
            this.Body <- body
            return new HttpResponseMessage(status, Content = new StringContent(responseBody))
        }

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
                        TransferAccountId = Some (Ledger.Events.LedgerAccountId cashAccountGuid)
                }
            expectRejected transferId twoLines "Übertrag zwischen Budget-Konten"

            let reconciledId = seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Cleared = Reconciled }
            expectRejected reconciledId twoLines "abgeglichene Buchung"

        testCase "Sperre: Ändern und Aufheben einer Split-Buchung mit import_id YNAB:" <| fun () ->
            let ynabId = freshYnabId ()
            let entryId =
                seed { observedPayload ynabId (Some "YNAB:-12000:2026-10-01:1") with Splits = twoLines }
            expectRejected entryId [ line catA -4.00m; line catC -8.00m ] "Ändern mit fremder import_id"
            expectRejected entryId [ line catA -12.00m ] "Aufheben mit fremder import_id"

        testCase "Aufteilen einer unaufgeteilten Buchung mit import_id YNAB: ist erlaubt" <| fun () ->
            let ynabId = freshYnabId ()
            let entryId = seed (observedPayload ynabId (Some "YNAB:-12000:2026-10-01:2"))
            let outcome = setSplits entryId twoLines |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
            Expect.equal (entryOf entryId).Splits twoLines "Zeilen in BB"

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
            Expect.equal (outcome.Change, outcome.WriteBack) (CategoryChanged, CategoryNotSent) "geändert, nicht gesperrt"
            Expect.equal (entryOf entryId).Splits newLines "Zustand"

        testCase "eine Split-Buchung ohne import_id lässt sich ändern" <| fun () ->
            let ynabId = freshYnabId ()
            let entryId = seed { observedPayload ynabId None with Splits = twoLines }
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let outcome = setSplits entryId newLines |> unwrap
            Expect.equal (outcome.Change, outcome.WriteBack) (CategoryChanged, CategoryNotSent) "geändert"
            Expect.equal (entryOf entryId).Splits newLines "Zustand"

        testCase "Ziel gleich Ist ergibt CategoryUnchanged ohne Ereignis" <| fun () ->
            let splitId, _, _ = seedSplit ()
            let plainId, _, _ = seedPlain ()
            let sameSplit = setSplits splitId twoLines |> unwrap
            Expect.equal sameSplit.Change CategoryUnchanged "Split unverändert"
            Expect.equal sameSplit.WriteBack CategoryNotSent "nichts gesendet"
            Expect.equal (eventTypesOf splitId) [ "EntryObservedInYnab" ] "kein Ereignis (Split)"
            let sameCategory = setSplits plainId [ { Target = Uncategorized; Amount = eur -12.00m; Memo = None } ] |> unwrap
            Expect.equal sameCategory.Change CategoryUnchanged "ohne Kategorie bleibt ohne Kategorie"
            Expect.equal (eventTypesOf plainId) [ "EntryObservedInYnab" ] "kein Ereignis (Kategorie)"

        testCase "Aufteilen: ein EntryRecategorized mit NewSplits und leerer Zuordnung, die YNAB-Verknüpfungen bleiben" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let linksBefore = linksForEntry entryId |> Async.RunSynchronously
            let outcome = setSplits entryId twoLines |> unwrap

            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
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
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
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

/// Ein Schritt ohne Ziel: geändert, nicht gesendet, genau ein `EntryRecategorized` dazu, kein Fehlschlag.
let private expectWrittenOnlyInBb (entryId: EntryId) (lines: TransactionSplit list) (what: string) =
    let before = eventTypesOf entryId
    let outcome = splitsWithoutTarget entryId lines |> unwrap
    Expect.equal outcome.Change CategoryChanged $"{what}: geändert"
    Expect.equal outcome.WriteBack CategoryNotSent $"{what}: nicht gesendet"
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
                Expect.equal outcome.WriteBack CategoryNotSent $"{name}: nicht gesendet"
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
                plain [ line catA -5.00m; transferLine -7.00m ] "Das Zielkonto ist kein offenes Budget-Konto" "neue Übertragszeile"
            let unlinked = seedUnlinkedOn (seedBbOwnedAccount ())
            expectRejectedWithoutTarget
                unlinked [ line catA -5.00m; transferLine -7.00m ] "Das Zielkonto ist kein offenes Budget-Konto"
                "neue Übertragszeile, BB-eigenes Konto"
            let withTransfer =
                seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Splits = [ line catA -5.00m; transferLine -7.00m ] }
            expectRejectedWithoutTarget withTransfer twoLines sentence "vorhandene Übertragszeile, ändern"
            expectRejectedWithoutTarget withTransfer [ line catA -12.00m ] sentence "vorhandene Übertragszeile, aufheben"
            let result =
                setEntrySplitsWithAmount at withTransfer [ line catA -5.00m; line catB -10.00m ] -15.00m
                |> Async.RunSynchronously
            Expect.equal result (Error sentence) "mit Betrag: abgelehnt mit dem Satz"

        testCase "es bleiben gesperrt: abgeglichen, fremde import_id" <| fun () ->
            let reconciled = seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Cleared = Reconciled }
            expectRejectedWithoutTarget reconciled twoLines "Abgeglichene Buchungen lassen sich nicht aufteilen" "abgeglichen"
            let foreign = seed { observedPayload (freshYnabId ()) (Some $"YNAB:-12000:2026-10-01:{Guid.NewGuid():N}") with Splits = twoLines }
            expectRejectedWithoutTarget foreign [ line catA -4.00m; line catC -8.00m ] foreignImportIdChangeReason "fremde import_id"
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

// ============================================
// JSON-Verträge und HTTP-Wege des YnabClient
// ============================================

let private payeeMap = Map.ofList [ YnabAccountId cashAccountGuid, YnabPayeeId (Guid.Parse "0195c000-0000-7000-8000-0000000000e1") ]

let private replacement : Ynab.SplitReplacement = {
    AccountId = ynabAccount
    Date = DateTime(2026, 10, 1)
    Amount = eur -12.00m
    Payee = Some "Rewe"
    Memo = Some "Wocheneinkauf"
    FlagColor = Some "blue"
    Cleared = "cleared"
    Approved = true
    ImportId = Some "BB:abc:r1"
    CategoryId = None
    Splits = [ line catA -5.00m; transferLine -7.00m ]
    TransferAccountId = None
}

let private fieldOf (path: string list) (decoder: Decoder<'a>) (json: string) : 'a =
    match Decode.fromString (Decode.at path decoder) json with
    | Ok v -> v
    | Error e -> failtest $"Pfad {path}: {e}"

[<Tests>]
let splitYnabClientTests =
    let budget = YnabBudgetId "budget-1"
    testList "YnabClient Split-Schreibweg (Fake-Handler)" [

        testCase "Aufteilen: category_id null, Zeilen als subtransactions, Übertrag mit payee_id und ohne category_id, Milliunits als Zahl" <| fun () ->
            let body =
                match Ynab.buildSplitBody payeeMap replacement.Splits with
                | Ok b -> b
                | Error _ -> failtest "sollte gelingen"
            Expect.stringContains body "\"category_id\": null" "category_id wörtlich null"
            let subs = fieldOf [ "transaction"; "subtransactions" ] (Decode.list (Decode.keyValuePairs Decode.value)) body
            Expect.equal (subs |> List.map (List.map fst)) [ [ "amount"; "category_id" ]; [ "amount"; "payee_id"; "memo" ] ] "Schlüssel je Zeile"
            let amounts = fieldOf [ "transaction"; "subtransactions" ] (Decode.list (Decode.field "amount" Decode.int)) body
            Expect.equal amounts [ -5000; -7000 ] "Beträge in Milliunits als Zahl"
            let payeeIds = fieldOf [ "transaction"; "subtransactions" ] (Decode.list (Decode.object (fun get -> get.Optional.Field "payee_id" Decode.string))) body
            Expect.equal payeeIds [ None; Some "0195c000-0000-7000-8000-0000000000e1" ] "transfer_payee_id des Zielkontos"

        testCase "Aufteilen: ein Zielkonto ohne Übertrags-Payee wird als Fehler gemeldet" <| fun () ->
            Expect.equal (Ynab.buildSplitBody Map.empty replacement.Splits) (Error (YnabAccountId cashAccountGuid)) "Konto genannt"

        testCase "Neuanlage: Kopfdaten des Eintrags, import_id, Zeilen; ohne Zeilen category_id und keine subtransactions" <| fun () ->
            let body =
                match Ynab.buildReplacementBody payeeMap replacement with
                | Ok b -> b
                | Error _ -> failtest "sollte gelingen"
            let str name = fieldOf [ "transaction"; name ] Decode.string body
            Expect.equal (str "account_id") (ynabAccountGuid.ToString()) "account_id"
            Expect.equal (str "date") "2026-10-01" "date"
            Expect.equal (fieldOf [ "transaction"; "amount" ] Decode.int body) -12000 "amount in Milliunits als Zahl"
            Expect.equal (str "payee_name") "Rewe" "payee_name"
            Expect.equal (str "memo") "Wocheneinkauf" "memo"
            Expect.equal (str "cleared") "cleared" "cleared"
            Expect.isTrue (fieldOf [ "transaction"; "approved" ] Decode.bool body) "approved"
            Expect.equal (str "flag_color") "blue" "flag_color"
            Expect.equal (str "import_id") "BB:abc:r1" "import_id"
            Expect.stringContains body "subtransactions" "Zeilen"
            let topKeys = fieldOf [ "transaction" ] (Decode.keyValuePairs Decode.value) body |> List.map fst
            Expect.isFalse (List.contains "category_id" topKeys) "keine category_id auf der Buchung neben den Zeilen"

            let lifted =
                match Ynab.buildReplacementBody payeeMap { replacement with Splits = []; CategoryId = Some catC.CategoryId; ImportId = None; Payee = None; Memo = None; FlagColor = None } with
                | Ok b -> b
                | Error _ -> failtest "sollte gelingen"
            Expect.equal (fieldOf [ "transaction"; "category_id" ] Decode.string lifted) (catC.CategoryId |> fun (YnabCategoryId g) -> g.ToString()) "category_id beim Aufheben"
            Expect.isFalse (lifted.Contains "subtransactions") "keine subtransactions beim Aufheben"
            Expect.isFalse (lifted.Contains "import_id") "ohne alte import_id keine neue"
            Expect.isFalse (lifted.Contains "payee_name") "ohne Payee kein payee_name"

        testCase "PUT: Antwort mit subtransactions ist Erfolg, ohne subtransactions ein Fehlschlag" <| fun () ->
            let ok = new FakeHandler(HttpStatusCode.OK, """{"data":{"transaction":{"id":"t","subtransactions":[{"id":"s1"},{"id":"s2"}]}}}""")
            use okClient = new HttpClient(ok)
            Expect.equal (Ynab.sendSplits okClient budget "tx-1" "{}" |> Async.RunSynchronously) (Ok ()) "Erfolg"
            Expect.equal ok.Method HttpMethod.Put "PUT"
            Expect.stringEnds ok.Url "/budgets/budget-1/transactions/tx-1" "Pfad"

            let ignored = new FakeHandler(HttpStatusCode.OK, """{"data":{"transaction":{"id":"t","subtransactions":[]}}}""")
            use ignoredClient = new HttpClient(ignored)
            match Ynab.sendSplits ignoredClient budget "tx-1" "{}" |> Async.RunSynchronously with
            | Error (YnabError.InvalidResponse msg) -> Expect.stringContains msg "subtransactions" "Grund"
            | other -> failtest $"erwartet Fehlschlag, war {other}"

            let bad = new FakeHandler(HttpStatusCode.BadRequest, "{}")
            use badClient = new HttpClient(bad)
            match Ynab.sendSplits badClient budget "tx-1" "{}" |> Async.RunSynchronously with
            | Error (YnabError.InvalidResponse _) -> ()
            | other -> failtest $"400: {other}"

        testCase "DELETE: Methode, Pfad und Fehlerzuordnung" <| fun () ->
            let ok = new FakeHandler(HttpStatusCode.OK, """{"data":{}}""")
            use okClient = new HttpClient(ok)
            Expect.equal (Ynab.sendDeleteTransaction okClient budget "tx-9" |> Async.RunSynchronously) (Ok ()) "200 ist Erfolg"
            Expect.equal ok.Method HttpMethod.Delete "DELETE"
            Expect.stringEnds ok.Url "/budgets/budget-1/transactions/tx-9" "Pfad"

            let limited = new FakeHandler(enum<HttpStatusCode> 429, "{}")
            use limitedClient = new HttpClient(limited)
            match Ynab.sendDeleteTransaction limitedClient budget "tx-9" |> Async.RunSynchronously with
            | Error (YnabError.RateLimitExceeded _) -> ()
            | other -> failtest $"429: {other}"

        testCase "POST: Methode, Pfad, neue Id aus der Antwort, 409 heißt YNAB kennt die import_id" <| fun () ->
            let ok = new FakeHandler(HttpStatusCode.Created, """{"data":{"transaction_ids":["neu-1"],"transaction":{"id":"neu-1"}}}""")
            use okClient = new HttpClient(ok)
            Expect.equal (Ynab.sendCreateTransaction okClient budget "{\"transaction\":{}}" |> Async.RunSynchronously) (Ok "neu-1") "Id"
            Expect.equal ok.Method HttpMethod.Post "POST"
            Expect.stringEnds ok.Url "/budgets/budget-1/transactions" "Pfad"
            Expect.stringContains ok.Body "transaction" "Body"

            let conflict = new FakeHandler(HttpStatusCode.Conflict, """{"error":{"detail":"same import_id"}}""")
            use conflictClient = new HttpClient(conflict)
            // ledger-f8bjm, Iteration 3: wie bei der Einzelbuchung, sonst beendete der Handler den
            // offenen Ersatz und legte mit der nächsten Ersatz-import_id doppelt an.
            Expect.equal
                (Ynab.sendCreateTransaction conflictClient budget "{}" |> Async.RunSynchronously)
                (Error YnabError.ImportIdAlreadyInYnab)
                "409"

        testCase "POST einer Ersatzbuchung: eine Ausnahme beim Senden heißt YNAB nicht erreichbar, ohne die Ausnahme" <| fun () ->
            // Review rv3: die Meldung der Ausnahme ging roh an den Client ("Failed to create transaction: …").
            let marker = "geheime-ausnahme-rv3"
            let throwing =
                { new HttpMessageHandler() with
                    member _.SendAsync(_, _) = raise (HttpRequestException marker) }
            use client = new HttpClient(throwing)
            match Ynab.sendCreateTransaction client budget "{}" |> Async.RunSynchronously with
            | Error err ->
                Expect.equal (ynabErrorText err) "Netzwerkfehler: YNAB nicht erreichbar" "fester Satz"
            | Ok _ -> failtest "eine Ausnahme ist ein Fehler"

        testCase "parseCreatedTransactionId liest data.transaction.id, sonst data.transaction_ids[0]" <| fun () ->
            Expect.equal (Ynab.parseCreatedTransactionId """{"data":{"transaction":{"id":"a"}}}""") (Some "a") "transaction.id"
            Expect.equal (Ynab.parseCreatedTransactionId """{"data":{"transaction_ids":["b"]}}""") (Some "b") "transaction_ids"
            Expect.equal (Ynab.parseCreatedTransactionId """{"data":{}}""") None "keine Id"

        testCase "parseAccountsResponse liest on_budget" <| fun () ->
            let body =
                $"""{{"data":{{"accounts":[{{"id":"{ynabAccountGuid}","name":"Giro","balance":0,"on_budget":false,"closed":false}}]}}}}"""
            match Ynab.parseAccountsResponse body with
            | Ok [ account ] -> Expect.isFalse account.OnBudget "Tracking-Konto"
            | other -> failtest $"erwartet ein Konto, war {other}"
    ]
