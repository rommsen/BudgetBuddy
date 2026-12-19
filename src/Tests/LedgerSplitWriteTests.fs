module LedgerSplitWriteTests

// Split-Schreibweg (ledger-kxme4, ADR 0058).
//
// Gruppen:
//  * reine Domäne: Codec, `apply`, `linksFrom`, `import_id`-Ableitung, Prüfung der Zeilen;
//  * der Befehl `setEntrySplits` und "Erneut senden" gegen In-Memory-SQLite
//    (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall, ADR 0030), mit einem injizierten Satz
//    YNAB-Aufrufe, der nie YNAB erreicht;
//  * der Spiegel nach einem Ersatz (abgelöste Id, Split-Übertrags-Verknüpfung);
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
open Server.YnabObservations
open WithoutYnabFixture

module Ynab = Server.YnabClient

/// Übertrags-Werkzeuge, die in diesen Tests nie gebraucht werden (ledger-qvjvs).
let private noTransfer : TransferWriteTools =
    { Push = fun _ _ -> async { return Error (YnabError.NetworkError "kein Übertrag im Test") }
      FetchPayees = fun () -> async { return Error (YnabError.NetworkError "kein Übertrag im Test") } }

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

        testCase "replacementImportId hängt :r<n> an, n zählt die bisherigen Ersätze" <| fun () ->
            Expect.equal (replacementImportId (Some "BB:abc")) (Some "BB:abc:r1") "erster Ersatz"
            Expect.equal (replacementImportId (Some "BB:abc:r1")) (Some "BB:abc:r2") "zweiter Ersatz"
            Expect.equal (replacementImportId (Some "BB:abc:r9")) (Some "BB:abc:r10") "zehnter Ersatz"
            Expect.equal (replacementImportId None) None "ohne import_id keine"

        // ledger-m7k2d, kaputt: GIVEN eine lange import_id (`BB:` plus 32 Zeichen, wie
        // `cashEntryImportId`), WHEN die Ersatz-import_id gebildet wird, THEN war sie vor dem Fix
        // 38 Zeichen lang und YNAB-untauglich. Jetzt wird der Stamm von hinten gekürzt
        // (ADR 0058, Nachtrag 2026-11-09).
        testCase "replacementImportId kürzt bei einer langen import_id den Stamm auf höchstens 36 Zeichen" <| fun () ->
            let stem = "BB:" + String.replicate 32 "a"
            let first = replacementImportId (Some stem) |> Option.get
            Expect.isLessThanOrEqual first.Length ImportIdMaxLength "höchstens 36 Zeichen"
            Expect.stringEnds first ":r1" "endet auf :r1"
            Expect.isTrue (stem.StartsWith (first.Substring(0, first.Length - 3))) "Stamm ist Präfix des alten"
            Expect.notEqual first stem "anders als die alte"
            // Fester Wert: nur so weit kürzen wie nötig. Zu starkes Kürzen ließe die Stämme verschiedener
            // Buchungen mehr Zeichen teilen, und YNAB verwirft eine doppelte import_id still.
            Expect.equal first ("BB:" + String.replicate 30 "a" + ":r1") "genau 36 Zeichen"

            let second = replacementImportId (Some first) |> Option.get
            Expect.isLessThanOrEqual second.Length ImportIdMaxLength "zweiter Ersatz höchstens 36 Zeichen"
            Expect.stringEnds second ":r2" "endet auf :r2"
            Expect.notEqual second first "anders als die erste Ersatz-Id"
            Expect.notEqual second stem "anders als die alte"
            Expect.equal second ("BB:" + String.replicate 30 "a" + ":r2") "zweiter Ersatz genau 36 Zeichen"

            let ninth = $"{stem.Substring(0, 33)}:r9"
            let tenth = replacementImportId (Some ninth) |> Option.get
            Expect.isLessThanOrEqual tenth.Length ImportIdMaxLength "zehnter Ersatz höchstens 36 Zeichen"
            Expect.stringEnds tenth ":r10" "endet auf :r10"
            Expect.isTrue (stem.StartsWith (tenth.Substring(0, tenth.Length - 4))) "Stamm bleibt Präfix"
            Expect.equal tenth ("BB:" + String.replicate 29 "a" + ":r10") "zehnter Ersatz genau 36 Zeichen"

        // ledger-m7k2d, intakt: GIVEN eine kurze import_id (`BB:` plus 20 Zeichen), WHEN die
        // Ersatz-import_id gebildet wird, THEN bleibt der Stamm voll erhalten.
        testCase "replacementImportId lässt eine kurze import_id ungekürzt" <| fun () ->
            let short = "BB:" + String.replicate 20 "b"
            Expect.equal (replacementImportId (Some short)) (Some $"{short}:r1") "voller Stamm"
            Expect.equal (replacementImportId (Some $"{short}:r1")) (Some $"{short}:r2") "voller Stamm beim zweiten Ersatz"

        testCase "currentImportId findet unter gekürzten Stämmen die höchste Ersatz-Zahl" <| fun () ->
            let entryId = newEntryId ()
            let link v = { EntryId = entryId; System = ImportIdSystem; Value = v }
            let stem = "BB:" + String.replicate 32 "c"
            let r1 = replacementImportId (Some stem) |> Option.get
            let r2 = replacementImportId (Some r1) |> Option.get
            let r10 = replacementImportId (Some $"{stem.Substring(0, 33)}:r9") |> Option.get
            Expect.equal (currentImportId [ link r1; link stem; link r2 ]) (Some r2) "r2 gewinnt"
            Expect.equal (currentImportId [ link r10; link r2; link stem ]) (Some r10) "r10 gewinnt"

        testCase "currentImportId wählt die mit der höchsten Ersatz-Zahl" <| fun () ->
            let entryId = newEntryId ()
            let link v = { EntryId = entryId; System = ImportIdSystem; Value = v }
            Expect.equal (currentImportId [ link "BB:abc:r1"; link "BB:abc"; link "BB:abc:r2" ]) (Some "BB:abc:r2") "r2 gewinnt"
            Expect.equal (currentImportId [ { link "x" with System = YnabSystem } ]) None "nur import_id-Verknüpfungen"

        testCase "currentYnabTransactionId überspringt abgelöste Ids" <| fun () ->
            let entryId = newEntryId ()
            let link system v = { EntryId = entryId; System = system; Value = v }
            Expect.equal
                (currentYnabTransactionId [ link YnabSystem "alt"; link YnabSystem "neu"; link YnabSupersededSystem "alt" ])
                (Some "neu")
                "die neue Id gilt"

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

let private eventsOfEntry (entryId: EntryId) : RecordedLedgerEvent list =
    loadEventsForEntry entryId |> Async.RunSynchronously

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

/// Der POST einer Ersatzbuchung über den echten Adapter (`Ynab.buildReplacementBody`,
/// `Ynab.sendCreateTransaction`), YNAB antwortet mit `status` und `responseBody` (ledger-f8bjm:
/// der Handler sieht genau den Fehler, den der Live-Port liefert).
let private postReplacementVia (status: HttpStatusCode) (responseBody: string) (request: Ynab.SplitReplacement) =
    async {
        match Ynab.buildReplacementBody Map.empty request with
        | Error _ -> return failtest "der Ersatz-Body sollte sich bauen lassen"
        | Ok body ->
            use client = new HttpClient(new FakeHandler(status, responseBody))
            return! Ynab.sendCreateTransaction client (YnabBudgetId "budget-1") body
    }

/// Der Satz YNAB-Aufrufe, der aufzeichnet und feste Ergebnisse liefert.
type private ToolsProbe() =
    member val Puts : (string * TransactionSplit list) list = [] with get, set
    member val CategoryPuts : (string * YnabCategoryId option) list = [] with get, set
    member val Deletes : string list = [] with get, set
    member val Creates : Ynab.SplitReplacement list = [] with get, set
    member val TrackingCalls = 0 with get, set
    member val Tracking : YnabResult<bool> = Ok false with get, set
    member val PutResult : YnabResult<unit> = Ok () with get, set
    member val DeleteResult : YnabResult<unit> = Ok () with get, set
    member val CreateResult : YnabResult<string> option = None with get, set
    /// Statt `CreateResult`: YNAB antwortet mit diesem Status und Rumpf, der echte Adapter ordnet zu.
    member val CreateHttp : (HttpStatusCode * string) option = None with get, set
    member val OnPut : unit -> unit = ignore with get, set
    member val MirrorTriggers = 0 with get, set
    member this.WriteCalls = this.Puts.Length + this.CategoryPuts.Length + this.Deletes.Length + this.Creates.Length
    member this.Tools : SplitWriteTools = {
        IsTrackingAccount =
            fun _ ->
                async {
                    this.TrackingCalls <- this.TrackingCalls + 1
                    return this.Tracking
                }
        PutCategory =
            fun id category ->
                async {
                    this.CategoryPuts <- this.CategoryPuts @ [ id, category ]
                    return this.PutResult
                }
        PutSplits =
            fun id splits ->
                async {
                    this.OnPut ()
                    this.Puts <- this.Puts @ [ id, splits ]
                    return this.PutResult
                }
        Delete =
            fun id ->
                async {
                    this.Deletes <- this.Deletes @ [ id ]
                    return this.DeleteResult
                }
        Create =
            fun request ->
                async {
                    this.Creates <- this.Creates @ [ request ]
                    match this.CreateHttp with
                    | Some (status, responseBody) -> return! postReplacementVia status responseBody request
                    | None -> return this.CreateResult |> Option.defaultWith (fun () -> Ok (freshYnabId ()))
                }
        TriggerMirror = fun () -> this.MirrorTriggers <- this.MirrorTriggers + 1
    }

