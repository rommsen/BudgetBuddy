module LedgerCounterpartTakeoverTests

// Der Import der anderen Seite ersetzt beim Abruf die Gegenbuchung, die BB für einen Übertrag angelegt hat (ledger-xbgv2,
// ADR 0113 Nachtrag ledger-xbgv2).
//
//  * reine Domäne: die Treffer-Funktion (`counterpartFor`, `assignCounterpartTakeovers`) je Grenze;
//  * Befehle gegen In-Memory-SQLite: `pushBankImports` ersetzt, `revokeCounterpartTakeover` stellt den Stand
//    davor her oder lehnt ab, Aufheben löst die Verbindung, wenn beide Seiten Bankimporte sind (an BBs eigener
//    Gegenbuchung gilt R1, `LedgerTransferPairWithoutYnabTests`);
//  * Lesesichten: Bankvergleich, Tag der ersetzten Gegenbuchung in allen vier Lesern, Historie.
// Den Abruf von Comdirect und ING samt Zählern prüfen `BankImportTests` und `IngImportTests`.
// Alle Namen, Beträge und Ids sind künstlich.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Server.Users
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open CounterpartTakeoverFixture

let private run (work: Async<'T>) = Async.RunSynchronously work
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 10)

// ============================================
// Rein: Treffer-Funktion
// ============================================

let private ownAccount = LedgerAccountId (Guid.NewGuid())
let private otherAccount = LedgerAccountId (Guid.NewGuid())

/// Eine Gegenbuchung aus BB über `amount` am `date` im Konto `account`, mit lebendem ganzen Partner. `CreatedAt` legt die
/// Reihenfolge des Anlegens fest.
let private candidate (account: LedgerAccountId) (amount: decimal) (date: DateTime) (createdAt: int64) : CounterpartCandidate =
    let counterpartId, partnerId = newEntryId (), newEntryId ()
    let partner =
        { (replay [
              { EntryId = partnerId; OccurredAt = at; Actor = IngImport
                Body = EntryImportedFromIng {
                    AccountId = otherAccount; ImportId = "ING:rein"; Date = date; Amount = eur -amount; Payee = Some "Max"
                    Memo = None; Cleared = Uncleared; Approved = false } } ]
           |> Option.get) with
            TransferEntryId = Some counterpartId }
    let counterpart =
        transferPairEvents (romanAt at) partner None (CounterpartAdded (counterpartId, account, None, "ING"))
        |> replay
        |> Option.get
    { Entry = counterpart; CreatedAsCounterpartInBb = true; IsBankImport = false; Partner = Some partner; CreatedAt = createdAt }

let private hit (candidates: CounterpartCandidate list) (amount: decimal) (date: DateTime) : EntryId option =
    counterpartFor candidates ownAccount (eur amount) date |> Option.map (fun c -> c.Entry.Id)

