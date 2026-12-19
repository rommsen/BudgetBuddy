/// ING-Import im Kassenbuch (ledger-jebte, ADR 0102 Punkt 7): das eigene Entstehungs-Ereignis
/// `EntryImportedFromIng` mit Actor `IngImport`, die Verknüpfungen `importid` und `ing`, der
/// Import-Push mit Herkunft `FromIng`, die Historie und die Herkunft im Detail. Erfundene Daten.
/// Split-Sperre und Ersatz stehen in `LedgerSplitReadTests` und `LedgerSplitWriteTests`, die
/// Zusammenlegung in `LedgerYnabMergeTests`, das Paar zweier Entstehungen in `LedgerTests`.
module LedgerIngImportTests

open System

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Server.YnabClient

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }

let private noTrigger () = ()

let private account = LedgerAccountId (Guid.Parse "0195f000-0000-7000-8000-00000000a001")

let private at (hour: int) = DateTime(2026, 11, 20, hour, 0, 0, DateTimeKind.Utc)

/// Ein `ING:`-Schlüssel in der Form aus ADR 0102 Punkt 4 (28 Hex-Zeichen), hier zufällig.
let private freshIngKey () = "ING:" + Guid.NewGuid().ToString("N").Substring(0, 28)

let private ingPayload (importId: string) : EntryImportedFromIngPayload = {
    AccountId = account
    ImportId = importId
    Date = DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -23.45m
    Payee = Some "Beispielmarkt"
    Memo = Some "Einkauf Beispiel"
    Cleared = Uncleared
    Approved = false
}

let private ev (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at 8; Actor = actor; Body = body }

let private food = { CategoryId = YnabCategoryId (Guid.Parse "0195f000-0000-7000-8000-00000000c001"); CategoryName = "Lebensmittel" }
let private household = { CategoryId = YnabCategoryId (Guid.Parse "0195f000-0000-7000-8000-00000000c002"); CategoryName = "Haushalt" }

// ============================================
// Rein: Faltung, Verknüpfungen, Codec, Actor, Import-Push, Historie
// ============================================