let private setSplits (probe: ToolsProbe) (entryId: EntryId) (lines: TransactionSplit list) =
    setEntrySplits at (Some probe.Tools) entryId lines |> Async.RunSynchronously

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private expectRejected (probe: ToolsProbe) (entryId: EntryId) (lines: TransactionSplit list) (what: string) =
    let before = eventTypesOf entryId
    match setSplits probe entryId lines with
    | Error _ -> ()
    | Ok _ -> failtest $"{what} muss abgelehnt werden"
    Expect.equal (eventTypesOf entryId) before $"{what}: kein Ereignis"
    Expect.equal probe.WriteCalls 0 $"{what}: kein schreibender YNAB-Aufruf"

/// Eine Beobachtung des Spiegels auf dem Girokonto: die Felder aus `observedPayload`, Splits und
/// Löschung nach Wahl.
let private observation (ynabId: string) (importId: string option) (splits: TransactionSplit list) (deleted: bool) : YnabObservation = {
    YnabTransactionId = ynabId
    AccountId = ynabAccount
    ImportId = importId
    Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -12.00m
    Payee = Some "Rewe"
    Memo = Some "Wocheneinkauf"
    Category = None
    Splits = splits
    MatchedYnabTransactionId = None
    SplitTransfers = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Deleted = deleted
    Approved = true
    FlagColor = Some "blue"
    FlagName = None
}

/// Ein Spiegel-Lauf mit festen Beobachtungen auf dem Girokonto.
let private mirrorWith (observations: YnabObservation list) : MirrorRunSummary =
    let fetchers : MirrorFetchers = {
        emptyMirrorFetchers with
            FetchAccounts =
                fun _ ->
                    async { return Ok { Accounts = [ { AccountId = ynabAccount; Name = "Girokonto"; Closed = false; Deleted = false; TransferPayeeId = None } ]; ServerKnowledge = 1L } }
            FetchTransactions = fun _ -> async { return Ok { Observations = observations; ServerKnowledge = 1L } }
    }
    match runMirror at fetchers (YnabBudgetId "budget-f8bjm") |> Async.RunSynchronously with
    | Ok summary -> summary
    | Error e -> failtest $"Spiegel sollte gelingen, war: {e}"

