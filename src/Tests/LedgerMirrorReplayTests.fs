module LedgerMirrorReplayTests

// Die Ereignisse des Spiegels bleiben nach seinem Ausbau lesbar (ledger-wy10y, ADR 0119 Punkt 2, ADR 0013 Punkt 7):
// ein Log mit jedem Spiegel-Ereignistyp in jeder Schema-Version, so gespeichert wie in `events` (Typ, Version, JSON),
// über `decodePayload` gelesen und mit `replay` gefaltet, ergibt den festgehaltenen Zustand. Der Spiegel schreibt
// diese Ereignisse nicht mehr; der Test hält fest, dass Decoder, Upcaster und `apply` bleiben. Alle Daten sind erfunden.

open System
open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain

let private account = LedgerAccountId (Guid.Parse "0195e000-0000-7000-8000-0000000b0001")
let private otherAccount = LedgerAccountId (Guid.Parse "0195e000-0000-7000-8000-0000000b0002")
let private targetAccount = LedgerAccountId (Guid.Parse "0195e000-0000-7000-8000-0000000b0003")
/// Das YNAB-Konto des Übertragsziels, wie es Schema-Version 1 und 2 von `EntryObservedInYnab` speichern (ADR 0118).
let private targetYnab = YnabAccountId (Guid.Parse "0195e000-0000-7000-8000-0000000b00a3")
let private resolution : YnabAccountResolution = fun id -> if id = targetYnab then Some targetAccount else None

let private entry = EntryId (Guid.Parse "0195e000-0000-7000-8000-0000000b1001")
let private absorbed = EntryId (Guid.Parse "0195e000-0000-7000-8000-0000000b1002")
let private counterpart = EntryId (Guid.Parse "0195e000-0000-7000-8000-0000000b1003")
let private splitCounterpart = EntryId (Guid.Parse "0195e000-0000-7000-8000-0000000b1004")
let private at = DateTime(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc)
let private category = Guid.Parse "0195e000-0000-7000-8000-0000000bc001"

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }

/// Ein gespeichertes Ereignis, gelesen wie aus `events`; ein Lesefehler lässt den Test scheitern.
let private stored (entryId: EntryId) (eventType: string) (version: int) (json: string) : LedgerEvent =
    match decodePayload resolution eventType version json with
    | Ok body -> { EntryId = entryId; OccurredAt = at; Actor = YnabMirror; Body = body }
    | Error error -> failtest $"{eventType} Version {version} nicht lesbar: {error}"

let private (|AccountGuid|) (LedgerAccountId id) = id

let private observedJson (version: int) (ynabId: string) (transfer: string) =
    let (AccountGuid own) = account
    let common =
        $"\"accountId\":\"{own}\",\"ynabTransactionId\":\"{ynabId}\",\"importId\":\"YNAB:-1250:2026-11-03:1\","
        + "\"date\":\"2026-11-03T00:00:00.0000000Z\",\"amount\":{\"amount\":-12.50,\"currency\":\"EUR\"},"
        + "\"payee\":\"Bäckerei\",\"memo\":\"Brötchen\","
        + $"\"category\":{{\"categoryId\":\"{category}\",\"categoryName\":\"Lebensmittel\"}},\"splits\":[],"
        + $"\"cleared\":\"Uncleared\",\"transferAccountId\":\"{transfer}\",\"transferYnabTransactionId\":\"gegen-1\""
    match version with
    | 1 -> "{" + common + "}"
    | _ -> "{" + common + ",\"approved\":false,\"flagColor\":\"purple\",\"flagName\":\"Lena\"}"

let private ynabGuid (YnabAccountId id) = id

let private observedV (version: int) (entryId: EntryId) (ynabId: string) =
    let (AccountGuid target) = targetAccount
    let transfer = if version = 3 then string target else string (ynabGuid targetYnab)
    stored entryId "EntryObservedInYnab" version (observedJson version ynabId transfer)