[<Tests>]
let matchTests =
    testList "Import ersetzt Gegenbuchung: Treffer (rein)" [
        testCase "4 Tage vor oder nach dem Umsatz trifft, 5 nicht" <| fun () ->
            let c = candidate ownAccount 100m day 1L
            for offset in [ -4.0; 4.0 ] do
                Expect.equal (hit [ c ] 100m (day.AddDays offset)) (Some c.Entry.Id) $"Abstand {offset} trifft"
            for offset in [ -5.0; 5.0 ] do
                Expect.isNone (hit [ c ] 100m (day.AddDays offset)) $"Abstand {offset} trifft nicht"

        testCase "anderer Betrag und anderes Konto treffen nicht" <| fun () ->
            Expect.isNone (hit [ candidate ownAccount 100m day 1L ] 100.01m day) "anderer Betrag"
            Expect.isNone (hit [ candidate otherAccount 100m day 1L ] 100m day) "anderes Konto"

        testCase "gelöschte Gegenbuchung, Gegenbuchung ohne lebenden Partner und die einer Split-Zeile treffen nicht" <| fun () ->
            let c = candidate ownAccount 100m day 1L
            let deleted = { c with Entry = { c.Entry with Removal = Some DeletedInBb } }
            let partnerDeleted = { c with Partner = c.Partner |> Option.map (fun p -> { p with Removal = Some DeletedInBb }) }
            let noPartner = { c with Partner = None }
            let splitLine =
                { c with
                    Partner =
                        c.Partner
                        |> Option.map (fun p ->
                            { p with
                                Splits =
                                    [ { Target = ToTransfer (LedgerAccountId (Guid.NewGuid()), "Comdirect"); Amount = eur -60m; Memo = None }
                                      { Target = Uncategorized; Amount = eur -40m; Memo = None } ] }) }
            for label, cand in [ "gelöscht", deleted; "Partner gelöscht", partnerDeleted; "ohne Partner", noPartner; "Split-Zeile", splitLine ] do
                Expect.isNone (hit [ cand ] 100m day) label

        testCase "eine Buchung, die keine von BB angelegte Gegenbuchung ist (Bankimport, Erfassung), trifft nicht" <| fun () ->
            let c = candidate ownAccount 100m day 1L
            Expect.isNone (hit [ { c with IsBankImport = true } ] 100m day) "Bankimport"
            Expect.isNone (hit [ { c with CreatedAsCounterpartInBb = false } ] 100m day) "Erfassung oder Spiegel"

        testCase "bei zwei Treffern gewinnt der kleinere Abstand, bei Gleichstand die früher angelegte" <| fun () ->
            let near = candidate ownAccount 100m (day.AddDays 1.0) 9L
            let far = candidate ownAccount 100m (day.AddDays -3.0) 1L
            Expect.equal (hit [ far; near ] 100m day) (Some near.Entry.Id) "kleinerer Abstand"
            let early = candidate ownAccount 100m (day.AddDays -2.0) 3L
            let late = candidate ownAccount 100m (day.AddDays 2.0) 7L
            Expect.equal (hit [ late; early ] 100m day) (Some early.Entry.Id) "früher angelegt"

        testCase "zwei Umsätze auf dieselbe Gegenbuchung: der erste bekommt sie, der zweite keine" <| fun () ->
            let c = candidate ownAccount 100m day 1L
            let imports = [ for key in [ "erster"; "zweiter" ] -> { Key = key; AccountId = ownAccount; Amount = eur 100m; Date = day } ]
            let assigned = assignCounterpartTakeovers [ c ] imports
            Expect.equal (assigned |> Map.map (fun _ (counterpart, _) -> counterpart.Id)) (Map.ofList [ "erster", c.Entry.Id ]) "nur der erste"
    ]

// ============================================
// Befehle und Lesesichten gegen In-Memory-SQLite
// ============================================

/// Ein Übertrag aus einem ING-Konto ins Comdirect-Konto, beide gespeichert, dazu ein Comdirect-Umsatz, der BBs
/// Gegenbuchung ersetzt hat (über das echte `pushBankImports`).
type private Scene = {
    Pair: SeededPair
    Imported: EntryId
    Ing: LedgerAccountId
    Comdirect: LedgerAccountId
    IngName: string
    ComdirectName: string
}

/// Wie `scene`, mit der Wahl, ob das Comdirect-Konto im Kassenbuch steht (`saveComdirect`), und dem Ergebnis des Abrufs.
let private sceneWith (saveComdirect: bool) : Scene * ImportPushResult =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let ing, comdirect = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    let ingYnab, comdirectYnab = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    let ingName, comdirectName = $"ING {suffix}", $"Comdirect {suffix}"
    saveAccount ing ingYnab ingName
    if saveComdirect then saveAccount comdirect comdirectYnab comdirectName
    let pair = seedPair ing ingYnab ingName comdirect comdirectYnab comdirectName day -100m
    let reference = $"xbgv2-{Guid.NewGuid():N}"
    let result = pushBankImports at comdirect [ importCandidate reference 100m (day.AddDays 1.0) ] |> run
    let imported = findEntryByLink ImportIdSystem $"BB:{reference}" |> run |> Option.get
    { Pair = pair; Imported = imported; Ing = ing; Comdirect = comdirect; IngName = ingName; ComdirectName = comdirectName }, result

let private scene () : Scene = sceneWith true |> fst

