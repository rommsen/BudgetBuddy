module LedgerPushReplayTests

// Die Ereignisse von Push und Rückschreibung nach YNAB bleiben nach deren Ausbau lesbar (ledger-cmd1j, ADR 0119
// Punkt 2, ADR 0013 Punkt 7): ein Log mit jedem dieser Ereignistypen in jeder Schema-Version, so gespeichert wie in
// `events` (Typ, Version, JSON), über `decodePayload` gelesen und mit `replay` gefaltet, ergibt den festgehaltenen
// Zustand. Geschrieben werden sie nicht mehr; der Test hält fest, dass Decoder, Upcaster, `apply` und `linksFrom`
// bleiben. Die Spiegel-Ereignisse deckt `LedgerMirrorReplayTests`. Alle Daten sind erfunden.

open System
open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain

let private account = LedgerAccountId (Guid.Parse "0195e000-0000-7000-8000-0000000c0001")
let private baselineTarget = LedgerAccountId (Guid.Parse "0195e000-0000-7000-8000-0000000c0003")
/// Das YNAB-Konto des Baseline-Übertragsziels, wie es Schema-Version 1 von `EntryCategorizationWriteBackFailed`
/// speichert (ADR 0118).
let private baselineYnab = YnabAccountId (Guid.Parse "0195e000-0000-7000-8000-0000000c00a3")
let private resolution : YnabAccountResolution = fun id -> if id = baselineYnab then Some baselineTarget else None

let private entry = EntryId (Guid.Parse "0195e000-0000-7000-8000-0000000c1001")
let private at = DateTime(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc)
let private category = Guid.Parse "0195e000-0000-7000-8000-0000000cc001"

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }

let private (|AccountGuid|) (LedgerAccountId id) = id
let private (|YnabGuid|) (YnabAccountId id) = id

/// Ein gespeichertes Ereignis, gelesen wie aus `events`; ein Lesefehler lässt den Test scheitern.
let private stored (eventType: string) (version: int) (json: string) : LedgerEvent =
    match decodePayload resolution eventType version json with
    | Ok body -> { EntryId = entry; OccurredAt = at; Actor = romanInBb; Body = body }
    | Error error -> failtest $"{eventType} Version {version} nicht lesbar: {error}"

/// Die in BB erfasste Buchung, mit der jedes Log beginnt (Version 3, mit `importId`).
let private captured : LedgerEvent =
    let (AccountGuid own) = account
    stored "CashExpenseAdded" 3 (
        $"{{\"accountId\":\"{own}\",\"date\":\"2026-11-03T00:00:00.0000000Z\","
        + "\"amount\":{\"amount\":-12.50,\"currency\":\"EUR\"},\"payee\":\"Bäckerei\",\"memo\":\"Brötchen\","
        + $"\"category\":{{\"categoryId\":\"{category}\",\"categoryName\":\"Lebensmittel\"}},"
        + "\"cleared\":\"Uncleared\",\"approved\":false,\"importId\":\"BB:erfunden01\"}")

let private pushFailed = stored "EntryPushToYnabFailed" 1 "{\"reason\":\"YNAB nicht erreichbar\"}"
let private linked = stored "EntryLinkedToYnab" 1 "{\"ynabTransactionId\":\"ynab-1\"}"

/// Je ein Fehlschlag jeder Rückschreibung; die Kategorie in Version 1 (Übertragsziel als YNAB-Konto).
let private failures : LedgerEvent list =
    let (YnabGuid ynabTarget) = baselineYnab
    [ stored "EntryReviewMarkWriteBackFailed" 1 "{\"reason\":\"Prüfvermerk abgelehnt\"}"
      stored "EntryCategorizationWriteBackFailed" 1 (
          "{\"reason\":\"Kategorie abgelehnt\","
          + $"\"baselineCategory\":{{\"categoryId\":\"{category}\",\"categoryName\":\"Lebensmittel\"}},"
          + "\"baselineSplits\":[],\"ynabDeletedTransactionId\":\"ynab-alt\","
          + $"\"baselineTransferAccountId\":\"{ynabTarget}\"}}")
      stored "EntryFlagWriteBackFailed" 1 "{\"reason\":\"Flag abgelehnt\",\"baselineFlagColor\":\"purple\",\"baselineFlagName\":\"Lena\"}"
      stored "EntryMemoWriteBackFailed" 1 "{\"reason\":\"Memo abgelehnt\",\"baselineMemo\":\"Brötchen\"}"
      stored "EntryAmountWriteBackFailed" 1 (
          "{\"reason\":\"Betrag abgelehnt\",\"baselineAmount\":{\"amount\":-12.50,\"currency\":\"EUR\"}}")
      stored "EntryPayeeWriteBackFailed" 1 "{\"reason\":\"Payee abgelehnt\",\"baselinePayee\":\"Bäckerei\"}" ]

