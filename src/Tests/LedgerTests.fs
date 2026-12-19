module LedgerTests

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Server.YnabClient

// ============================================
// Bausteine
// ============================================

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }

/// Steht für `triggerMirror` in Tests, die den Spiegel-Auslöser nach einem Push
/// (ADR 0014 Punkt 2, ledger-h4p6c) nicht selbst prüfen. Die eigenen Tests dafür
/// stehen bei `addCashExpense`/`pushBankImports`.
let private noTrigger () = ()

/// `pushBankImports` mit YNAB-Ziel (der Push als `Some`, banking-import-m7b3z): die Tests hier prüfen den Weg mit Push.
let private pushBankImports now push trigger account candidates =
    Ledger.CommandHandlers.pushBankImports now (Some push) trigger account candidates

/// Steht für `resolveCategoryName` in Tests, die den Kategorie-Namen-Resolver
/// (ledger-jkb0f) nicht selbst prüfen: liefert nie einen Namen, `recordImportPush`
/// fällt dann immer auf `ReviewStep.CategoryName` zurück, wie vor dem Fix.
let private noResolveCategoryName (_: YnabCategoryId) : string option = None

let private testAccountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-000000000001")
let private otherAccountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-000000000002")

let private category (name: string) = {
    CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000aa")
    CategoryName = name
}

let private observedPayload (ynabTxId: string) (importId: string option) : EntryObservedInYnabPayload = {
    AccountId = testAccountId
    YnabTransactionId = ynabTxId
    ImportId = importId
    Date = DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -42.50m
    Payee = Some "Rewe"
    Memo = Some "Wocheneinkauf"
    Category = Some (category "Lebensmittel")
    Splits = []
    Cleared = Uncleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private splitLinkEvent (entryId: EntryId) (subtransactionId: string) (counterpartId: EntryId) : LedgerEvent = {
    EntryId = entryId
    OccurredAt = DateTime(2026, 2, 5, 7, 0, 0, DateTimeKind.Utc)
    Actor = YnabMirror
    Body =
        EntrySplitTransferCounterpartObservedInYnab {
            YnabSubtransactionId = subtransactionId
            CounterpartEntryId = counterpartId
            CounterpartYnabTransactionId = $"ynab-gegen-{subtransactionId}"
            SplitAmount = { Amount = -100.00m; Currency = "EUR" }
        }
}

let private observedEvent (entryId: EntryId) (payload: EntryObservedInYnabPayload) : LedgerEvent = {
    EntryId = entryId
    OccurredAt = DateTime(2026, 1, 16, 8, 30, 0, DateTimeKind.Utc)
    Actor = YnabMirror
    Body = EntryObservedInYnab payload
}

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent = {
    EntryId = entryId
    OccurredAt = DateTime(2026, 1, 17, 9, 0, 0, DateTimeKind.Utc)
    Actor = actor
    Body = body
}

let private detailsChange = EntryDetailsChangeObservedInYnab {
    OldDate = DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc)
    NewDate = DateTime(2026, 1, 18, 0, 0, 0, DateTimeKind.Utc)
    OldAmount = eur -42.50m
    NewAmount = eur -43.10m
    OldPayee = Some "Rewe"
    NewPayee = Some "REWE Markt"
    OldMemo = Some "Wocheneinkauf"
    NewMemo = None
    OldAccountId = testAccountId
    NewAccountId = otherAccountId
}