[<Tests>]
let pureTests =
    testList "ING-Import im Kassenbuch (rein)" [

        testCase "EntryImportedFromIng legt eine unbestätigte Buchung ohne Flag und ohne Kategorie an" <| fun () ->
            let payload = ingPayload (freshIngKey ())
            let entry = apply None (ev (newEntryId ()) IngImport (EntryImportedFromIng payload))
            Expect.equal entry.AccountId account "Konto"
            Expect.equal entry.Date payload.Date "Datum"
            Expect.equal entry.Amount (eur -23.45m) "Betrag"
            Expect.equal entry.Payee (Some "Beispielmarkt") "Payee"
            Expect.equal entry.Memo (Some "Einkauf Beispiel") "Memo"
            Expect.equal entry.Cleared Uncleared "unbestätigt"
            Expect.isFalse entry.Approved "nicht genehmigt"
            Expect.equal (entry.FlagColor, entry.FlagName) (None, None) "ohne Flag"
            Expect.isNone entry.Category "kategorielos, die Regel folgt als eigenes Ereignis"
            Expect.isFalse entry.LinkedToYnab "noch nicht verknüpft"

        testCase "die Herkunft einer ING-Buchung heißt ING-Import, die Historie zeigt IMPORT" <| fun () ->
            let origin = Ledger.QueryHandlers.ReadModel.originOf IngImport
            Expect.equal origin ImportedFromIng "Herkunft aus dem Actor"
            Expect.equal (originLabel origin) "ING-Import" "Name der Herkunft"
            Expect.equal (Components.Ledger.View.historyWhoTag origin) "IMPORT" "Kürzel wie beim Comdirect-Import"

        testCase "EntryImportedFromIng stiftet die importid- und die ing-Verknüpfung mit dem Schlüssel" <| fun () ->
            let key = freshIngKey ()
            let links = linksFrom (ev (newEntryId ()) IngImport (EntryImportedFromIng (ingPayload key)))
            Expect.equal
                (links |> List.map (fun l -> l.System, l.Value))
                [ ImportIdSystem, key; IngSystem, key ]
                "ohne importid fände knownImports die Buchung nicht"

        // Der Erzeuger (`IngImportKey`, kompiliert nach dem Kassenbuch) und die Prüfung (`isBbOwnImportId`) teilen
        // den Präfix nur über `IngImportIdPrefix`. Ein abweichender Präfix ließe ING-Buchungen als fremd gelten,
        // die Split-Sperre griffe und der Ersatz-Schreibweg wäre zu.
        testCase "ein echt erzeugter ING-Schlüssel ist BB-eigen" <| fun () ->
            let key = Server.Ing.IngImportKey.keyOfNumberedLine "v1|2026-11-19|-23.45|EUR|Beispielmarkt|1"
            Expect.isTrue (isBbOwnImportId key) $"{key} ist BB-eigen"
            Expect.equal Server.Ing.IngImportKey.KeyPrefix IngImportIdPrefix "Erzeuger und Prüfung mit demselben Präfix"
            Expect.isFalse (isBbOwnImportId "YNAB:-23450:2026-11-19:1") "eine YNAB-import_id bleibt fremd"

        testCase "die Verknüpfung ing liest sich aus ihrer gespeicherten Form zurück" <| fun () ->
            Expect.equal (linkSystemToString IngSystem) "ing" "gespeicherte Form"
            Expect.equal (linkSystemFromString "ing") (Ok IngSystem) "Rückweg"

        testCase "EntryImportedFromIng trägt Typname und Version 1 und übersteht die Codec-Rundreise" <| fun () ->
            let body = EntryImportedFromIng (ingPayload (freshIngKey ()))
            Expect.equal (eventTypeName body) "EntryImportedFromIng" "Typname"
            Expect.equal (schemaVersion body) 1 "Schema-Version"
            Expect.equal (decodePayload noYnabAccountResolution "EntryImportedFromIng" 1 (encodePayload body)) (Ok body) "Rundreise"
            let withoutPayeeAndMemo = EntryImportedFromIng { ingPayload (freshIngKey ()) with Payee = None; Memo = None }
            Expect.equal
                (decodePayload noYnabAccountResolution "EntryImportedFromIng" 1 (encodePayload withoutPayeeAndMemo))
                (Ok withoutPayeeAndMemo)
                "Rundreise ohne Payee und Memo"

        testCase "IngImport steht als IngImport in der Spalte, ein unbekannter Actor bleibt ein Fehler" <| fun () ->
            Expect.equal (actorToColumns IngImport) ("IngImport", None) "Spalten"
            Expect.isError (actorFromColumns "SparkasseImport" None) "unbekannter Actor"

        testCase "recordImportPush mit FromIng: EntryImportedFromIng mit IngImport, Review-Schritte mit eigenem Actor" <| fun () ->
            let key = freshIngKey ()
            let ruleId = RuleId (Guid.NewGuid())
            let ruleStep : ReviewStep = {
                At = at 9; By = ByRule (ruleId, "Beispielmarkt -> Lebensmittel"); Category = Some food.CategoryId
                CategoryName = Some food.CategoryName; Splits = None; PayeeOverride = None }
            let userStep : ReviewStep = {
                At = at 10; By = ByUser; Category = Some household.CategoryId
                CategoryName = Some household.CategoryName; Splits = None; PayeeOverride = None }
            let events =
                recordImportPush (fun _ -> None) {
                    EntryId = newEntryId ()
                    AccountId = account
                    ImportId = key
                    Origin = FromIng
                    Date = DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -23.45m
                    Payee = Some "Beispielmarkt"
                    RawPayee = Some "Beispielmarkt"
                    Memo = Some "Einkauf Beispiel"
                    PushedAt = at 11
                    ReviewSteps = [ ruleStep; userStep ]
                    // Eine Rückfrage Lena gibt es beim ING-Import nicht, auch wenn eine Farbe käme.
                    LenaFlagColor = Some "purple"
                }
            Expect.equal
                (events |> List.map (fun e -> eventTypeName e.Body, e.Actor))
                [ "EntryImportedFromIng", IngImport
                  "EntryCategorizedByRule", Rule ruleId
                  "EntryRecategorized", UserInBb ]
                "Entstehung mit IngImport, Regel und Roman mit eigenem Actor"
            match events.Head.Body with
            | EntryImportedFromIng p -> Expect.equal p (ingPayload key) "Payload wie im Request, unbestätigt"
            | other -> failtestf "EntryImportedFromIng erwartet, war %A" other
            let entry = replay events |> Option.get
            Expect.equal (entry.FlagColor, entry.FlagName) (None, None) "kein Flag beim ING-Import"
            Expect.equal entry.Category (Some household) "Kategorie aus dem letzten Schritt"

        testCase "Historie: ING-Import angelegt mit Payee und Betrag, der Betrag steht in der Betragsspalte" <| fun () ->
            let recorded = {
                Sequence = 1
                EventType = "EntryImportedFromIng"
                SchemaVersion = 1
                Event = ev (newEntryId ()) IngImport (EntryImportedFromIng (ingPayload (freshIngKey ()))) }
            let line = Ledger.QueryHandlers.ReadModel.toHistoryLine false recorded
            Expect.equal line.Description "ING-Import angelegt: Beispielmarkt, -23,45 EUR" "Satz"
            Expect.equal line.Amount (Some (eur -23.45m)) "Betrag"
            Expect.equal line.Origin ImportedFromIng "Herkunft der Zeile"
            let withoutPayee =
                { recorded with Event = ev (newEntryId ()) IngImport (EntryImportedFromIng { ingPayload (freshIngKey ()) with Payee = None }) }
            Expect.equal
                (Ledger.QueryHandlers.ReadModel.toHistoryLine false withoutPayee).Description
                "ING-Import angelegt: ohne Payee, -23,45 EUR"
                "ohne Payee steht „ohne Payee“ an seiner Stelle"
    ]