/// Die sichtbaren (nicht gelöschten) Buchungen des Girokontos.
let private visibleEntryCount () : int =
    loadEntriesForAccount accountId |> Async.RunSynchronously |> List.filter (fun e -> e.Removal.IsNone) |> List.length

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
    // Dazu: ein Fall zählt die sichtbaren Buchungen über das ganze Kassenbuch.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Split-Schreibweg (Befehle)" [

        testCase "Validierung: Summe ungleich Betrag, leere Liste, einzelne Übertrags-Zeile, unbekannte Kategorie" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let probe = ToolsProbe()
            expectRejected probe entryId [ line catA -5.00m; line catB -6.00m ] "Summe ungleich Betrag"
            expectRejected probe entryId [] "leere Liste"
            expectRejected probe entryId [ transferLine -12.00m ] "einzelne Übertrags-Zeile"
            expectRejected
                probe
                entryId
                [ line catA -5.00m; line (catRef (Guid.NewGuid()) "Unbekannt") -7.00m ]
                "unbekannte Kategorie"
            expectRejected probe entryId [ line (catRef (Guid.NewGuid()) "Unbekannt") -12.00m ] "unbekannte Kategorie (eine Zeile)"
            expectRejected probe (newEntryId ()) twoLines "unbekannte Buchung"

        testCase "Sperren: in YNAB gelöscht, nicht verknüpft, Übertrag zwischen Budget-Konten, Reconciled" <| fun () ->
            let probe = ToolsProbe()

            let deletedId, _, _ = seedPlain ()
            appendAndApply [ eventOn deletedId YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            expectRejected probe deletedId twoLines "in YNAB gelöschte Buchung"

            let unlinkedId = newEntryId ()
            appendAndApply [
                eventOn unlinkedId QuickAdd (
                    CashExpenseAdded {
                        AccountId = accountId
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
            expectRejected probe unlinkedId twoLines "nicht verknüpfte Buchung"

            let transferId =
                seed {
                    observedPayload (freshYnabId ()) (Some (freshImportId ())) with
                        TransferAccountId = Some (Ledger.Events.LedgerAccountId cashAccountGuid)
                }
            expectRejected probe transferId twoLines "Übertrag zwischen Budget-Konten"

            let reconciledId = seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Cleared = Reconciled }
            expectRejected probe reconciledId twoLines "abgeglichene Buchung"
            Expect.equal probe.TrackingCalls 0 "die Konto-Prüfung kommt erst nach den lokalen Sperren"

        testCase "Sperre: Tracking-Konto" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let probe = ToolsProbe()
            probe.Tracking <- Ok true
            expectRejected probe entryId twoLines "Tracking-Konto"
            Expect.equal probe.TrackingCalls 1 "das Konto wurde geprüft"

        testCase "Sperre: Ändern und Aufheben einer Split-Buchung mit import_id YNAB:" <| fun () ->
            let ynabId = freshYnabId ()
            let entryId =
                seed { observedPayload ynabId (Some "YNAB:-12000:2026-10-01:1") with Splits = twoLines }
            let probe = ToolsProbe()
            expectRejected probe entryId [ line catA -4.00m; line catC -8.00m ] "Ändern mit fremder import_id"
            expectRejected probe entryId [ line catA -12.00m ] "Aufheben mit fremder import_id"

        testCase "Aufteilen einer unaufgeteilten Buchung mit import_id YNAB: ist erlaubt" <| fun () ->
            let ynabId = freshYnabId ()
            let entryId = seed (observedPayload ynabId (Some "YNAB:-12000:2026-10-01:2"))
            let probe = ToolsProbe()
            let outcome = setSplits probe entryId twoLines |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal probe.Puts [ ynabId, twoLines ] "PUT mit den Zeilen"

        // infrastructure-hmg3f: nach dem Schreiben lud der Befehl die Buchung neu und nahm sie per `Option.get`.
        // Fehlt sie dabei, warf er. Die Änderung ist zu dem Zeitpunkt gespeichert, also `Ok` ohne Push.
        testCase "Buchung beim Nachladen nach dem Schreiben nicht da: CategoryNotSent, kein Push" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let probe = ToolsProbe()
            let outcome =
                changeSplitsWith (fun _ -> async.Return None) at (Some probe.Tools) entryId twoLines None
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal outcome.Change CategoryChanged "die Änderung ist gespeichert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
            Expect.equal probe.WriteCalls 0 "kein Schreib-Aufruf an YNAB"
            Expect.equal (entryOf entryId).Splits twoLines "die Aufteilung steht in BB"

        // ledger-jebte: eine ING-Buchung trägt den BB-eigenen Schlüssel `ING:` (ADR 0102 Punkt 4). Mit dem festen
        // Präfix `BB:` galt er als fremd, Ändern und Aufheben einer aufgeteilten ING-Buchung waren gesperrt.
        testCase "Ändern einer aufgeteilten ING-Buchung: DELETE, danach POST mit import_id ING:…:r1" <| fun () ->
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
            let probe = ToolsProbe()
            setSplits probe entryId twoLines |> unwrap |> ignore
            Expect.equal probe.Puts [ ynabId, twoLines ] "Aufteilen per PUT"

            probe.CreateResult <- Some (Ok "ynab-ing-neu")
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let outcome = setSplits probe entryId newLines |> unwrap
            Expect.equal outcome.WriteBack CategorySent "gesendet, nicht gesperrt"
            Expect.equal probe.Deletes [ ynabId ] "DELETE der alten Id"
            Expect.equal (probe.Creates |> List.map (fun c -> c.ImportId)) [ Some $"{key}:r1" ] "Ersatz-import_id ING:…:r1"
            Expect.equal (entryOf entryId).Splits newLines "Zustand"

        testCase "eine Split-Buchung ohne import_id lässt sich ändern" <| fun () ->
            let ynabId = freshYnabId ()
            let entryId = seed { observedPayload ynabId None with Splits = twoLines }
            let probe = ToolsProbe()
            let outcome = setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal (probe.Creates |> List.map (fun c -> c.ImportId)) [ None ] "ohne alte import_id keine neue"

        testCase "Ziel gleich Ist ergibt CategoryUnchanged ohne Ereignis und ohne Push" <| fun () ->
            let splitId, _, _ = seedSplit ()
            let plainId, _, _ = seedPlain ()
            let probe = ToolsProbe()
            let sameSplit = setSplits probe splitId twoLines |> unwrap
            Expect.equal sameSplit.Change CategoryUnchanged "Split unverändert"
            Expect.equal sameSplit.WriteBack CategoryNotSent "nichts gesendet"
            Expect.equal (eventTypesOf splitId) [ "EntryObservedInYnab" ] "kein Ereignis (Split)"
            let sameCategory = setSplits probe plainId [ { Target = Uncategorized; Amount = eur -12.00m; Memo = None } ] |> unwrap
            Expect.equal sameCategory.Change CategoryUnchanged "ohne Kategorie bleibt ohne Kategorie"
            Expect.equal probe.WriteCalls 0 "kein Push"

        testCase "Aufteilen: ein Recategorized mit NewSplits vor dem Push, danach genau ein PUT, YNAB-Id unverändert" <| fun () ->
            let entryId, ynabId, _ = seedPlain ()
            let probe = ToolsProbe()
            let mutable typesAtPush : string list = []
            probe.OnPut <- fun () -> typesAtPush <- eventTypesOf entryId
            let outcome = setSplits probe entryId twoLines |> unwrap

            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal typesAtPush [ "EntryObservedInYnab"; "EntryRecategorized" ] "Ereignis liegt vor dem Push"
            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            let changed = recorded |> List.last
            Expect.equal changed.EventType "EntryRecategorized" "ohne offenen Fehlschlag kein weiteres Ereignis (ADR 0055, Punkt 2)"
            Expect.equal changed.Event.Actor UserInBb "Actor"
            match changed.Event.Body with
            | EntryRecategorized p ->
                Expect.equal p.NewSplits twoLines "NewSplits"
                Expect.isNone p.NewCategory "keine Kategorie neben den Splits"
                Expect.isEmpty p.OldSplits "vorher kein Split"
                // ledger-s2f8v: mit YNAB-Ziel führt der Spiegel die Zuordnung der Gegenbuchungen, das Ereignis lässt sie stehen.
                Expect.isNone p.SplitTransferCounterparts "mit YNAB-Ziel keine Zuordnung im Ereignis"
            | other -> failtest $"erwartet Recategorized, war {other}"
            Expect.equal (entryOf entryId).Splits twoLines "Zustand"
            Expect.equal probe.Puts [ ynabId, twoLines ] "genau ein PUT"
            Expect.isEmpty probe.Deletes "kein DELETE"
            Expect.isEmpty probe.Creates "kein POST"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some ynabId) "YNAB-Id unverändert"

        testCase "Aufteilen: PUT scheitert (auch: Antwort ohne subtransactions) ergibt den Fehlschlag, Erneut senden beendet ihn" <| fun () ->
            let entryId, ynabId, _ = seedPlain ()
            let probe = ToolsProbe()
            probe.PutResult <-
                Error (YnabError.InvalidResponse "Die Antwort enthält keine subtransactions")
            let outcome = setSplits probe entryId twoLines |> unwrap
            match outcome.WriteBack with
            | CategorySendFailed reason ->
                Expect.stringContains reason "Aufteilung abgelehnt" "Grund"
                let failure = (entryOf entryId).CategorizationWriteBackFailure |> Option.get
                Expect.equal failure.BaselineSplits [] "Baseline: in YNAB nicht aufgeteilt"
                Expect.isNone failure.YnabDeletedTransactionId "nichts gelöscht"
            | other -> failtest $"erwartet Fehlschlag, war {other}"
            Expect.equal (entryOf entryId).Splits twoLines "BB behält den Split"
            Expect.equal
                (eventTypesOf entryId)
                [ "EntryObservedInYnab"; "EntryRecategorized"; "EntryCategorizationWriteBackFailed" ]
                "Log"

            probe.PutResult <- Ok ()
            let retry = retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) (Some noTransfer) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal retry CategorySent "erneut gesendet"
            Expect.equal probe.Puts [ ynabId, twoLines; ynabId, twoLines ] "zweiter PUT"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "Fehlschlag beendet"
            Expect.equal (eventTypesOf entryId |> List.last) "EntryCategorizationWrittenBackToYnab" "WrittenBack"

        testCase "Ändern: DELETE, danach POST mit den Feldern des Eintrags und import_id :r1, ein zweiter Ersatz :r2" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Ok "ynab-new-1")
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let outcome = setSplits probe entryId newLines |> unwrap

            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal probe.Deletes [ oldId ] "DELETE der alten Id"
            Expect.isEmpty probe.Puts "kein PUT"
            let request = List.exactlyOne probe.Creates
            Expect.equal request.AccountId ynabAccount "Konto"
            Expect.equal request.Date (DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)) "Datum"
            Expect.equal request.Amount (eur -12.00m) "Betrag"
            Expect.equal request.Payee (Some "Rewe") "Payee"
            Expect.equal request.Memo (Some "Wocheneinkauf") "Memo"
            Expect.equal request.FlagColor (Some "blue") "Flag"
            Expect.equal request.Cleared "cleared" "cleared"
            Expect.isTrue request.Approved "approved"
            Expect.equal request.ImportId (Some $"{importId}:r1") "import_id mit Suffix"
            Expect.equal request.Splits newLines "neue Zeilen"
            Expect.isNone request.CategoryId "keine Kategorie neben den Splits"
            Expect.equal
                (eventTypesOf entryId)
                [ "EntryObservedInYnab"; "EntryRecategorized"; "EntryReplacementSentToYnab"; "EntryReplacedInYnab" ]
                "Ereignisse"
            Expect.equal (entryOf entryId).Splits newLines "Zustand"

            probe.CreateResult <- Some (Ok "ynab-new-2")
            setSplits probe entryId twoLines |> unwrap |> ignore
            Expect.equal probe.Deletes [ oldId; "ynab-new-1" ] "der zweite Ersatz löscht die neue Id"
            Expect.equal (probe.Creates |> List.map (fun c -> c.ImportId) |> List.last) (Some $"{importId}:r2") "zweiter Ersatz sendet :r2"

        testCase "Aufheben (eine Zeile): DELETE, POST mit category_id und ohne subtransactions, Eintrag trägt die Kategorie" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let probe = ToolsProbe()
            let outcome = setSplits probe entryId [ line catC -12.00m ] |> unwrap

            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal probe.Deletes [ oldId ] "DELETE"
            let request = List.exactlyOne probe.Creates
            Expect.equal request.CategoryId (Some catC.CategoryId) "category_id"
            Expect.isEmpty request.Splits "ohne subtransactions"
            Expect.equal request.ImportId (Some $"{importId}:r1") "import_id"
            let e = entryOf entryId
            Expect.equal e.Category (Some catC) "Kategorie"
            Expect.isEmpty e.Splits "keine Splits"
            match (loadEventsForEntry entryId |> Async.RunSynchronously |> List.item 1).Event.Body with
            | EntryRecategorized p ->
                Expect.equal p.OldSplits twoLines "alte Zeilen"
                Expect.equal p.NewCategory (Some catC) "NewCategory"
                Expect.isEmpty p.NewSplits "NewSplits leer"
            | other -> failtest $"erwartet Recategorized, war {other}"

        // ledger-m7k2d, kaputt: GIVEN eine aufgeteilte Barbuchung mit der alten festen import_id
        // `BB:<EntryId>` (35 Zeichen), aus YNAB beobachtet, WHEN der Split geändert wird, THEN lehnte `setEntrySplits` vor dem Fix ab
        // ("länger als 36 Zeichen"). Jetzt laufen DELETE und POST mit gekürzter Ersatz-Id, und
        // eine zweite Änderung schickt wieder eine andere import_id.
        testCase "Ändern einer aufgeteilten Barbuchung mit fester import_id: POST mit gekürzter Ersatz-Id, zweite Änderung wieder anders" <| fun () ->
            let entryId = newEntryId ()
            let oldId = freshYnabId ()
            let importId = (let (EntryId g) = entryId in $"BB:{g:N}")
            appendAndApply
                [ eventOn entryId YnabMirror (EntryObservedInYnab { observedPayload oldId (Some importId) with Splits = twoLines }) ]
            |> Async.RunSynchronously
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Ok "ynab-cash-1")
            setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap |> ignore

            Expect.equal probe.Deletes [ oldId ] "DELETE der alten Id"
            let first = (List.exactlyOne probe.Creates).ImportId |> Option.get
            Expect.isLessThanOrEqual first.Length ImportIdMaxLength "höchstens 36 Zeichen"
            Expect.stringEnds first ":r1" "endet auf :r1"
            Expect.isTrue (importId.StartsWith (first.Substring(0, first.Length - 3))) "Stamm ist Präfix"
            Expect.equal (findEntryByLink ImportIdSystem first |> Async.RunSynchronously) (Some entryId) "Verknüpfung der neuen import_id"
            Expect.equal (findEntryByLink YnabSystem "ynab-cash-1" |> Async.RunSynchronously) (Some entryId) "Verknüpfung der neuen YNAB-Id"

            probe.CreateResult <- Some (Ok "ynab-cash-2")
            setSplits probe entryId twoLines |> unwrap |> ignore
            let second = (List.last probe.Creates).ImportId |> Option.get
            Expect.isLessThanOrEqual second.Length ImportIdMaxLength "zweiter Ersatz höchstens 36 Zeichen"
            Expect.notEqual second first "andere als die erste Ersatz-Id"
            Expect.notEqual second importId "andere als die ursprüngliche"
            Expect.equal (findEntryByLink ImportIdSystem second |> Async.RunSynchronously) (Some entryId) "Verknüpfung der zweiten Ersatz-Id"

        testCase "Aufheben auf 'ohne Kategorie' (unkategorisierte Zeile)" <| fun () ->
            let entryId, _, _ = seedSplit ()
            let probe = ToolsProbe()
            setSplits probe entryId [ { Target = Uncategorized; Amount = eur -12.00m; Memo = None } ] |> unwrap |> ignore
            Expect.isNone (entryOf entryId).Category "ohne Kategorie"
            Expect.isNone (List.exactlyOne probe.Creates).CategoryId "kein category_id im POST"

        testCase "nach einem Ersatz zeigen neue YNAB-Id und neue import_id auf denselben Eintrag, die Lösch-Beobachtung der alten Id setzt keinen Löschgrund" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let newId = freshYnabId ()
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Ok newId)
            setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap |> ignore

            Expect.equal (findEntryByLink YnabSystem newId |> Async.RunSynchronously) (Some entryId) "neue YNAB-Id"
            Expect.equal (findEntryByLink ImportIdSystem $"{importId}:r1" |> Async.RunSynchronously) (Some entryId) "neue import_id"
            Expect.equal (findEntryByLink YnabSystem oldId |> Async.RunSynchronously) (Some entryId) "die alte Id findet den Eintrag weiter"
            Expect.equal (findEntryByLink YnabSupersededSystem oldId |> Async.RunSynchronously) (Some entryId) "alte Id als abgelöst festgehalten"

            let deletion (ynabId: string) : YnabObservation = {
                YnabTransactionId = ynabId
                AccountId = ynabAccount
                ImportId = None
                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -12.00m
                Payee = Some "Rewe"
                Memo = Some "Wocheneinkauf"
                Category = None
                Splits = []
                MatchedYnabTransactionId = None
                SplitTransfers = []
                Cleared = Cleared
                TransferAccountId = None
                TransferYnabTransactionId = None
                Deleted = true
                Approved = true
                FlagColor = Some "blue"
                FlagName = None
            }
            let runWith (observations: YnabObservation list) =
                let fetchers : MirrorFetchers = {
                    emptyMirrorFetchers with
                        FetchAccounts =
                            fun _ ->
                                async { return Ok { Accounts = [ { AccountId = ynabAccount; Name = "Girokonto"; Closed = false; Deleted = false; TransferPayeeId = None } ]; ServerKnowledge = 1L } }
                        FetchTransactions = fun _ -> async { return Ok { Observations = observations; ServerKnowledge = 1L } }
                }
                runMirror at fetchers (YnabBudgetId "budget-kxme4") |> Async.RunSynchronously |> unwrap

            let summary = runWith [ deletion oldId ]
            Expect.equal summary.DeletedEntries 0 "die abgelöste Id zählt nicht als gelöscht"
            Expect.isFalse (entryOf entryId).Removal.IsSome "kein Löschgrund"
            Expect.isFalse (List.contains "EntryDeletionObservedInYnab" (eventTypesOf entryId)) "kein Lösch-Ereignis"

            runWith [ deletion newId ] |> ignore
            Expect.isTrue (entryOf entryId).Removal.IsSome "die Lösch-Beobachtung der neuen Id gilt weiter"

        testCase "POST scheitert nach gelungenem DELETE: Fehlschlag 'Neuanlage offen', Erneut senden ruft nur POST" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            let outcome = setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap

            match outcome.WriteBack with
            | CategorySendFailed _ -> ()
            | other -> failtest $"erwartet Fehlschlag, war {other}"
            let failure = (entryOf entryId).CategorizationWriteBackFailure |> Option.get
            Expect.equal failure.YnabDeletedTransactionId (Some oldId) "gelöschte Id gemerkt"
            Expect.equal failure.BaselineSplits twoLines "Baseline: der alte Split"
            Expect.isFalse (List.contains "EntryReplacedInYnab" (eventTypesOf entryId)) "noch kein Ersatz"

            // Der Spiegel sieht das Löschen der alten Id und darf die Buchung nicht als gelöscht führen.
            let fetchers : MirrorFetchers = {
                emptyMirrorFetchers with
                    FetchAccounts =
                        fun _ ->
                            async { return Ok { Accounts = [ { AccountId = ynabAccount; Name = "Girokonto"; Closed = false; Deleted = false; TransferPayeeId = None } ]; ServerKnowledge = 1L } }
                    FetchTransactions =
                        fun _ ->
                            async {
                                return
                                    Ok {
                                        Observations = [
                                            {
                                                YnabTransactionId = oldId
                                                AccountId = ynabAccount
                                                ImportId = Some importId
                                                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                                                Amount = eur -12.00m
                                                Payee = Some "Rewe"
                                                Memo = Some "Wocheneinkauf"
                                                Category = None
                                                Splits = []
                                                MatchedYnabTransactionId = None
                                                SplitTransfers = []
                                                Cleared = Cleared
                                                TransferAccountId = None
                                                TransferYnabTransactionId = None
                                                Deleted = true
                                                Approved = true
                                                FlagColor = Some "blue"
                                                FlagName = None
                                            }
                                        ]
                                        ServerKnowledge = 1L
                                    }
                            }
            }
            runMirror at fetchers (YnabBudgetId "budget-kxme4") |> Async.RunSynchronously |> unwrap |> ignore
            Expect.isFalse (entryOf entryId).Removal.IsSome "kein Löschgrund"

            let retryProbe = ToolsProbe()
            retryProbe.DeleteResult <- Error (YnabError.NetworkError "darf nicht aufgerufen werden")
            retryProbe.CreateResult <- Some (Ok "ynab-recreated")
            let retry =
                retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some retryProbe.Tools) (Some noTransfer) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retry CategorySent "gesendet"
            Expect.isEmpty retryProbe.Deletes "kein erneutes DELETE"
            let request = List.exactlyOne retryProbe.Creates
            Expect.equal request.ImportId (Some $"{importId}:r1") "import_id wie beim ersten Versuch"
            Expect.equal request.Splits [ line catA -4.00m; line catC -8.00m ] "BB-Stand"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "Fehlschlag beendet"
            Expect.equal
                (eventTypesOf entryId |> List.skip 2)
                [ "EntryReplacementSentToYnab"; "EntryCategorizationWriteBackFailed"; "EntryReplacedInYnab"; "EntryCategorizationWrittenBackToYnab" ]
                "Log nach dem Ereignis"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some "ynab-recreated") "neue Id gilt"

        testCase "Kaputt (ledger-f8bjm): POST legt an, Antwort geht verloren; der Spiegel ordnet die Ersatzbuchung der bestehenden zu" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            setSplits probe entryId newLines |> unwrap |> ignore
            let request = List.exactlyOne probe.Creates
            Expect.equal request.ImportId (Some $"{importId}:r1") "Ersatz-import_id im POST"
            let visibleBefore = visibleEntryCount ()

            // YNAB hat angelegt: der Spiegel sieht die Ersatzbuchung und die Löschung der alten Id.
            let newId = freshYnabId ()
            let summary = mirrorWith [ observation newId request.ImportId newLines false; observation oldId (Some importId) [] true ]

            Expect.equal summary.NewEntries 0 "keine neue Kassenbuch-Buchung"
            Expect.equal (findEntryByLink YnabSystem newId |> Async.RunSynchronously) (Some entryId) "neue YNAB-Id an der bestehenden Buchung"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some newId) "die neue Id gilt"
            Expect.isFalse (entryOf entryId).Removal.IsSome "nicht als gelöscht markiert"
            Expect.equal (visibleEntryCount ()) visibleBefore "Zahl der sichtbaren Buchungen unverändert"

        testCase "Kaputt (ledger-f8bjm): Erneut senden nach verlorener Antwort, 409 heißt angekommen" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            setSplits probe entryId newLines |> unwrap |> ignore

            let retryProbe = ToolsProbe()
            retryProbe.CreateHttp <- Some (HttpStatusCode.Conflict, """{"error":{"id":"409","name":"conflict","detail":"same import_id"}}""")
            let retry =
                retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some retryProbe.Tools) (Some noTransfer) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retry CategorySent "angekommen, kein Fehlschlag"
            Expect.isEmpty retryProbe.Deletes "kein zweites DELETE"
            Expect.equal (List.exactlyOne retryProbe.Creates).ImportId (Some $"{importId}:r1") "dieselbe Ersatz-import_id"
            let conflictText = ynabErrorText YnabError.ImportIdAlreadyInYnab
            let failure = (entryOf entryId).CategorizationWriteBackFailure
            Expect.isFalse
                (failure |> Option.exists (fun f -> f.Reason.Contains conflictText || f.Reason.Contains "409"))
                "kein Fehlschlag mit dem 409-Text"
            Expect.equal retryProbe.MirrorTriggers 1 "Spiegel angestoßen"
            // ledger-f8bjm, Iteration 3: das 409 kommt über den echten Adapter; es beendet den offenen
            // Ersatz nicht, sonst ginge der nächste Versuch mit :r2 und legte in YNAB doppelt an.
            Expect.isFalse (List.contains "EntryReplacementRejectedByYnab" (eventTypesOf entryId)) "keine Ablehnung"
            Expect.equal
                ((entryOf entryId).PendingReplacement |> Option.map (fun p -> p.NewImportId))
                (Some $"{importId}:r1")
                "der offene Ersatz bleibt"
            let againProbe = ToolsProbe()
            againProbe.CreateHttp <- retryProbe.CreateHttp
            retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some againProbe.Tools) (Some noTransfer) entryId
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            Expect.equal (againProbe.Creates |> List.map (fun r -> r.ImportId)) [ Some $"{importId}:r1" ] "auch danach :r1, kein :r2"

            let newId = freshYnabId ()
            let summary = mirrorWith [ observation oldId (Some importId) [] true; observation newId (Some $"{importId}:r1") newLines false ]
            Expect.equal summary.NewEntries 0 "keine neue Kassenbuch-Buchung"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some newId) "nach dem Spiegel verknüpft"
            Expect.isFalse (entryOf entryId).Removal.IsSome "nicht als gelöscht markiert"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "kein offener Fehlschlag mehr"

        testCase "Replay (ledger-f8bjm): nach verlorener Antwort und Spiegel-Abschluss ergeben Log und Zustand dieselben Verknüpfungen" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let newLines = [ line catA -4.00m; line catC -8.00m ]
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            setSplits probe entryId newLines |> unwrap |> ignore
            let pendingFromDb = entryOf entryId
            let replay () =
                loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.Event) |> replay |> Option.get
            Expect.equal pendingFromDb (replay ()) "offener Ersatz: Zustand gleich Replay"
            Expect.equal
                (pendingFromDb.PendingReplacement |> Option.map (fun p -> p.OldYnabTransactionId, p.NewImportId))
                (Some (oldId, $"{importId}:r1"))
                "offener Ersatz mit alter Id und Ersatz-import_id"

            let newId = freshYnabId ()
            mirrorWith [ observation newId (Some $"{importId}:r1") newLines false ] |> ignore
            Expect.equal (entryOf entryId) (replay ()) "nach dem Abschluss: Zustand gleich Replay"
            let fromLog =
                loadEventsForEntry entryId
                |> Async.RunSynchronously
                |> List.collect (fun r -> linksFrom r.Event)
                |> List.map (fun l -> l.System, l.Value)
                |> Set.ofList
            let stored = linksForEntry entryId |> Async.RunSynchronously |> List.map (fun l -> l.System, l.Value) |> Set.ofList
            Expect.equal stored fromLog "Verknüpfungen aus dem Log gleich den gespeicherten"
            Expect.isTrue (Set.contains (YnabSupersededSystem, oldId) fromLog) "alte Id abgelöst"
            Expect.isTrue (Set.contains (ImportIdSystem, $"{importId}:r1") fromLog) "Ersatz-import_id"
            Expect.isTrue (Set.contains (YnabSystem, newId) fromLog) "neue YNAB-Id"
            Expect.equal
                (eventsOfEntry entryId |> List.filter (fun r -> r.EventType = "EntryReplacedInYnab") |> List.map (fun r -> r.Event.Actor))
                [ YnabMirror ]
                "der Spiegel schließt den Ersatz ab"

        testCase "Offener Ersatz ohne Fehlschlag (ledger-f8bjm): die Lösch-Beobachtung der alten Id setzt keinen Löschgrund" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            // Wie nach einem Absturz zwischen Senden und Fehlschlag: nur das Sende-Ereignis steht im Log.
            appendAndApply [
                eventOn entryId UserInBb (EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"{importId}:r1" })
            ]
            |> Async.RunSynchronously
            let summary = mirrorWith [ observation oldId (Some importId) [] true ]
            Expect.equal summary.DeletedEntries 0 "die abgelöste Id zählt nicht als gelöscht"
            Expect.isFalse (entryOf entryId).Removal.IsSome "kein Löschgrund"

        testCase "Kaputt: verlorene Antwort, Aufteilung erneut ändern; abgelehnt statt falscher Erfolg nach 409" <| fun () ->
            // ledger-f8bjm, Verifier-FAIL Iteration 1: C ging mit der Ersatz-import_id von B hinaus, YNAB
            // antwortete 409, BB meldete Erfolg, der Spiegel überschrieb C danach still mit B.
            let entryId, _, _ = seedSplit ()
            let sentLines = [ line catA -4.00m; line catC -8.00m ]
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            setSplits probe entryId sentLines |> unwrap |> ignore

            // YNAB hält den gesendeten Stand unter der Ersatz-import_id; ein POST darauf gäbe 409.
            let changeProbe = ToolsProbe()
            changeProbe.CreateHttp <- Some (HttpStatusCode.Conflict, """{"error":{"id":"409","name":"conflict","detail":"same import_id"}}""")
            let before = eventTypesOf entryId
            match setSplits changeProbe entryId [ line catA -6.00m; line catC -6.00m ] with
            | Error reason -> Expect.equal reason replacementPendingText "der Satz sagt, was zu tun ist"
            | Ok outcome -> failtest $"eine andere Aufteilung bei offenem Ersatz muss abgelehnt werden, war {outcome.WriteBack}"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"
            Expect.equal changeProbe.WriteCalls 0 "kein schreibender YNAB-Aufruf"
            Expect.equal changeProbe.MirrorTriggers 0 "kein Spiegel-Anstoß"
            Expect.equal (entryOf entryId).Splits sentLines "BB hält den gesendeten Stand"
            Expect.isSome (entryOf entryId).CategorizationWriteBackFailure "der Fehlschlag bleibt offen"

            // Derselbe Inhalt ist kein Änderungswunsch; "Erneut senden" läuft weiter (Test oben).
            let sameProbe = ToolsProbe()
            let same = setSplits sameProbe entryId sentLines |> unwrap
            Expect.equal same.Change CategoryUnchanged "gleicher Inhalt: unverändert"
            Expect.equal sameProbe.WriteCalls 0 "kein Aufruf"

        testCase "Kaputt: offener Ersatz ohne Fehlschlag, Betrag und Aufteilung ändern wird abgelehnt" <| fun () ->
            // ledger-f8bjm, Iteration 2: ohne Fehlschlag sperrt `amountNotChangeableReason` nichts.
            let entryId, oldId, importId = seedSplit ()
            // Wie nach einem Absturz zwischen Senden und Fehlschlag: kein Fehlschlag sperrt den Betrag.
            appendAndApply [
                eventOn entryId UserInBb (EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"{importId}:r1" })
            ]
            |> Async.RunSynchronously
            let probe = ToolsProbe()
            probe.CreateHttp <- Some (HttpStatusCode.Conflict, """{"error":{"id":"409","name":"conflict","detail":"same import_id"}}""")
            let before = eventTypesOf entryId
            let result =
                setEntrySplitsWithAmount at (Some probe.Tools) entryId [ line catA -5.00m; line catC -10.00m ] -15.00m
                |> Async.RunSynchronously
            Expect.equal result (Error replacementPendingText) "abgelehnt mit dem Satz"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"
            Expect.equal probe.WriteCalls 0 "kein schreibender YNAB-Aufruf"
            Expect.equal (entryOf entryId).Amount (eur -12.00m) "Betrag unverändert"

        testCase "Kaputt: offener Ersatz ohne Fehlschlag lässt sich erneut senden" <| fun () ->
            // ledger-f8bjm, Review rv3: nach einem Absturz zwischen `EntryReplacementSentToYnab` und dem
            // Fehlschlag gab "Erneut senden" `CategoryNotSent`, `splitLocksOf` meldete nichts, und
            // Löschen sowie jede Änderung blieben mit `replacementPendingText` dauerhaft gesperrt.
            let entryId, oldId, importId = seedSplit ()
            appendAndApply [
                eventOn entryId UserInBb (EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"{importId}:r1" })
            ]
            |> Async.RunSynchronously
            let locks = splitLocksOf false false (Some importId) (entryOf entryId)
            Expect.equal (locks |> Option.map (fun l -> l.ReplacementPending)) (Some true) "der Lesepfad meldet die offene Neuanlage"

            let probe = ToolsProbe()
            probe.CreateResult <- Some (Ok "ynab-nach-absturz")
            let retry =
                retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) (Some noTransfer) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retry CategorySent "gesendet"
            Expect.isEmpty probe.Deletes "kein zweites DELETE"
            Expect.isEmpty probe.Puts "kein PUT"
            Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some $"{importId}:r1" ] "dieselbe Ersatz-import_id"
            Expect.isNone (entryOf entryId).PendingReplacement "der Ersatz ist abgeschlossen"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some "ynab-nach-absturz") "neue Id gilt"

        testCase "Kaputt: offener Ersatz ohne Fehlschlag nach dem Aufheben geht als POST, nicht als PUT" <| fun () ->
            // ledger-f8bjm, Review rv3: ohne Fehlschlag ist die Baseline der BB-Stand, nach dem Aufheben
            // unaufgeteilt; ein PUT träfe die in YNAB schon gelöschte alte Id.
            let entryId, oldId, importId = seedSplit ()
            appendAndApply [
                eventOn entryId UserInBb (
                    EntryRecategorized {
                        OldCategory = None
                        NewCategory = Some catA
                        OldSplits = twoLines
                        NewSplits = []
                        OldPayee = Some "Rewe"
                        NewPayee = Some "Rewe"
                        SplitTransferCounterparts = None
                    }
                )
                eventOn entryId UserInBb (EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"{importId}:r1" })
            ]
            |> Async.RunSynchronously
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) (Some noTransfer) entryId
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            Expect.isEmpty probe.CategoryPuts "kein PUT der Kategorie"
            Expect.isEmpty probe.Deletes "kein DELETE"
            let request = List.exactlyOne probe.Creates
            Expect.equal request.CategoryId (Some catA.CategoryId) "POST mit der Kategorie"
            Expect.equal request.ImportId (Some $"{importId}:r1") "dieselbe Ersatz-import_id"
            Expect.isSome (entryOf entryId).CategorizationWriteBackFailure "Fehlschlag offen"

            // Der zweite Versuch nach dem Fehlschlag (Baseline unaufgeteilt) bleibt beim POST.
            let again = ToolsProbe()
            again.CreateResult <- Some (Ok "ynab-neu")
            let retry =
                retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some again.Tools) (Some noTransfer) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retry CategorySent "gesendet"
            Expect.isEmpty again.CategoryPuts "kein PUT der Kategorie"
            Expect.equal (again.Creates |> List.map (fun r -> r.ImportId)) [ Some $"{importId}:r1" ] "wieder :r1"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "Fehlschlag beendet"

        testCase "Kaputt: offener Ersatz ohne Fehlschlag, Erneut senden am Betrag schickt das POST" <| fun () ->
            // ledger-f8bjm, Review rv3: `retryAmountWriteBack` gab ohne Betrags-Fehlschlag `AmountNotSent`.
            let entryId, oldId, importId = seedSplit ()
            appendAndApply [
                eventOn entryId UserInBb (EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"{importId}:r1" })
            ]
            |> Async.RunSynchronously
            let probe = ToolsProbe()
            let mutable amountPushes = 0
            let push = fun _ _ -> async { amountPushes <- amountPushes + 1; return Ok () }
            let result = retryAmountWriteBack at (Some push) (Some probe.Tools) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal result AmountSent "gesendet"
            Expect.equal amountPushes 0 "kein Update des Betrags"
            Expect.isEmpty probe.Deletes "kein DELETE"
            Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some $"{importId}:r1" ] "dieselbe Ersatz-import_id"
            Expect.isNone (entryOf entryId).PendingReplacement "abgeschlossen"

        testCase "Erneut senden am Betrag nennt bei einer Ablehnung den Betrag, nicht die Aufteilung" <| fun () ->
            // Review rv3: der Grund hieß auch beim Betrags-Retry "YNAB hat die Aufteilung abgelehnt".
            let entryId, _, _ = seedSplit ()
            let failing = ToolsProbe()
            failing.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            setEntrySplitsWithAmount at (Some failing.Tools) entryId [ line catA -5.00m; line catB -9.50m ] -14.50m
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            let probe = ToolsProbe()
            probe.CreateHttp <- Some (HttpStatusCode.BadRequest, """{"error":{"id":"400"}}""")
            match retryAmountWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) entryId |> Async.RunSynchronously |> unwrap with
            | AmountSendFailed reason ->
                Expect.equal reason "YNAB hat den Betrag abgelehnt: Ersatzbuchung ungültig (HTTP 400)" "Betrag als Gegenstand"
            | other -> failtest $"erwartet Fehlschlag, war {other}"

        testCase "Ohne offenen Ersatz und ohne Fehlschlag tut Erneut senden nichts" <| fun () ->
            let entryId, _, _ = seedSplit ()
            let probe = ToolsProbe()
            let retry =
                retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) (Some noTransfer) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retry CategoryNotSent "nichts zu senden"
            let amount = retryAmountWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal amount AmountNotSent "nichts zu senden"
            Expect.equal probe.WriteCalls 0 "kein Aufruf"
            Expect.isNone (splitLocksOf false false (Some (freshImportId ())) (entryOf entryId)) "keine Sperre"

        testCase "POST mit 400: YNAB hat abgelehnt, der offene Ersatz endet; eine neue Aufteilung geht mit :r2 ohne DELETE" <| fun () ->
            // ledger-f8bjm, Iteration 2: die Sperre darf eine abgelehnte Buchung nicht festhalten.
            let entryId, oldId, importId = seedSplit ()
            let probe = ToolsProbe()
            probe.CreateHttp <- Some (HttpStatusCode.BadRequest, """{"error":{"id":"400","name":"bad_request","detail":"x"}}""")
            match (setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap).WriteBack with
            | CategorySendFailed reason ->
                Expect.equal reason "YNAB hat die Aufteilung abgelehnt: Ersatzbuchung ungültig (HTTP 400)" "Ablehnung als Satz"
            | other -> failtest $"erwartet Fehlschlag, war {other}"
            Expect.equal ((entryOf entryId).CategorizationWriteBackFailure |> Option.bind (fun f -> f.YnabDeletedTransactionId)) (Some oldId) "Neuanlage offen"
            Expect.isNone (entryOf entryId).PendingReplacement "kein offener Ersatz mehr"
            Expect.isTrue (List.contains "EntryReplacementRejectedByYnab" (eventTypesOf entryId)) "Ablehnung im Log"
            Expect.equal
                (entryOf entryId)
                (loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.Event) |> replay |> Option.get)
                "Zustand gleich Replay"
            Expect.equal probe.MirrorTriggers 0 "kein Spiegel-Anstoß"

            // Ein neuer Inhalt ist danach möglich: nur das POST, mit der nächsten Ersatz-import_id.
            let changeProbe = ToolsProbe()
            let changed = setSplits changeProbe entryId [ line catA -6.00m; line catC -6.00m ] |> unwrap
            Expect.equal changed.WriteBack CategorySent "gesendet"
            Expect.isEmpty changeProbe.Deletes "kein zweites DELETE"
            Expect.equal (List.exactlyOne changeProbe.Creates).ImportId (Some $"{importId}:r2") "nächste Ersatz-import_id"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "Fehlschlag beendet"
            Expect.isNone (entryOf entryId).PendingReplacement "abgeschlossen"

        testCase "POST mit unlesbarer Antwort: YNAB kann angelegt haben, der offene Ersatz bleibt" <| fun () ->
            // ledger-f8bjm, Iteration 2.
            let entryId, _, importId = seedSplit ()
            let probe = ToolsProbe()
            probe.CreateHttp <- Some (HttpStatusCode.Created, """{"data":{}}""")
            match (setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap).WriteBack with
            | CategorySendFailed reason ->
                // Review rv3: die unlesbare Antwort ist keine Ablehnung ("YNAB hat die Aufteilung abgelehnt: YNAB-Antwort nicht lesbar").
                Expect.equal reason splitPushUnreadableText "unlesbar, der Spiegel klärt"
                Expect.isFalse (reason.Contains "abgelehnt") "keine Ablehnung"
            | other -> failtest $"erwartet Fehlschlag, war {other}"
            Expect.equal
                ((entryOf entryId).PendingReplacement |> Option.map (fun p -> p.NewImportId))
                (Some $"{importId}:r1")
                "offener Ersatz bleibt"
            Expect.isFalse (List.contains "EntryReplacementRejectedByYnab" (eventTypesOf entryId)) "keine Ablehnung"

        testCase "POST mit Netzfehler (ledger-f8bjm): Fehlschlag wie bisher, der offene Ersatz bleibt, Erneut senden schickt dieselbe import_id" <| fun () ->
            let entryId, oldId, importId = seedSplit ()
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            match (setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap).WriteBack with
            | CategorySendFailed _ -> ()
            | other -> failtest $"erwartet Fehlschlag, war {other}"
            Expect.equal ((entryOf entryId).CategorizationWriteBackFailure |> Option.bind (fun f -> f.YnabDeletedTransactionId)) (Some oldId) "Neuanlage offen"
            Expect.equal probe.MirrorTriggers 0 "kein Spiegel-Anstoß"
            let retryProbe = ToolsProbe()
            retryProbe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some retryProbe.Tools) (Some noTransfer) entryId
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            Expect.isEmpty retryProbe.Deletes "kein zweites DELETE"
            Expect.equal (List.exactlyOne retryProbe.Creates).ImportId (Some $"{importId}:r1") "dieselbe Ersatz-import_id, nicht :r2"
            Expect.equal
                (eventTypesOf entryId |> List.filter ((=) "EntryReplacementSentToYnab") |> List.length)
                1
                "nur ein Sende-Ereignis"

        testCase "DELETE scheitert: Fehlschlag wie bei der Kategorie, kein POST; Erneut senden wiederholt das DELETE" <| fun () ->
            let entryId, oldId, _ = seedSplit ()
            let probe = ToolsProbe()
            probe.DeleteResult <- Error (YnabError.RateLimitExceeded 60)
            let outcome = setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap
            match outcome.WriteBack with
            | CategorySendFailed reason -> Expect.stringContains reason "Limit" "Grund"
            | other -> failtest $"erwartet Fehlschlag, war {other}"
            Expect.isEmpty probe.Creates "kein POST"
            let failure = (entryOf entryId).CategorizationWriteBackFailure |> Option.get
            Expect.isNone failure.YnabDeletedTransactionId "nichts gelöscht"
            Expect.equal failure.BaselineSplits twoLines "Baseline"

            probe.DeleteResult <- Ok ()
            let retry = retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) (Some noTransfer) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal retry CategorySent "gesendet"
            Expect.equal probe.Deletes [ oldId; oldId ] "DELETE wiederholt"
            Expect.equal probe.Creates.Length 1 "ein POST"

        testCase "setEntryCategory lehnt ab, solange YNAB noch den alten Split hält" <| fun () ->
            let entryId, _, _ = seedSplit ()
            let probe = ToolsProbe()
            probe.DeleteResult <- Error (YnabError.NetworkError "x")
            setSplits probe entryId [ line catC -12.00m ] |> unwrap |> ignore
            Expect.isEmpty (entryOf entryId).Splits "BB hat keinen Split mehr"
            let result =
                setEntryCategory at (Some (fun _ _ -> async { return Ok () })) (Some noTransfer) entryId (Some catA.CategoryId)
                |> Async.RunSynchronously
            match result with
            | Error msg -> Expect.stringContains msg "erneut senden" "Hinweis"
            | Ok _ -> failtest "muss abgelehnt werden"

        testCase "Ersatz mit Übertrags-Zeile: SplitTransferCounterparts zeigt auf die neue Subtransaction-Id und die neue Gegenbuchung" <| fun () ->
            let oldId = freshYnabId ()
            let importId = freshImportId ()
            let withTransfer = [ line catA -5.00m; transferLine -7.00m ]
            let entryId = seed { observedPayload oldId (Some importId) with Splits = withTransfer }

            // Die Gegenbuchung vor dem Ersatz und ihre Verknüpfung (ADR 0046).
            let oldCounterpartYnab = freshYnabId ()
            let oldCounterpart = seed { observedPayload oldCounterpartYnab None with Amount = eur 7.00m; AccountId = accountId }
            appendAndApply [
                eventOn entryId YnabMirror (
                    EntrySplitTransferCounterpartObservedInYnab {
                        YnabSubtransactionId = "sub-old"
                        CounterpartEntryId = oldCounterpart
                        CounterpartYnabTransactionId = oldCounterpartYnab
                        SplitAmount = eur -7.00m
                    }
                )
            ]
            |> Async.RunSynchronously
            Expect.equal (entryOf entryId).SplitTransferCounterparts (Map.ofList [ "sub-old", oldCounterpart ]) "vorher verknüpft"

            let newId = freshYnabId ()
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Ok newId)
            let newLines = [ line catB -5.00m; transferLine -7.00m ]
            setSplits probe entryId newLines |> unwrap |> ignore
            Expect.isEmpty (Map.toList (entryOf entryId).SplitTransferCounterparts) "nach dem Ersatz leer"

            // YNAB hat die Gegenbuchung neu angelegt; der Spiegel sieht sie und die neue Buchung.
            let newCounterpartYnab = freshYnabId ()
            let newCounterpart = seed { observedPayload newCounterpartYnab None with Amount = eur 7.00m }
            let observation : YnabObservation = {
                YnabTransactionId = newId
                AccountId = ynabAccount
                ImportId = Some $"{importId}:r1"
                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -12.00m
                Payee = Some "Rewe"
                Memo = Some "Wocheneinkauf"
                Category = None
                Splits = newLines
                MatchedYnabTransactionId = None
                SplitTransfers = [
                    {
                        YnabSubtransactionId = "sub-new"
                        TransferAccountId = YnabAccountId cashAccountGuid
                        TransferYnabTransactionId = Some newCounterpartYnab
                        Amount = eur -7.00m
                    }
                ]
                Cleared = Cleared
                TransferAccountId = None
                TransferYnabTransactionId = None
                Deleted = false
                Approved = true
                FlagColor = Some "blue"
                FlagName = None
            }
            let fetchers : MirrorFetchers = {
                emptyMirrorFetchers with
                    FetchAccounts =
                        fun _ ->
                            async { return Ok { Accounts = [ { AccountId = ynabAccount; Name = "Girokonto"; Closed = false; Deleted = false; TransferPayeeId = None } ]; ServerKnowledge = 1L } }
                    FetchTransactions = fun _ -> async { return Ok { Observations = [ observation ]; ServerKnowledge = 1L } }
            }
            runMirror at fetchers (YnabBudgetId "budget-kxme4") |> Async.RunSynchronously |> unwrap |> ignore
            Expect.equal
                (entryOf entryId).SplitTransferCounterparts
                (Map.ofList [ "sub-new", newCounterpart ])
                "neue Subtransaction-Id, neue Gegenbuchung"
            Expect.isFalse (List.contains "EntryCategorizationChangeObservedInYnab" (eventTypesOf entryId)) "der Spiegel meldet keine Änderung: BB und YNAB stimmen überein"

        testCase "Zustand aus der Datenbank gleich Replay des Logs nach Ersatz und Fehlschlag" <| fun () ->
            let entryId, _, _ = seedSplit ()
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "x"))
            setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap |> ignore
            let fromDb = entryOf entryId
            let replayed =
                loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.Event) |> replay |> Option.get
            Expect.equal fromDb replayed "gelesener Zustand gleich Replay des Logs"
    ]