let private splitLines = [
    { Target = ToCategory (YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000bb"), "Haushalt")
      Amount = eur -30.00m
      Memo = Some "Putzzeug" }
    { Target = ToTransfer (YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000cc"), "Bar")
      Amount = eur -13.10m
      Memo = None }
]

let private categorizationChange = EntryCategorizationChangeObservedInYnab {
    OldCategory = Some (category "Lebensmittel")
    NewCategory = None
    OldSplits = []
    NewSplits = splitLines
}

let private clearedChange = EntryClearedStateChangeObservedInYnab {
    OldCleared = Uncleared
    NewCleared = Cleared
}

let private approvalChange = EntryApprovalChangeObservedInYnab {
    OldApproved = false
    NewApproved = true
}

let private flagChange = EntryFlagChangeObservedInYnab {
    OldFlagColor = None
    OldFlagName = None
    NewFlagColor = Some "purple"
    NewFlagName = Some "Lena"
}

let private categoryDrogerie = category "Drogerie"

let private categoryHaushalt = {
    CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000ee")
    CategoryName = "Haushalt"
}

let private importedFromComdirectPayload (importId: string) (comdirectRef: string) : EntryImportedFromComdirectPayload = {
    AccountId = testAccountId
    ImportId = importId
    ComdirectReference = comdirectRef
    Date = DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -17.40m
    Payee = Some "dm"
    Memo = None
    Cleared = Uncleared
    Approved = false
    FlagColor = None
    FlagName = None
}

let private cashExpenseAddedPayload : CashExpenseAddedPayload = {
    AccountId = testAccountId
    Date = DateTime(2026, 2, 5, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -8.00m
    Payee = Some "Baecker"
    Memo = None
    Category = None
    Cleared = Uncleared
    Approved = false
    ImportId = None
}

let private categorizedByRule = EntryCategorizedByRule {
    RuleName = "dm -> Drogerie"
    Category = Some categoryDrogerie
    Splits = []
    PayeeOverride = None
}

let private recategorized = EntryRecategorized {
    OldCategory = Some categoryDrogerie
    NewCategory = Some categoryHaushalt
    OldSplits = []
    NewSplits = []
    OldPayee = Some "dm"
    NewPayee = Some "dm-Filiale"
    SplitTransferCounterparts = None
}

let private entryIdText (EntryId id) = id.ToString()

// ============================================
// Reine Faltung (Domain)
// ============================================

[<Tests>]
let ledgerDomainTests =
    testList "Ledger Domain (apply)" [

        testCase "Buchungs-Id ist eine Guid der Version 7" <| fun () ->
            let (EntryId id) = newEntryId ()
            Expect.equal id.Version 7 "ADR 0015 verlangt Guid.CreateVersion7()"

        testCase "Erstbeobachtung erzeugt die Buchung aus dem Snapshot" <| fun () ->
            let entryId = newEntryId ()
            let payload = observedPayload "ynab-1" (Some "import-1")
            let entry = apply None (observedEvent entryId payload)

            Expect.equal entry.Id entryId "Buchung traegt die eigene Id"
            Expect.equal entry.AccountId payload.AccountId "Konto uebernommen"
            Expect.equal entry.Date payload.Date "Datum uebernommen"
            Expect.equal entry.Amount payload.Amount "Betrag uebernommen"
            Expect.equal entry.Payee payload.Payee "Payee uebernommen"
            Expect.equal entry.Memo payload.Memo "Memo uebernommen"
            Expect.equal entry.Category payload.Category "Kategorie uebernommen"
            Expect.equal entry.Splits payload.Splits "Splits uebernommen"
            Expect.equal entry.Cleared payload.Cleared "Cleared-Status uebernommen"
            Expect.isNone entry.TransferEntryId "Uebertrags-Verknuepfung erst spaeter aufgeloest"
            Expect.isFalse entry.Removal.IsSome "frisch beobachtete Buchung ist nicht geloescht"

        testCase "Kopfdaten-Beobachtung uebernimmt die neuen Werte, auch das Konto" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-2" None))
            let after = apply (Some before) (eventOn entryId YnabMirror detailsChange)

            Expect.equal after.Date (DateTime(2026, 1, 18, 0, 0, 0, DateTimeKind.Utc)) "neues Datum"
            Expect.equal after.Amount (eur -43.10m) "neuer Betrag"
            Expect.equal after.Payee (Some "REWE Markt") "neuer Payee"
            Expect.equal after.Memo None "Memo geleert"
            Expect.equal after.AccountId otherAccountId "auf anderes Konto verschoben"
            Expect.equal after.Category before.Category "Kategorie bleibt unberuehrt"

        testCase "Kategorisierungs-Beobachtung ersetzt Kategorie und Splits" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-3" None))
            let after = apply (Some before) (eventOn entryId YnabMirror categorizationChange)

            Expect.isNone after.Category "Kategorie entfaellt zugunsten der Splits"
            Expect.equal after.Splits splitLines "Splits uebernommen"
            Expect.equal after.Amount before.Amount "Kopfdaten bleiben unberuehrt"

        testCase "Cleared-Beobachtung aendert nur den Cleared-Status" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-4" None))
            let after = apply (Some before) (eventOn entryId YnabMirror clearedChange)

            Expect.equal after.Cleared Cleared "neuer Cleared-Status"
            Expect.equal { after with Cleared = before.Cleared } before "sonst nichts geaendert"

        testCase "Loeschung setzt das Flag, die Buchung bleibt erhalten" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-5" None))
            let after = apply (Some before) (eventOn entryId YnabMirror EntryDeletionObservedInYnab)

            Expect.isTrue after.Removal.IsSome "in YNAB geloescht gesehen"
            Expect.equal after.Amount before.Amount "Betrag bleibt lesbar"
            Expect.equal after.Payee before.Payee "Payee bleibt lesbar"

        testCase "Aenderungs-Ereignis ohne Erstbeobachtung wird laut abgelehnt" <| fun () ->
            let entryId = newEntryId ()
            Expect.throws
                (fun () -> apply None (eventOn entryId YnabMirror clearedChange) |> ignore)
                "ein Aenderungs-Ereignis ohne vorherige Buchung ist ein kaputtes Log"

        testCase "Comdirect-Import erzeugt eine kategorielose Buchung" <| fun () ->
            let entryId = newEntryId ()
            let payload = importedFromComdirectPayload "import-10" "comdirect-10"
            let entry =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect payload))

            Expect.equal entry.AccountId payload.AccountId "Konto uebernommen"
            Expect.equal entry.Amount payload.Amount "Betrag uebernommen"
            Expect.equal entry.Payee payload.Payee "Payee uebernommen"
            Expect.isNone entry.Category "kategorielos: die Regel entscheidet in einem eigenen Ereignis"
            Expect.isEmpty entry.Splits "keine Splits bei der Entstehung"
            Expect.isFalse entry.Removal.IsSome "frisch entstandene Buchung ist nicht geloescht"

        testCase "Quick Add erzeugt eine Buchung mit optionaler Kategorie" <| fun () ->
            let entryId = newEntryId ()
            let payload = { cashExpenseAddedPayload with Category = Some categoryHaushalt }
            let entry = apply None (eventOn entryId QuickAdd (CashExpenseAdded payload))

            Expect.equal entry.AccountId payload.AccountId "Konto uebernommen"
            Expect.equal entry.Amount payload.Amount "Betrag uebernommen"
            Expect.equal entry.Category (Some categoryHaushalt) "Quick Add darf sofort kategorisieren"
            Expect.isEmpty entry.Splits "keine Splits bei der Entstehung"

        testCase "Regel kategorisiert eine unkategorisierte Buchung" <| fun () ->
            let entryId = newEntryId ()
            let uncategorized =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-11" "comdirect-11")))
            let after = apply (Some uncategorized) (eventOn entryId (Rule (RuleId (Guid.NewGuid()))) categorizedByRule)

            Expect.equal after.Category (Some categoryDrogerie) "Kategorie von der Regel uebernommen"
            Expect.isEmpty after.Splits "keine Splits bei Kategorie-Zuordnung"
            Expect.equal after.Payee uncategorized.Payee "kein PayeeOverride gesetzt, Payee bleibt"

        testCase "Regel mit PayeeOverride ersetzt den Payee" <| fun () ->
            let entryId = newEntryId ()
            let uncategorized =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-11o" "comdirect-11o")))
            let withOverride =
                EntryCategorizedByRule { RuleName = "dm -> Drogerie"; Category = Some categoryDrogerie; Splits = []; PayeeOverride = Some "dm Drogeriemarkt" }
            let after = apply (Some uncategorized) (eventOn entryId (Rule (RuleId (Guid.NewGuid()))) withOverride)

            Expect.equal after.Payee (Some "dm Drogeriemarkt") "PayeeOverride ersetzt den Payee"

        testCase "Regel schlaegt fehl auf einer bereits kategorisierten Buchung" <| fun () ->
            let entryId = newEntryId ()
            let categorized = apply None (observedEvent entryId (observedPayload "ynab-12" None))
            Expect.throws
                (fun () -> apply (Some categorized) (eventOn entryId (Rule (RuleId (Guid.NewGuid()))) categorizedByRule) |> ignore)
                "EntryCategorizedByRule ist nur auf einer noch unkategorisierten Buchung zulaessig"

        testCase "Regel: Kategorie und Splits schliessen sich aus" <| fun () ->
            let entryId = newEntryId ()
            let uncategorized =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-13" "comdirect-13")))
            let invalid =
                EntryCategorizedByRule { RuleName = "kaputte Regel"; Category = Some categoryDrogerie; Splits = splitLines; PayeeOverride = None }
            Expect.throws
                (fun () -> apply (Some uncategorized) (eventOn entryId (Rule (RuleId (Guid.NewGuid()))) invalid) |> ignore)
                "Kategorie und Splits schliessen sich aus, auch bei EntryCategorizedByRule"

        testCase "Regel: Splits mit falscher Summe werden abgelehnt (mkSplits)" <| fun () ->
            let entryId = newEntryId ()
            let uncategorized =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-13b" "comdirect-13b")))
            // importedFromComdirectPayload traegt -17,40 EUR; splitLines summiert auf -43,10 EUR.
            let wrongSum =
                EntryCategorizedByRule { RuleName = "Summe passt nicht"; Category = None; Splits = splitLines; PayeeOverride = None }
            Expect.throws
                (fun () -> apply (Some uncategorized) (eventOn entryId (Rule (RuleId (Guid.NewGuid()))) wrongSum) |> ignore)
                "mkSplits: die vorzeichenrichtige Summe der Splits muss dem Buchungsbetrag entsprechen"

        testCase "Regel: eine einzelne Split-Zeile wird abgelehnt (mkSplits: mindestens zwei Zeilen)" <| fun () ->
            let entryId = newEntryId ()
            let uncategorized =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-13c" "comdirect-13c")))
            let singleLine = [
                { Target = ToCategory (YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000ff"), "Einzelposten")
                  Amount = uncategorized.Amount
                  Memo = None }
            ]
            let oneLine =
                EntryCategorizedByRule { RuleName = "nur eine Zeile"; Category = None; Splits = singleLine; PayeeOverride = None }
            Expect.throws
                (fun () -> apply (Some uncategorized) (eventOn entryId (Rule (RuleId (Guid.NewGuid()))) oneLine) |> ignore)
                "mkSplits: ein Split von nur einer Zeile ist keiner"

        testCase "Regel: gueltige Splits werden uebernommen (mkSplits erfuellt)" <| fun () ->
            let entryId = newEntryId ()
            let uncategorized =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-13d" "comdirect-13d")))
            let validSplits = [
                { Target = ToCategory (YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000bb"), "Haushalt")
                  Amount = eur -10.00m
                  Memo = None }
                { Target = ToCategory (YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000cc"), "Sonstiges")
                  Amount = eur -7.40m
                  Memo = None }
            ]
            let valid =
                EntryCategorizedByRule { RuleName = "gueltige Splits"; Category = None; Splits = validSplits; PayeeOverride = None }
            let after = apply (Some uncategorized) (eventOn entryId (Rule (RuleId (Guid.NewGuid()))) valid)
            Expect.equal after.Splits validSplits "gueltige Splits (mkSplits erfuellt) werden uebernommen"

        testCase "Recategorized uebernimmt neue Kategorie, Splits und Payee" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-14" None))
            let after = apply (Some before) (eventOn entryId UserInBb recategorized)

            Expect.equal after.Category (Some categoryHaushalt) "neue Kategorie uebernommen"
            Expect.isEmpty after.Splits "keine Splits nach dieser Umkategorisierung"
            Expect.equal after.Payee (Some "dm-Filiale") "neuer Payee uebernommen"

        testCase "Recategorized: Splits mit falscher Summe werden abgelehnt (mkSplits)" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-14b" None))
            // observedPayload traegt -42,50 EUR; splitLines summiert auf -43,10 EUR.
            let wrongSum =
                EntryRecategorized {
                    OldCategory = before.Category
                    NewCategory = None
                    OldSplits = []
                    NewSplits = splitLines
                    OldPayee = before.Payee
                    NewPayee = before.Payee
                    SplitTransferCounterparts = None
                }
            Expect.throws
                (fun () -> apply (Some before) (eventOn entryId UserInBb wrongSum) |> ignore)
                "mkSplits: die Summe der neuen Splits muss dem Buchungsbetrag entsprechen"

        testCase "Recategorized: eine einzelne Split-Zeile wird abgelehnt (mkSplits: mindestens zwei Zeilen)" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-14c" None))
            let singleLine = [
                { Target = ToCategory (YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000ff"), "Einzelposten")
                  Amount = before.Amount
                  Memo = None }
            ]
            let oneLine =
                EntryRecategorized {
                    OldCategory = before.Category
                    NewCategory = None
                    OldSplits = []
                    NewSplits = singleLine
                    OldPayee = before.Payee
                    NewPayee = before.Payee
                    SplitTransferCounterparts = None
                }
            Expect.throws
                (fun () -> apply (Some before) (eventOn entryId UserInBb oneLine) |> ignore)
                "mkSplits: ein Split von nur einer Zeile ist keiner"

        testCase "EntryLinkedToYnab setzt nur LinkedToYnab, verlangt aber eine bestehende" <| fun () ->
            let entryId = newEntryId ()
            let before =
                apply None (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-15" "comdirect-15")))
            let after =
                apply (Some before) (eventOn entryId ComdirectImport (EntryLinkedToYnab { YnabTransactionId = "ynab-15" }))

            Expect.equal
                after
                { before with LinkedToYnab = true }
                "EntryLinkedToYnab setzt nur LinkedToYnab (die Verknüpfung selbst liegt in der Fremd-Id-Tabelle)"

            let entryId2 = newEntryId ()
            Expect.throws
                (fun () -> apply None (eventOn entryId2 YnabMirror (EntryLinkedToYnab { YnabTransactionId = "ynab-16" })) |> ignore)
                "EntryLinkedToYnab ohne vorangehende Entstehung ist ein kaputtes Log"

        testCase "EntryTransferCounterpartObservedInYnab setzt TransferEntryId, alle uebrigen Felder unveraendert" <| fun () ->
            // AC2 (ledger-t7v2q).
            let entryId = newEntryId ()
            let counterpartId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-transfer-a" None))
            let linked =
                apply
                    (Some before)
                    (eventOn
                        entryId
                        YnabMirror
                        (EntryTransferCounterpartObservedInYnab
                            { CounterpartEntryId = counterpartId; CounterpartYnabTransactionId = "ynab-transfer-b" }))

            Expect.equal linked.TransferEntryId (Some counterpartId) "TransferEntryId zeigt auf die Gegenbuchung"
            Expect.equal
                { linked with TransferEntryId = before.TransferEntryId }
                before
                "alle uebrigen Felder bleiben unveraendert (Record-Gleichheit prueft jedes Feld)"

        // ledger-h4nxz (ADR 0046): Split-Zeilen-Übertrag, Verknüpfung je Subtransaction-Id.
        testCase "EntrySplitTransferCounterpartObservedInYnab fügt einen Schlüssel ein, alle übrigen Felder unverändert" <| fun () ->
            let entryId = newEntryId ()
            let counterpartId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-h4n-1" None))
            let linked = apply (Some before) (splitLinkEvent entryId "sub-h4n-a" counterpartId)

            Expect.equal
                linked.SplitTransferCounterparts
                (Map.ofList [ "sub-h4n-a", counterpartId ])
                "die Gegenbuchung steht unter der Subtransaction-Id"
            Expect.equal
                { linked with SplitTransferCounterparts = before.SplitTransferCounterparts }
                before
                "alle übrigen Felder bleiben unverändert, auch TransferEntryId"

        testCase "EntrySplitTransferCounterpartObservedInYnab überschreibt denselben Schlüssel, ohne zu werfen" <| fun () ->
            let entryId = newEntryId ()
            let first = newEntryId ()
            let second = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-h4n-2" None))
            let state =
                apply (Some before) (splitLinkEvent entryId "sub-h4n-a" first)
                |> Some
                |> fun s -> apply s (splitLinkEvent entryId "sub-h4n-a" second)

            Expect.equal
                state.SplitTransferCounterparts
                (Map.ofList [ "sub-h4n-a", second ])
                "das letzte Ereignis gewinnt je Schlüssel"

        testCase "EntrySplitTransferCounterpartObservedInYnab lässt eine zweite Split-Zeile derselben Buchung unberührt" <| fun () ->
            let entryId = newEntryId ()
            let first = newEntryId ()
            let second = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-h4n-3" None))
            let state =
                apply (Some before) (splitLinkEvent entryId "sub-h4n-a" first)
                |> Some
                |> fun s -> apply s (splitLinkEvent entryId "sub-h4n-b" second)

            Expect.equal
                state.SplitTransferCounterparts
                (Map.ofList [ "sub-h4n-a", first; "sub-h4n-b", second ])
                "beide Zeilen sind verknüpft (0..n)"

        testCase "EntrySplitTransferCounterpartObservedInYnab entfernt den alten Schlüssel bei bereits verknüpfter Gegenbuchung" <| fun () ->
            // YNAB legt die Split-Zeile neu an (neue Subtransaction-Id), dieselbe Gegenbuchung.
            let entryId = newEntryId ()
            let counterpartId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-h4n-4" None))
            let state =
                apply (Some before) (splitLinkEvent entryId "sub-h4n-alt" counterpartId)
                |> Some
                |> fun s -> apply s (splitLinkEvent entryId "sub-h4n-neu" counterpartId)

            Expect.equal
                state.SplitTransferCounterparts
                (Map.ofList [ "sub-h4n-neu", counterpartId ])
                "eine Gegenbuchung gehört zu höchstens einer Split-Zeile"

        testCase "EntrySplitTransferCounterpartObservedInYnab wirft bei Selbstverknüpfung und ohne Erstbeobachtung" <| fun () ->
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-h4n-5" None))
            Expect.throws
                (fun () -> apply (Some before) (splitLinkEvent entryId "sub-h4n-a" entryId) |> ignore)
                "eine Buchung darf sich nicht selbst als Gegenseite einer Split-Zeile verknüpfen"

            let unknownId = newEntryId ()
            Expect.throws
                (fun () -> apply None (splitLinkEvent unknownId "sub-h4n-a" (newEntryId ())) |> ignore)
                "ohne vorangehende Erstbeobachtung ist das Log kaputt"

        testCase "EntryTransferCounterpartObservedInYnab wirft bei Selbstverknuepfung und ohne vorangehende Erstbeobachtung" <| fun () ->
            // AC3.
            let entryId = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-transfer-self" None))
            Expect.throws
                (fun () ->
                    apply
                        (Some before)
                        (eventOn
                            entryId
                            YnabMirror
                            (EntryTransferCounterpartObservedInYnab
                                { CounterpartEntryId = entryId; CounterpartYnabTransactionId = "ynab-transfer-self" }))
                    |> ignore)
                "eine Buchung darf sich nicht selbst als Uebertrags-Gegenseite verknuepfen"

            let unknownId = newEntryId ()
            Expect.throws
                (fun () ->
                    apply
                        None
                        (eventOn
                            unknownId
                            YnabMirror
                            (EntryTransferCounterpartObservedInYnab
                                { CounterpartEntryId = newEntryId (); CounterpartYnabTransactionId = "ynab-transfer-unbekannt" }))
                    |> ignore)
                "ohne vorangehende Erstbeobachtung ist das Log kaputt"

        testCase "ein zweites EntryTransferCounterpartObservedInYnab mit anderer Gegenbuchung ueberschreibt TransferEntryId, ohne zu werfen" <| fun () ->
            // AC4: YNAB kann einen Uebertrag aufheben und neu verbinden, das letzte
            // Ereignis gewinnt.
            let entryId = newEntryId ()
            let counterpartB = newEntryId ()
            let counterpartC = newEntryId ()
            let before = apply None (observedEvent entryId (observedPayload "ynab-transfer-overwrite" None))
            let firstLink =
                apply
                    (Some before)
                    (eventOn
                        entryId
                        YnabMirror
                        (EntryTransferCounterpartObservedInYnab
                            { CounterpartEntryId = counterpartB; CounterpartYnabTransactionId = "ynab-transfer-b" }))
            let secondLink =
                apply
                    (Some firstLink)
                    (eventOn
                        entryId
                        YnabMirror
                        (EntryTransferCounterpartObservedInYnab
                            { CounterpartEntryId = counterpartC; CounterpartYnabTransactionId = "ynab-transfer-c" }))

            Expect.equal
                secondLink.TransferEntryId
                (Some counterpartC)
                "die neue Gegenbuchung gewinnt, kein Wurf trotz abweichender bestehender Verknuepfung"

        testCase "zwei Entstehungs-Ereignisse auf derselben Buchung schlagen fehl" <| fun () ->
            let creationBodies () = [
                EntryObservedInYnab (observedPayload "ynab-dup" None)
                EntryImportedFromComdirect (importedFromComdirectPayload "import-dup" "comdirect-dup")
                // ledger-jebte: das vierte Entstehungs-Ereignis, gepaart mit jedem anderen und mit sich selbst.
                EntryImportedFromIng {
                    AccountId = testAccountId
                    ImportId = "ING:0123456789abcdef0123456789ab"
                    Date = DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -17.40m
                    Payee = Some "dm"
                    Memo = None
                    Cleared = Uncleared
                    Approved = false
                }
                CashExpenseAdded cashExpenseAddedPayload
            ]

            for firstBody in creationBodies () do
                for secondBody in creationBodies () do
                    let entryId = newEntryId ()
                    let first = apply None (eventOn entryId UserInBb firstBody)
                    Expect.throws
                        (fun () -> apply (Some first) (eventOn entryId UserInBb secondBody) |> ignore)
                        $"ein zweites Entstehungs-Ereignis ({eventTypeName firstBody} gefolgt von {eventTypeName secondBody}) darf nicht durchgehen"

        testCase "replay faltet eine ganze Historie" <| fun () ->
            let entryId = newEntryId ()
            let history = [
                observedEvent entryId (observedPayload "ynab-6" None)
                eventOn entryId YnabMirror categorizationChange
                eventOn entryId YnabMirror clearedChange
                eventOn entryId YnabMirror EntryDeletionObservedInYnab
            ]
            match replay history with
            | None -> failtest "Historie ergab keinen Zustand"
            | Some entry ->
                Expect.equal entry.Splits splitLines "Splits aus dem zweiten Ereignis"
                Expect.equal entry.Cleared Cleared "Cleared aus dem dritten Ereignis"
                Expect.isTrue entry.Removal.IsSome "Loeschung aus dem vierten Ereignis"

        testCase "jedes Ereignis traegt Typname und Schema-Version" <| fun () ->
            let bodies = [
                EntryObservedInYnab (observedPayload "ynab-7" None)
                detailsChange
                categorizationChange
                clearedChange
                approvalChange
                flagChange
                EntryTransferCounterpartObservedInYnab
                    { CounterpartEntryId = newEntryId (); CounterpartYnabTransactionId = "ynab-7-transfer-gegen" }
                EntrySplitTransferCounterpartObservedInYnab
                    { YnabSubtransactionId = "sub-h4n-7"
                      CounterpartEntryId = newEntryId ()
                      CounterpartYnabTransactionId = "ynab-7-split-gegen"
                      SplitAmount = { Amount = -100.00m; Currency = "EUR" } }
                EntryDeletionObservedInYnab
                EntryImportedFromComdirect (importedFromComdirectPayload "import-7" "comdirect-7")
                categorizedByRule
                recategorized
                CashExpenseAdded cashExpenseAddedPayload
                EntryLinkedToYnab { YnabTransactionId = "ynab-7-linked" }
            ]
            let names = bodies |> List.map eventTypeName
            Expect.equal
                names
                [ "EntryObservedInYnab"
                  "EntryDetailsChangeObservedInYnab"
                  "EntryCategorizationChangeObservedInYnab"
                  "EntryClearedStateChangeObservedInYnab"
                  "EntryApprovalChangeObservedInYnab"
                  "EntryFlagChangeObservedInYnab"
                  "EntryTransferCounterpartObservedInYnab"
                  "EntrySplitTransferCounterpartObservedInYnab"
                  "EntryDeletionObservedInYnab"
                  "EntryImportedFromComdirect"
                  "EntryCategorizedByRule"
                  "EntryRecategorized"
                  "CashExpenseAdded"
                  "EntryLinkedToYnab" ]
                "Ereignisnamen sind fachlich, in Vergangenheitsform, kein CRUD-Naming"
            Expect.all (bodies |> List.map schemaVersion) (fun v -> v >= 1) "Schema-Version ab 1"
            Expect.equal
                (schemaVersion (EntryObservedInYnab (observedPayload "ynab-7" None)))
                3
                "EntryObservedInYnab schreibt seit ADR 0118 Schema-Version 3"
            Expect.equal
                (schemaVersion (EntryImportedFromComdirect (importedFromComdirectPayload "import-7" "comdirect-7")))
                2
                "EntryImportedFromComdirect schreibt seit ADR 0032 Schema-Version 2"
            Expect.equal
                (schemaVersion (CashExpenseAdded cashExpenseAddedPayload))
                3
                "CashExpenseAdded schreibt seit ledger-p3vq8 Schema-Version 3 (importId)"

        testCase "Payloads ueberstehen den JSON-Roundtrip verlustfrei" <| fun () ->
            let bodies = [
                EntryObservedInYnab
                    { observedPayload "ynab-8" (Some "import-8") with
                        Splits = splitLines
                        Cleared = Reconciled
                        TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000dd"))
                        TransferYnabTransactionId = Some "ynab-8-gegen" }
                detailsChange
                categorizationChange
                clearedChange
                approvalChange
                flagChange
                EntryFlagChangeObservedInYnab
                    { OldFlagColor = Some "purple"; OldFlagName = Some "Lena"; NewFlagColor = None; NewFlagName = None }
                EntryTransferCounterpartObservedInYnab
                    { CounterpartEntryId = newEntryId (); CounterpartYnabTransactionId = "ynab-8-transfer-gegen" }
                // ledger-h4nxz (ADR 0046): Codec-Roundtrip in Schema-Version 1.
                EntrySplitTransferCounterpartObservedInYnab
                    { YnabSubtransactionId = "sub-h4n-8"
                      CounterpartEntryId = newEntryId ()
                      CounterpartYnabTransactionId = "ynab-8-split-gegen"
                      SplitAmount = { Amount = -100.00m; Currency = "EUR" } }
                EntryDeletionObservedInYnab
                EntryImportedFromComdirect (importedFromComdirectPayload "import-8b" "comdirect-8b")
                categorizedByRule
                EntryCategorizedByRule { RuleName = "mit Splits"; Category = None; Splits = splitLines; PayeeOverride = Some "Override" }
                recategorized
                CashExpenseAdded cashExpenseAddedPayload
                CashExpenseAdded { cashExpenseAddedPayload with Category = Some categoryHaushalt }
                EntryLinkedToYnab { YnabTransactionId = "ynab-8-linked" }
            ]
            for body in bodies do
                let json = encodePayload body
                match decodePayload noYnabAccountResolution (eventTypeName body) (schemaVersion body) json with
                | Ok decoded -> Expect.equal decoded body $"Roundtrip von {eventTypeName body}"
                | Error e -> failtest $"Roundtrip von {eventTypeName body} fehlgeschlagen: {e}"

        testCase "unbekannter Ereignistyp wird nicht geraten" <| fun () ->
            match decodePayload noYnabAccountResolution "EntryTeleportedToMars" 1 "{}" with
            | Ok _ -> failtest "unbekannter Typ darf nicht stillschweigend gelesen werden"
            | Error _ -> ()

        // ============================================
        // Kategoriegruppe im Lesepfad, nicht im Ereignis-Log (ADR 0039, ledger-h6ptn):
        // `CategoryRef` bleibt unverändert, es gibt keine Migration. Diese beiden
        // Tests halten genau das fest, statt es nur zu behaupten.
        // ============================================

        testCase "Codec.encodeCategory trägt genau categoryId und categoryName, keine Gruppe (ADR 0039)" <| fun () ->
            let json : string = Thoth.Json.Net.Encode.toString 0 (Codec.encodeCategory (category "Lebensmittel"))
            use doc = System.Text.Json.JsonDocument.Parse(json)
            let keys =
                doc.RootElement.EnumerateObject()
                |> Seq.map (fun p -> p.Name)
                |> Set.ofSeq
            Expect.equal
                keys
                (Set.ofList [ "categoryId"; "categoryName" ])
                "CategoryRef darf im Log nur Id und Name tragen, keine Gruppe (ADR 0039, Punkt 1)"

        testCase "EntryObservedInYnab mit Kategorie bleibt in Schema-Version 1 und 2 lesbar (ADR 0039)" <| fun () ->
            // Tritt an die Stelle des ursprünglich geforderten Migrations-Kriteriums:
            // es gibt keine Migration, weil das Ereignisformat unverändert bleibt.
            let v1Json =
                """{"accountId":"0195c000-0000-7000-8000-000000000001","ynabTransactionId":"ynab-v1-cat","importId":null,"date":"2026-01-15T00:00:00.0000000Z","amount":{"amount":-42.5,"currency":"EUR"},"payee":"Rewe","memo":null,"category":{"categoryId":"0195c000-0000-7000-8000-0000000000aa","categoryName":"Lebensmittel"},"splits":[],"cleared":"Uncleared","transferAccountId":null,"transferYnabTransactionId":null}"""

            match decodePayload noYnabAccountResolution "EntryObservedInYnab" 1 v1Json with
            | Ok (EntryObservedInYnab p) ->
                Expect.equal
                    (p.Category |> Option.map (fun c -> c.CategoryName))
                    (Some "Lebensmittel")
                    "Version 1 mit Kategorie bleibt lesbar, unverändert durch dieses Item"
            | other -> failtestf "Version 1 mit Kategorie sollte lesbar sein, war %A" other

            let v2Json = encodePayload (EntryObservedInYnab (observedPayload "ynab-v2-cat" None))
            match decodePayload noYnabAccountResolution "EntryObservedInYnab" 2 v2Json with
            | Ok (EntryObservedInYnab p) ->
                Expect.equal
                    (p.Category |> Option.map (fun c -> c.CategoryName))
                    (Some "Lebensmittel")
                    "Version 2 mit Kategorie bleibt lesbar, unverändert durch dieses Item"
            | other -> failtestf "Version 2 mit Kategorie sollte lesbar sein, war %A" other

        // ============================================
        // Schema-Version 1 -> 2 (ADR 0032, ledger-kdnnz): kein Nachholen für den
        // Bestand, gespeicherte Ereignisse ohne die neuen Felder gelten als
        // genehmigt, ohne Flag.
        // ============================================

        testCase "EntryObservedInYnab in Schema-Version 1 dekodiert zu Approved = true, ohne Flag" <| fun () ->
            // AC3: Regressionstest gegen eine tatsächlich vor ADR 0032 gespeicherte
            // Payload, handgeschrieben ohne approved/flagColor/flagName.
            let v1Json =
                """{"accountId":"0195c000-0000-7000-8000-000000000001","ynabTransactionId":"ynab-v1","importId":null,"date":"2026-01-15T00:00:00.0000000Z","amount":{"amount":-42.5,"currency":"EUR"},"payee":"Rewe","memo":null,"category":null,"splits":[],"cleared":"Uncleared","transferAccountId":null,"transferYnabTransactionId":null}"""

            match decodePayload noYnabAccountResolution "EntryObservedInYnab" 1 v1Json with
            | Ok (EntryObservedInYnab payload) ->
                Expect.isTrue payload.Approved "Bestand ohne das Feld gilt als genehmigt"
                Expect.isNone payload.FlagColor "kein Flag im Bestand"
                Expect.isNone payload.FlagName "kein Flag im Bestand"
                Expect.equal payload.YnabTransactionId "ynab-v1" "die restlichen Felder bleiben unverändert"
                Expect.equal payload.Cleared Uncleared "Cleared aus der Version 1"
            | other -> failtestf "EntryObservedInYnab in Version 1 sollte lesbar sein, war %A" other

        testCase "EntryImportedFromComdirect in Schema-Version 1 dekodiert zu Approved = true" <| fun () ->
            // AC4: eine alte BB-Buchung fällt nicht in "Zu prüfen".
            let v1Json =
                """{"accountId":"0195c000-0000-7000-8000-000000000001","importId":"import-v1","comdirectReference":"comdirect-v1","date":"2026-02-01T00:00:00.0000000Z","amount":{"amount":-17.4,"currency":"EUR"},"payee":"dm","memo":null,"cleared":"Uncleared"}"""

            match decodePayload noYnabAccountResolution "EntryImportedFromComdirect" 1 v1Json with
            | Ok (EntryImportedFromComdirect payload) ->
                Expect.isTrue payload.Approved "Bestand ohne das Feld gilt als genehmigt"
            | other -> failtestf "EntryImportedFromComdirect in Version 1 sollte lesbar sein, war %A" other

        testCase "CashExpenseAdded in Schema-Version 1 dekodiert zu Approved = true" <| fun () ->
            // AC4.
            let v1Json =
                """{"accountId":"0195c000-0000-7000-8000-000000000001","date":"2026-02-05T00:00:00.0000000Z","amount":{"amount":-8.0,"currency":"EUR"},"payee":"Baecker","memo":null,"category":null,"cleared":"Uncleared"}"""

            match decodePayload noYnabAccountResolution "CashExpenseAdded" 1 v1Json with
            | Ok (CashExpenseAdded payload) ->
                Expect.isTrue payload.Approved "Bestand ohne das Feld gilt als genehmigt"
            | other -> failtestf "CashExpenseAdded in Version 1 sollte lesbar sein, war %A" other

        testCase "CashExpenseAdded in Schema-Version 2 dekodiert ohne import_id" <| fun () ->
            // ledger-p3vq8: Buchungen vor der festen import_id bleiben lesbar und pushen ohne sie.
            let v2Json =
                """{"accountId":"0195c000-0000-7000-8000-000000000001","date":"2026-02-05T00:00:00.0000000Z","amount":{"amount":-8.0,"currency":"EUR"},"payee":"Baecker","memo":null,"category":null,"cleared":"Uncleared","approved":false}"""

            match decodePayload noYnabAccountResolution "CashExpenseAdded" 2 v2Json with
            | Ok (CashExpenseAdded payload) ->
                Expect.isNone payload.ImportId "ohne import_id"
                Expect.isFalse payload.Approved "approved wie gespeichert"
            | other -> failtestf "CashExpenseAdded in Version 2 sollte lesbar sein, war %A" other

        testCase "CashExpenseAdded mit import_id übersteht den Roundtrip und stiftet die ImportId-Verknüpfung" <| fun () ->
            // ledger-p3vq8: über diese Verknüpfung findet der Spiegel die YNAB-Buchung.
            let entryId = newEntryId ()
            let body = CashExpenseAdded { cashExpenseAddedPayload with ImportId = Some "BB:p3vq8" }
            Expect.equal (decodePayload noYnabAccountResolution "CashExpenseAdded" 3 (encodePayload body)) (Ok body) "Roundtrip"
            Expect.equal
                (linksFrom (eventOn entryId QuickAdd body))
                [ { EntryId = entryId; System = ImportIdSystem; Value = "BB:p3vq8" } ]
                "ImportId-Verknüpfung"
            Expect.isEmpty (linksFrom (eventOn entryId QuickAdd (CashExpenseAdded cashExpenseAddedPayload))) "ohne import_id keine"

        testCase "Neu geschriebene Entstehungs-Ereignisse tragen ihre Schema-Version" <| fun () ->
            // AC5: eine neue Comdirect- oder Quick-Add-Buchung hat Approved = false.
            let comdirect = EntryImportedFromComdirect (importedFromComdirectPayload "import-neu" "comdirect-neu")
            let cash = CashExpenseAdded cashExpenseAddedPayload
            Expect.equal (schemaVersion comdirect) 2 "EntryImportedFromComdirect schreibt Version 2"
            Expect.equal (schemaVersion cash) 3 "CashExpenseAdded schreibt Version 3"
            match comdirect, cash with
            | EntryImportedFromComdirect p1, CashExpenseAdded p2 ->
                Expect.isFalse p1.Approved "der Push sendet kein approved"
                Expect.isFalse p2.Approved "Quick Add sendet kein approved"
            | _ -> failtest "unerwartete Form"

        testCase "Erstbeobachtung stiftet die Fremd-Id-Verknuepfungen" <| fun () ->
            let entryId = newEntryId ()
            let links = linksFrom (observedEvent entryId (observedPayload "ynab-9" (Some "import-9")))
            Expect.equal (links |> List.map (fun l -> l.System, l.Value))
                [ YnabSystem, "ynab-9"; ImportIdSystem, "import-9" ]
                "YNAB-Id und ImportId als Verknuepfungen"

        testCase "Comdirect-Import stiftet ImportId- und Comdirect-Verknuepfung" <| fun () ->
            let entryId = newEntryId ()
            let links =
                linksFrom (eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload "import-17" "comdirect-17")))
            Expect.equal (links |> List.map (fun l -> l.System, l.Value))
                [ ImportIdSystem, "import-17"; ComdirectSystem, "comdirect-17" ]
                "ImportId und Comdirect-Reference als Verknuepfungen, keine YNAB-Id vor dem Push"

        testCase "EntryLinkedToYnab stiftet die YNAB-Verknuepfung" <| fun () ->
            let entryId = newEntryId ()
            let links = linksFrom (eventOn entryId ComdirectImport (EntryLinkedToYnab { YnabTransactionId = "ynab-18" }))
            Expect.equal (links |> List.map (fun l -> l.System, l.Value)) [ YnabSystem, "ynab-18" ] "YNAB-Id als Verknuepfung"

        testCase "CashExpenseAdded stiftet keine Fremd-Id-Verknuepfung" <| fun () ->
            let entryId = newEntryId ()
            let links = linksFrom (eventOn entryId QuickAdd (CashExpenseAdded cashExpenseAddedPayload))
            Expect.isEmpty links "Quick Add hat keine ImportId (ADR 0004), Verknuepfung folgt erst mit EntryLinkedToYnab"

        testCase "Actor ueberlebt die Persistenzform" <| fun () ->
            let ruleId = RuleId (Guid.NewGuid())
            let actors =
                [ YnabMirror; ComdirectImport; IngImport; Rule ruleId; UserInBb; QuickAdd; OrderIdMatch "order-42" ]
            for actor in actors do
                let kind, rule = actorToColumns actor
                match actorFromColumns kind rule with
                | Ok back -> Expect.equal back actor "Actor-Roundtrip"
                | Error e -> failtest e
    ]

// ============================================
// splitCategoryIds: Ableitung der Split-Zeilen-Kategorien (ADR 0038, ledger-xk9wq)
// ============================================

[<Tests>]
let splitCategoryIdsTests =
    testList "Ledger Domain (splitCategoryIds)" [

        testCase "AC8: zwei Split-Zeilen derselben Kategorie liefern genau einen Eintrag" <| fun () ->
            let catA = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000aa")
            let entry = {
                Id = newEntryId ()
                AccountId = testAccountId
                Date = DateTime(2026, 5, 1)
                Amount = eur -10.00m
                Payee = None
                Memo = None
                Category = None
                Splits = [
                    { Target = ToCategory (catA, "Kategorie A"); Amount = eur -6.00m; Memo = None }
                    { Target = ToCategory (catA, "Kategorie A"); Amount = eur -4.00m; Memo = None }
                ]
                Cleared = Uncleared
                TransferEntryId = None
                TransferAccountId = None
                SplitTransferCounterparts = Map.empty
                Removal = None
                Approved = true
                FlagColor = None
                FlagName = None
                ReviewMarkWriteBackFailure = None
                CategorizationWriteBackFailure = None
                FlagWriteBackFailure = None
                MemoWriteBackFailure = None
                AmountWriteBackFailure = None
                PayeeWriteBackFailure = None
                LinkedToYnab = false
                PushToYnabFailure = None
                PayeeBeforeTransfer = None
                PossibleDuplicate = None; PendingReplacement = None; MergedIntoEntryId = None; AwaitsCounterpartLink = false
            }
            let (YnabCategoryId rawA) = catA
            Expect.equal (splitCategoryIds entry) [ rawA ] "Zwei Zeilen derselben Kategorie ergeben genau einen Eintrag, kein Duplikat"

        testCase "AC8: eine Buchung, deren Zeilen ausschließlich ToTransfer/Uncategorized sind, liefert eine leere Liste" <| fun () ->
            let entry = {
                Id = newEntryId ()
                AccountId = testAccountId
                Date = DateTime(2026, 5, 1)
                Amount = eur -10.00m
                Payee = None
                Memo = None
                Category = None
                Splits = [
                    { Target = ToTransfer (YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000cc"), "Bar")
                      Amount = eur -6.00m
                      Memo = None }
                    { Target = Uncategorized; Amount = eur -4.00m; Memo = None }
                ]
                Cleared = Uncleared
                TransferEntryId = None
                TransferAccountId = None
                SplitTransferCounterparts = Map.empty
                Removal = None
                Approved = true
                FlagColor = None
                FlagName = None
                ReviewMarkWriteBackFailure = None
                CategorizationWriteBackFailure = None
                FlagWriteBackFailure = None
                MemoWriteBackFailure = None
                AmountWriteBackFailure = None
                PayeeWriteBackFailure = None
                LinkedToYnab = false
                PushToYnabFailure = None
                PayeeBeforeTransfer = None
                PossibleDuplicate = None; PendingReplacement = None; MergedIntoEntryId = None; AwaitsCounterpartLink = false
            }
            Expect.equal (splitCategoryIds entry) [] "ToTransfer und Uncategorized sind keine Kategorie, der Kategorie-Filter findet eine solche Buchung nicht"

        testCase "Eine Buchung ohne Splits liefert eine leere Liste" <| fun () ->
            let entry = {
                Id = newEntryId ()
                AccountId = testAccountId
                Date = DateTime(2026, 5, 1)
                Amount = eur -10.00m
                Payee = None
                Memo = None
                Category = Some (category "Lebensmittel")
                Splits = []
                Cleared = Uncleared
                TransferEntryId = None
                TransferAccountId = None
                SplitTransferCounterparts = Map.empty
                Removal = None
                Approved = true
                FlagColor = None
                FlagName = None
                ReviewMarkWriteBackFailure = None
                CategorizationWriteBackFailure = None
                FlagWriteBackFailure = None
                MemoWriteBackFailure = None
                AmountWriteBackFailure = None
                PayeeWriteBackFailure = None
                LinkedToYnab = false
                PushToYnabFailure = None
                PayeeBeforeTransfer = None
                PossibleDuplicate = None; PendingReplacement = None; MergedIntoEntryId = None; AwaitsCounterpartLink = false
            }
            Expect.equal (splitCategoryIds entry) [] "Ohne Splits gibt es keine Split-Zeilen-Kategorie, unabhängig von der einfachen Kategorie"

        testCase "Mehrere verschiedene Kategorien in Split-Zeilen liefern alle, je einmal" <| fun () ->
            let catA = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000aa")
            let catB = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000000bb")
            let entry = {
                Id = newEntryId ()
                AccountId = testAccountId
                Date = DateTime(2026, 5, 1)
                Amount = eur -10.00m
                Payee = None
                Memo = None
                Category = None
                Splits = [
                    { Target = ToCategory (catA, "Kategorie A"); Amount = eur -6.00m; Memo = None }
                    { Target = ToCategory (catB, "Kategorie B"); Amount = eur -4.00m; Memo = None }
                ]
                Cleared = Uncleared
                TransferEntryId = None
                TransferAccountId = None
                SplitTransferCounterparts = Map.empty
                Removal = None
                Approved = true
                FlagColor = None
                FlagName = None
                ReviewMarkWriteBackFailure = None
                CategorizationWriteBackFailure = None
                FlagWriteBackFailure = None
                MemoWriteBackFailure = None
                AmountWriteBackFailure = None
                PayeeWriteBackFailure = None
                LinkedToYnab = false
                PushToYnabFailure = None
                PayeeBeforeTransfer = None
                PossibleDuplicate = None; PendingReplacement = None; MergedIntoEntryId = None; AwaitsCounterpartLink = false
            }
            let (YnabCategoryId rawA) = catA
            let (YnabCategoryId rawB) = catB
            Expect.equal (List.sort (splitCategoryIds entry)) (List.sort [ rawA; rawB ]) "Beide verschiedenen Kategorien kommen vor, je einmal"
    ]

// ============================================
// Import-Push: Kassenbuch-Ereignisse aus Comdirect-Buchung und Review-Spur bauen
// (ADR 0021, ledger-qvt84, reine Faltung)
// ============================================

[<Tests>]
let recordImportPushTests =
    testList "Ledger Domain (recordImportPush)" [

        testCase "ohne Review-Spur entsteht nur die Comdirect-Buchung" <| fun () ->
            let entryId = newEntryId ()
            let pushedAt = DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc)
            let events =
                recordImportPush noResolveCategoryName {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-1"
                    Origin = FromComdirect "comdirect-1"
                    Date = DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -17.40m
                    Payee = Some "dm"
                    RawPayee = Some "dm"
                    Memo = None
                    PushedAt = pushedAt
                    ReviewSteps = []
                    LenaFlagColor = None
                }

            Expect.equal
                (events |> List.map (fun e -> eventTypeName e.Body))
                [ "EntryImportedFromComdirect" ]
                "nur die Entstehung, keine Review-Spur"
            Expect.equal events.Head.Actor ComdirectImport "Herkunft Comdirect-Import"
            Expect.equal events.Head.OccurredAt pushedAt "Zeitpunkt ist der Push-Zeitpunkt"

        testCase "Regel-Schritt und Korrektur behalten ihre eigenen Zeitpunkte aus der Review-Spur" <| fun () ->
            let entryId = newEntryId ()
            let ruleAt = DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc)
            let userAt = DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc)
            let pushedAt = DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc)
            let ruleId = RuleId (Guid.NewGuid())

            let ruleStep : ReviewStep = {
                At = ruleAt
                By = ByRule (ruleId, "dm -> Drogerie")
                Category = Some categoryDrogerie.CategoryId
                CategoryName = Some categoryDrogerie.CategoryName
                Splits = None
                PayeeOverride = None
            }
            let userStep : ReviewStep = {
                At = userAt
                By = ByUser
                Category = Some categoryHaushalt.CategoryId
                CategoryName = Some categoryHaushalt.CategoryName
                Splits = None
                PayeeOverride = None
            }

            let events =
                recordImportPush noResolveCategoryName {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-2"
                    Origin = FromComdirect "comdirect-2"
                    Date = DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -17.40m
                    Payee = Some "dm"
                    RawPayee = Some "dm"
                    Memo = None
                    PushedAt = pushedAt
                    ReviewSteps = [ ruleStep; userStep ]
                    LenaFlagColor = None
                }

            Expect.equal
                (events |> List.map (fun e -> eventTypeName e.Body))
                [ "EntryImportedFromComdirect"; "EntryCategorizedByRule"; "EntryRecategorized" ]
                "Entstehung, dann Regel, dann Korrektur, in dieser Reihenfolge"
            Expect.equal
                (events |> List.map (fun e -> e.Actor))
                [ ComdirectImport; Rule ruleId; UserInBb ]
                "Herkunft je Ereignis"
            Expect.equal
                (events |> List.map (fun e -> e.OccurredAt))
                [ pushedAt; ruleAt; userAt ]
                "jeder Review-Schritt behält seinen eigenen Zeitpunkt, nicht den Push-Zeitpunkt"

            match events.[1].Body with
            | EntryCategorizedByRule p ->
                Expect.equal p.RuleName "dm -> Drogerie" "RuleName kommt direkt aus dem Schritt, kein Nachschlagen"
                Expect.equal p.Category (Some categoryDrogerie) "Kategorie aus dem Schritt"
            | other -> failtest $"erwartete EntryCategorizedByRule, war {other}"

            match events.[2].Body with
            | EntryRecategorized p ->
                Expect.equal p.OldCategory (Some categoryDrogerie) "OldCategory ist der Stand des vorherigen Schritts"
                Expect.equal p.NewCategory (Some categoryHaushalt) "NewCategory aus dem Schritt"
                Expect.equal p.NewPayee (Some "dm") "kein PayeeOverride im Schritt: der bisherige Payee bleibt erhalten"
            | other -> failtest $"erwartete EntryRecategorized, war {other}"

        testCase "Order-ID-Abgleich erzeugt EntryRecategorized mit Actor OrderIdMatch" <| fun () ->
            let entryId = newEntryId ()
            let at = DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc)
            let orderIdStep : ReviewStep = {
                At = at
                By = ByOrderIdMatch "order-42"
                Category = Some categoryHaushalt.CategoryId
                CategoryName = Some categoryHaushalt.CategoryName
                Splits = None
                PayeeOverride = None
            }

            let events =
                recordImportPush noResolveCategoryName {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-3"
                    Origin = FromComdirect "comdirect-3"
                    Date = DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -25.00m
                    Payee = Some "Amazon"
                    RawPayee = Some "Amazon"
                    Memo = None
                    PushedAt = DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc)
                    ReviewSteps = [ orderIdStep ]
                    LenaFlagColor = None
                }

            Expect.equal
                (events |> List.map (fun e -> eventTypeName e.Body))
                [ "EntryImportedFromComdirect"; "EntryRecategorized" ]
                "Order-ID-Abgleich ist ein Recategorized-Ereignis mit eigenem Urheber"
            Expect.equal events.[1].Actor (OrderIdMatch "order-42")
                "Actor trägt die Bestell-Id, weder Regel noch Roman für DIESE Buchung"

        // ============================================
        // Vier Randfälle, in denen das Kassenbuch-Ereignis beim Push nicht dem
        // tatsächlichen YNAB-Request entsprach (ledger-jkb0f)
        // ============================================

        testCase "Regel setzt Payee-Override, Roman entfernt ihn: NewPayee fällt auf den rohen Bank-Payee zurück, nicht auf den entfernten Override" <| fun () ->
            let entryId = newEntryId ()
            let ruleAt = DateTime(2026, 3, 3, 8, 0, 0, DateTimeKind.Utc)
            let userAt = DateTime(2026, 3, 3, 9, 0, 0, DateTimeKind.Utc)
            let ruleStep : ReviewStep = {
                At = ruleAt
                By = ByRule (RuleId (Guid.NewGuid()), "dm -> Drogerie mit Override")
                Category = Some categoryDrogerie.CategoryId
                CategoryName = Some categoryDrogerie.CategoryName
                Splits = None
                PayeeOverride = Some "dm Drogeriemarkt"
            }
            let removeOverrideStep : ReviewStep = {
                At = userAt
                By = ByUser
                Category = Some categoryDrogerie.CategoryId
                CategoryName = Some categoryDrogerie.CategoryName
                Splits = None
                PayeeOverride = None
            }

            let events =
                recordImportPush noResolveCategoryName {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-payee-override"
                    Origin = FromComdirect "comdirect-payee-override"
                    Date = DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -12.00m
                    // Wie tatsächlich gesendet: der Override war beim Push noch aktiv.
                    Payee = Some "dm Drogeriemarkt"
                    RawPayee = Some "dm"
                    Memo = None
                    PushedAt = DateTime(2026, 3, 3, 10, 0, 0, DateTimeKind.Utc)
                    ReviewSteps = [ ruleStep; removeOverrideStep ]
                    LenaFlagColor = None
                }

            match events |> List.tryFind (fun e -> eventTypeName e.Body = "EntryRecategorized") with
            | Some { Body = EntryRecategorized p } ->
                Expect.equal
                    p.NewPayee
                    (Some "dm")
                    "NewPayee entspricht dem rohen Bank-Payee nach Entfernen des Overrides, nicht dem alten Override"
            | other -> failtest $"erwartete EntryRecategorized, war {other}"

        testCase "kein Bank-Payee und kein Override: NewPayee entspricht genau dem PayeeName, den YnabClient tatsächlich sendet (Unknown), nicht None" <| fun () ->
            // Verifier-Fund, Iteration 1: `YnabClient.buildTransactionRequest` fällt bei
            // fehlendem Bank-Payee auf den festen Text "Unknown" zurück
            // (`Server.PayeeFormatting.resolvePayeeName`); ein Review-Schritt ohne
            // Override darf im Kassenbuch-Ereignis nicht `NewPayee = None` schreiben,
            // sonst sieht der nächste Spiegel-Lauf "Unknown" gegen None und meldet
            // fälschlich eine Änderung in YNAB.
            let entryId = newEntryId ()
            let step : ReviewStep = {
                At = DateTime(2026, 3, 6, 8, 0, 0, DateTimeKind.Utc)
                By = ByUser
                Category = Some categoryDrogerie.CategoryId
                CategoryName = Some categoryDrogerie.CategoryName
                Splits = None
                PayeeOverride = None
            }

            let events =
                recordImportPush noResolveCategoryName {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-no-payee"
                    Origin = FromComdirect "comdirect-no-payee"
                    Date = DateTime(2026, 3, 6, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -3.50m
                    // Wie tatsächlich gesendet: kein Override aktiv, kein Bank-Payee
                    // bekannt, `buildTransactionRequest` sendet also "Unknown".
                    Payee = Some (Server.PayeeFormatting.resolvePayeeName None None)
                    RawPayee = None
                    Memo = None
                    PushedAt = DateTime(2026, 3, 6, 10, 0, 0, DateTimeKind.Utc)
                    ReviewSteps = [ step ]
                    LenaFlagColor = None
                }

            let expectedPayeeName = Server.PayeeFormatting.resolvePayeeName step.PayeeOverride None

            match events |> List.tryFind (fun e -> eventTypeName e.Body = "EntryRecategorized") with
            | Some { Body = EntryRecategorized p } ->
                Expect.equal
                    p.NewPayee
                    (Some expectedPayeeName)
                    "NewPayee entspricht genau dem PayeeName, den YnabClient tatsächlich sendet"
            | other -> failtest $"erwartete EntryRecategorized, war {other}"

        testCase "ein Split-Memo über 300 Zeichen wird im Ereignis genauso gekürzt wie im tatsächlich gesendeten Request" <| fun () ->
            let entryId = newEntryId ()
            let longMemo = String.replicate 40 "Supermarkt Einkauf mit sehr langer Beschreibung "
            let splitLine : TransactionSplit = {
                Target = ToCategory (categoryDrogerie.CategoryId, categoryDrogerie.CategoryName)
                Amount = eur -5.00m
                Memo = Some longMemo
            }
            let step : ReviewStep = {
                At = DateTime(2026, 3, 4, 8, 0, 0, DateTimeKind.Utc)
                By = ByUser
                Category = None
                CategoryName = None
                Splits = Some [ splitLine ]
                PayeeOverride = None
            }

            let events =
                recordImportPush noResolveCategoryName {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-split-memo"
                    Origin = FromComdirect "comdirect-split-memo"
                    Date = DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -5.00m
                    Payee = Some "Supermarkt"
                    RawPayee = Some "Supermarkt"
                    Memo = None
                    PushedAt = DateTime(2026, 3, 4, 10, 0, 0, DateTimeKind.Utc)
                    ReviewSteps = [ step ]
                    LenaFlagColor = None
                }

            match events |> List.tryFind (fun e -> eventTypeName e.Body = "EntryRecategorized") with
            | Some { Body = EntryRecategorized p } ->
                let expected = Server.MemoFormatting.truncateSplitMemo longMemo
                match p.NewSplits with
                | [ s ] ->
                    Expect.equal
                        s.Memo
                        (Some expected)
                        "das Split-Memo im Ereignis entspricht der Kürzung, die YnabClient tatsächlich sendet"
                | other -> failtest $"erwartete genau eine Split-Zeile, war {other}"
            | other -> failtest $"erwartete EntryRecategorized, war {other}"

        testCase "fehlender CategoryName im Review-Schritt (gescheiterter getCategories-Aufruf): der Resolver liefert trotzdem eine vollständige CategoryRef" <| fun () ->
            let entryId = newEntryId ()
            let catId = YnabCategoryId (Guid.NewGuid())
            let resolve (id: YnabCategoryId) = if id = catId then Some "Freizeit" else None
            let step : ReviewStep = {
                At = DateTime(2026, 3, 5, 8, 0, 0, DateTimeKind.Utc)
                By = ByUser
                Category = Some catId
                CategoryName = None
                Splits = None
                PayeeOverride = None
            }

            let events =
                recordImportPush resolve {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-missing-name"
                    Origin = FromComdirect "comdirect-missing-name"
                    Date = DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -8.00m
                    Payee = Some "Kino"
                    RawPayee = Some "Kino"
                    Memo = None
                    PushedAt = DateTime(2026, 3, 5, 10, 0, 0, DateTimeKind.Utc)
                    ReviewSteps = [ step ]
                    LenaFlagColor = None
                }

            match events |> List.tryFind (fun e -> eventTypeName e.Body = "EntryRecategorized") with
            | Some { Body = EntryRecategorized p } ->
                Expect.equal
                    p.NewCategory
                    (Some { CategoryId = catId; CategoryName = "Freizeit" })
                    "der Resolver liefert den Namen, obwohl der Review-Schritt keinen CategoryName trägt"
            | other -> failtest $"erwartete EntryRecategorized, war {other}"

        testCase "veralteter, gecachter CategoryName im Review-Schritt: der Resolver liefert den frischeren Namen" <| fun () ->
            let entryId = newEntryId ()
            let catId = YnabCategoryId (Guid.NewGuid())
            let resolve (id: YnabCategoryId) = if id = catId then Some "Freizeit (neu)" else None
            let step : ReviewStep = {
                At = DateTime(2026, 3, 6, 8, 0, 0, DateTimeKind.Utc)
                By = ByRule (RuleId (Guid.NewGuid()), "Kino -> Freizeit")
                Category = Some catId
                CategoryName = Some "Freizeit (alt, aus dem Regel-Cache)"
                Splits = None
                PayeeOverride = None
            }

            let events =
                recordImportPush resolve {
                    EntryId = entryId
                    AccountId = testAccountId
                    ImportId = "import-stale-name"
                    Origin = FromComdirect "comdirect-stale-name"
                    Date = DateTime(2026, 3, 6, 0, 0, 0, DateTimeKind.Utc)
                    Amount = eur -8.00m
                    Payee = Some "Kino"
                    RawPayee = Some "Kino"
                    Memo = None
                    PushedAt = DateTime(2026, 3, 6, 10, 0, 0, DateTimeKind.Utc)
                    ReviewSteps = [ step ]
                    LenaFlagColor = None
                }

            match events |> List.tryFind (fun e -> eventTypeName e.Body = "EntryCategorizedByRule") with
            | Some { Body = EntryCategorizedByRule p } ->
                Expect.equal
                    p.Category
                    (Some { CategoryId = catId; CategoryName = "Freizeit (neu)" })
                    "der Resolver liefert den frischeren Namen, nicht den gecachten aus dem Review-Schritt"
            | other -> failtest $"erwartete EntryCategorizedByRule, war {other}"
    ]