let private descriptions (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> run |> List.map (fun r -> Ledger.QueryHandlers.ReadModel.describe r.Event.Body)

let private viewOf (entryId: EntryId) : LedgerEntryView =
    let (EntryId g) = entryId
    Ledger.QueryHandlers.getLedgerEntry g |> run |> Option.get

[<Tests>]
let handlerTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())
    // Geteilt: die In-Memory-DB, nacheinander in `TestGroups.InMemoryDb`; jeder Testfall hat eigene Konten und Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Import ersetzt Gegenbuchung: Befehle und Lesesichten" [

        testCase "der ersetzte Umsatz trägt den Payee der Bank ohne Regel-Override, das Memo und keine Kategorie" <| fun () ->
            let s, result = sceneWith true
            Expect.equal (result.Outcomes |> Map.toList |> List.map snd) [ ReplacedTransferCounterpart s.Imported ] "als Ersetzen gemeldet"
            let entry = entryOf s.Imported
            Expect.equal entry.Payee (Some "Max Beispiel") "Payee der Bank"
            Expect.equal entry.Memo (Some "Umbuchung Ref: x") "Memo"
            Expect.isNone entry.Category "keine Kategorie"
            Expect.equal entry.TransferAccountId (entryOf s.Pair.Counterpart).TransferAccountId "Gegenkonto wie die Gegenbuchung"

        // Review ledger-xbgv2: fehlt das Konto der Partnerseite im Kassenbuch, stand in der Historie „Konto“. Jetzt ersetzt
        // der Umsatz nicht und läuft durch die Duplikatprüfung (hier mit ihrer Wartemarke).
        testCase "fehlt das Konto der Partnerseite im Kassenbuch, ersetzt der Umsatz nicht und wartet mit der Wartemarke der Prüfung" <| fun () ->
            let ing, comdirect = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
            let pair = seedPair ing (YnabAccountId (Guid.NewGuid())) "ING" comdirect (YnabAccountId (Guid.NewGuid())) "Comdirect" day -100m
            let reference = $"xbgv2-{Guid.NewGuid():N}"
            let hold : EntryHeldAsPossibleDuplicatePayload =
                { Reason = transferDuplicateReason day
                  MatchYnabTransactionId = ""
                  MatchEntryId = Some pair.Counterpart
                  Match = { Date = day; Amount = eur 100m; Payee = None; CategoryName = None } }
            let candidate = { importCandidate reference 100m (day.AddDays 1.0) with Hold = Some hold }
            let result = pushBankImports at comdirect [ candidate ] |> run
            let imported = findEntryByLink ImportIdSystem $"BB:{reference}" |> run |> Option.get
            Expect.equal (result.Outcomes |> Map.toList |> List.map snd) [ HeldAsPossibleDuplicate imported ] "wartet"
            Expect.equal (eventTypesOf imported) [ "EntryImportedFromComdirect"; "EntryHeldAsPossibleDuplicate" ] "kein Ersetzen"
            Expect.isNone (entryOf pair.Counterpart).Removal "Gegenbuchung lebt"
            Expect.equal (entryOf pair.Partner).TransferEntryId (Some pair.Counterpart) "Partnerseite unverändert"

        testCase "Bankvergleich: nach dem Ersetzen zählt der Betrag im bestätigten Saldo, nicht unter „noch nicht bei der Bank“" <| fun () ->
            let s = scene ()
            saveBankBalance s.Comdirect { Amount = eur 100m; ObservedAt = at } |> run
            let (LedgerAccountId raw) = s.Comdirect
            let c = Ledger.QueryHandlers.getBankComparison () |> run |> List.find (fun c -> c.AccountId = raw)
            Expect.equal (c.ConfirmedBalance, c.NotYetAtBank) (eur 100m, eur 0m) "bestätigt, nichts offen"

        testCase "Rückgängig: Gegenbuchung lebt und ist Partner, der Umsatz ist kein Übertrag und wartet mit ihr als Treffer" <| fun () ->
            let s = scene ()
            Expect.equal (revokeCounterpartTakeover (romanAt at) s.Imported |> run) (Ok ()) "zurückgenommen"
            let import, partner, counterpart = entryOf s.Imported, entryOf s.Pair.Partner, entryOf s.Pair.Counterpart
            Expect.isNone counterpart.Removal "Gegenbuchung lebt"
            Expect.equal (wholeTransferPartner partner (Some counterpart) |> Option.map (fun e -> e.Id)) (Some s.Pair.Counterpart) "wieder Partner"
            Expect.equal (import.TransferEntryId, import.TransferAccountId) (None, None) "kein Übertrag"
            Expect.equal import.Payee (Some "Max Beispiel") "Payee bleibt"
            Expect.isTrue (isAwaitingDuplicateDecision import) "wartet als „doppelt?“"
            Expect.equal (import.PossibleDuplicate |> Option.bind (fun h -> h.MatchEntryId)) (Some s.Pair.Counterpart) "Treffer ist die Gegenbuchung"
            Expect.equal (balanceOf s.Comdirect) 200m "beide zählen, wie vor dem Ersetzen mit „doppelt?“"
            Expect.isNone (viewOf s.Imported).ReplacedCounterpartDate "kein Hinweis mehr"

        testCase "Rückgängig nach einer Änderung am Umsatz oder an der Partnerseite lehnt ohne Ereignis ab" <| fun () ->
            for changeImport in [ true; false ] do
                let s = scene ()
                if changeImport then setEntryMemo (romanAt at) s.Imported "anders" |> run |> ignore
                else setEntryMemo (romanAt at) s.Pair.Partner "anders" |> run |> ignore
                let before = eventTypesOf s.Imported, eventTypesOf s.Pair.Counterpart, eventTypesOf s.Pair.Partner
                Expect.equal (revokeCounterpartTakeover (romanAt at) s.Imported |> run) (Error counterpartTakeoverChangedText) $"abgelehnt (Import geändert: {changeImport})"
                Expect.equal (eventTypesOf s.Imported, eventTypesOf s.Pair.Counterpart, eventTypesOf s.Pair.Partner) before "kein Ereignis"

        testCase "Rückgängig an einer Buchung, die nichts ersetzt hat, lehnt mit eigenem Satz ab" <| fun () ->
            let s = scene ()
            Expect.equal (revokeCounterpartTakeover (romanAt at) s.Pair.Partner |> run) (Error counterpartTakeoverMissingText) "nichts ersetzt"

        testCase "Aufheben am Import löst die Verbindung: die ING-Seite lebt, ist kein Übertrag und trägt ihren Payee" <| fun () ->
            let s = scene ()
            Expect.isOk (setEntryCategory (romanAt at) s.Imported None |> run) "aufgehoben"
            let import, partner = entryOf s.Imported, entryOf s.Pair.Partner
            Expect.isNone partner.Removal "andere Seite lebt"
            Expect.equal (partner.TransferEntryId, partner.TransferAccountId) (None, None) "andere Seite kein Übertrag"
            Expect.equal partner.Payee (Some "Max Beispiel") "andere Seite mit ihrem Payee"
            Expect.equal (eventTypesOf s.Pair.Partner |> List.last) "TransferCounterpartUnlinkedInBb" "gelöst"
            Expect.equal (import.TransferEntryId, import.Payee) (None, Some "Max Beispiel") "handelnde Seite normal"

        testCase "Aufheben an der ING-Seite löst die Verbindung: der Import lebt, ist kein Übertrag, die ING-Seite hat die Kategorie" <| fun () ->
            let s = scene ()
            let category : CategoryRef =
                { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-00000000b9a2"); CategoryName = "Umbuchung xbgv2" }
            upsertCategories [ { Id = category.CategoryId; Name = category.CategoryName; GroupName = "Alltag"; Available = None } ] |> run
            Expect.isOk (setEntryCategory (romanAt at) s.Pair.Partner (Some category.CategoryId) |> run) "aufgehoben"
            let import, partner = entryOf s.Imported, entryOf s.Pair.Partner
            Expect.equal partner.Category (Some category) "handelnde Seite mit der gewählten Kategorie"
            Expect.isNone import.Removal "Import lebt"
            Expect.equal (import.TransferEntryId, import.TransferAccountId, import.Payee) (None, None, Some "Max Beispiel") "Import normal mit Payee"
            Expect.equal (balanceOf s.Comdirect) 100m "Comdirect-Konto unverändert"

        // Review ledger-xbgv2: fehlte das eigene Konto, stand in der Historie der anderen Seite „Konto“.
        testCase "Aufheben am Import ohne sein Konto im Kassenbuch lehnt mit festem Satz ab, ohne Ereignis" <| fun () ->
            let s = sceneWith false |> fst
            let before = eventTypesOf s.Imported, eventTypesOf s.Pair.Partner
            Expect.equal
                (setEntryCategory (romanAt at) s.Imported None |> run |> Result.map ignore)
                (Error transferUnlinkAccountUnknownText)
                "abgelehnt"
            Expect.equal (eventTypesOf s.Imported, eventTypesOf s.Pair.Partner) before "kein Ereignis"

        testCase "Ziel wechseln an einer Seite, deren andere Seite ein Bankimport ist, lehnt weiter ab" <| fun () ->
            let s = scene ()
            let third = LedgerAccountId (Guid.NewGuid())
            let thirdYnab = YnabAccountId (Guid.NewGuid())
            saveAccount third thirdYnab $"Tagesgeld {Guid.NewGuid():N}"
            Expect.equal (setEntryTransfer (romanAt at) s.Imported third |> run |> Result.map ignore) (Error transferPartnerBankImportReason) "R1"

        testCase "Historie: Übernehmen, Wegnehmen, Rückgängig und Lösen mit festen Sätzen" <| fun () ->
            let s = scene ()
            Expect.contains (descriptions s.Imported) $"Beim Abruf als andere Seite des Übertrags mit {s.IngName} übernommen" "am Import"
            Expect.contains (descriptions s.Pair.Counterpart) "Weggenommen: durch den Import der Bank ersetzt" "an der Gegenbuchung"
            revokeCounterpartTakeover (romanAt at) s.Imported |> run |> ignore
            let revoked = "In BB zurückgenommen: der Import der Bank ersetzt die Gegenbuchung nicht mehr"
            Expect.contains (descriptions s.Imported) revoked "Rückgängig am Import"
            Expect.contains (descriptions s.Pair.Counterpart) revoked "Rückgängig an der Gegenbuchung"
            let t = scene ()
            setEntryCategory (romanAt at) t.Imported None |> run |> ignore
            Expect.contains (descriptions t.Pair.Partner) $"In BB gelöst: der Übertrag mit {t.ComdirectName} ist aufgehoben" "nach dem Lösen"
    ]

