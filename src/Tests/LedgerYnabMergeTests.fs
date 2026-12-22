module LedgerYnabMergeTests

// In YNAB zusammengelegte Buchungen (ledger-nkwqb, ADR 0015 Nachtrag 2026-11-13): die beiden Ereignisse
// `EntryMergedIntoOtherObservedInYnab` und `EntryMergedFromOtherObservedInYnab` bleiben nach dem Ausbau des Spiegels
// lesbar und anwendbar (ledger-wy10y, ADR 0119 Punkt 2). Geprüft werden `apply`, `knownImportDecision`, Codec und
// Historien-Sätze. Die Abgleiche des Laufs und die Vollabruf-Generation sind mit dem Spiegel-Lauf entfallen.
//
// Alle Ids, Beträge, Payees und Referenzen sind erfunden (öffentliches Repo).

open System
open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.CommandHandlers

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private day (d: int) = DateTime(2026, 10, d, 0, 0, 0, DateTimeKind.Utc)
let private at (d: int) = DateTime(2026, 10, d, 6, 0, 0, DateTimeKind.Utc)

// ============================================
// Bausteine der reinen Domäne
// ============================================

let private pureAccount = LedgerAccountId (Guid.Parse "0195e000-0000-7000-8000-00000000f001")

let private observedEntry (ynabId: string) : Entry =
    let entryId = newEntryId ()
    apply None {
        EntryId = entryId
        OccurredAt = at 5
        Actor = YnabMirror
        Body =
            EntryObservedInYnab {
                AccountId = pureAccount
                YnabTransactionId = ynabId
                ImportId = None
                Date = day 5
                Amount = eur -250.00m
                Payee = Some "Transfer : Sparkonto"
                Memo = None
                Category = None
                Splits = []
                Cleared = Cleared
                TransferAccountId = None
                TransferYnabTransactionId = None
                Approved = true
                FlagColor = None
                FlagName = None
            }
    }

let private importedEntry (reference: string) : Entry =
    let entryId = newEntryId ()
    apply None {
        EntryId = entryId
        OccurredAt = at 7
        Actor = ComdirectImport
        Body =
            EntryImportedFromComdirect {
                AccountId = pureAccount
                ImportId = $"BB:{reference}"
                ComdirectReference = reference
                Date = day 6
                Amount = eur -250.00m
                Payee = Some "Sparplan Beispielbank"
                Memo = None
                Cleared = Uncleared
                Approved = false
                FlagColor = None
                FlagName = None
            }
    }

let private applyBody (entry: Entry) (actor: Actor) (body: LedgerEventBody) : Entry =
    apply (Some entry) { EntryId = entry.Id; OccurredAt = at 8; Actor = actor; Body = body }

/// Bleibende Buchung (A, in YNAB ein Übertrag) und aufgenommene Buchung (B, Comdirect-Import).
let private pureScenario () =
    let survivor = observedEntry "ynab-a"
    let absorbed = applyBody (importedEntry "ref-0001") ComdirectImport (EntryLinkedToYnab { YnabTransactionId = "ynab-b" })
    survivor, absorbed

let private mergedIntoPayload (survivor: Entry) : EntryMergedIntoOtherObservedInYnabPayload = {
    SurvivorEntryId = survivor.Id
    SurvivorYnabTransactionId = "ynab-a"
    AbsorbedYnabTransactionId = "ynab-b"
    SurvivorPayee = Some "Transfer : Sparkonto"
    SurvivorDate = day 5
}

let private mergedFromPayload (absorbed: Entry) : EntryMergedFromOtherObservedInYnabPayload = {
    AbsorbedEntryId = absorbed.Id
    AbsorbedYnabTransactionId = "ynab-b"
    AbsorbedComdirectReference = Some "ref-0001"
    AbsorbedPayee = Some "Sparplan Beispielbank"
    AbsorbedDate = day 6
    AbsorbedAmount = eur -250.00m
}

// ============================================
// Reine Domäne
// ============================================