// ============================================
// Log und Zustand (Persistence, In-Memory-SQLite)
// ============================================

[<Tests>]
let ledgerPersistenceTests =
    // initializeLedgerSchema() läuft erst, wenn ein Testfall tatsächlich ausgeführt wird,
    // nicht schon beim Modul-Laden (ADR 0030, infra-sdad8). Idempotent (CREATE TABLE IF
    // NOT EXISTS), der wiederholte Aufruf pro Testfall kostet nur eine überflüssige Prüfung.
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: Replay über das ganze Kassenbuch-Log.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Persistence (appendAndApply)" [

        testCase "Ereignis anhaengen, Zustand lesen" <| fun () ->
            let entryId = newEntryId ()
            let payload = observedPayload $"ynab-{entryIdText entryId}" None
            appendAndApply [ observedEvent entryId payload ] |> Async.RunSynchronously

            match loadEntry entryId |> Async.RunSynchronously with
            | None -> failtest "Zustand nach dem Anhaengen nicht gefunden"
            | Some entry ->
                Expect.equal entry.Payee payload.Payee "Payee im Zustand"
                Expect.equal entry.Amount payload.Amount "Betrag im Zustand"
                Expect.equal entry.Category payload.Category "Kategorie im Zustand"
                Expect.equal entry.Date payload.Date "Datum im Zustand"

        testCase "Betraege bleiben exakt, ohne Gleitkomma-Drift" <| fun () ->
            let entryId = newEntryId ()
            let exact = 1234567.12345678m
            let payload =
                { observedPayload $"ynab-{entryIdText entryId}" None with Amount = eur exact }
            appendAndApply [ observedEvent entryId payload ] |> Async.RunSynchronously

            let entry = (loadEntry entryId |> Async.RunSynchronously).Value
            Expect.equal entry.Amount.Amount exact "Betrag exakt zurueckgelesen (kein REAL)"

        testCase "zwei Ereignisse auf eine Buchung ergeben zwei Historie-Eintraege mit steigender Nummer" <| fun () ->
            let entryId = newEntryId ()
            appendAndApply [ observedEvent entryId (observedPayload $"ynab-{entryIdText entryId}" None) ]
            |> Async.RunSynchronously
            appendAndApply [ eventOn entryId YnabMirror clearedChange ] |> Async.RunSynchronously

            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal (recorded |> List.map (fun r -> r.Sequence)) [ 1; 2 ] "laufende Nummer ab 1, steigend"
            Expect.equal
                (recorded |> List.map (fun r -> r.EventType))
                [ "EntryObservedInYnab"; "EntryClearedStateChangeObservedInYnab" ]
                "Typnamen im Log"
            Expect.equal
                (recorded |> List.map (fun r -> r.SchemaVersion))
                [ 3; 1 ]
                "EntryObservedInYnab schreibt seit ADR 0118 Schema-Version 3, Cleared-Aenderung bleibt Version 1"
            Expect.equal
                (loadEntry entryId |> Async.RunSynchronously).Value.Cleared
                Cleared
                "Zustand ist mitgezogen"

        testCase "mehrere Ereignisse in einem Aufruf falten aufeinander auf" <| fun () ->
            let entryId = newEntryId ()
            appendAndApply [
                observedEvent entryId (observedPayload $"ynab-{entryIdText entryId}" None)
                eventOn entryId YnabMirror categorizationChange
                eventOn entryId YnabMirror clearedChange
            ]
            |> Async.RunSynchronously

            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal (recorded |> List.map (fun r -> r.Sequence)) [ 1; 2; 3 ] "drei Eintraege, steigend"
            let entry = (loadEntry entryId |> Async.RunSynchronously).Value
            Expect.equal entry.Splits splitLines "letzter Stand der Splits"
            Expect.equal entry.Cleared Cleared "letzter Cleared-Status"

        testCase "Loeschung setzt das Flag, statt die Buchung zu loeschen" <| fun () ->
            let entryId = newEntryId ()
            appendAndApply [ observedEvent entryId (observedPayload $"ynab-{entryIdText entryId}" None) ]
            |> Async.RunSynchronously
            appendAndApply [ eventOn entryId YnabMirror EntryDeletionObservedInYnab ]
            |> Async.RunSynchronously

            match loadEntry entryId |> Async.RunSynchronously with
            | None -> failtest "Buchung wurde geloescht statt markiert"
            | Some entry ->
                Expect.isTrue entry.Removal.IsSome "Löschgrund gesetzt"
                Expect.equal entry.Payee (Some "Rewe") "Buchung bleibt vollstaendig lesbar"

        testCase "Actor mit RuleId ueberlebt Schreiben und Lesen" <| fun () ->
            let entryId = newEntryId ()
            let ruleId = RuleId (Guid.NewGuid())
            appendAndApply [
                { observedEvent entryId (observedPayload $"ynab-{entryIdText entryId}" None) with
                    Actor = Rule ruleId }
            ]
            |> Async.RunSynchronously

            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal (recorded |> List.map (fun r -> r.Event.Actor)) [ Rule ruleId ] "Herkunft gespeichert"

        testCase "Replay aus dem Log ergibt denselben Zustand wie die Zustandstabellen" <| fun () ->
            // Pflichtgegenprobe (ADR 0013, Punkt 6): driftet das synchron gefuehrte
            // Zustandsmodell vom Log weg, faellt es hier auf.
            let entryId = newEntryId ()
            appendAndApply [
                observedEvent entryId (observedPayload $"ynab-{entryIdText entryId}" (Some $"import-{entryIdText entryId}"))
                eventOn entryId YnabMirror detailsChange
                eventOn entryId YnabMirror categorizationChange
                eventOn entryId YnabMirror clearedChange
                // ADR 0032: die beiden neuen Beobachtungs-Ereignisse gehören mit in
                // die Pflichtgegenprobe (AC9), sonst fällt eine Drift bei Approved/
                // Flag nicht auf.
                eventOn entryId YnabMirror approvalChange
                eventOn entryId YnabMirror flagChange
            ]
            |> Async.RunSynchronously

            let byId (entries: Entry list) =
                entries |> List.sortBy (fun e -> entryIdText e.Id)

            let fromTables = loadAllEntries () |> Async.RunSynchronously |> byId
            let fromLog = replayAll () |> Async.RunSynchronously |> byId

            Expect.isNonEmpty fromTables "es gibt Buchungen zu vergleichen"
            Expect.equal fromLog fromTables "Replay und Zustandstabellen stimmen ueberein"

        testCase "Replay rekonstruiert Buchungen aus allen drei Entstehungsarten, kategorisiert und verknuepft" <| fun () ->
            // AC: der Replay-Test muss den Zustand fuer Buchungen rekonstruieren, die mit
            // jeder der drei Entstehungsarten beginnen und danach kategorisiert und
            // verknuepft werden (EntryObservedInYnab, EntryImportedFromComdirect,
            // CashExpenseAdded).
            let observedId = newEntryId ()
            let importedId = newEntryId ()
            let cashId = newEntryId ()
            let importedYnabTxId = $"ynab-linked-{entryIdText importedId}"
            let cashYnabTxId = $"ynab-linked-{entryIdText cashId}"

            appendAndApply [
                // Entstehung 1: YNAB-Beobachtung, danach in BB umkategorisiert.
                observedEvent observedId (observedPayload $"ynab-{entryIdText observedId}" None)
                eventOn observedId UserInBb recategorized

                // Entstehung 2: Comdirect-Import (kategorielos), per Regel kategorisiert,
                // dann per Push-Antwort mit YNAB verknuepft (ADR 0021).
                eventOn
                    importedId
                    ComdirectImport
                    (EntryImportedFromComdirect (importedFromComdirectPayload $"import-{entryIdText importedId}" $"comdirect-{entryIdText importedId}"))
                eventOn importedId (Rule (RuleId (Guid.NewGuid()))) categorizedByRule
                eventOn importedId ComdirectImport (EntryLinkedToYnab { YnabTransactionId = importedYnabTxId })

                // Entstehung 3: Quick Add mit sofortiger Kategorie, danach verknuepft.
                eventOn cashId QuickAdd (CashExpenseAdded { cashExpenseAddedPayload with Category = Some categoryHaushalt })
                eventOn cashId QuickAdd (EntryLinkedToYnab { YnabTransactionId = cashYnabTxId })
            ]
            |> Async.RunSynchronously

            let byId (entries: Entry list) =
                entries |> List.sortBy (fun e -> entryIdText e.Id)

            let fromTables = loadAllEntries () |> Async.RunSynchronously |> byId
            let fromLog = replayAll () |> Async.RunSynchronously |> byId
            Expect.equal fromLog fromTables "Replay und Zustandstabellen stimmen fuer alle drei Entstehungsarten ueberein"

            let imported = fromTables |> List.find (fun e -> e.Id = importedId)
            Expect.equal imported.Category (Some categoryDrogerie) "per Regel kategorisierte Comdirect-Buchung"

            let cash = fromTables |> List.find (fun e -> e.Id = cashId)
            Expect.equal cash.Category (Some categoryHaushalt) "Quick-Add-Buchung traegt ihre Kategorie"

            Expect.equal
                (findEntryByLink YnabSystem importedYnabTxId |> Async.RunSynchronously)
                (Some importedId)
                "Comdirect-Buchung ist ueber die Push-Antwort mit YNAB verknuepft"
            Expect.equal
                (findEntryByLink YnabSystem cashYnabTxId |> Async.RunSynchronously)
                (Some cashId)
                "Quick-Add-Buchung ist ueber die Push-Antwort mit YNAB verknuepft"

        testCase "Replay reproduziert die Uebertrags-Verknuepfung (TransferEntryId)" <| fun () ->
            // AC8 (ledger-t7v2q): Pflichtgegenprobe auch fuer das neue Feld.
            let entryA = newEntryId ()
            let entryB = newEntryId ()
            appendAndApply [
                observedEvent entryA (observedPayload $"ynab-{entryIdText entryA}" None)
                observedEvent entryB (observedPayload $"ynab-{entryIdText entryB}" None)
                eventOn
                    entryA
                    YnabMirror
                    (EntryTransferCounterpartObservedInYnab
                        { CounterpartEntryId = entryB; CounterpartYnabTransactionId = $"ynab-{entryIdText entryB}" })
                eventOn
                    entryB
                    YnabMirror
                    (EntryTransferCounterpartObservedInYnab
                        { CounterpartEntryId = entryA; CounterpartYnabTransactionId = $"ynab-{entryIdText entryA}" })
            ]
            |> Async.RunSynchronously

            let byId (entries: Entry list) =
                entries |> List.sortBy (fun e -> entryIdText e.Id)

            let fromTables = loadAllEntries () |> Async.RunSynchronously |> byId
            let fromLog = replayAll () |> Async.RunSynchronously |> byId
            Expect.equal fromLog fromTables "Replay reproduziert TransferEntryId wie die Zustandstabellen"

            let entryAState = fromTables |> List.find (fun e -> e.Id = entryA)
            Expect.equal entryAState.TransferEntryId (Some entryB) "TransferEntryId steht im replizierten Zustand"

        testCase "schlaegt das Zustands-Update fehl, steht auch kein Ereignis im Log" <| fun () ->
            // Ein Aenderungs-Ereignis auf eine unbekannte Buchung laesst `apply` scheitern,
            // nachdem das Ereignis bereits in die Transaktion geschrieben wurde. Der
            // Rollback muss beides zuruecknehmen (ADR 0013, Punkt 5).
            let entryId = newEntryId ()
            Expect.throws
                (fun () -> appendAndApply [ eventOn entryId YnabMirror clearedChange ] |> Async.RunSynchronously)
                "Zustands-Update muss scheitern"

            Expect.isEmpty
                (loadEventsForEntry entryId |> Async.RunSynchronously)
                "kein Ereignis im Log nach dem Rollback"
            Expect.isNone (loadEntry entryId |> Async.RunSynchronously) "kein Zustand nach dem Rollback"

        testCase "gescheiterte Fremd-Id nimmt das ganze Ereignis zurueck" <| fun () ->
            let firstId = newEntryId ()
            let ynabTxId = $"ynab-kollision-{entryIdText firstId}"
            appendAndApply [ observedEvent firstId (observedPayload ynabTxId None) ] |> Async.RunSynchronously

            let secondId = newEntryId ()
            Expect.throws
                (fun () ->
                    appendAndApply [ observedEvent secondId (observedPayload ynabTxId None) ]
                    |> Async.RunSynchronously)
                "dieselbe YNAB-Id darf nicht zweimal vergeben werden"

            Expect.isEmpty
                (loadEventsForEntry secondId |> Async.RunSynchronously)
                "kein Ereignis der abgelehnten Buchung im Log"
            Expect.isNone (loadEntry secondId |> Async.RunSynchronously) "kein Zustand der abgelehnten Buchung"

        testCase "ein zweites Entstehungs-Ereignis in appendAndApply nimmt die ganze Buchung zurueck" <| fun () ->
            let entryId = newEntryId ()
            appendAndApply [
                observedEvent entryId (observedPayload $"ynab-{entryIdText entryId}" None)
            ]
            |> Async.RunSynchronously

            Expect.throws
                (fun () ->
                    appendAndApply [
                        eventOn entryId ComdirectImport (EntryImportedFromComdirect (importedFromComdirectPayload $"import-{entryIdText entryId}" $"comdirect-{entryIdText entryId}"))
                    ]
                    |> Async.RunSynchronously)
                "ein zweites Entstehungs-Ereignis auf derselben Buchung schlaegt fehl"

            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal (recorded |> List.map (fun r -> r.EventType)) [ "EntryObservedInYnab" ] "nur die erste Entstehung steht im Log"

        testCase "Fremd-Ids der Erstbeobachtung sind verknuepft und auffindbar" <| fun () ->
            let entryId = newEntryId ()
            let ynabTxId = $"ynab-{entryIdText entryId}"
            let importId = $"import-{entryIdText entryId}"
            appendAndApply [ observedEvent entryId (observedPayload ynabTxId (Some importId)) ]
            |> Async.RunSynchronously

            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal
                (links |> List.map (fun l -> l.System, l.Value) |> List.sortBy fst)
                ([ YnabSystem, ynabTxId; ImportIdSystem, importId ] |> List.sortBy fst)
                "YNAB-Id und ImportId verknuepft"
            Expect.equal (findEntryByLink YnabSystem ynabTxId |> Async.RunSynchronously) (Some entryId) "ueber YNAB-Id gefunden"
            Expect.equal (findEntryByLink ImportIdSystem importId |> Async.RunSynchronously) (Some entryId) "ueber ImportId gefunden"

        testCase "Fremd-Id ist je System eindeutig" <| fun () ->
            let first = newEntryId ()
            let second = newEntryId ()
            let value = $"kollision-{entryIdText first}"

            appendAndApply [ observedEvent first (observedPayload value None) ] |> Async.RunSynchronously
            Expect.throws
                (fun () ->
                    appendAndApply [ observedEvent second (observedPayload value None) ]
                    |> Async.RunSynchronously)
                "derselbe Wert im selben System darf nicht zwei Buchungen gehoeren"

            // Dasselbe Textmuster in einem anderen System ist eine andere Fremd-Id.
            appendAndApply [ observedEvent second (observedPayload $"ynab-{entryIdText second}" (Some value)) ]
            |> Async.RunSynchronously
            Expect.equal (findEntryByLink YnabSystem value |> Async.RunSynchronously) (Some first) "YNAB-Id zeigt auf die erste Buchung"
            Expect.equal (findEntryByLink ImportIdSystem value |> Async.RunSynchronously) (Some second) "ImportId zeigt auf die zweite Buchung"

        // Review banking-import-jjwms (T3): der Live-Port hinter `IngSettingsPorts.MirroredYnabAccounts` war ungetestet.
        testCase "ING: nur ein YNAB-Konto mit gespiegeltem Kassenbuch-Konto zählt als gespiegelt" <| fun () ->
            let mirrored = Guid.NewGuid()
            let foreign = Guid.NewGuid()
            saveAccount
                { Id = newLedgerAccountId ()
                  Name = "ING Girokonto (Test)"
                  Kind = BankAccount
                  BudgetAxis = InBudget
                  Link = YnabMirrored (YnabAccountId mirrored)
                  Closed = false }
            |> Async.RunSynchronously
            let found =
                Server.Ing.IngSettings.mirroredYnabAccountsWith findAccountByYnabAccountId [ mirrored; foreign ]
                |> Async.RunSynchronously
            Expect.equal found (Set.ofList [ mirrored ]) "nur das gespiegelte Konto"

        testCase "Konto wird gespeichert und ueber die YnabAccountId gefunden" <| fun () ->
            let accountId = newLedgerAccountId ()
            let ynabAccountId = YnabAccountId (Guid.NewGuid())
            let account = {
                Id = accountId
                Name = "Comdirect Giro"
                Kind = BankAccount
                BudgetAxis = InBudget
                Link = YnabMirrored ynabAccountId
                Closed = false
            }
            saveAccount account |> Async.RunSynchronously

            match findAccountByYnabAccountId ynabAccountId |> Async.RunSynchronously with
            | None -> failtest "gespiegeltes Konto nicht gefunden"
            | Some found -> Expect.equal found account "Konto vollstaendig zurueckgelesen"

            Expect.contains (loadAccounts () |> Async.RunSynchronously) account "Konto ist in der Liste"

        // ============================================
        // Kategorie-Stammdaten (ledger_categories, ADR 0039)
        // ============================================

        testCase "Kategorie wird upsertet und die Ladefunktion findet sie unter ihrer Id" <| fun () ->
            let categoryId = YnabCategoryId (Guid.NewGuid())
            let (YnabCategoryId rawId) = categoryId
            let category : YnabCategory =
                { Id = categoryId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = None; Hidden = false }

            upsertCategories [ category ] |> Async.RunSynchronously

            let groups = loadCategoryGroups () |> Async.RunSynchronously
            Expect.equal (Map.tryFind rawId groups) (Some "Alltag") "Gruppenname unter der Kategorie-Id gefunden"

        testCase "ein zweiter Upsert mit geändertem Gruppennamen überschreibt, keine zweite Zeile entsteht" <| fun () ->
            let categoryId = YnabCategoryId (Guid.NewGuid())
            let (YnabCategoryId rawId) = categoryId
            let erste : YnabCategory =
                { Id = categoryId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = None; Hidden = false }
            let zweite : YnabCategory = { erste with GroupName = "Haushalt" }

            upsertCategories [ erste ] |> Async.RunSynchronously
            upsertCategories [ zweite ] |> Async.RunSynchronously

            let groups = loadCategoryGroups () |> Async.RunSynchronously
            Expect.equal (Map.tryFind rawId groups) (Some "Haushalt") "der geänderte Gruppenname ist sichtbar"

            use conn = new Microsoft.Data.Sqlite.SqliteConnection(global.Persistence.activeConnectionString())
            conn.Open()
            use countCmd =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    "SELECT COUNT(*) FROM ledger_categories WHERE ynab_category_id = @id", conn)
            countCmd.Parameters.AddWithValue("@id", rawId.ToString()) |> ignore
            Expect.equal (Convert.ToInt32(countCmd.ExecuteScalar())) 1 "genau eine Zeile für diese Kategorie-Id"

        testCase "ein Upsert ohne eine zuvor gespeicherte Kategorie löscht deren Zeile nicht" <| fun () ->
            let bleibtId = YnabCategoryId (Guid.NewGuid())
            let (YnabCategoryId rawBleibtId) = bleibtId
            let verschwindetId = YnabCategoryId (Guid.NewGuid())
            let (YnabCategoryId rawVerschwindetId) = verschwindetId
            let bleibt : YnabCategory =
                { Id = bleibtId; Name = "Miete"; GroupName = "Wohnen"; Available = None; Hidden = false }
            let verschwindet : YnabCategory =
                { Id = verschwindetId; Name = "Alte Kategorie"; GroupName = "Früher"; Available = None; Hidden = false }

            upsertCategories [ bleibt; verschwindet ] |> Async.RunSynchronously
            // Zweiter Lauf liefert nur noch "bleibt": "verschwindet" ist in YNAB gelöscht.
            upsertCategories [ bleibt ] |> Async.RunSynchronously

            let groups = loadCategoryGroups () |> Async.RunSynchronously
            Expect.equal (Map.tryFind rawBleibtId groups) (Some "Wohnen") "die verbliebene Kategorie ist da"
            Expect.equal
                (Map.tryFind rawVerschwindetId groups)
                (Some "Früher")
                "die in YNAB gelöschte Kategorie behält ihre letzte Beschriftung, keine Zeile wird gelöscht"

        testCase "loadCategoryGroups liefert für eine nie gespeicherte Kategorie-Id keinen Eintrag, keinen Fehler" <| fun () ->
            let neverSeen = Guid.NewGuid()
            let groups = loadCategoryGroups () |> Async.RunSynchronously
            Expect.equal (Map.tryFind neverSeen groups) None "eine unbekannte Kategorie-Id liefert keinen Gruppennamen"

        testCase "loadCategoryNames findet den Namen unter der Kategorie-Id (ledger-jkb0f)" <| fun () ->
            let categoryId = YnabCategoryId (Guid.NewGuid())
            let (YnabCategoryId rawId) = categoryId
            let category : YnabCategory =
                { Id = categoryId; Name = "Freizeit"; GroupName = "Alltag"; Available = None; Hidden = false }

            upsertCategories [ category ] |> Async.RunSynchronously

            let names = loadCategoryNames () |> Async.RunSynchronously
            Expect.equal (Map.tryFind rawId names) (Some "Freizeit") "eigener Name unter der Kategorie-Id gefunden, nicht der Gruppenname"

        testCase "loadCategoryNames liefert für eine nie gespeicherte Kategorie-Id keinen Eintrag, keinen Fehler" <| fun () ->
            let neverSeen = Guid.NewGuid()
            let names = loadCategoryNames () |> Async.RunSynchronously
            Expect.equal (Map.tryFind neverSeen names) None "eine unbekannte Kategorie-Id liefert keinen Namen"

        testCase "loadCategoryGroups liefert für eine leere Tabelle eine leere Map statt eines Fehlers" <| fun () ->
            use conn = new Microsoft.Data.Sqlite.SqliteConnection(global.Persistence.activeConnectionString())
            conn.Open()
            use clearCmd = new Microsoft.Data.Sqlite.SqliteCommand("DELETE FROM ledger_categories", conn)
            clearCmd.ExecuteNonQuery() |> ignore

            let groups = loadCategoryGroups () |> Async.RunSynchronously
            Expect.isTrue (Map.isEmpty groups) "eine leere Tabelle liefert eine leere Map, keinen Fehler"

        // banking-import-xg30v (ADR 0114): der Bankstand je Kassenbuch-Konto, eine Zeile je Konto.
        testCase "das Schema legt ledger_bank_balances auf einer bestehenden Datenbank wiederholbar an" <| fun () ->
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            conn.Open()
            use createUnrelatedTable =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    "CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL)", conn)
            createUnrelatedTable.ExecuteNonQuery() |> ignore

            Ledger.Persistence.createLedgerSchemaOn conn
            use insertRow =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    """INSERT INTO ledger_bank_balances (account_id, amount, currency, observed_at)
                       VALUES ('konto', '1.50', 'EUR', '2026-12-09T10:00:00.0000000Z')""",
                    conn)
            Expect.equal (insertRow.ExecuteNonQuery()) 1 "die neu angelegte Tabelle nimmt eine Zeile an"

            // Ein zweiter Aufruf (weiterer Prozessstart) wirft nicht und lässt den Stand stehen.
            Ledger.Persistence.createLedgerSchemaOn conn
            use count = new Microsoft.Data.Sqlite.SqliteCommand("SELECT COUNT(*) FROM ledger_bank_balances", conn)
            Expect.equal (count.ExecuteScalar() :?> int64) 1L "der Stand bleibt"

        testCase "das Schema legt ledger_categories auf einer bestehenden Datenbank an, die die Tabelle noch nicht hat" <| fun () ->
            // Eigene, isolierte Verbindung (nicht die geteilte Test-DB): nur so lässt
            // sich "eine bestehende Datenbank, die die Tabelle noch nicht hat" überhaupt
            // herstellen, weil die geteilte Test-DB die Tabelle längst kennt.
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            conn.Open()

            // Ein unbeteiligtes Bestandsdatum steht für "eine bestehende Datenbank":
            // keine Kopie der echten `ledger_accounts`-Spalten hier, sonst weicht dieser
            // Stellvertreter vom Produktionsschema ab, sobald sich dort etwas ändert.
            use createUnrelatedTable =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    "CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL)", conn)
            createUnrelatedTable.ExecuteNonQuery() |> ignore

            Ledger.Persistence.createLedgerSchemaOn conn

            use insertRow =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    """INSERT INTO ledger_categories (ynab_category_id, name, group_name, updated_at)
                       VALUES ('probe', 'Probe', 'Probegruppe', '2026-01-01T00:00:00.0000000Z')""",
                    conn)
            Expect.equal (insertRow.ExecuteNonQuery()) 1 "die neu angelegte Tabelle nimmt eine Zeile an"

            // Ein zweiter Aufruf (z. B. weiterer Prozessstart) bleibt folgenlos statt zu werfen.
            Ledger.Persistence.createLedgerSchemaOn conn

        testCase "Migration fügt approved/flag_color/flag_name einer bestehenden Zustandstabelle hinzu" <| fun () ->
            // AC (ledger-kdnnz, ADR 0032): eine Zustandstabelle vor dieser Änderung
            // hatte diese Spalten nicht. Die im Bestand vorhandenen Zeilen müssen
            // danach `approved = 1` und kein Flag tragen, ohne dass ein Ereignis dafür
            // nötig ist. Ruft dafür die echte Produktionsfunktion
            // `Ledger.Persistence.migrateLedgerEntryColumns` gegen eine eigene,
            // isolierte Verbindung auf, statt die ALTER-TABLE-Anweisungen im Test zu
            // wiederholen: die geteilte In-Memory-Testdatenbank hat die drei Spalten
            // schon seit dem allerersten `initializeLedgerSchema()`-Aufruf dieses
            // Prozesses, ein zweiter Aufruf könnte die Migration selbst also nicht
            // mehr beobachten.
            use conn =
                new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            conn.Open()

            use createOldTable =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    """CREATE TABLE ledger_entries (
                        id TEXT PRIMARY KEY,
                        account_id TEXT NOT NULL,
                        deleted_in_ynab INTEGER NOT NULL DEFAULT 0
                    )""",
                    conn)
            createOldTable.ExecuteNonQuery() |> ignore

            use insertOldRow =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    "INSERT INTO ledger_entries (id, account_id) VALUES ('bestand-1', 'konto-1')", conn)
            insertOldRow.ExecuteNonQuery() |> ignore

            Ledger.Persistence.migrateLedgerEntryColumns conn

            use readBack =
                new Microsoft.Data.Sqlite.SqliteCommand(
                    "SELECT approved, flag_color, flag_name FROM ledger_entries WHERE id = 'bestand-1'", conn)
            use reader = readBack.ExecuteReader()
            Expect.isTrue (reader.Read()) "die Bestandszeile ist weiterhin da"
            Expect.equal (reader.GetInt64 0) 1L "approved = 1 ohne Nachholen"
            Expect.isTrue (reader.IsDBNull 1) "kein flag_color im Bestand"
            Expect.isTrue (reader.IsDBNull 2) "kein flag_name im Bestand"

            // Ein zweiter Migrationsversuch (z. B. ein weiterer Prozessstart) bleibt
            // folgenlos statt zu werfen.
            Ledger.Persistence.migrateLedgerEntryColumns conn

        testCase "Replay reproduziert SplitTransferCounterparts wie die Zustandstabellen (ADR 0013)" <| fun () ->
            let entryA = newEntryId ()
            let entryB = newEntryId ()
            let entryC = newEntryId ()
            appendAndApply [
                observedEvent entryA (observedPayload $"ynab-{entryIdText entryA}" None)
                observedEvent entryB (observedPayload $"ynab-{entryIdText entryB}" None)
                observedEvent entryC (observedPayload $"ynab-{entryIdText entryC}" None)
                splitLinkEvent entryA "sub-h4n-r1" entryB
                splitLinkEvent entryA "sub-h4n-r2" entryC
            ]
            |> Async.RunSynchronously

            let byId (entries: Entry list) =
                entries |> List.sortBy (fun e -> entryIdText e.Id)

            let fromTables = loadAllEntries () |> Async.RunSynchronously |> byId
            let fromLog = replayAll () |> Async.RunSynchronously |> byId
            Expect.equal fromLog fromTables "Replay und Zustandstabellen stimmen überein"

            let stateA = fromTables |> List.find (fun e -> e.Id = entryA)
            Expect.equal
                stateA.SplitTransferCounterparts
                (Map.ofList [ "sub-h4n-r1", entryB; "sub-h4n-r2", entryC ])
                "beide Verknüpfungen stehen im Zustand"
    ]