// ============================================
// Split ohne YNAB-Ziel (ledger-h5d2n, ADR 0112 Punkt 3 und 4)
// ============================================
//
// Ohne Ziel bekommt der Befehl keine Werkzeuge (`None`): kein Push, kein Spiegel-Anstoß (der Anstoß hängt an den
// Werkzeugen), kein Fehlschlag. Vor ledger-h5d2n scheiterte eine nicht verknüpfte Buchung am Verknüpfungszwang und
// eine verknüpfte auf einem gespiegelten Konto an der Prüfung auf ein Tracking-Konto (`accountCheckFailedText`).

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

let private splitsWithoutTarget (entryId: EntryId) (lines: TransactionSplit list) =
    setEntrySplits at None entryId lines |> Async.RunSynchronously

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
                    setEntrySplitsWithAmount at None entryId [ line catA -5.00m; line catC -10.00m ] -15.00m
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
                setEntrySplitsWithAmount at None withTransfer [ line catA -5.00m; line catB -10.00m ] -15.00m
                |> Async.RunSynchronously
            Expect.equal result (Error sentence) "mit Betrag: abgelehnt mit dem Satz"

        testCase "es bleiben gesperrt: abgeglichen, fremde import_id, offener Ersatz" <| fun () ->
            let reconciled = seed { observedPayload (freshYnabId ()) (Some (freshImportId ())) with Cleared = Reconciled }
            expectRejectedWithoutTarget reconciled twoLines "Abgeglichene Buchungen lassen sich nicht aufteilen" "abgeglichen"
            let foreign = seed { observedPayload (freshYnabId ()) (Some $"YNAB:-12000:2026-10-01:{Guid.NewGuid():N}") with Splits = twoLines }
            expectRejectedWithoutTarget foreign [ line catA -4.00m; line catC -8.00m ] foreignImportIdChangeReason "fremde import_id"
            let pending, oldId, importId = seedSplit ()
            appendAndApply [
                eventOn pending UserInBb (EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"{importId}:r1" })
            ]
            |> Async.RunSynchronously
            expectRejectedWithoutTarget
                pending
                [ line catA -4.00m; line catC -8.00m ]
                "Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB."
                "offener Ersatz"
            // ynab-sync-hvgyk: nach dem Umschalten auf „ohne YNAB“ ein Satz ohne YNAB.
            withWithoutYnab (fun () ->
                expectRejectedWithoutTarget
                    pending
                    [ line catA -4.00m; line catC -8.00m ]
                    "Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht."
                    "offener Ersatz, nach dem Umschalten")
    ]