// ============================================
// Mit In-Memory-SQLite: knownImports, Import-Push, Detail
// ============================================

module private Push =
    let request (importId: string) : YnabTransactionRequest = {
        AccountId = "11111111-1111-1111-1111-111111111111"
        Date = "2026-11-19"
        Amount = -23450
        PayeeName = "Beispielmarkt"
        Memo = "Einkauf Beispiel"
        Cleared = "uncleared"
        ImportId = importId
        CategoryId = None
        Subtransactions = None
        FlagColor = None
    }

    let candidate (txId: string) (key: string) (reviewSteps: ReviewStep list) (hold: EntryHeldAsPossibleDuplicatePayload option) : ImportCandidate = {
        Prepared = { TransactionId = TransactionId txId; ImportId = key; Request = request key }
        Origin = FromIng
        Date = DateTime(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc)
        Amount = eur -23.45m
        Payee = Some "Beispielmarkt"
        RawPayee = Some "Beispielmarkt"
        Memo = Some "Einkauf Beispiel"
        ReviewSteps = reviewSteps
        Hold = hold; MayReplaceCounterpart = false
    }

    let run (push: PreparedTransaction list -> Async<YnabResult<TransactionCreateResult>>) (cand: ImportCandidate) =
        pushBankImports (at 12) (Some push) noTrigger account [ cand ] |> Async.RunSynchronously

    let succeeds (ynabTxId: string) (prepared: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
        async.Return (
            Ok {
                emptyCreateResult with
                    Created =
                        prepared
                        |> List.map (fun p ->
                            ({ TransactionId = p.TransactionId; ImportId = p.ImportId; YnabTransactionId = ynabTxId }
                                : CreatedTransactionResult)) })

    let logOf (entryId: EntryId) =
        loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType, r.Event.Actor)