// ============================================
// Quick Add: Kassenbuch zuerst, dann Push, dann Verknuepfung (ADR 0021, addCashExpense)
// ============================================

[<Tests>]
let ledgerQuickAddCommandTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger CommandHandlers (addCashExpense)" [

        testCase "schreibt zuerst CashExpenseAdded, pusht danach und verknuepft mit der Push-Antwort" <| fun () ->
            let input : CashExpenseInput = {
                AccountId = testAccountId
                Date = DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -12.50m
                Payee = Some "Kiosk"
                Memo = None
                Category = None
            }
            let ynabTxId = $"ynab-quickadd-{Guid.NewGuid()}"
            let push () : Async<YnabResult<string>> = async.Return (Ok ynabTxId)

            match
                addCashExpense QuickAdd (DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc)) (newEntryId ()) (Some push) noTrigger input
                |> Async.RunSynchronously
            with
            | Error err -> failtest $"addCashExpense sollte gelingen, war: {err}"
            | Ok entryId ->
                let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
                Expect.equal
                    (recorded |> List.map (fun r -> r.EventType))
                    [ "CashExpenseAdded"; "EntryLinkedToYnab" ]
                    "erst Kassenbuch, dann Verknuepfung"
                Expect.equal
                    (recorded |> List.map (fun r -> r.Event.Actor))
                    [ QuickAdd; QuickAdd ]
                    "beide Ereignisse tragen die Herkunft Quick Add"
                Expect.equal
                    (findEntryByLink YnabSystem ynabTxId |> Async.RunSynchronously)
                    (Some entryId)
                    "ueber die Push-Antwort mit YNAB verknuepft"

        testCase "ein gescheiterter Push laesst die Kassenbuch-Buchung ohne Verknuepfung stehen" <| fun () ->
            let input : CashExpenseInput = {
                AccountId = testAccountId
                Date = DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -3.20m
                Payee = Some "Baeckerei Quick-Add-Fehler"
                Memo = None
                Category = None
            }
            let push () : Async<YnabResult<string>> =
                async.Return (Error (YnabError.NetworkError "Timeout"))

            let result =
                addCashExpense QuickAdd (DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc)) (newEntryId ()) (Some push) noTrigger input
                |> Async.RunSynchronously

            match result with
            | Ok entryId -> failtest $"addCashExpense sollte den Push-Fehler durchreichen, lieferte stattdessen {entryId}"
            | Error (YnabError.NetworkError msg) -> Expect.equal msg "Timeout" "Fehler wird unveraendert durchgereicht"
            | Error other -> failtest $"unerwarteter Fehler: {other}"

            // ADR 0021, Punkt 2: kein Rollback bei Push-Fehler, die Buchung bleibt stehen.
            let created =
                loadEntriesForAccount testAccountId
                |> Async.RunSynchronously
                |> List.filter (fun e -> e.Payee = Some "Baeckerei Quick-Add-Fehler")
            Expect.hasLength created 1 "die Kassenbuch-Buchung bleibt trotz Push-Fehler stehen"

            let entryId = created.Head.Id
            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal
                (recorded |> List.map (fun r -> r.EventType))
                [ "CashExpenseAdded"; "EntryPushToYnabFailed" ]
                "Fehlschlag statt Verknuepfung nach gescheitertem Push"
            Expect.isNone
                (linksForEntry entryId |> Async.RunSynchronously |> List.tryFind (fun l -> l.System = YnabSystem))
                "keine YNAB-Verknuepfung nach gescheitertem Push"

        testCase "ein erfolgreicher Push stößt den Spiegel genau einmal an" <| fun () ->
            // ledger-h4p6c, ADR 0014 Punkt 2: der Spiegel läuft nach einem
            // erfolgreichen Push, aber erst nachdem `EntryLinkedToYnab` steht (Task-
            // Nachtrag, ADR 0021): `triggerMirror` hängt darum hinter der
            // Verknüpfung, nicht hinter dem Schreiben der Buchung.
            let input : CashExpenseInput = {
                AccountId = testAccountId
                Date = DateTime(2026, 3, 8, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -2.10m
                Payee = Some "Spiegel-Auslöser Erfolg"
                Memo = None
                Category = None
            }
            let push () : Async<YnabResult<string>> = async.Return (Ok $"ynab-{Guid.NewGuid()}")
            let mutable triggerCount = 0
            let triggerMirror () = triggerCount <- triggerCount + 1

            addCashExpense QuickAdd (DateTime(2026, 3, 8, 9, 0, 0, DateTimeKind.Utc)) (newEntryId ()) (Some push) triggerMirror input
            |> Async.RunSynchronously
            |> ignore

            Expect.equal triggerCount 1 "genau ein Auslöser nach erfolgreichem Push"

        testCase "EntryLinkedToYnab steht schon im Log, wenn der Auslöser feuert" <| fun () ->
            // Task-Nachtrag, ADR 0021: ein Lauf, der zwischen dem Push und der
            // Verknüpfung dazwischenkommt, sähe die YNAB-Buchung ungematcht (Quick Add
            // trägt keine ImportId) und legte eine zweite Buchung an. Der Zähler-Test
            // oben prüft nur, dass triggerMirror überhaupt feuert, nicht wann; dieser
            // Test schaut während des Callbacks selbst ins Log.
            let payee = $"Spiegel-Reihenfolge {Guid.NewGuid()}"
            let input : CashExpenseInput = {
                AccountId = testAccountId
                Date = DateTime(2026, 3, 10, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -2.30m
                Payee = Some payee
                Memo = None
                Category = None
            }
            let push () : Async<YnabResult<string>> = async.Return (Ok $"ynab-{Guid.NewGuid()}")
            let mutable eventTypesAtTriggerTime : string list option = None
            let triggerMirror () =
                let entryId =
                    loadAllEvents ()
                    |> Async.RunSynchronously
                    |> List.tryPick (fun recorded ->
                        match recorded.Event.Body with
                        | CashExpenseAdded body when body.Payee = Some payee -> Some recorded.Event.EntryId
                        | _ -> None)
                eventTypesAtTriggerTime <-
                    entryId
                    |> Option.map (fun id ->
                        loadEventsForEntry id |> Async.RunSynchronously |> List.map (fun r -> r.EventType))

            addCashExpense QuickAdd (DateTime(2026, 3, 10, 9, 0, 0, DateTimeKind.Utc)) (newEntryId ()) (Some push) triggerMirror input
            |> Async.RunSynchronously
            |> ignore

            match eventTypesAtTriggerTime with
            | Some types ->
                Expect.contains
                    types
                    "EntryLinkedToYnab"
                    "EntryLinkedToYnab steht schon im Log, wenn triggerMirror aufgerufen wird"
            | None -> failtest "die Buchung wurde im Auslöser-Callback nicht gefunden"

        testCase "ein gescheiterter Push löst keinen Spiegel-Lauf aus" <| fun () ->
            let input : CashExpenseInput = {
                AccountId = testAccountId
                Date = DateTime(2026, 3, 9, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -2.20m
                Payee = Some "Spiegel-Auslöser Fehlschlag"
                Memo = None
                Category = None
            }
            let push () : Async<YnabResult<string>> =
                async.Return (Error (YnabError.NetworkError "Timeout"))
            let mutable triggerCount = 0
            let triggerMirror () = triggerCount <- triggerCount + 1

            addCashExpense QuickAdd (DateTime(2026, 3, 9, 9, 0, 0, DateTimeKind.Utc)) (newEntryId ()) (Some push) triggerMirror input
            |> Async.RunSynchronously
            |> ignore

            Expect.equal triggerCount 0 "kein Auslöser ohne erfolgreiche Verknüpfung"
    ]

// ============================================
// Quick Add und Bob unter der Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================

[<Tests>]
let ledgerQuickAddWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let freshInput (label: string) : CashExpenseInput = {
        AccountId = testAccountId
        Date = DateTime(2026, 11, 6, 0, 0, 0, DateTimeKind.Utc)
        Amount = eur -8.40m
        Payee = Some $"kfd5m-{label}-{Guid.NewGuid()}"
        Memo = None
        Category = None
    }
    let now = DateTime(2026, 11, 7, 9, 0, 0, DateTimeKind.Utc)

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // einen Spiegel-Lauf fest, und Listen, die über alle Buchungen zählen, sähen seine Buchungen.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger CommandHandlers (addCashExpense, Schreib-Sperre)" [

        testCase "eine Barbuchung, die während eines Spiegel-Laufs startet, schreibt und pusht erst nach dem Lauf" <| fun () ->
            // ledger-kfd5m: `addCashExpense` lief ohne Schreib-Sperre. Ein Spiegel-Lauf
            // zwischen Push und `EntryLinkedToYnab` sah die neue YNAB-Buchung ohne Partner
            // (Quick Add und Bob tragen keine ImportId) und legte sie ein zweites Mal ins
            // Kassenbuch. Der Befehl muss auf einen laufenden Lauf warten.
            let entryId = newEntryId ()
            let mutable pushCalls = 0
            let push () : Async<YnabResult<string>> =
                async {
                    pushCalls <- pushCalls + 1
                    return Ok $"ynab-kfd5m-{Guid.NewGuid()}"
                }
            let eventTypes () =
                loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType)

            let result =
                LedgerWriteGuardProbe.commandWaitsForMirror
                    (fun () ->
                        Expect.isEmpty (eventTypes ()) "noch kein CashExpenseAdded während des Laufs"
                        Expect.equal pushCalls 0 "noch kein Push")
                    (addCashExpense Bob now entryId (Some push) noTrigger (freshInput "gesperrt"))

            Expect.equal result (Ok entryId) "gebucht"
            Expect.equal (eventTypes ()) [ "CashExpenseAdded"; "EntryLinkedToYnab" ] "Ereignisse erst nach dem Lauf"
            Expect.equal pushCalls 1 "ein Push"

        testCase "der Spiegel-Auslöser nach dem Push läuft erst nach Freigabe der Sperre" <| fun () ->
            // ledger-kfd5m: `triggerMirror` darf nicht im gesperrten Abschnitt sitzen. Ein
            // Auslöser, der dort synchron einen gesperrten Lauf abwartet, käme nie an die
            // Sperre; die Frist macht den Fehler sichtbar, ohne den Testlauf festzuhalten.
            let trigger = LedgerWriteGuardProbe.SyncMirrorTrigger(2000)
            let push () : Async<YnabResult<string>> = async.Return (Ok $"ynab-kfd5m-{Guid.NewGuid()}")

            LedgerWriteGuardProbe.serialized (fun () ->
                let run = Async.StartAsTask(addCashExpense QuickAdd now (newEntryId ()) (Some push) trigger.Trigger (freshInput "auslöser"))
                Expect.isTrue (run.Wait 10000) "Befehl beendet")

            Expect.equal trigger.FinishedInTime (Some true) "der Lauf des Auslösers endet in der Frist, die Sperre ist schon frei"
    ]