/// Die Folge-Ereignisse des Spiegels an einer Buchung, je Typ eins, in Schema-Version 1.
let private followUps : LedgerEvent list =
    let (EntryId counterpartId) = counterpart
    let (EntryId splitCounterpartId) = splitCounterpart
    let (EntryId absorbedId) = absorbed
    let (AccountGuid other) = otherAccount
    let (AccountGuid own) = account
    [ stored entry "EntryDetailsChangeObservedInYnab" 1 (
          "{\"oldDate\":\"2026-11-03T00:00:00.0000000Z\",\"newDate\":\"2026-11-04T00:00:00.0000000Z\","
          + "\"oldAmount\":{\"amount\":-12.50,\"currency\":\"EUR\"},\"newAmount\":{\"amount\":-14.00,\"currency\":\"EUR\"},"
          + "\"oldPayee\":\"Bäckerei\",\"newPayee\":\"Bäcker Eck\",\"oldMemo\":\"Brötchen\",\"newMemo\":\"Kuchen\","
          + $"\"oldAccountId\":\"{own}\",\"newAccountId\":\"{other}\"}}")
      stored entry "EntryCategorizationChangeObservedInYnab" 1 (
          $"{{\"oldCategory\":{{\"categoryId\":\"{category}\",\"categoryName\":\"Lebensmittel\"}},\"newCategory\":null,"
          + "\"oldSplits\":[],\"newSplits\":[]}")
      stored entry "EntryClearedStateChangeObservedInYnab" 1 "{\"oldCleared\":\"Uncleared\",\"newCleared\":\"Cleared\"}"
      stored entry "EntryApprovalChangeObservedInYnab" 1 "{\"oldApproved\":false,\"newApproved\":true}"
      stored entry "EntryFlagChangeObservedInYnab" 1 (
          "{\"oldFlagColor\":\"purple\",\"oldFlagName\":\"Lena\",\"newFlagColor\":\"blue\",\"newFlagName\":null}")
      stored entry "EntryTransferCounterpartObservedInYnab" 1 (
          $"{{\"counterpartEntryId\":\"{counterpartId}\",\"counterpartYnabTransactionId\":\"gegen-1\"}}")
      stored entry "EntrySplitTransferCounterpartObservedInYnab" 1 (
          $"{{\"ynabSubtransactionId\":\"sub-1\",\"counterpartEntryId\":\"{splitCounterpartId}\","
          + "\"counterpartYnabTransactionId\":\"gegen-2\",\"splitAmount\":{\"amount\":-4.00,\"currency\":\"EUR\"}}")
      stored entry "EntryMergedFromOtherObservedInYnab" 1 (
          $"{{\"absorbedEntryId\":\"{absorbedId}\",\"absorbedYnabTransactionId\":\"ynab-absorbed\","
          + "\"absorbedComdirectReference\":\"REF-ERFUNDEN\",\"absorbedPayee\":\"Bäckerei\","
          + "\"absorbedDate\":\"2026-11-03T00:00:00.0000000Z\",\"absorbedAmount\":{\"amount\":-14.00,\"currency\":\"EUR\"}}")
      stored entry "EntryDeletionObservedInYnab" 1 "{}" ]

let private mergedInto : LedgerEvent =
    let (EntryId entryId) = entry
    stored absorbed "EntryMergedIntoOtherObservedInYnab" 1 (
        $"{{\"survivorEntryId\":\"{entryId}\",\"survivorYnabTransactionId\":\"ynab-1\","
        + "\"absorbedYnabTransactionId\":\"ynab-absorbed\",\"survivorPayee\":\"Bäcker Eck\","
        + "\"survivorDate\":\"2026-11-04T00:00:00.0000000Z\"}")

let private replayed (events: LedgerEvent list) : Entry =
    match replay events with
    | Some e -> e
    | None -> failtest "kein Zustand"