// ============================================
// Die offene Frage an der Gegenbuchung (ledger-w2gaw)
// ============================================

let private questionOf (id: EntryId) : EntryQuestion option = (entryOf id).OpenQuestion

/// Ein Paar in zwei gespeicherten Konten; Roman fragt Lena zur Gegenbuchung. Liefert Paar, Zielkonto und Frage.
let private askedPair () : SeededPair * LedgerAccountId * EntryQuestion =
    let ing, comdirect = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    let ingYnab, comdirectYnab = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    saveAccount ing ingYnab "ING"
    saveAccount comdirect comdirectYnab "Comdirect"
    let pair = seedPair ing ingYnab "ING" comdirect comdirectYnab "Comdirect" day -100m
    Expect.isOk (askUser (romanAt (at.AddHours -1.0)) knownUsers Guid.NewGuid pair.Counterpart lenaUserId |> run) "gefragt"
    pair, comdirect, (questionOf pair.Counterpart).Value

/// Die sichtbaren Buchungen mit dieser Frage in „Fragen an dich“.
let private entriesAsking (question: EntryQuestion) : EntryId list =
    Ledger.QueryHandlers.getOpenQuestionEntries ()
    |> run
    |> List.filter (fun e -> e.OpenQuestion |> Option.exists (fun q -> q.QuestionId = question.QuestionId))
    |> List.map (fun e -> EntryId e.Id)