// ============================================
// Import-Push: Kassenbuch zuerst, dann YNAB, dann Verknüpfung (ADR 0021, Teil 2,
// ledger-qvt84, pushBankImports)
// ============================================

module private PushFixtures =
    let dummyRequest (importId: string) : YnabTransactionRequest = {
        AccountId = "11111111-1111-1111-1111-111111111111"
        Date = "2026-03-01"
        Amount = -1740
        PayeeName = "dm"
        Memo = ""
        Cleared = "uncleared"
        ImportId = importId
        CategoryId = None
        Subtransactions = None
        FlagColor = None
    }

    let prepared (txId: string) (importId: string) : PreparedTransaction = {
        TransactionId = TransactionId txId
        ImportId = importId
        Request = dummyRequest importId
    }

    let candidate
        (txId: string)
        (importId: string)
        (amount: Money)
        (reviewSteps: ReviewStep list)
        : ImportCandidate =
        {
            Prepared = prepared txId importId
            Origin = FromComdirect ($"ref-{txId}")
            Date = DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
            Amount = amount
            Payee = Some "dm"
            RawPayee = Some "dm"
            Memo = None
            ReviewSteps = reviewSteps
            Hold = None; MayReplaceCounterpart = false
        }

    /// Die Entstehung einer Comdirect-Buchung, für eine Buchung im Kassenbuch als Ausgangsstand.
    let importedEvent () : LedgerEvent =
        { EntryId = newEntryId ()
          OccurredAt = DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc)
          Actor = ComdirectImport
          Body =
            EntryImportedFromComdirect {
                AccountId = testAccountId
                ImportId = "import-x"
                ComdirectReference = "ref-x"
                Date = DateTime(2026, 3, 1)
                Amount = { Amount = -17.40m; Currency = "EUR" }
                Payee = Some "dm"
                Memo = None
                Cleared = Uncleared
                Approved = false
                FlagColor = None
                FlagName = None
            } }

    /// Ein injizierter `push`, der jede vorbereitete Buchung unter einer eigenen
    /// YNAB-Id "anlegt" (Erfolgspfad).
    let successfulPush (ynabTxId: string) (prepared: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
        async.Return (
            Ok {
                emptyCreateResult with
                    Created =
                        prepared
                        |> List.map (fun p ->
                            ({ TransactionId = p.TransactionId; ImportId = p.ImportId; YnabTransactionId = ynabTxId }
                                : CreatedTransactionResult))
            })

[<Tests>]
let ledgerImportPushCommandTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger CommandHandlers (pushBankImports)" [

        testCase "Kassenbuch zuerst: Import, Regel, Korrektur, dann Verknüpfung" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let ruleId = RuleId (Guid.NewGuid())
            let ruleAt = DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc)
            let userAt = DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc)
            let ruleStep : ReviewStep = {
                At = ruleAt
                By = ByRule (ruleId, "dm -> Drogerie")
                Category = Some categoryDrogerie.CategoryId
                CategoryName = Some categoryDrogerie.CategoryName
                Splits = None
                PayeeOverride = None
            }
            let userStep : ReviewStep = {
                At = userAt
                By = ByUser
                Category = Some categoryHaushalt.CategoryId
                CategoryName = Some categoryHaushalt.CategoryName
                Splits = None
                PayeeOverride = None
            }
            let cand = PushFixtures.candidate txId importId (eur -17.40m) [ ruleStep; userStep ]
            let ynabTxId = $"ynab-{txId}"

            let result =
                pushBankImports
                    (DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc))
                    (PushFixtures.successfulPush ynabTxId)
                    noTrigger
                    testAccountId
                    [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (Linked (entryId, gotYnabTxId)) ->
                Expect.equal gotYnabTxId ynabTxId "Verknüpfung über die Push-Antwort"
                let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
                Expect.equal
                    (recorded |> List.map (fun r -> r.EventType))
                    [ "EntryImportedFromComdirect"; "EntryCategorizedByRule"; "EntryRecategorized"; "EntryLinkedToYnab" ]
                    "Import, Regel, Korrektur, Verknüpfung in dieser Reihenfolge"
                Expect.equal
                    (recorded |> List.map (fun r -> r.Event.Actor))
                    [ ComdirectImport; Rule ruleId; UserInBb; ComdirectImport ]
                    "Herkunft je Ereignis"
            | other -> failtest $"erwartete Linked, war {other}"

        testCase "ein Push-Fehler lässt die Kassenbuch-Buchung ohne Verknüpfung stehen" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -9.99m) []
            let push (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Error (YnabError.NetworkError "Timeout"))

            let result =
                pushBankImports (DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc)) push noTrigger testAccountId [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (WrittenNotLinked entryId) ->
                let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
                Expect.equal
                    (recorded |> List.map (fun r -> r.EventType))
                    [ "EntryImportedFromComdirect"; "EntryPushToYnabFailed" ]
                    "Entstehung und Fehlschlag, kein Rollback (ADR 0021 Punkt 2)"
                Expect.isNone
                    (linksForEntry entryId |> Async.RunSynchronously |> List.tryFind (fun l -> l.System = YnabSystem))
                    "keine YNAB-Verknüpfung nach einem Push-Fehler"
            | other -> failtest $"erwartete WrittenNotLinked, war {other}"
            match result.SendResult with
            | Some (Error (YnabError.NetworkError msg)) -> Expect.equal msg "Timeout" "der rohe Push-Fehler wird durchgereicht"
            | other -> failtest $"erwartete Some (Error NetworkError), war {other}"

        testCase "ein zweiter Versuch für dieselbe ImportId erzeugt keine zweite Buchung" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -5.00m) []
            let ynabTxId = $"ynab-{txId}"
            let push = PushFixtures.successfulPush ynabTxId

            let firstOutcome =
                pushBankImports (DateTime(2026, 3, 3, 10, 0, 0, DateTimeKind.Utc)) push noTrigger testAccountId [ cand ]
                |> Async.RunSynchronously
            let firstEntryId =
                match Map.tryFind (TransactionId txId) firstOutcome.Outcomes with
                | Some (Linked (entryId, _)) -> entryId
                | other -> failtest $"erster Versuch sollte Linked liefern, war {other}"

            let secondResult =
                pushBankImports (DateTime(2026, 3, 3, 11, 0, 0, DateTimeKind.Utc)) push noTrigger testAccountId [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) secondResult.Outcomes with
            | Some (AlreadyImported entryId) -> Expect.equal entryId firstEntryId "derselbe Eintrag, keine zweite Buchung"
            | other -> failtest $"zweiter Versuch sollte AlreadyImported liefern, war {other}"
            Expect.isNone secondResult.SendResult "der zweite Versuch sendet nichts an YNAB"

        testCase "erster Push scheitert, zweiter Push gelingt: dieselbe Buchung, jetzt Linked" <| fun () ->
            // Regressionstest (Verifier-Fund, Iteration 2): nach einem gescheiterten
            // Push (Netzwerkfehler, Timeout, 429, 400) hat `EntryImportedFromComdirect`
            // bereits die `importid`-Verknüpfung geschrieben. Ein zweiter Versuch fand
            // die Buchung darum über `findEntryByLink ImportIdSystem` und behandelte sie
            // als `AlreadyImported`, ohne sie erneut zu senden: die Buchung erreichte
            // YNAB nie. Ohne den Fix bleibt der zweite Versuch bei `AlreadyImported`
            // (nicht `Linked`) und `SendResult = None` (nicht gesendet) stehen.
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -7.50m) []
            let ynabTxId = $"ynab-{txId}"

            let firstPush (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Error (YnabError.NetworkError "Timeout"))

            let firstEntryId =
                match
                    pushBankImports (DateTime(2026, 3, 6, 10, 0, 0, DateTimeKind.Utc)) firstPush noTrigger testAccountId [ cand ]
                    |> Async.RunSynchronously
                    |> fun r -> Map.tryFind (TransactionId txId) r.Outcomes
                with
                | Some (WrittenNotLinked entryId) -> entryId
                | other -> failtest $"erster Versuch sollte WrittenNotLinked liefern, war {other}"

            let secondResult =
                pushBankImports
                    (DateTime(2026, 3, 6, 11, 0, 0, DateTimeKind.Utc))
                    (PushFixtures.successfulPush ynabTxId)
                    noTrigger
                    testAccountId
                    [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) secondResult.Outcomes with
            | Some (Linked (entryId, gotYnabTxId)) ->
                Expect.equal entryId firstEntryId "derselbe Eintrag wird nachträglich verknüpft, keine zweite Buchung"
                Expect.equal gotYnabTxId ynabTxId "Verknüpfung über die zweite, erfolgreiche Push-Antwort"
                let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
                Expect.equal
                    (recorded |> List.map (fun r -> r.EventType))
                    [ "EntryImportedFromComdirect"; "EntryPushToYnabFailed"; "EntryLinkedToYnab" ]
                    "genau eine Entstehung, der Fehlschlag des ersten, die Verknüpfung des zweiten Versuchs"
            | other -> failtest $"zweiter Versuch sollte Linked liefern, war {other}"
            Expect.isSome secondResult.SendResult "der zweite Versuch sendet tatsächlich an YNAB"

        testCase "eine von YNAB als Duplikat abgelehnte Buchung bleibt ohne Verknüpfung stehen" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -6.00m) []
            let push (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Ok { emptyCreateResult with DuplicateImportIds = [ importId ] })

            let result =
                pushBankImports (DateTime(2026, 3, 4, 10, 0, 0, DateTimeKind.Utc)) push noTrigger testAccountId [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (WrittenNotLinked entryId) ->
                Expect.isNone
                    (linksForEntry entryId |> Async.RunSynchronously |> List.tryFind (fun l -> l.System = YnabSystem))
                    "keine YNAB-Verknüpfung für ein Duplikat"
                // ledger-xqqnv: eine bekannte import_id heißt angekommen, kein Fehlschlag.
                Expect.equal
                    (loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType))
                    [ "EntryImportedFromComdirect" ]
                    "nur die Entstehung, kein EntryPushToYnabFailed"
            | other -> failtest $"erwartete WrittenNotLinked, war {other}"

        testCase "Kaputt: erneuter Abruf nach Fehlschlag, YNAB kennt die import_id; kein zweiter Fehlschlag, der Spiegel verknüpft" <| fun () ->
            // ledger-xqqnv: der erste Sammelpush kam an, nur seine Antwort nicht. Bisher schrieb der erneute Abruf
            // „YNAB hat die Buchung als Duplikat abgelehnt“ als Fehlschlag, obwohl die Buchung in YNAB ist.
            let ynabAccount = YnabAccountId (Guid.NewGuid())
            let account : LedgerAccount = {
                Id = LedgerAccountId (Guid.NewGuid())
                Name = $"Giro-{Guid.NewGuid()}"
                Kind = BankAccount
                BudgetAxis = InBudget
                Link = YnabMirrored ynabAccount
                Closed = false
            }
            saveAccount account |> Async.RunSynchronously
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -17.40m) []
            let failingPush (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Error (YnabError.NetworkError "Zeitüberschreitung"))
            let entryId =
                match
                    (pushBankImports (DateTime(2026, 3, 10, 10, 0, 0, DateTimeKind.Utc)) failingPush noTrigger account.Id [ cand ]
                     |> Async.RunSynchronously).Outcomes
                    |> Map.tryFind (TransactionId txId)
                with
                | Some (WrittenNotLinked entryId) -> entryId
                | other -> failtest $"erster Versuch sollte WrittenNotLinked liefern, war {other}"

            // WHEN: der erneute Abruf sendet sie, YNAB meldet die import_id in duplicate_import_ids.
            let duplicatePush (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Ok { emptyCreateResult with DuplicateImportIds = [ importId ] })
            let mutable triggerCount = 0
            let second =
                pushBankImports
                    (DateTime(2026, 3, 10, 11, 0, 0, DateTimeKind.Utc))
                    duplicatePush
                    (fun () -> triggerCount <- triggerCount + 1)
                    account.Id
                    [ cand ]
                |> Async.RunSynchronously

            // THEN: kein zweiter Fehlschlag, angekommen ohne Verknüpfung, ein Auslöser.
            Expect.equal (Map.tryFind (TransactionId txId) second.Outcomes) (Some (WrittenNotLinked entryId)) "WrittenNotLinked"
            Expect.equal
                (loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType))
                [ "EntryImportedFromComdirect"; "EntryPushToYnabFailed" ]
                "kein zweites EntryPushToYnabFailed"
            Expect.equal triggerCount 1 "der Spiegel wird genau einmal angestoßen"

            // AND: der Spiegel sieht die YNAB-Buchung mit derselben import_id und verknüpft sie.
            let ynabTxId = $"ynab-{txId}"
            let observation : Server.YnabObservations.YnabObservation = {
                YnabTransactionId = ynabTxId
                AccountId = ynabAccount
                ImportId = Some importId
                Date = DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -17.40m
                Payee = Some "dm"
                Memo = None
                Category = None
                Splits = []
                MatchedYnabTransactionId = None
                SplitTransfers = []
                Cleared = Uncleared
                TransferAccountId = None
                TransferYnabTransactionId = None
                Deleted = false
                Approved = false
                FlagColor = None
                FlagName = None
            }
            let fetchers = {
                emptyMirrorFetchers with
                    FetchAccounts =
                        fun _ ->
                            async.Return (Ok { Accounts = [ { AccountId = ynabAccount; Name = account.Name; Closed = false; Deleted = false; TransferPayeeId = None } ]; ServerKnowledge = 7L })
                    FetchTransactions = fun _ -> async.Return (Ok { Observations = [ observation ]; ServerKnowledge = 7L })
            }
            match runMirror (DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc)) fetchers (YnabBudgetId $"budget-xqqnv-{Guid.NewGuid()}") |> Async.RunSynchronously with
            | Ok summary -> Expect.equal summary.NewEntries 0 "keine zweite Buchung"
            | Error err -> failtest $"Lauf sollte gelingen, war: {err}"
            Expect.hasLength (loadEntriesForAccount account.Id |> Async.RunSynchronously) 1 "genau eine Buchung auf dem Konto"
            Expect.equal (findEntryByLink YnabSystem ynabTxId |> Async.RunSynchronously) (Some entryId) "die YNAB-Id zeigt auf die Buchung"
            let linked =
                loadEventsForEntry entryId
                |> Async.RunSynchronously
                |> List.filter (fun r -> r.EventType = "EntryLinkedToYnab")
            Expect.equal (linked |> List.map (fun r -> r.Event.Actor)) [ YnabMirror ] "der Spiegel verknüpft"

        testCase "gemischte Antwort: eine angelegt, eine in duplicate_import_ids, genau ein Auslöser" <| fun () ->
            let createdTx, duplicateTx = $"tx-{Guid.NewGuid()}", $"tx-{Guid.NewGuid()}"
            let createdImport, duplicateImport = $"import-{createdTx}", $"import-{duplicateTx}"
            let candidates =
                [ PushFixtures.candidate createdTx createdImport (eur -1.30m) []
                  PushFixtures.candidate duplicateTx duplicateImport (eur -2.40m) [] ]
            let ynabTxId = $"ynab-{createdTx}"
            let push (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (
                    Ok {
                        emptyCreateResult with
                            Created = [ { TransactionId = TransactionId createdTx; ImportId = createdImport; YnabTransactionId = ynabTxId } ]
                            DuplicateImportIds = [ duplicateImport ]
                    })
            let mutable triggerCount = 0

            let result =
                pushBankImports
                    (DateTime(2026, 3, 10, 13, 0, 0, DateTimeKind.Utc))
                    push
                    (fun () -> triggerCount <- triggerCount + 1)
                    testAccountId
                    candidates
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId createdTx) result.Outcomes with
            | Some (Linked (entryId, gotId)) ->
                Expect.equal gotId ynabTxId "verknüpft über die Antwort"
                Expect.equal
                    (loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType))
                    [ "EntryImportedFromComdirect"; "EntryLinkedToYnab" ]
                    "Entstehung und Verknüpfung"
            | other -> failtest $"erwartete Linked, war {other}"
            match Map.tryFind (TransactionId duplicateTx) result.Outcomes with
            | Some (WrittenNotLinked entryId) ->
                Expect.equal
                    (loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType))
                    [ "EntryImportedFromComdirect" ]
                    "kein Ereignis nach der Entstehung"
            | other -> failtest $"erwartete WrittenNotLinked, war {other}"
            Expect.equal triggerCount 1 "genau ein Auslöser"

        testCase "eine nicht auswertbare YNAB-Antwort verknüpft nichts, kein pauschaler Erfolg" <| fun () ->
            // AC: eine nicht auswertbare Antwort markiert Buchungen nicht pauschal als
            // importiert. `pushBankImports` bekommt hier direkt ein Ergebnis mit
            // `ResponseUnparseable = true` (wie `buildCreateResult` es bei einem
            // Parse-Fehler liefert) und muss die geschriebene Buchung unverändert und
            // unverknüpft lassen.
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -4.20m) []
            let push (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Ok { emptyCreateResult with ResponseUnparseable = true })

            let result =
                pushBankImports (DateTime(2026, 3, 7, 10, 0, 0, DateTimeKind.Utc)) push noTrigger testAccountId [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (WrittenNotLinked entryId) ->
                Expect.isNone
                    (linksForEntry entryId |> Async.RunSynchronously |> List.tryFind (fun l -> l.System = YnabSystem))
                    "keine YNAB-Verknüpfung bei nicht auswertbarer Antwort"
                match loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.Event.Body) with
                | [ EntryImportedFromComdirect _; EntryPushToYnabFailed failure ] ->
                    Expect.equal failure.Reason "Die Antwort von YNAB war nicht auswertbar" "Grund des Fehlschlags"
                | other -> failtest $"erwartete Entstehung und Fehlschlag, war {other}"
            | other -> failtest $"erwartete WrittenNotLinked, war {other}"

        testCase "eine nicht angelegte Buchung ohne Eintrag in duplicate_import_ids schreibt den Fehlschlag mit Grund" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -4.30m) []
            let push (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Ok { emptyCreateResult with DuplicateImportIds = [ "import-fremd" ] })
            let mutable triggerCount = 0

            let result =
                pushBankImports
                    (DateTime(2026, 3, 7, 11, 0, 0, DateTimeKind.Utc))
                    push
                    (fun () -> triggerCount <- triggerCount + 1)
                    testAccountId
                    [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (WrittenNotLinked entryId) ->
                match loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.Event.Body) with
                | [ EntryImportedFromComdirect _; EntryPushToYnabFailed failure ] ->
                    Expect.equal failure.Reason "YNAB hat die Buchung nicht angelegt" "Grund des Fehlschlags"
                | other -> failtest $"erwartete Entstehung und Fehlschlag, war {other}"
            | other -> failtest $"erwartete WrittenNotLinked, war {other}"
            Expect.equal triggerCount 0 "kein Auslöser, wenn keine Buchung ankam"

        testCase "Split mit Transfer-Zeile landet korrekt im Kassenbuch" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let total = eur -43.10m
            let splits = [
                { Target = ToCategory (YnabCategoryId (Guid.NewGuid()), "Drogerie"); Amount = eur -30.00m; Memo = None }
                { Target = ToTransfer (YnabAccountId (Guid.NewGuid()), "Bar"); Amount = eur -13.10m; Memo = None }
            ]
            let step : ReviewStep = {
                At = DateTime(2026, 3, 5, 9, 0, 0, DateTimeKind.Utc)
                By = ByUser
                Category = None
                CategoryName = None
                Splits = Some splits
                PayeeOverride = None
            }
            let cand = PushFixtures.candidate txId importId total [ step ]
            let ynabTxId = $"ynab-{txId}"

            let result =
                pushBankImports
                    (DateTime(2026, 3, 5, 10, 0, 0, DateTimeKind.Utc))
                    (PushFixtures.successfulPush ynabTxId)
                    noTrigger
                    testAccountId
                    [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (Linked (entryId, _)) ->
                let entry = (loadEntry entryId |> Async.RunSynchronously).Value
                Expect.equal entry.Splits splits "Kategorie- und Transfer-Zeile im Kassenbuch"
                Expect.equal entry.Category None "keine Top-Level-Kategorie bei Splits"
                Expect.equal
                    (entry.Splits |> List.sumBy (fun s -> s.Amount.Amount))
                    total.Amount
                    "Split-Summe stimmt mit dem Buchungsbetrag überein"
            | other -> failtest $"erwartete Linked, war {other}"

        testCase "eine Spur \"erst Split, dann Kategorie\" wird geschrieben, gesendet und verknüpft" <| fun () ->
            // Regressionstest (Verifier-Fund, Iteration 3): Roman teilt eine Buchung auf
            // und wählt danach über den Kategorie-Chip "Aufgeteilt" eine Kategorie.
            // `categorizeTransaction` (`Server.Api`) lässt `Splits` dabei stehen; der
            // Review-Schritt trägt dann Kategorie UND mindestens zwei Split-Zeilen
            // zugleich. `buildTransactionRequest` (`YnabClient`) sendet in diesem Fall
            // nur die Splits, nie eine `category_id`. Ohne dieselbe Regel in
            // `recordImportPush` lehnt `apply`s Kategorie/Splits-Ausschluss das
            // Ereignis ab, `pushBankImports` liefert `LedgerWriteFailed`, und die
            // Buchung erreicht YNAB nie, still.
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let total = eur -43.10m
            let splits = [
                { Target = ToCategory (YnabCategoryId (Guid.NewGuid()), "Drogerie"); Amount = eur -30.00m; Memo = None }
                { Target = ToCategory (YnabCategoryId (Guid.NewGuid()), "Haushalt"); Amount = eur -13.10m; Memo = None }
            ]
            let splitStep : ReviewStep = {
                At = DateTime(2026, 3, 6, 8, 0, 0, DateTimeKind.Utc)
                By = ByUser
                Category = None
                CategoryName = None
                Splits = Some splits
                PayeeOverride = None
            }
            let categoryChipStep : ReviewStep = {
                At = DateTime(2026, 3, 6, 8, 5, 0, DateTimeKind.Utc)
                By = ByUser
                Category = Some categoryHaushalt.CategoryId
                CategoryName = Some categoryHaushalt.CategoryName
                Splits = Some splits
                PayeeOverride = None
            }
            let cand = PushFixtures.candidate txId importId total [ splitStep; categoryChipStep ]
            let ynabTxId = $"ynab-{txId}"

            let result =
                pushBankImports
                    (DateTime(2026, 3, 6, 9, 0, 0, DateTimeKind.Utc))
                    (PushFixtures.successfulPush ynabTxId)
                    noTrigger
                    testAccountId
                    [ cand ]
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (Linked (entryId, gotYnabTxId)) ->
                Expect.equal gotYnabTxId ynabTxId "die Buchung wurde tatsächlich gesendet und verknüpft"
                let entry = (loadEntry entryId |> Async.RunSynchronously).Value
                Expect.equal entry.Splits splits "die Splits bleiben erhalten (wie gesendet)"
                Expect.equal entry.Category None "keine Top-Level-Kategorie: die Splits haben gewonnen, wie beim Push"
                let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
                Expect.equal
                    (recorded |> List.map (fun r -> r.EventType))
                    [ "EntryImportedFromComdirect"; "EntryRecategorized"; "EntryRecategorized"; "EntryLinkedToYnab" ]
                    "beide Review-Schritte plus Entstehung und Verknüpfung stehen im Log"
            | other -> failtest $"erwartete Linked, war {other}"

        testCase "ein erfolgreicher Sende-Versuch stößt den Spiegel genau einmal an" <| fun () ->
            // ledger-h4p6c, ADR 0014 Punkt 2.
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -8.40m) []
            let ynabTxId = $"ynab-{txId}"
            let mutable triggerCount = 0
            let triggerMirror () = triggerCount <- triggerCount + 1

            pushBankImports
                (DateTime(2026, 3, 8, 10, 0, 0, DateTimeKind.Utc))
                (PushFixtures.successfulPush ynabTxId)
                triggerMirror
                testAccountId
                [ cand ]
            |> Async.RunSynchronously
            |> ignore

            Expect.equal triggerCount 1 "genau ein Auslöser nach erfolgreich gesendetem Push"

        testCase "EntryLinkedToYnab steht schon im Log, wenn der Auslöser beim Import feuert" <| fun () ->
            // Sinngemäß dieselbe Reihenfolge-Sicherung wie bei `addCashExpense`, hier für
            // den Import-Push (`ledger-qvt84`): die ImportId fängt Duplikate zwar ab
            // (ADR 0004), aber ein dazwischenkommender Lauf soll trotzdem erst starten,
            // wenn die Verknüpfung dieses Sende-Versuchs schon im Log steht.
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -6.60m) []
            let ynabTxId = $"ynab-{txId}"
            let mutable eventTypesAtTriggerTime : string list option = None
            let triggerMirror () =
                let entryId = findEntryByLink ImportIdSystem importId |> Async.RunSynchronously
                eventTypesAtTriggerTime <-
                    entryId
                    |> Option.map (fun id ->
                        loadEventsForEntry id |> Async.RunSynchronously |> List.map (fun r -> r.EventType))

            pushBankImports
                (DateTime(2026, 3, 8, 14, 0, 0, DateTimeKind.Utc))
                (PushFixtures.successfulPush ynabTxId)
                triggerMirror
                testAccountId
                [ cand ]
            |> Async.RunSynchronously
            |> ignore

            match eventTypesAtTriggerTime with
            | Some types ->
                Expect.contains
                    types
                    "EntryLinkedToYnab"
                    "EntryLinkedToYnab steht schon im Log, wenn triggerMirror aufgerufen wird"
            | None -> failtest "die Buchung wurde im Auslöser-Callback nicht gefunden"

        testCase "ein gescheiterter Sende-Versuch löst keinen Spiegel-Lauf aus" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -9.10m) []
            let push (_: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async.Return (Error (YnabError.NetworkError "Timeout"))
            let mutable triggerCount = 0
            let triggerMirror () = triggerCount <- triggerCount + 1

            pushBankImports (DateTime(2026, 3, 8, 11, 0, 0, DateTimeKind.Utc)) push triggerMirror testAccountId [ cand ]
            |> Async.RunSynchronously
            |> ignore

            Expect.equal triggerCount 0 "kein Auslöser ohne erfolgreichen Sende-Versuch"

        testCase "kein neuer Versand (alles schon AlreadyImported) löst keinen Spiegel-Lauf aus" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -3.30m) []
            let ynabTxId = $"ynab-{txId}"
            let mutable triggerCount = 0
            let triggerMirror () = triggerCount <- triggerCount + 1

            pushBankImports
                (DateTime(2026, 3, 8, 12, 0, 0, DateTimeKind.Utc))
                (PushFixtures.successfulPush ynabTxId)
                triggerMirror
                testAccountId
                [ cand ]
            |> Async.RunSynchronously
            |> ignore
            triggerCount <- 0

            // Zweiter Versuch für dieselbe ImportId: schon verknüpft, nichts zu
            // senden (`AlreadyImported`, `SendResult = None`).
            pushBankImports
                (DateTime(2026, 3, 8, 13, 0, 0, DateTimeKind.Utc))
                (PushFixtures.successfulPush ynabTxId)
                triggerMirror
                testAccountId
                [ cand ]
            |> Async.RunSynchronously
            |> ignore

            Expect.equal triggerCount 0 "ohne neuen Versand gibt es nichts, was der Spiegel sofort sehen müsste"

        // Review-Fund zu banking-import-d0fey: Schreiben, Push und Verknüpfen liefen ohne Schreib-Sperre. Ein
        // Spiegel-Lauf während des Pushs verknüpfte die Buchung über die import_id, danach warf das Verknüpfen
        // hier an der bestehenden Verknüpfung. Belegt über einen echten, gesperrten Lauf (ledger-xqqnv).
        testCase "ein Spiegel-Lauf hält den Import-Push an, bis er fertig ist" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -8.80m) []
            let ynabTxId = $"ynab-{txId}"
            let mutable pushCalls = 0
            let push (prepared: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                pushCalls <- pushCalls + 1
                PushFixtures.successfulPush ynabTxId prepared

            let result =
                LedgerWriteGuardProbe.commandWaitsForMirror
                    (fun () ->
                        Expect.isNone
                            (findEntryByLink ImportIdSystem importId |> Async.RunSynchronously)
                            "während der Lauf hängt, gibt es zur ImportId keine Buchung"
                        Expect.equal pushCalls 0 "und keinen Push")
                    (pushBankImports (DateTime(2026, 3, 9, 10, 0, 0, DateTimeKind.Utc)) push noTrigger testAccountId [ cand ])

            match Map.tryFind (TransactionId txId) result.Outcomes with
            | Some (Linked (entryId, _)) ->
                let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
                Expect.equal
                    (recorded |> List.map (fun r -> r.EventType, r.Event.Actor))
                    [ "EntryImportedFromComdirect", ComdirectImport; "EntryLinkedToYnab", ComdirectImport ]
                    "Entstehung und Verknüpfung des Imports"
            | other -> failtest $"erwartete Linked, war {other}"

        testCase "der Spiegel-Auslöser nach dem Import-Push läuft erst nach Freigabe der Sperre" <| fun () ->
            let txId = $"tx-{Guid.NewGuid()}"
            let importId = $"import-{txId}"
            let cand = PushFixtures.candidate txId importId (eur -8.90m) []
            let trigger = LedgerWriteGuardProbe.SyncMirrorTrigger(2000)

            LedgerWriteGuardProbe.serialized (fun () ->
                let run =
                    Async.StartAsTask(
                        pushBankImports
                            (DateTime(2026, 3, 9, 10, 30, 0, DateTimeKind.Utc))
                            (PushFixtures.successfulPush $"ynab-{txId}")
                            trigger.Trigger
                            testAccountId
                            [ cand ])
                Expect.isTrue (run.Wait 10000) "Befehl beendet")

            Expect.equal trigger.FinishedInTime (Some true) "der Lauf des Auslösers endet in der Frist, die Sperre ist schon frei"

        // Review-Fund zu banking-import-d0fey: eine Ausnahme beim Verknüpfen einer Buchung brach den ganzen Push ab,
        // die übrigen Buchungen bekamen keinen Ausgang und der Spiegel keinen Auslöser.
        testCase "scheitert die Verknüpfung einer Buchung, behalten die übrigen ihren Ausgang und der Spiegel wird angestoßen" <| fun () ->
            let brokenTx, okTx = $"tx-{Guid.NewGuid()}", $"tx-{Guid.NewGuid()}"
            let brokenImport, okImport = $"import-{brokenTx}", $"import-{okTx}"
            let candidates =
                [ PushFixtures.candidate brokenTx brokenImport (eur -1.10m) []
                  PushFixtures.candidate okTx okImport (eur -2.20m) [] ]
            // Zwischen Schreiben und Verknüpfen trägt die eine Buchung schon die Verknüpfung mit derselben YNAB-Id
            // (wie nach einem Spiegel-Lauf), das Verknüpfen wirft an ihr.
            let push (prepared: PreparedTransaction list) : Async<YnabResult<TransactionCreateResult>> =
                async {
                    let! broken = findEntryByLink ImportIdSystem brokenImport
                    do!
                        appendAndApply [
                            { EntryId = broken.Value
                              OccurredAt = DateTime(2026, 3, 9, 11, 0, 0, DateTimeKind.Utc)
                              Actor = YnabMirror
                              Body = EntryLinkedToYnab { YnabTransactionId = $"ynab-{brokenTx}" } }
                        ]
                    return!
                        async.Return (
                            Ok {
                                emptyCreateResult with
                                    Created =
                                        prepared
                                        |> List.map (fun p ->
                                            ({ TransactionId = p.TransactionId; ImportId = p.ImportId; YnabTransactionId = (let (TransactionId t) = p.TransactionId in $"ynab-{t}") }
                                                : CreatedTransactionResult))
                            })
                }
            let mutable triggerCount = 0

            let result =
                pushBankImports
                    (DateTime(2026, 3, 9, 11, 0, 0, DateTimeKind.Utc))
                    push
                    (fun () -> triggerCount <- triggerCount + 1)
                    testAccountId
                    candidates
                |> Async.RunSynchronously

            match Map.tryFind (TransactionId okTx) result.Outcomes with
            | Some (Linked _) -> ()
            | other -> failtest $"die andere Buchung sollte Linked sein, war {other}"
            match Map.tryFind (TransactionId brokenTx) result.Outcomes with
            | Some (WrittenNotLinked _) -> ()
            | other -> failtest $"die Buchung mit gescheiterter Verknüpfung sollte WrittenNotLinked sein, war {other}"
            Expect.equal triggerCount 1 "der Spiegel wird angestoßen"

        // Review-Fund zu banking-import-d0fey: ein erneuter Abruf sendete die frisch klassifizierten Bankdaten, nicht
        // BBs Stand. Ein in BB gesetzter Übertrag braucht die Übertrags-Payee, die der Sammel-Push nicht kennt.
        testCase "erneut gesendet: der Request trägt BBs Stand, ein Übertrag geht nicht in den Sammel-Push" <| fun () ->
            let request = PushFixtures.dummyRequest "import-x"
            let category = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Haushalt" }
            let imported = replay [ PushFixtures.importedEvent () ] |> Option.get
            let entry =
                { imported with
                    Payee = Some "Drogerie in BB"
                    Memo = Some "Memo in BB"
                    Category = Some category
                    FlagColor = Some "purple" }
            match importResendRequest request entry with
            | Ok sent ->
                let (YnabCategoryId categoryId) = category.CategoryId
                Expect.equal sent.CategoryId (Some (categoryId.ToString())) "BBs Kategorie"
                Expect.equal (sent.PayeeName, sent.Memo, sent.FlagColor) ("Drogerie in BB", "Memo in BB", Some "purple") "BBs Payee, Memo, Flag"
                Expect.equal (sent.ImportId, sent.AccountId) (request.ImportId, request.AccountId) "import_id und Konto bleiben"
            | Error reason -> failtest $"erwartete einen Request, war {reason}"
            let transfer = { entry with Category = None; TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid())) }
            Expect.equal (importResendRequest request transfer) (Error importResendTransferReason) "Übertrag über Erneut senden"

    ]