[<Tests>]
let mirrorReplayTests =
    testList "Ledger Spiegel-Ereignisse nur lesen (Replay)" [
        for version in [ 1; 2; 3 ] do
            testCase $"EntryObservedInYnab Version {version} ergibt die Buchung mit Ziel im Kassenbuch-Konto" <| fun () ->
                let e = replayed [ observedV version entry "ynab-1" ]
                Expect.equal e.AccountId account "Konto"
                Expect.equal e.Date (DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc)) "Datum"
                Expect.equal e.Amount (eur -12.50m) "Betrag"
                Expect.equal e.Payee (Some "Bäckerei") "Payee"
                Expect.equal e.Memo (Some "Brötchen") "Memo"
                Expect.equal e.Category (Some { CategoryId = YnabCategoryId category; CategoryName = "Lebensmittel" }) "Kategorie"
                Expect.equal e.TransferAccountId (Some targetAccount) "Übertragsziel über die Abbildung (ADR 0118)"
                Expect.isTrue e.LinkedToYnab "verknüpft"
                Expect.isNone e.Removal "zählt"
                if version = 1 then
                    Expect.isTrue e.Approved "Version 1 gilt als genehmigt"
                    Expect.isNone e.FlagColor "Version 1 ohne Flag"
                    Expect.isNone e.OpenQuestion "Version 1 ohne Frage"
                else
                    Expect.isFalse e.Approved "approved aus dem Ereignis"
                    Expect.equal (e.FlagColor, e.FlagName) (None, None) "das Lena-Flag ist kein Flag mehr (ledger-p2hd0)"
                    Expect.equal (e.OpenQuestion |> Option.map (fun q -> q.AskedUserId)) (Some lenaUser.Id) "sondern eine Frage an Lena"

        testCase "jedes Folge-Ereignis des Spiegels wirkt wie vor dem Ausbau" <| fun () ->
            let e = replayed (observedV 3 entry "ynab-1" :: followUps)
            Expect.equal e.Date (DateTime(2026, 11, 4, 0, 0, 0, DateTimeKind.Utc)) "Datum aus der Änderung"
            Expect.equal e.Amount (eur -14.00m) "Betrag aus der Änderung"
            Expect.equal e.Payee (Some "Bäcker Eck") "Payee aus der Änderung"
            Expect.equal e.Memo (Some "Kuchen") "Memo aus der Änderung"
            Expect.equal e.AccountId otherAccount "Konto aus der Änderung"
            Expect.isNone e.Category "Kategorie entfernt"
            Expect.equal e.Cleared Cleared "Cleared"
            Expect.isTrue e.Approved "genehmigt"
            Expect.equal (e.FlagColor, e.FlagName) (Some "blue", None) "Flag"
            Expect.isNone e.OpenQuestion "das andere Flag beendet die Frage aus dem Lena-Flag"
            Expect.equal e.TransferEntryId (Some counterpart) "Gegenbuchung"
            Expect.equal e.SplitTransferCounterparts (Map [ "sub-1", splitCounterpart ]) "Gegenbuchung der Split-Zeile"
            Expect.equal e.Removal (Some DeletionObservedInYnab) "in YNAB gelöscht"
            Expect.isNone e.MergedIntoEntryId "die bleibende Buchung trägt keinen Verweis"

        testCase "EntryMergedIntoOtherObservedInYnab nimmt die Buchung heraus und zeigt auf die bleibende" <| fun () ->
            let e = replayed [ observedV 2 absorbed "ynab-absorbed"; mergedInto ]
            Expect.equal e.Removal (Some MergedIntoOtherInYnab) "zusammengelegt"
            Expect.equal e.MergedIntoEntryId (Some entry) "bleibende Buchung"

        testCase "ohne Abbildung scheitert das Lesen einer alten Version laut, nie still (ADR 0118)" <| fun () ->
            let unknown = string (Guid.Parse "0195e000-0000-7000-8000-0000000b00ff")
            Expect.isError
                (decodePayload resolution "EntryObservedInYnab" 2 (observedJson 2 "ynab-x" unknown))
                "unbekanntes YNAB-Konto"
    ]