// ============================================
// Schreib-Sperre gegen den Spiegel-Lauf (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================
//
// ledger-kfd5m: die Sperren an `setEntrySplits` und `retryCategorizationOrSplitWriteBack`
// waren ungetestet. Ohne Sperre sähe ein Lauf zwischen Ereignis und PUT den alten
// YNAB-Stand als Änderung und drehte die Aufteilung zurück.

[<Tests>]
let splitWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            seedAccount ()
            body ())

    let waitsForMirror (entryId: EntryId) (probe: ToolsProbe) (command: Async<'a>) : 'a =
        let before = eventTypesOf entryId
        let callsBefore = probe.WriteCalls
        LedgerWriteGuardProbe.commandWaitsForMirror
            (fun () ->
                Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während des Laufs"
                Expect.equal probe.WriteCalls callsBefore "noch kein Push")
            command

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // einen Spiegel-Lauf fest, und Listen, die über alle Buchungen zählen, sähen seine Buchungen.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Split-Schreibweg (Schreib-Sperre)" [

        testCase "Aufteilen während eines Spiegel-Laufs schreibt und pusht erst nach dem Lauf" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let probe = ToolsProbe()
            waitsForMirror entryId probe (setEntrySplits at (Some probe.Tools) entryId twoLines) |> unwrap |> ignore
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryRecategorized" ] "Ereignis erst nach dem Lauf"
            Expect.equal probe.Puts.Length 1 "ein PUT"

        testCase "Erneut senden der Aufteilung während eines Spiegel-Laufs pusht erst nach dem Lauf" <| fun () ->
            let entryId, _, _ = seedPlain ()
            let probe = ToolsProbe()
            probe.PutResult <- Error (YnabError.NetworkError "Timeout")
            setSplits probe entryId twoLines |> unwrap |> ignore
            Expect.isSome (entryOf entryId).CategorizationWriteBackFailure "offener Fehlschlag"
            probe.PutResult <- Ok ()
            let result =
                waitsForMirror
                    entryId
                    probe
                    (retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some probe.Tools) (Some noTransfer) entryId)
            Expect.equal (unwrap result) CategorySent "gesendet"
            Expect.equal (eventTypesOf entryId |> List.last) "EntryCategorizationWrittenBackToYnab" "Ereignis erst nach dem Lauf"
            Expect.equal probe.Puts.Length 2 "zweiter PUT erst nach dem Lauf"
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

        testCase "POST einer Ersatzbuchung (ledger-f8bjm): nur ein gesendeter POST mit 400 oder 404 gilt als abgelehnt" <| fun () ->
            let post (status: int) (responseBody: string) =
                let handler = new FakeHandler(enum<HttpStatusCode> status, responseBody)
                use client = new HttpClient(handler)
                Ynab.sendCreateTransaction client budget "{}" |> Async.RunSynchronously
            let rejected (status: int) (responseBody: string) =
                match post status responseBody with
                | Error err -> replacementRejected err
                | Ok _ -> false
            Expect.isTrue (rejected 400 """{"error":{"id":"400"}}""") "400 abgelehnt"
            Expect.isTrue (rejected 404 """{"error":{"id":"404"}}""") "404 abgelehnt"
            Expect.isFalse (rejected 409 """{"error":{"id":"409"}}""") "409 angekommen"
            Expect.isFalse (rejected 201 """{"data":{}}""") "201 ohne Id: kann angelegt sein"
            Expect.isFalse (rejected 500 "boom") "5xx"
            Expect.isFalse (rejected 429 "{}") "429"
            Expect.isFalse (rejected 401 "{}") "401"
            match post 400 """{"error":{"detail":"geheimer Rumpf"}}""" with
            | Error err -> Expect.isFalse ((ynabErrorText err).Contains "geheimer Rumpf") "der Rumpf bleibt im Log"
            | Ok _ -> failtest "400 ist ein Fehler"
            // Fehler vor dem POST (Payees, Übertrags-Payee, fehlende Settings) beenden den Ersatz nicht.
            Expect.isFalse (replacementRejected (YnabError.InvalidResponse "Bad request: payees")) "Payees mit 400"
            Expect.isFalse (replacementRejected (YnabError.InvalidResponse "Transaction not found")) "Payees mit 404"
            Expect.isFalse (replacementRejected (YnabError.Unauthorized "No YNAB token configured")) "kein Token"

        testCase "Ein Text wie der einer Ersatz-Ablehnung aus einem anderen Pfad zählt nicht als Ablehnung" <| fun () ->
            // Review rv3: `replacementRejectedByYnab` verglich Texte; ein `InvalidResponse` mit demselben Satz
            // (etwa aus PUT, DELETE oder den Payees) beendete den offenen Ersatz, die nächste
            // Ersatz-import_id legte in YNAB doppelt an.
            Expect.isFalse (replacementRejected (YnabError.InvalidResponse "Ersatzbuchung ungültig (HTTP 400)")) "400-Satz"
            Expect.isFalse
                (replacementRejected (YnabError.InvalidResponse "Budget oder Konto der Ersatzbuchung nicht gefunden (HTTP 404)"))
                "404-Satz"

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
                Expect.isFalse (replacementRejected err) "keine Ablehnung"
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