let private expectReplayEqualsState (ids: EntryId list) =
    for id in ids do Expect.equal (replayedOf id) (entryOf id) "Replay = Zustand"

[<Tests>]
let questionTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            Server.UserStore.initializeUsersSchema ()
            body ())
    // Geteilt: die In-Memory-DB, nacheinander in `TestGroups.InMemoryDb`; jeder Testfall hat eigene Konten und Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Import ersetzt Gegenbuchung: offene Frage" [

        // Bug ledger-w2gaw: die Frage blieb an der weggenommenen Gegenbuchung und verschwand ohne Hinweis bei der Gefragten.
        testCase "der Import übernimmt die offene Frage mit Id, Fragendem, Gefragtem und Zeitpunkt, sie steht genau einmal da" <| fun () ->
            let pair, comdirect, question = askedPair ()
            let imported = replaceByImport at pair
            Expect.equal (questionOf imported) (Some question) "dieselbe Frage"
            Expect.equal
                (eventTypesOf imported)
                [ "EntryImportedFromComdirect"; "EntryQuestionReopened"; "EntryTookOverTransferCounterpartOnImport" ]
                "die Frage vor dem Ersetzen"
            Expect.equal (entriesAsking question) [ imported ] "Fragen an dich"
            let (LedgerAccountId account), (UserId lena) = comdirect, lenaUserId
            let page =
                Ledger.QueryHandlers.getLedgerEntriesPage
                    { AccountId = Some account; Scope = EveryAccount; Page = 0; PageSize = 100; LocallyRemoved = 0; IncludeDeleted = false
                      OnlyNeedsReview = false; QuestionFor = Some lena; WithoutCategory = false; CategoryIds = []; DateFrom = None
                      DateTo = None; Search = None; AmountMin = None; AmountMax = None; AmountDirection = AllDirections
                      Sort = LedgerSort.defaultSort }
                |> run
            Expect.equal (page.Entries |> List.map (fun e -> EntryId e.Id)) [ imported ] "Liste „An Lena“"
            Expect.equal page.QuestionCounts (countsOf [ lenaUserId, 1 ]) "Zähler"
            let history = Ledger.QueryHandlers.getEntryHistory (let (EntryId id) = imported in id) |> run
            Expect.contains (history |> List.map (fun l -> l.Description)) "Frage an Lena von der Gegenbuchung übernommen" "Historie"
            expectReplayEqualsState [ imported; pair.Counterpart; pair.Partner ]

        testCase "ohne offene Frage entstehen dieselben Ereignisse wie bisher, Memo und Prüfvermerk gehen nicht über" <| fun () ->
            for asked in [ false; true ] do
                let s =
                    if asked then
                        // Eine schon erledigte Frage zählt nicht als offen.
                        let pair, _, question = askedPair ()
                        Expect.isOk (resolveQuestion (lenaAt at) knownUsers pair.Counterpart question.QuestionId |> run) "erledigt"
                        pair
                    else
                        (scene ()).Pair
                let imported = if asked then replaceByImport at s else (entryOf s.Partner).TransferEntryId.Value
                Expect.equal (eventTypesOf imported) [ "EntryImportedFromComdirect"; "EntryTookOverTransferCounterpartOnImport" ] "am Import"
                Expect.equal (eventTypesOf s.Counterpart |> List.last) "TransferCounterpartRemovedInBb" "an der Gegenbuchung"
                Expect.equal (eventTypesOf s.Partner |> List.last) "TransferCounterpartReplacedOnImport" "an der Partnerseite"
                Expect.equal ((entryOf imported).Memo, (entryOf imported).Approved) (Some "Umbuchung Ref: x", false) "Memo und Prüfvermerk"

        testCase "„Erledigt“ am Import schließt die Frage" <| fun () ->
            let pair, _, question = askedPair ()
            let imported = replaceByImport at pair
            Expect.isOk (resolveQuestion (lenaAt at) knownUsers imported question.QuestionId |> run) "erledigt"
            Expect.isEmpty (entriesAsking question) "nirgends mehr offen"

        testCase "Rückgängig: die Frage steht wieder an der Gegenbuchung, am Import auch nach „Ist neu“ nicht" <| fun () ->
            let pair, _, question = askedPair ()
            let imported = replaceByImport at pair
            Expect.equal (revokeCounterpartTakeover (romanAt at) imported |> run) (Ok ()) "zurückgenommen"
            Expect.equal (questionOf pair.Counterpart, questionOf imported) (Some question, None) "nur an der Gegenbuchung"
            Expect.isOk (confirmEntryIsNew (romanAt at) imported |> run) "Ist neu"
            Expect.equal (entriesAsking question) [ pair.Counterpart ] "nach „Ist neu“ genau einmal"
            expectReplayEqualsState [ imported; pair.Counterpart; pair.Partner ]

        testCase "ist die Frage am Import erledigt, zurückgenommen oder neu gestellt, lehnt Rückgängig ohne Ereignis ab" <| fun () ->
            let changes : (string * (EntryId -> EntryQuestion -> Async<Result<QuestionOutcome, string>>)) list =
                [ "erledigt", fun id question -> resolveQuestion (lenaAt at) knownUsers id question.QuestionId
                  "zurückgenommen", fun id question -> withdrawQuestion (romanAt at) knownUsers id question.QuestionId
                  "neu gestellt", fun id _ -> askUser (romanAt at) knownUsers Guid.NewGuid id maxUser.Id ]
            for label, change in changes do
                let pair, _, question = askedPair ()
                let imported = replaceByImport at pair
                Expect.isOk (change imported question |> run) label
                let before = eventTypesOf imported, eventTypesOf pair.Counterpart, eventTypesOf pair.Partner
                Expect.equal (revokeCounterpartTakeover (romanAt at) imported |> run) (Error counterpartTakeoverChangedText) label
                Expect.equal (eventTypesOf imported, eventTypesOf pair.Counterpart, eventTypesOf pair.Partner) before $"{label}: kein Ereignis"
    ]