[<Tests>]
let domainTests =
    testList "Zusammenlegung in YNAB: Domäne" [

        testCase "die aufgenommene Buchung gilt als gelöscht, trägt die Marke, und ihre offenen Fehlschläge enden" <| fun () ->
            let survivor, absorbed = pureScenario ()
            let withFailures =
                [ EntryCategorizationWriteBackFailed {
                      Reason = "YNAB nicht erreichbar"; BaselineCategory = None; BaselineSplits = []
                      BaselineTransferAccountId = None; YnabDeletedTransactionId = None }
                  EntryFlagWriteBackFailed { Reason = "YNAB nicht erreichbar"; BaselineFlagColor = None; BaselineFlagName = None }
                  EntryMemoWriteBackFailed { Reason = "YNAB nicht erreichbar"; BaselineMemo = None }
                  EntryAmountWriteBackFailed { Reason = "YNAB nicht erreichbar"; BaselineAmount = eur -250.00m }
                  EntryPayeeWriteBackFailed { Reason = "YNAB nicht erreichbar"; BaselinePayee = None }
                  EntryReviewMarkWriteBackFailed { Reason = "YNAB nicht erreichbar" }
                  EntryPushToYnabFailed { Reason = "YNAB nicht erreichbar" } ]
                |> List.fold (fun e body -> applyBody e romanInBb body) absorbed
            Expect.isSome withFailures.CategorizationWriteBackFailure "Vorbedingung: Kategorie-Fehlschlag"
            Expect.isSome withFailures.PushToYnabFailure "Vorbedingung: Push-Fehlschlag"
            let merged = applyBody withFailures YnabMirror (EntryMergedIntoOtherObservedInYnab (mergedIntoPayload survivor))
            Expect.isTrue merged.Removal.IsSome "zählt nirgends"
            Expect.equal merged.MergedIntoEntryId (Some survivor.Id) "Marke"
            Expect.isTrue merged.LinkedToYnab "LinkedToYnab bleibt"
            Expect.isNone merged.CategorizationWriteBackFailure "Kategorie"
            Expect.isNone merged.FlagWriteBackFailure "Flag"
            Expect.isNone merged.MemoWriteBackFailure "Memo"
            Expect.isNone merged.AmountWriteBackFailure "Betrag"
            Expect.isNone merged.PayeeWriteBackFailure "Payee"
            Expect.isNone merged.ReviewMarkWriteBackFailure "Prüfvermerk"
            Expect.isNone merged.PushToYnabFailure "Push"

        testCase "die bleibende Buchung ändert durch die Zusammenlegung ihren Zustand nicht" <| fun () ->
            let survivor, absorbed = pureScenario ()
            Expect.equal
                (applyBody survivor YnabMirror (EntryMergedFromOtherObservedInYnab (mergedFromPayload absorbed)))
                survivor
                "nur Historie"

        testCase "eine wartende Buchung oder eine Zusammenlegung mit sich selbst wird beim Anwenden verweigert" <| fun () ->
            let survivor, absorbed = pureScenario ()
            let held =
                applyBody (importedEntry "ref-0002") ComdirectImport (
                    EntryHeldAsPossibleDuplicate {
                        Reason = "gleicher Betrag"; MatchYnabTransactionId = "ynab-x"; MatchEntryId = None
                        Match = { Date = day 6; Amount = eur -250.00m; Payee = None; CategoryName = None } })
            Expect.throwsT<InvalidOperationException>
                (fun () -> applyBody held YnabMirror (EntryMergedIntoOtherObservedInYnab (mergedIntoPayload survivor)) |> ignore)
                "wartende Buchung"
            Expect.throwsT<InvalidOperationException>
                (fun () -> applyBody absorbed YnabMirror (EntryMergedIntoOtherObservedInYnab (mergedIntoPayload absorbed)) |> ignore)
                "aufgenommen in sich selbst"
            Expect.throwsT<InvalidOperationException>
                (fun () -> applyBody survivor YnabMirror (EntryMergedFromOtherObservedInYnab (mergedFromPayload survivor)) |> ignore)
                "bleibend aus sich selbst"

        testCase "ein erneuter Import überspringt eine aufgenommene Buchung wie eine verworfene" <| fun () ->
            let survivor, absorbed = pureScenario ()
            Expect.equal (knownImportDecision absorbed) AlreadyLinkedImport "Vorbedingung: verknüpft"
            let merged = applyBody absorbed YnabMirror (EntryMergedIntoOtherObservedInYnab (mergedIntoPayload survivor))
            Expect.equal (knownImportDecision merged) SkipKnownImport "zusammengelegt gilt wie verworfen"

        testCase "beide Ereignisse tragen Typname und Version 1 und überstehen das Speichern und Lesen" <| fun () ->
            let survivor, absorbed = pureScenario ()
            let bodies = [
                EntryMergedIntoOtherObservedInYnab (mergedIntoPayload survivor)
                EntryMergedIntoOtherObservedInYnab { mergedIntoPayload survivor with SurvivorPayee = None }
                EntryMergedFromOtherObservedInYnab (mergedFromPayload absorbed)
                EntryMergedFromOtherObservedInYnab
                    { mergedFromPayload absorbed with AbsorbedComdirectReference = None; AbsorbedPayee = None }
            ]
            Expect.equal
                (bodies |> List.map eventTypeName |> List.distinct)
                [ "EntryMergedIntoOtherObservedInYnab"; "EntryMergedFromOtherObservedInYnab" ]
                "Typnamen"
            for body in bodies do
                Expect.equal (schemaVersion body) 1 "Version"
                Expect.equal (decodePayload noYnabAccountResolution (eventTypeName body) 1 (encodePayload body)) (Ok body) $"Rundreise {eventTypeName body}"

        testCase "Historie: die Sätze beider Seiten samt Rückfällen" <| fun () ->
            let survivor, absorbed = pureScenario ()
            let describe = Ledger.QueryHandlers.ReadModel.describe
            let into = mergedIntoPayload survivor
            let from = mergedFromPayload absorbed
            Expect.equal
                (describe (EntryMergedIntoOtherObservedInYnab into))
                "In YNAB mit Transfer : Sparkonto vom 05.10.2026 zusammengelegt"
                "aufgenommen mit Payee"
            Expect.equal
                (describe (EntryMergedIntoOtherObservedInYnab { into with SurvivorPayee = None }))
                "In YNAB mit der Buchung vom 05.10.2026 zusammengelegt"
                "aufgenommen ohne Payee"
            Expect.equal
                (describe (EntryMergedFromOtherObservedInYnab from))
                "Import ref-0001 in YNAB hierher zusammengelegt"
                "bleibend mit Referenz"
            Expect.equal
                (describe (EntryMergedFromOtherObservedInYnab { from with AbsorbedComdirectReference = None }))
                "Buchung Sparplan Beispielbank vom 06.10.2026 über -250,00 EUR in YNAB hierher zusammengelegt"
                "bleibend ohne Referenz"
            Expect.equal
                (describe (EntryMergedFromOtherObservedInYnab { from with AbsorbedComdirectReference = None; AbsorbedPayee = None }))
                "Buchung vom 06.10.2026 über -250,00 EUR in YNAB hierher zusammengelegt"
                "bleibend ohne Referenz und ohne Payee"
    ]