// ============================================
// Ersatz einer in BB erfassten Buchung (ledger-ay81j, Owner-Entscheidung 2026-11-13)
// ============================================

/// Der Stamm einer in BB erfassten Buchung: `BB:` und die EntryId ohne Bindestriche (35 Zeichen).
let private capturedStemOf (EntryId g) = $"BB:{g:N}"

/// Die erste Ersatz-import_id einer erfassten Buchung: der Stamm auf 33 Zeichen gekürzt, damit mit `:r1`
/// höchstens 36 bleiben (ledger-m7k2d).
let private firstReplacementIdOf (entryId: EntryId) = (capturedStemOf entryId).Substring(0, 33) + ":r1"

/// Eine in BB erfasste, mit YNAB verknüpfte und aufgeteilte Buchung. `oldImportId` ist die alte feste
/// `BB:<EntryId>` aus der Zeit vor ledger-ay81j (oder keine). Aufgeteilt per PUT, damit YNAB sie aufgeteilt hält.
let private seedCapturedSplit (oldImportId: bool) : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = freshYnabId ()
    appendAndApply [
        eventOn entryId QuickAdd (
            CashExpenseAdded {
                AccountId = accountId; Date = at.Date; Amount = eur -12.00m; Payee = Some "Kiosk"; Memo = None
                Category = Some catA; Cleared = Uncleared; Approved = true
                ImportId = if oldImportId then Some (capturedStemOf entryId) else None }
        )
        eventOn entryId QuickAdd (EntryLinkedToYnab { YnabTransactionId = ynabId })
    ]
    |> Async.RunSynchronously
    setEntrySplits at (Some (ToolsProbe()).Tools) entryId twoLines |> Async.RunSynchronously |> ignore
    entryId, ynabId