// ============================================
// summarizeLedgerWriteFailures: ein gescheitertes Kassenbuch-Schreiben darf nie still
// bleiben (Verifier-Fund, Iteration 3, extrahiert damit `Server.Api.importToYnab`s
// Sichtbarmachen ohne HTTP testbar ist).
// ============================================

[<Tests>]
let pushArrivalTests =
    let prepared = PushFixtures.prepared "tx-ausgang" "import-ausgang"
    testList "Ledger Ausgang eines Versands (rein, ledger-xqqnv)" [
        testCase "Einzel-Post: Ok mit Id ist verknüpft" <| fun () ->
            Expect.equal (singlePushArrival (Ok "ynab-1")) (ArrivedLinked "ynab-1") "verknüpft"
            Expect.equal (arrivalEvent (ArrivedLinked "ynab-1")) (Some (EntryLinkedToYnab { YnabTransactionId = "ynab-1" })) "EntryLinkedToYnab"
            Expect.isTrue (arrivalTriggersMirror (ArrivedLinked "ynab-1")) "Spiegel"

        testCase "Einzel-Post: 409 ist angekommen ohne Id, kein Ereignis, Spiegel" <| fun () ->
            Expect.equal (singlePushArrival (Error ImportIdAlreadyInYnab)) ArrivedWithoutId "angekommen"
            Expect.isNone (arrivalEvent ArrivedWithoutId) "kein Ereignis"
            Expect.isTrue (arrivalTriggersMirror ArrivedWithoutId) "Spiegel"

        testCase "Einzel-Post: ein anderer Fehler ist gescheitert, mit Grund, ohne Spiegel" <| fun () ->
            let err = YnabError.NetworkError "weg"
            let arrival = singlePushArrival (Error err)
            Expect.equal arrival (PushFailedBecause (ynabErrorText err)) "gescheitert"
            Expect.equal (arrivalEvent arrival) (Some (EntryPushToYnabFailed { Reason = ynabErrorText err })) "Fehlschlag"
            Expect.isFalse (arrivalTriggersMirror arrival) "kein Spiegel"

        testCase "Sammel-Post: die Id in Created ist verknüpft" <| fun () ->
            let created = { emptyCreateResult with Created = [ { TransactionId = prepared.TransactionId; ImportId = prepared.ImportId; YnabTransactionId = "ynab-2" } ] }
            Expect.equal (batchPushArrival prepared (Ok created)) (ArrivedLinked "ynab-2") "verknüpft"

        testCase "Sammel-Post: die import_id in duplicate_import_ids ist angekommen ohne Id" <| fun () ->
            let created = { emptyCreateResult with DuplicateImportIds = [ prepared.ImportId ] }
            Expect.equal (batchPushArrival prepared (Ok created)) ArrivedWithoutId "angekommen"

        testCase "Sammel-Post: nicht angelegt ist gescheitert" <| fun () ->
            let created = { emptyCreateResult with DuplicateImportIds = [ "import-fremd" ] }
            Expect.equal (batchPushArrival prepared (Ok created)) (PushFailedBecause "YNAB hat die Buchung nicht angelegt") "gescheitert"

        testCase "Sammel-Post: nicht auswertbar ist gescheitert" <| fun () ->
            let created = { emptyCreateResult with ResponseUnparseable = true }
            Expect.equal (batchPushArrival prepared (Ok created)) (PushFailedBecause "Die Antwort von YNAB war nicht auswertbar") "gescheitert"

        testCase "Sammel-Post: ein Sende-Fehler ist gescheitert, mit dem Fehlertext" <| fun () ->
            let err = YnabError.NetworkError "weg"
            Expect.equal (batchPushArrival prepared (Error err)) (PushFailedBecause (ynabErrorText err)) "gescheitert"
    ]