// ============================================
// Der Tag der ersetzten Gegenbuchung in allen Lesern
// ============================================

/// Eine Seite nur dieses Kontos.
let private pageQueryOn (account: LedgerAccountId) : LedgerEntryPageQuery =
    let (LedgerAccountId id) = account
    { AccountId = Some id; Scope = EveryAccount; Page = 0; PageSize = 100; LocallyRemoved = 0; IncludeDeleted = false; OnlyNeedsReview = false
      QuestionFor = None; WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None; Search = None
      AmountMin = None; AmountMax = None; AmountDirection = AllDirections; Sort = LedgerSort.defaultSort }

[<Tests>]
let readerTests =
    // Geteilt: die In-Memory-DB, nacheinander in `TestGroups.InMemoryDb`; jeder Testfall hat eigene Konten und Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Import ersetzt Gegenbuchung: Tag der ersetzten Gegenbuchung je Leser" [
        // Review ledger-xbgv2: jeder der drei Leser hängt `withReplacedCounterpart` an; ein vergessener Leser zeigte den
        // Hinweis mit „Rückgängig“ dort nicht.
        let readers : (string * (LedgerAccountId -> EntryId -> LedgerEntryView option)) list =
            [ "getLedgerEntriesPage",
              fun account (EntryId id) ->
                  (Ledger.QueryHandlers.getLedgerEntriesPage (pageQueryOn account) |> run).Entries
                  |> List.tryFind (fun e -> e.Id = id)
              "getLedgerEntry", fun _ (EntryId id) -> Ledger.QueryHandlers.getLedgerEntry id |> run
              "getReviewQueue",
              fun _ (EntryId id) -> Ledger.QueryHandlers.getReviewQueue () |> run |> List.tryFind (fun e -> e.Id = id) ]
        for name, read in readers ->
            testCase $"{name}: der Tag steht am Import, solange Rückgängig frei ist, nach einer Änderung an einer der Seiten nicht mehr" <| fun () ->
                initializeLedgerSchema ()
                global.Persistence.initializeDatabase ()
                let s = scene ()
                let importView (scene: Scene) = Expect.wantSome (read scene.Comdirect scene.Imported) "Import gelesen"
                Expect.equal (importView s).ReplacedCounterpartDate (Some day) "Tag der Gegenbuchung"
                // Die Warteschlange enthält die Partnerseite nur, solange sie zu prüfen ist.
                read s.Ing s.Pair.Partner
                |> Option.iter (fun v -> Expect.isNone v.ReplacedCounterpartDate "an der Partnerseite nicht")
                for changeImport in [ true; false ] do
                    let t = scene ()
                    setEntryMemo (romanAt at) (if changeImport then t.Imported else t.Pair.Partner) "geändert" |> run |> ignore
                    Expect.isNone (importView t).ReplacedCounterpartDate $"nach der Änderung nicht mehr (Import geändert: {changeImport})"
    ]