[<Tests>]
let capturedReplacementTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            seedAccount ()
            body ())
    let conflict = Some (HttpStatusCode.Conflict, """{"error":{"id":"409","name":"conflict","detail":"same import_id"}}""")

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Split-Ersatz einer erfassten Buchung (ledger-ay81j)" [
        testCase "Erfasst: der Ersatz geht mit BB:<EntryId>:r1 und EntryReplacementSentToYnab, mit und ohne alte Verknüpfung" <| fun () ->
            for withOldImportId in [ true; false ] do
                let entryId, oldId = seedCapturedSplit withOldImportId
                let replacementId = firstReplacementIdOf entryId
                let probe = ToolsProbe()
                probe.CreateResult <- Some (Ok (freshYnabId ()))
                setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap |> ignore
                Expect.equal probe.Deletes [ oldId ] "DELETE der alten Id"
                Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some replacementId ] $"POST mit Ersatz-import_id (alte Verknüpfung: {withOldImportId})"
                Expect.contains (eventTypesOf entryId) "EntryReplacementSentToYnab" "vor dem POST im Kassenbuch"
                match (eventsOfEntry entryId |> List.last).Event.Body with
                | EntryReplacedInYnab p -> Expect.equal p.NewImportId (Some replacementId) "Ersatz mit import_id"
                | other -> failtest $"EntryReplacedInYnab erwartet, war {other}"

        testCase "Kaputt: erfasst ohne import_id, Ersatz-POST mit verlorener Antwort; Erneut senden schickt dieselbe :r1, 409 heißt angekommen" <| fun () ->
            // Verhindert eine zweite echte Buchung in YNAB: ohne import_id schickte das Wiederholen nach
            // verlorener Antwort das POST noch einmal, und YNAB legte die Ersatzbuchung doppelt an.
            let entryId, _ = seedCapturedSplit false
            let replacementId = firstReplacementIdOf entryId
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            setSplits probe entryId [ line catA -4.00m; line catC -8.00m ] |> unwrap |> ignore
            Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some replacementId ] "erster POST mit :r1"

            let retryProbe = ToolsProbe()
            retryProbe.CreateHttp <- conflict
            let retry =
                retryCategorizationOrSplitWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some retryProbe.Tools) (Some noTransfer) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retry CategorySent "angekommen, kein Fehlschlag"
            Expect.isEmpty retryProbe.Deletes "kein zweites DELETE"
            Expect.equal (retryProbe.Creates |> List.map (fun r -> r.ImportId)) [ Some replacementId ] "dieselbe Ersatz-import_id"
            Expect.equal retryProbe.MirrorTriggers 1 "Spiegel angestoßen"
            Expect.equal
                ((entryOf entryId).PendingReplacement |> Option.map (fun p -> p.NewImportId))
                (Some replacementId)
                "der offene Ersatz bleibt, bis der Spiegel ihn abschließt"

        testCase "Kaputt: erfasst ohne import_id, Betrag und Aufteilung mit verlorener Antwort; Erneut senden des Betrags schickt dieselbe :r1" <| fun () ->
            let entryId, _ = seedCapturedSplit false
            let replacementId = firstReplacementIdOf entryId
            let probe = ToolsProbe()
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Timeout"))
            setEntrySplitsWithAmount at (Some probe.Tools) entryId [ line catA -5.00m; line catC -10.00m ] -15.00m
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some replacementId ] "erster POST mit :r1"

            let retryProbe = ToolsProbe()
            retryProbe.CreateHttp <- conflict
            let retry =
                retryAmountWriteBack at (Some (fun _ _ -> async { return Ok () })) (Some retryProbe.Tools) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retry AmountSent "angekommen, kein Fehlschlag"
            Expect.equal (retryProbe.Creates |> List.map (fun r -> r.ImportId)) [ Some replacementId ] "dieselbe Ersatz-import_id"
            Expect.equal retryProbe.MirrorTriggers 1 "Spiegel angestoßen"

    ]