let private writtenBack : LedgerEvent list =
    [ stored "EntryReviewMarkWrittenBackToYnab" 1 "{}"
      stored "EntryCategorizationWrittenBackToYnab" 1 "{}"
      stored "EntryFlagWrittenBackToYnab" 1 "{}"
      stored "EntryMemoWrittenBackToYnab" 1 "{}"
      stored "EntryAmountWrittenBackToYnab" 1 "{}"
      stored "EntryPayeeWrittenBackToYnab" 1 "{}" ]

let private replacementSent =
    stored "EntryReplacementSentToYnab" 1 "{\"oldYnabTransactionId\":\"ynab-1\",\"newImportId\":\"BB:erfunden01:r1\"}"

let private restoreSent =
    stored "EntryRestoreSentToYnab" 1 "{\"oldYnabTransactionId\":\"ynab-1\",\"newImportId\":\"BB:erfunden01:r1\"}"

let private replacementRejected =
    stored "EntryReplacementRejectedByYnab" 1 "{\"oldYnabTransactionId\":\"ynab-1\",\"newImportId\":\"BB:erfunden01:r1\"}"

let private replaced =
    stored "EntryReplacedInYnab" 1 (
        "{\"oldYnabTransactionId\":\"ynab-1\",\"newYnabTransactionId\":\"ynab-2\",\"newImportId\":\"BB:erfunden01:r1\"}")

let private replayed (events: LedgerEvent list) : Entry =
    match replay events with
    | Some e -> e
    | None -> failtest "kein Zustand"

let private linksOf (events: LedgerEvent list) : (LinkSystem * string) list =
    events |> List.collect linksFrom |> List.map (fun l -> l.System, l.Value)