[<Tests>]
let summarizeLedgerWriteFailuresTests =
    testList "summarizeLedgerWriteFailures" [

        testCase "keine LedgerWriteFailed-Fälle ergeben None" <| fun () ->
            let result : ImportPushResult = {
                Outcomes =
                    Map.ofList [
                        TransactionId "tx-1", Linked (newEntryId (), "ynab-1")
                        TransactionId "tx-2", AlreadyImported (newEntryId ())
                    ]
                SendResult = None
            }
            Expect.isNone (summarizeLedgerWriteFailures result) "ohne Fehlschlag gibt es nichts zusammenzufassen"

        testCase "LedgerWriteFailed-Fälle werden gezählt und ihre Meldungen zusammengefasst" <| fun () ->
            // Regressionstest: vorher blieb ein gescheitertes Kassenbuch-Schreiben in
            // `importToYnab` unsichtbar (die SyncTransaction blieb unverändert, kein
            // Fehler, die Session schloss trotzdem ab).
            let result : ImportPushResult = {
                Outcomes =
                    Map.ofList [
                        TransactionId "tx-1", Linked (newEntryId (), "ynab-1")
                        TransactionId "tx-2", LedgerWriteFailed "Kategorie und Splits schließen sich aus"
                        TransactionId "tx-3", LedgerWriteFailed "UNIQUE constraint failed"
                    ]
                SendResult = None
            }
            match summarizeLedgerWriteFailures result with
            | Some (count, messages) ->
                Expect.equal count 2 "beide gescheiterten Buchungen werden gezählt"
                Expect.stringContains messages "Kategorie und Splits schließen sich aus" "erste Meldung enthalten"
                Expect.stringContains messages "UNIQUE constraint failed" "zweite Meldung enthalten"
            | None -> failtest "sollte Some liefern, zwei Buchungen sind gescheitert"
    ]