[<Tests>]
let commandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`). Isolation über frische ING-Schlüssel und Buchungs-Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING-Import im Kassenbuch (Befehle und Sichten)" [

        // Ohne den Fall in `linksFrom` (vorher Wildcard) fehlte die importid-Verknüpfung, knownImports fand die
        // ING-Buchung nicht, und jeder Abruf hätte sie neu gebucht.
        testCase "knownImports findet eine ING-Buchung über ihren Schlüssel ohne Konto" <| fun () ->
            let key = freshIngKey ()
            let entryId = newEntryId ()
            appendAndApply [
                ev entryId IngImport (EntryImportedFromIng (ingPayload key))
                ev entryId IngImport (EntryLinkedToYnab { YnabTransactionId = $"ynab-{key}" })
            ]
            |> Async.RunSynchronously
            let known = knownImports [ key; freshIngKey () ] |> Async.RunSynchronously
            Expect.equal known (Map [ key, AlreadyLinkedImport ]) "verknüpft gefunden, der fremde Schlüssel fehlt"
            Expect.equal (findEntryByLink IngSystem key |> Async.RunSynchronously) (Some entryId) "ing-Verknüpfung gespeichert"

        testCase "Import-Push mit FromIng: Entstehung, Regel, Korrektur und Verknüpfung, Herkunft je Ereignis" <| fun () ->
            let key = freshIngKey ()
            let ruleId = RuleId (Guid.NewGuid())
            let steps : ReviewStep list = [
                { At = at 9; By = ByRule (ruleId, "Beispielmarkt -> Lebensmittel"); Category = Some food.CategoryId
                  CategoryName = Some food.CategoryName; Splits = None; PayeeOverride = None }
                { At = at 10; By = ByUser; Category = Some household.CategoryId
                  CategoryName = Some household.CategoryName; Splits = None; PayeeOverride = None } ]
            let txId = $"tx-{key}"
            let result = Push.run (Push.succeeds $"ynab-{key}") (Push.candidate txId key steps None)
            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (Linked (entryId, ynabTxId)) ->
                Expect.equal ynabTxId $"ynab-{key}" "Verknüpfung über die Push-Antwort"
                Expect.equal
                    (Push.logOf entryId)
                    [ "EntryImportedFromIng", IngImport
                      "EntryCategorizedByRule", Rule ruleId
                      "EntryRecategorized", UserInBb
                      "EntryLinkedToYnab", IngImport ]
                    "Herkunft je Ereignis"
            | other -> failtest $"erwartete Linked, war {other}"

        testCase "Import-Push mit FromIng: ein Push-Fehler schreibt EntryPushToYnabFailed mit IngImport" <| fun () ->
            let key = freshIngKey ()
            let txId = $"tx-{key}"
            let push (_: PreparedTransaction list) = async.Return (Error (YnabError.NetworkError "Timeout"))
            let result = Push.run push (Push.candidate txId key [] None)
            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (WrittenNotLinked entryId) ->
                Expect.equal
                    (Push.logOf entryId)
                    [ "EntryImportedFromIng", IngImport; "EntryPushToYnabFailed", IngImport ]
                    "Entstehung und Fehlschlag, kein Rollback"
            | other -> failtest $"erwartete WrittenNotLinked, war {other}"

        testCase "Import-Push mit FromIng: kennt YNAB die import_id schon, bleibt es bei der Entstehung" <| fun () ->
            let key = freshIngKey ()
            let txId = $"tx-{key}"
            let push (_: PreparedTransaction list) =
                async.Return (Ok { emptyCreateResult with DuplicateImportIds = [ key ] })
            let result = Push.run push (Push.candidate txId key [] None)
            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (WrittenNotLinked entryId) ->
                Expect.equal (Push.logOf entryId) [ "EntryImportedFromIng", IngImport ] "angekommen, kein Fehlschlag"
            | other -> failtest $"erwartete WrittenNotLinked, war {other}"

        testCase "Import-Push mit FromIng: ein unsicheres Duplikat wartet mit IngImport und geht nicht hinaus" <| fun () ->
            let key = freshIngKey ()
            let txId = $"tx-{key}"
            let held : EntryHeldAsPossibleDuplicatePayload = {
                Reason = "Bei der ING geändert?"
                MatchYnabTransactionId = "ynab-treffer"
                MatchEntryId = None
                Match = { Date = DateTime(2026, 11, 19); Amount = eur -23.45m; Payee = Some "Beispielmarkt"; CategoryName = None } }
            let mutable pushed = 0
            let push (prepared: PreparedTransaction list) =
                pushed <- pushed + prepared.Length
                Push.succeeds "ynab-nie" prepared
            let result = Push.run push (Push.candidate txId key [] (Some held))
            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (HeldAsPossibleDuplicate entryId) ->
                Expect.equal
                    (Push.logOf entryId)
                    [ "EntryImportedFromIng", IngImport; "EntryHeldAsPossibleDuplicate", IngImport ]
                    "wartet statt Push"
                Expect.equal pushed 0 "nichts an YNAB gesendet"
            | other -> failtest $"erwartete HeldAsPossibleDuplicate, war {other}"

        testCase "die Herkunft im Detail einer ING-Buchung heißt ING-Import" <| fun () ->
            let entryId = newEntryId ()
            appendAndApply [ ev entryId IngImport (EntryImportedFromIng (ingPayload (freshIngKey ()))) ]
            |> Async.RunSynchronously
            let (EntryId guid) = entryId
            match Ledger.QueryHandlers.getLedgerEntry true false guid |> Async.RunSynchronously with
            | Some view ->
                Expect.equal view.Origin ImportedFromIng "Herkunft"
                Expect.equal (originLabel view.Origin) "ING-Import" "Name im Detail"
            | None -> failtest "Buchung sollte lesbar sein"
    ]