[<Tests>]
let pushReplayTests =
    testList "Ledger Push- und Rückschreibungs-Ereignisse nur lesen (Replay)" [
        testCase "EntryPushToYnabFailed hält den Fehlschlag fest, EntryLinkedToYnab löst ihn auf und verknüpft" <| fun () ->
            let failed = replayed [ captured; pushFailed ]
            Expect.equal failed.PushToYnabFailure (Some { Reason = "YNAB nicht erreichbar"; FailedAt = at }) "Fehlschlag"
            Expect.isFalse failed.LinkedToYnab "noch nicht verknüpft"

            let e = replayed [ captured; pushFailed; linked ]
            Expect.isNone e.PushToYnabFailure "aufgelöst"
            Expect.isTrue e.LinkedToYnab "verknüpft"
            Expect.isFalse e.AwaitsCounterpartLink "wartet nicht"
            Expect.contains (linksOf [ captured; pushFailed; linked ]) (YnabSystem, "ynab-1") "YNAB-Verknüpfung"

        testCase "jeder Fehlschlag einer Rückschreibung steht mit Grund und Baseline im Zustand" <| fun () ->
            let e = replayed ([ captured; linked ] @ failures)
            Expect.equal e.ReviewMarkWriteBackFailure (Some "Prüfvermerk abgelehnt") "Prüfvermerk"
            Expect.equal
                e.CategorizationWriteBackFailure
                (Some {
                    Reason = "Kategorie abgelehnt"
                    BaselineCategory = Some { CategoryId = YnabCategoryId category; CategoryName = "Lebensmittel" }
                    BaselineSplits = []
                    YnabDeletedTransactionId = Some "ynab-alt"
                    BaselineTransferAccountId = Some baselineTarget })
                "Kategorie, Übertragsziel über die Abbildung (ADR 0118)"
            Expect.equal
                e.FlagWriteBackFailure
                (Some { Reason = "Flag abgelehnt"; BaselineFlagColor = Some "purple"; BaselineFlagName = Some "Lena" })
                "Flag"
            Expect.equal e.MemoWriteBackFailure (Some { Reason = "Memo abgelehnt"; BaselineMemo = Some "Brötchen" }) "Memo"
            Expect.equal e.AmountWriteBackFailure (Some { Reason = "Betrag abgelehnt"; BaselineAmount = eur -12.50m }) "Betrag"
            Expect.equal e.PayeeWriteBackFailure (Some { Reason = "Payee abgelehnt"; BaselinePayee = Some "Bäckerei" }) "Payee"

        testCase "EntryCategorizationWriteBackFailed Version 2 trägt das Übertragsziel als Kassenbuch-Konto" <| fun () ->
            let (AccountGuid target) = baselineTarget
            let v2 =
                stored "EntryCategorizationWriteBackFailed" 2 (
                    $"{{\"reason\":\"Kategorie abgelehnt\",\"baselineSplits\":[],\"baselineTransferAccountId\":\"{target}\"}}")
            let e = replayed [ captured; linked; v2 ]
            Expect.equal
                (e.CategorizationWriteBackFailure |> Option.map (fun f -> f.BaselineTransferAccountId))
                (Some (Some baselineTarget))
                "Übertragsziel"

        testCase "jedes WrittenBackToYnab löst seinen Fehlschlag auf, die Werte der Buchung bleiben" <| fun () ->
            let e = replayed ([ captured; linked ] @ failures @ writtenBack)
            Expect.isNone e.ReviewMarkWriteBackFailure "Prüfvermerk"
            Expect.isNone e.CategorizationWriteBackFailure "Kategorie"
            Expect.isNone e.FlagWriteBackFailure "Flag"
            Expect.isNone e.MemoWriteBackFailure "Memo"
            Expect.isNone e.AmountWriteBackFailure "Betrag"
            Expect.isNone e.PayeeWriteBackFailure "Payee"
            Expect.equal e.Amount (eur -12.50m) "Betrag"
            Expect.equal e.Payee (Some "Bäckerei") "Payee"
            Expect.equal e.Memo (Some "Brötchen") "Memo"

        testCase "EntryReplacementSentToYnab öffnet den Ersatz, EntryReplacedInYnab schließt ihn und löst die alte Id ab" <| fun () ->
            let pending = replayed [ captured; linked; replacementSent ]
            Expect.equal
                pending.PendingReplacement
                (Some { Kind = Replace; OldYnabTransactionId = "ynab-1"; NewImportId = "BB:erfunden01:r1" })
                "offener Ersatz"

            let log = [ captured; linked; replacementSent; replaced ]
            let e = replayed log
            Expect.isNone e.PendingReplacement "geschlossen"
            let links = linksOf log
            Expect.contains links (YnabSystem, "ynab-2") "neue YNAB-Id"
            Expect.contains links (YnabSupersededSystem, "ynab-1") "alte Id abgelöst"
            Expect.contains links (ImportIdSystem, "BB:erfunden01:r1") "Ersatz-import_id"

        testCase "EntryReplacementRejectedByYnab schließt den offenen Ersatz derselben import_id" <| fun () ->
            let e = replayed [ captured; linked; replacementSent; replacementRejected ]
            Expect.isNone e.PendingReplacement "geschlossen"

        testCase "EntryReplacementRejectedByYnab mit fremder import_id ist ein kaputter Ablauf und wirft" <| fun () ->
            let foreign =
                stored "EntryReplacementRejectedByYnab" 1 "{\"oldYnabTransactionId\":\"ynab-1\",\"newImportId\":\"BB:erfunden01:r9\"}"
            Expect.throwsT<InvalidOperationException>
                (fun () -> replayed [ captured; linked; replacementSent; foreign ] |> ignore)
                "der offene Ersatz trägt eine andere import_id"

        testCase "EntryRestoreSentToYnab öffnet einen Ersatz der Art Wiederherstellen" <| fun () ->
            let e = replayed [ captured; linked; restoreSent ]
            Expect.equal
                e.PendingReplacement
                (Some { Kind = Restore; OldYnabTransactionId = "ynab-1"; NewImportId = "BB:erfunden01:r1" })
                "offener Ersatz"
    ]
