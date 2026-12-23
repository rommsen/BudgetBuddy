module LedgerTransferLinkTests

// Übertrag mit einer vorhandenen Buchung im Zielkonto verbinden, statt eine Gegenbuchung anzulegen (ledger-g4d0b,
// ADR 0113 Nachtrag ledger-g4d0b, ohne YNAB-Ziel).
//
//  * reine Domäne: die Auswahl der passenden Buchung (`transferLinkFor`) je Grenze, `apply` des Verbindens;
//  * Befehle gegen In-Memory-SQLite: `setEntryTransfer` ohne Werkzeuge verbindet oder legt an, Ziel wechseln (R1),
//    Aufheben löst von beiden Seiten mit der Kategorie von vor dem Verbinden, Löschen und Wiederherstellen;
//  * Lesesichten: `LedgerEntryView`, Historie, Bankvergleich.
// Dass BB mit YNAB-Ziel nie verbindet, prüft `LedgerTransferPairTests`. Alle Namen, Beträge und Ids sind künstlich.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open CounterpartTakeoverFixture

let private run (work: Async<'T>) = Async.RunSynchronously work
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 11)

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

/// Eigene Kategorien, sonst nirgends in `src/Tests` (die In-Memory-DB ist geteilt).
let private catBefore : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000004d1"); CategoryName = "Server g4d0b" }
let private catChosen : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000004d2"); CategoryName = "Umbuchung g4d0b" }
let private catOwn : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000004d3"); CategoryName = "Sparen g4d0b" }

// ============================================
// Rein: Auswahl der passenden Buchung
// ============================================

let private ownAccount = LedgerAccountId (Guid.NewGuid())
let private targetAccount = LedgerAccountId (Guid.NewGuid())

/// Eine Buchung über `amount` am `date` im Konto `account`, als Erfassung in BB.
let private entryIn (account: LedgerAccountId) (amount: decimal) (date: DateTime) : Entry =
    replay [
        { EntryId = newEntryId (); OccurredAt = at; Actor = romanInBb
          Body =
            CashExpenseAdded {
                AccountId = account; Date = date; Amount = eur amount; Payee = Some "Bank"; Memo = None
                Category = Some catBefore; Cleared = Cleared; Approved = true; ImportId = None } } ]
    |> Option.get

let private side = entryIn ownAccount -5m day

let private candidate (createdAt: int64) (entry: Entry) : TransferLinkCandidate = { Entry = entry; CreatedAt = createdAt }

/// Die Id der Buchung, die BB für `side` verbindet.
let private linkOf (candidates: TransferLinkCandidate list) : EntryId option =
    transferLinkFor side targetAccount candidates |> Option.map (fun e -> e.Id)

let private hold : EntryHeldAsPossibleDuplicatePayload =
    { Reason = "Im Kassenbuch steht schon eine Buchung."
      MatchYnabTransactionId = ""
      MatchEntryId = None
      Match = { Date = day; Amount = eur 5m; Payee = None; CategoryName = None } }

[<Tests>]
let selectionTests =
    testList "Übertrag verbinden: passende Buchung (rein)" [

        testCase "4 Tage vor oder nach der Buchung trifft, 5 nicht" <| fun () ->
            for days in [ -4.0; 4.0 ] do
                let e = entryIn targetAccount 5m (day.AddDays days)
                Expect.equal (linkOf [ candidate 1L e ]) (Some e.Id) $"{days} Tage trifft"
            for days in [ -5.0; 5.0 ] do
                Expect.isNone (linkOf [ candidate 1L (entryIn targetAccount 5m (day.AddDays days)) ]) $"{days} Tage trifft nicht"

        testCase "falscher Betrag, gleiches Vorzeichen, andere Währung und ein anderes Konto treffen nicht" <| fun () ->
            Expect.isNone (linkOf [ candidate 1L (entryIn targetAccount 6m day) ]) "falscher Betrag"
            Expect.isNone (linkOf [ candidate 1L { entryIn targetAccount 5m day with Amount = { Amount = 5m; Currency = "USD" } } ]) "andere Währung"
            Expect.isNone (linkOf [ candidate 1L (entryIn targetAccount -5m day) ]) "gleiches Vorzeichen"
            Expect.isNone (linkOf [ candidate 1L (entryIn ownAccount 5m day) ]) "anderes Konto"

        testCase "gelöscht, verworfen, zusammengelegt, schon Übertrag, aufgeteilt, „doppelt?“ und die Buchung selbst treffen nicht" <| fun () ->
            let fitting () = entryIn targetAccount 5m day
            let split : TransactionSplit = { Target = ToCategory (catBefore.CategoryId, catBefore.CategoryName); Amount = eur 5m; Memo = None }
            let cases =
                [ "gelöscht", { fitting () with Removal = Some DeletedInBb }
                  "verworfen", { fitting () with Removal = Some DiscardedInBb }
                  "als doppelt verworfen", { fitting () with Removal = Some DiscardedAsDuplicateInBb }
                  // Nur der Verweis, ohne Wegnahme: die Bedingung auf `MergedIntoEntryId` allein.
                  "zusammengelegt", { fitting () with MergedIntoEntryId = Some (newEntryId ()) }
                  "mit Gegenkonto", { fitting () with TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())) }
                  "mit Gegenbuchung", { fitting () with TransferEntryId = Some (newEntryId ()) }
                  "aufgeteilt", { fitting () with Category = None; Splits = [ split ] }
                  "als vielleicht doppelt gehalten", { fitting () with PossibleDuplicate = Some hold }
                  "die Buchung selbst", { side with AccountId = targetAccount; Amount = eur 5m } ]
            for label, e in cases do
                Expect.isNone (linkOf [ candidate 1L e ]) label

        testCase "bei zwei Treffern gewinnt der kleinere Abstand, bei Gleichstand die früher angelegte" <| fun () ->
            let far, near = entryIn targetAccount 5m (day.AddDays 3.0), entryIn targetAccount 5m (day.AddDays -1.0)
            Expect.equal (linkOf [ candidate 1L far; candidate 2L near ]) (Some near.Id) "kleinerer Abstand"
            // Die früher angelegte trägt das spätere Datum: entschieden wird nach Anlage, nicht nach Datum.
            let createdLater, createdEarlier = entryIn targetAccount 5m (day.AddDays -2.0), entryIn targetAccount 5m (day.AddDays 2.0)
            Expect.equal (linkOf [ candidate 9L createdLater; candidate 3L createdEarlier ]) (Some createdEarlier.Id) "früher angelegt"

        testCase "apply: die verbundene Buchung ist Übertrag ohne Kategorie, Payee, Memo, Prüfvermerk bleiben, beide gegenseitig Partner" <| fun () ->
            let other = { entryIn targetAccount 5m (day.AddDays 1.0) with Memo = Some "Eingang" }
            let ownLedger = LedgerAccountId (Guid.NewGuid())
            let linked =
                match transferPairEvents (romanAt at) side (Some other) (CounterpartLinked (Some ownLedger, "ING")) with
                | [ e ] -> apply (Some other) e
                | events -> failtest $"genau ein Ereignis erwartet, waren {events.Length}"
            Expect.equal (linked.TransferEntryId, linked.TransferAccountId) (Some side.Id, Some ownLedger) "Partner und Gegenkonto"
            Expect.isNone linked.Category "keine Kategorie"
            Expect.equal (linked.Payee, linked.PayeeBeforeTransfer) (other.Payee, other.Payee) "Payee bleibt und ist der Payee davor"
            Expect.equal (linked.Memo, linked.Cleared, linked.Approved) (other.Memo, other.Cleared, other.Approved) "Memo und Prüfvermerk"
            Expect.equal (linked.Amount, linked.Date) (other.Amount, other.Date) "Betrag und Datum"
            Expect.isFalse linked.AwaitsCounterpartLink "wartet nicht"
            let acting = { side with TransferEntryId = Some other.Id }
            Expect.equal (wholeTransferPartner acting (Some linked) |> Option.map (fun e -> e.Id)) (Some other.Id) "handelnde → verbundene"
            Expect.equal (wholeTransferPartner linked (Some acting) |> Option.map (fun e -> e.Id)) (Some side.Id) "verbundene → handelnde"
    ]

// ============================================
// Rein: welche Kategorie die andere Seite nach dem Lösen trägt
// ============================================

let private actingId, linkedId, counterpartId = newEntryId (), newEntryId (), newEntryId ()
let private ownLedger = LedgerAccountId (Guid.NewGuid())
let private targetYnab = LedgerAccountId (Guid.NewGuid())

/// Übertrag setzen an der handelnden Seite, aus `old` (`None`: war kein Übertrag), mit der Kategorie davor.
let private targetSet (oldCategory: CategoryRef option) (old: LedgerAccountId option) (counterpart: EntryId) : LedgerEventBody =
    EntryTransferTargetSetInBb {
        OldCategory = oldCategory; OldPayee = Some "Roman Beispiel"; OldTransferAccountId = old
        NewTransferAccountId = targetYnab; NewTransferAccountName = "Comdirect"; TransferPayeeId = None
        NewPayee = Some "Transfer : Comdirect"; CounterpartEntryId = Some counterpart }

let private targetCleared : LedgerEventBody =
    EntryTransferTargetClearedInBb {
        OldTransferAccountId = targetYnab; NewCategory = Some catChosen; OldPayee = Some "Transfer : Comdirect"
        NewPayee = Some "Roman Beispiel" }

let private linkedTo (partner: EntryId) : LedgerEventBody =
    TransferCounterpartLinkedInBb {
        PartnerEntryId = partner; PartnerAccountId = Some ownLedger; PartnerAccountName = "ING"
        PreviousCategory = Some catBefore }

let private unlinkedFrom (partner: EntryId) : LedgerEventBody =
    TransferCounterpartUnlinkedInBb {
        PartnerEntryId = partner; PartnerAccountName = "ING"; OldTransferAccountId = Some ownLedger
        OldPayee = Some "Eingang"; NewPayee = Some "Eingang"; NewCategory = Some catBefore }

[<Tests>]
let unlinkCategoryTests =
    testList "Übertrag verbinden: Kategorie der anderen Seite nach dem Lösen (rein)" [

        testCase "ein späteres Memo an der verbundenen Seite ändert nichts: sie trägt ihre Kategorie von vor dem Verbinden" <| fun () ->
            // Gegenprobe: ohne den Filter auf paarbildende Ereignisse wäre das Memo das jüngste Ereignis.
            let acting = [ targetSet (Some catOwn) None linkedId ]
            let linked = [ linkedTo actingId; EntryMemoChangedInBb { OldMemo = None; NewMemo = Some "Eingang" } ]
            Expect.equal (linkedPairCategoryOnUnlink actingId acting linkedId linked) (Some (Some catBefore)) "Kategorie davor"

        testCase "verbunden, gelöst und neu mit angelegter Gegenbuchung gesetzt: das Paar gilt nicht als verbunden" <| fun () ->
            let acting = [ targetSet (Some catOwn) None linkedId; targetCleared; targetSet (Some catChosen) None counterpartId ]
            let added =
                [ TransferCounterpartAddedInBb {
                      AccountId = LedgerAccountId (Guid.NewGuid()); PartnerEntryId = actingId; PartnerAccountId = Some ownLedger
                      PartnerAccountName = "ING"; Date = day; Amount = eur 5m; Payee = None; Memo = None
                      Cleared = Uncleared; Approved = false } ]
            Expect.isNone (linkedPairCategoryOnUnlink actingId acting counterpartId added) "angelegte Gegenbuchung"
            Expect.isNone
                (linkedPairCategoryOnUnlink linkedId [ linkedTo actingId; unlinkedFrom actingId ] actingId acting)
                "die früher verbundene Buchung nach dem Lösen"

        testCase "von der verbundenen Seite aus trägt die handelnde Seite die Kategorie vor dem Setzen, das verbunden hat" <| fun () ->
            let acting = [ targetSet (Some catChosen) None counterpartId; targetCleared; targetSet (Some catOwn) None linkedId ]
            Expect.equal
                (linkedPairCategoryOnUnlink linkedId [ linkedTo actingId ] actingId acting)
                (Some (Some catOwn))
                "Kategorie vor dem verbindenden Setzen"
    ]

// ============================================
// Befehle und Lesesichten
// ============================================

/// Zwei Konten (ING und Comdirect) und darin je eine Seite: die ING-Seite über −5 am `day` (an ihr handelt Roman), als
/// Import oder als Erfassung mit Kategorie, die Comdirect-Seite über +5 am `day` + `offset`, als Import oder als
/// Erfassung mit Kategorie.
type private Scene = {
    Ing: LedgerAccountId
    IngYnab: YnabAccountId
    IngName: string
    Comdirect: LedgerAccountId
    ComdirectYnab: YnabAccountId
    ComdirectName: string
    Acting: EntryId
    Other: EntryId
}

let private sceneOf (actingIsImport: bool) (otherIsImport: bool) (offset: float) : Scene =
    let suffix = Guid.NewGuid().ToString("N").Substring(0, 6)
    let ing, comdirect = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    let ingYnab, comdirectYnab = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    let ingName, comdirectName = $"ING {suffix}", $"Comdirect {suffix}"
    saveAccount ing ingYnab ingName
    saveAccount comdirect comdirectYnab comdirectName
    let acting, other = newEntryId (), newEntryId ()
    let otherBody =
        if otherIsImport then
            EntryImportedFromComdirect {
                AccountId = comdirect; ImportId = $"BB:g4d0b-{Guid.NewGuid():N}"; ComdirectReference = $"g4d0b-{Guid.NewGuid():N}"
                Date = day.AddDays offset; Amount = eur 5m; Payee = Some "Eigene Überweisung"; Memo = Some "Eingang"
                Cleared = Cleared; Approved = false; FlagColor = None; FlagName = None }
        else
            CashExpenseAdded {
                AccountId = comdirect; Date = day.AddDays offset; Amount = eur 5m; Payee = Some "Bargeld eingezahlt"
                Memo = Some "Eingang"; Category = Some catBefore; Cleared = Cleared; Approved = true; ImportId = None }
    let actingBody =
        if actingIsImport then
            EntryImportedFromIng {
                AccountId = ing; ImportId = $"ING:g4d0b-{Guid.NewGuid():N}"; Date = day; Amount = eur -5m
                Payee = Some "Roman Beispiel"; Memo = Some "Umbuchung"; Cleared = Uncleared; Approved = false }
        else
            CashExpenseAdded {
                AccountId = ing; Date = day; Amount = eur -5m; Payee = Some "Roman Beispiel"; Memo = Some "Umbuchung"
                Category = Some catOwn; Cleared = Cleared; Approved = true; ImportId = None }
    appendAndApply [
        { EntryId = acting; OccurredAt = at; Actor = (if actingIsImport then IngImport else romanInBb); Body = actingBody }
        { EntryId = other; OccurredAt = at; Actor = (if otherIsImport then ComdirectImport else romanInBb); Body = otherBody }
    ]
    |> run
    { Ing = ing; IngYnab = ingYnab; IngName = ingName; Comdirect = comdirect; ComdirectYnab = comdirectYnab
      ComdirectName = comdirectName; Acting = acting; Other = other }

let private sceneWith (otherIsImport: bool) (offset: float) : Scene = sceneOf true otherIsImport offset

let private guidOf (EntryId g) = g

/// Ein drittes Kassenbuch-Konto mit YNAB-Konto.
let private thirdAccount () : LedgerAccountId * YnabAccountId =
    let third, thirdYnab = LedgerAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    saveAccount third thirdYnab $"Tagesgeld {Guid.NewGuid():N}"
    third, thirdYnab

/// Übertrag ohne YNAB-Ziel von der ING-Seite auf Comdirect.
let private setTransfer (s: Scene) : CategoryChangeOutcome =
    setEntryTransfer (romanAt at) s.Acting s.Comdirect |> run |> unwrap

let private liveIn (account: LedgerAccountId) : Entry list =
    loadEntriesForAccount account |> run |> List.filter (fun e -> e.Removal.IsNone)

let private descriptions (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> run |> List.map (fun r -> Ledger.QueryHandlers.ReadModel.describe r.Event.Body)

let private viewOf (entryId: EntryId) : LedgerEntryView =
    let (EntryId g) = entryId
    Ledger.QueryHandlers.getLedgerEntry g |> run |> Option.get

let private partnerId (a: EntryId) (b: EntryId) : EntryId option =
    wholeTransferPartner (entryOf a) (Some (entryOf b)) |> Option.map (fun e -> e.Id)

/// Bestätigter Saldo und „noch nicht bei der Bank“ eines Kontos im Bankvergleich.
let private comparison (account: LedgerAccountId) : Money * Money =
    let (LedgerAccountId raw) = account
    let c = Ledger.QueryHandlers.getBankComparison () |> run |> List.find (fun c -> c.AccountId = raw)
    c.ConfirmedBalance, c.NotYetAtBank

[<Tests>]
let handlerTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            upsertCategories [
                for c in [ catBefore; catChosen; catOwn ] ->
                    { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false } ]
            |> run
            body ())
    // Geteilt: die In-Memory-DB, nacheinander in `TestGroups.InMemoryDb`; jeder Testfall hat eigene Konten und Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertrag verbinden: Befehle und Lesesichten" [

        testCase "Übertrag setzen verbindet die passende Buchung im Zielkonto, keine neue Buchung, Saldo unverändert" <| fun () ->
            let s = sceneWith true 1.0
            let countBefore, balanceBefore = (liveIn s.Comdirect).Length, balanceOf s.Comdirect
            let outcome = setTransfer s
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.LinkedCounterpartDate (Some (day.AddDays 1.0)) "Antwort nennt das Datum der verbundenen Buchung"
            let recorded = loadEventsForEntry s.Acting |> run |> List.last
            match recorded.Event.Body with
            | EntryTransferTargetSetInBb p -> Expect.equal p.CounterpartEntryId (Some s.Other) "zeigt auf die vorhandene Buchung"
            | other -> failtest $"{other}"
            let linked = loadEventsForEntry s.Other |> run |> List.last
            Expect.equal linked.EventType "TransferCounterpartLinkedInBb" "an der vorhandenen Buchung verbunden"
            Expect.equal linked.Event.OccurredAt recorded.Event.OccurredAt "gleicher Zeitpunkt wie das Setzen"
            Expect.equal (liveIn s.Comdirect).Length countBefore "keine neue Buchung im Zielkonto"
            Expect.equal (balanceOf s.Comdirect) balanceBefore "Saldo des Zielkontos unverändert"

        testCase "die verbundene Buchung: Gegenkonto, Partner, keine Kategorie, Payee, Memo, Prüfvermerk wie vorher; Lesemodell" <| fun () ->
            let s = sceneWith false 1.0
            let before = entryOf s.Other
            setTransfer s |> ignore
            let after = entryOf s.Other
            Expect.equal (after.TransferAccountId, after.TransferEntryId) (Some s.Ing, Some s.Acting) "Gegenkonto und Partner"
            Expect.isNone after.Category "keine Kategorie"
            Expect.equal (after.Payee, after.Memo, after.Cleared, after.Approved) (before.Payee, before.Memo, before.Cleared, before.Approved) "wie vorher"
            Expect.equal (partnerId s.Acting s.Other, partnerId s.Other s.Acting) (Some s.Other, Some s.Acting) "gegenseitig Partner"
            Expect.equal (entryOf s.Acting).Payee (Some $"Transfer : {s.ComdirectName}") "handelnde Seite mit Übertrags-Payee"
            let view = viewOf s.Other
            Expect.isTrue view.IsTransfer "Lesemodell: Übertrag"
            Expect.equal (view.Payee, view.Memo, view.CategoryId) (Some "Bargeld eingezahlt", Some "Eingang", None) "Lesemodell: Payee, Memo, keine Kategorie"
            Expect.equal (view.TransferAccountId) (Some s.Ing) "Lesemodell: Gegenkonto als Kassenbuch-Konto"

        testCase "ohne passende Buchung (5 Tage Abstand) legt BB wie bisher eine Gegenbuchung an" <| fun () ->
            let s = sceneWith true 5.0
            let countBefore = (liveIn s.Comdirect).Length
            let outcome = setTransfer s
            Expect.isNone outcome.LinkedCounterpartDate "nicht verbunden"
            let counterpart = (entryOf s.Acting).TransferEntryId |> Option.get
            Expect.notEqual counterpart s.Other "nicht die vorhandene Buchung"
            Expect.equal (eventTypesOf counterpart) [ "TransferCounterpartAddedInBb" ] "neu angelegt"
            Expect.equal (liveIn s.Comdirect).Length (countBefore + 1) "eine Buchung mehr"
            Expect.isNone (entryOf s.Other).TransferEntryId "die Buchung außerhalb des Fensters bleibt, wie sie war"

        testCase "an der Grenze von 4 Tagen davor oder danach verbindet BB auch aus der Datenbank" <| fun () ->
            // Das Zeitfenster der Abfrage (`loadTransferLinkCandidates`) darf die Grenze von `transferLinkFor` nicht kappen.
            for offset in [ -4.0; 4.0 ] do
                let s = sceneWith false offset
                let outcome = setTransfer s
                Expect.equal outcome.LinkedCounterpartDate (Some (day.AddDays offset)) $"{offset} Tage: verbunden"

        // Regressionstest (Review nach ledger-g4d0b, Entscheidung Roman 2026-12-13): Ziel wechseln an einem verbundenen
        // Paar zog die verbundene Buchung (eine echte Buchung ihres Kontos) als Gegenbuchung ins neue Zielkonto, das
        // Comdirect-Konto verlor die Buchung. Von der verbundenen Seite aus zog es die handelnde Seite mit.
        testCase "Ziel wechseln an einer Seite eines verbundenen Paars lehnt von beiden Seiten ohne Ereignis ab" <| fun () ->
            for actingIsImport, otherIsImport in [ false, false; true, true ] do
                let label = if otherIsImport then "Bankimporte" else "Erfassungen"
                let s = sceneOf actingIsImport otherIsImport 1.0
                setTransfer s |> ignore
                let third, _ = thirdAccount ()
                for side in [ s.Acting; s.Other ] do
                    let before = eventTypesOf s.Acting, eventTypesOf s.Other
                    Expect.equal
                        (setEntryTransfer (romanAt at) side third |> run |> Result.map ignore)
                        (Error linkedPairRetargetReason)
                        $"{label}: abgelehnt"
                    Expect.equal (eventTypesOf s.Acting, eventTypesOf s.Other) before $"{label}: kein Ereignis"
                Expect.equal (entryOf s.Other).AccountId s.Comdirect $"{label}: die verbundene Buchung bleibt in ihrem Konto"
                Expect.equal (entryOf s.Acting).AccountId s.Ing $"{label}: die handelnde Seite bleibt in ihrem Konto"

        testCase "Ziel wechseln an einem Übertrag mit angelegter Gegenbuchung verbindet nie: die Gegenbuchung zieht um" <| fun () ->
            // 5 Tage Abstand: BB legt in Comdirect eine Gegenbuchung an.
            let s = sceneOf false false 5.0
            setTransfer s |> ignore
            let counterpart = (entryOf s.Acting).TransferEntryId |> Option.get
            let third, _ = thirdAccount ()
            let fitting = newEntryId ()
            appendAndApply [
                { EntryId = fitting; OccurredAt = at; Actor = romanInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = third; Date = day; Amount = eur 5m; Payee = Some "Eingang"; Memo = None
                        Category = Some catBefore; Cleared = Cleared; Approved = true; ImportId = None } } ]
            |> run
            let before = eventTypesOf fitting
            let outcome = setEntryTransfer (romanAt at) s.Acting third |> run |> unwrap
            Expect.isNone outcome.LinkedCounterpartDate "nicht verbunden"
            Expect.equal (entryOf s.Acting).TransferEntryId (Some counterpart) "dieselbe andere Seite"
            Expect.equal (entryOf counterpart).AccountId third "die Gegenbuchung steht jetzt im neuen Zielkonto"
            Expect.equal (eventTypesOf fitting) before "die passende Buchung bleibt unberührt"
            Expect.isNone (entryOf fitting).TransferEntryId "kein Übertrag"

        testCase "fehlt das eigene Konto im Kassenbuch, lehnt Übertrag setzen ohne Ereignis ab statt eine Seite ohne Namen zu bilden" <| fun () ->
            let s = sceneWith false 1.0
            let orphan = newEntryId ()
            appendAndApply [
                { EntryId = orphan; OccurredAt = at; Actor = romanInBb
                  Body =
                    CashExpenseAdded {
                        AccountId = LedgerAccountId (Guid.NewGuid()); Date = day; Amount = eur -5m; Payee = Some "Bar"
                        Memo = None; Category = Some catOwn; Cleared = Cleared; Approved = true; ImportId = None } } ]
            |> run
            let before = eventTypesOf orphan, eventTypesOf s.Other
            Expect.equal
                (setEntryTransfer (romanAt at) orphan s.Comdirect |> run |> Result.map ignore)
                (Error transferSetAccountUnknownText)
                "abgelehnt"
            Expect.equal (eventTypesOf orphan, eventTypesOf s.Other) before "kein Ereignis"

        // ledger-etfe2: der Client trägt den Stand aller Seiten ein, bevor die Liste nachlädt.
        testCase "Setzen, Wechseln, Lösen und Aufteilen nennen die Buchung und ihre anderen Seiten mit neuem Stand, eine reine Kategorie nicht" <| fun () ->
            let api = Server.Api.ledgerApi asRoman
            let changed (command: Async<Result<CategoryChangeOutcome, string>>) =
                match run command with
                | Ok outcome -> outcome.ChangedEntries
                | Error message -> failtest message
            let expectViews name (ids: EntryId list) (views: LedgerEntryView list option) =
                Expect.equal views (Some (ids |> List.map viewOf)) $"{name}: wie gelesen"
            // Verbunden mit einer vorhandenen Buchung.
            let linked = sceneOf false false 1.0
            api.setEntryTransfer (guidOf linked.Acting) linked.Comdirect |> changed |> expectViews "Verbinden" [ linked.Acting; linked.Other ]
            let released = api.setEntryCategory (guidOf linked.Acting) None |> changed
            released |> expectViews "Lösen eines verbundenen Paars" [ linked.Acting; linked.Other ]
            Expect.equal (released.Value |> List.map (fun v -> v.Payee)) [ Some "Roman Beispiel"; Some "Bargeld eingezahlt" ] "Payees von davor"
            // Mit eigener Gegenbuchung, die umzieht und beim Lösen wegfällt.
            let own = sceneOf false false 5.0
            let set = api.setEntryTransfer (guidOf own.Acting) own.Comdirect |> changed
            let counterpart = (entryOf own.Acting).TransferEntryId |> Option.get
            set |> expectViews "Setzen" [ own.Acting; counterpart ]
            let third, _ = thirdAccount ()
            let moved = api.setEntryTransfer (guidOf own.Acting) third |> changed
            moved |> expectViews "Wechseln" [ own.Acting; counterpart ]
            Expect.equal (LedgerAccountId moved.Value.[1].AccountId) third "Gegenbuchung im neuen Konto"
            let cleared = api.setEntryCategory (guidOf own.Acting) (Some catChosen.CategoryId) |> changed
            cleared |> expectViews "Lösen" [ own.Acting; counterpart ]
            Expect.isSome cleared.Value.[1].Removal "Gegenbuchung weggenommen"
            // Aufteilen mit Übertragszeile, danach aufheben.
            let line target amount : TransactionSplit = { Target = target; Amount = eur amount; Memo = None }
            let split =
                api.setEntrySplits (guidOf own.Acting)
                    [ line (ToCategory (catChosen.CategoryId, catChosen.CategoryName)) -3m; line (ToTransfer (third, "Tagesgeld")) -2m ]
                |> changed
            let lineSide = (entryOf own.Acting).SplitTransferCounterparts |> Map.toList |> List.map snd |> List.exactlyOne
            split |> expectViews "Aufteilen" [ own.Acting; lineSide ]
            // Dieselbe Aufteilung mit neuem Betrag: ein eigener Endpoint.
            let resized =
                api.setEntrySplitsWithAmount (guidOf own.Acting)
                    { Amount = { Amount = Some 6m; Direction = AmountDirectionOutflow }
                      Lines = [ line (ToCategory (catChosen.CategoryId, catChosen.CategoryName)) -3m; line (ToTransfer (third, "Tagesgeld")) -3m ] }
                |> changed
            let resizedSide = (entryOf own.Acting).SplitTransferCounterparts |> Map.toList |> List.map snd |> List.exactlyOne
            resized |> expectViews "Aufteilen mit neuem Betrag" (List.distinct [ own.Acting; lineSide; resizedSide ])
            Expect.equal (resized.Value |> List.map (fun v -> v.Amount) |> List.take 2) [ eur -6m; eur 3m ] "neue Beträge"
            let unsplit = api.setEntrySplits (guidOf own.Acting) [ line (ToCategory (catChosen.CategoryId, catChosen.CategoryName)) -6m ] |> changed
            unsplit |> expectViews "Aufheben" [ own.Acting; lineSide ]
            Expect.isNone (api.setEntryCategory (guidOf own.Acting) (Some catOwn.CategoryId) |> changed) "reine Kategorieänderung"

        testCase "Aufheben an der handelnden Seite löst, auch wenn die verbundene Seite kein Bankimport ist; sie trägt ihre Kategorie davor" <| fun () ->
            let s = sceneWith false 1.0
            setTransfer s |> ignore
            let outcome = setEntryCategory (romanAt at) s.Acting (Some catChosen.CategoryId) |> run |> unwrap
            let acting, other = entryOf s.Acting, entryOf s.Other
            Expect.equal (eventTypesOf s.Other |> List.last) "TransferCounterpartUnlinkedInBb" "gelöst"
            Expect.isNone other.Removal "verbundene Seite lebt"
            Expect.equal (other.TransferEntryId, other.TransferAccountId) (None, None) "kein Übertrag mehr"
            Expect.equal (other.Payee, other.Category) (Some "Bargeld eingezahlt", Some catBefore) "ihr Payee und die Kategorie davor"
            Expect.equal (acting.Payee, acting.Category) (Some "Roman Beispiel", Some catChosen) "handelnde Seite: Payee davor, gewählte Kategorie"
            Expect.equal (acting.TransferEntryId, acting.TransferAccountId) (None, None) "handelnde Seite kein Übertrag"

        testCase "Aufheben an der verbundenen Seite löst: die handelnde Seite trägt Payee und Kategorie von davor" <| fun () ->
            let s = sceneWith false 1.0
            // Die ING-Seite hat vor dem Übertrag eine Kategorie.
            setEntryCategory (romanAt at) s.Acting (Some catOwn.CategoryId) |> run |> unwrap |> ignore
            setTransfer s |> ignore
            let outcome = setEntryCategory (romanAt at) s.Other (Some catChosen.CategoryId) |> run |> unwrap
            let acting, other = entryOf s.Acting, entryOf s.Other
            Expect.equal (eventTypesOf s.Acting |> List.last) "TransferCounterpartUnlinkedInBb" "gelöst"
            Expect.isNone acting.Removal "handelnde Seite lebt"
            Expect.equal (acting.TransferEntryId, acting.TransferAccountId) (None, None) "kein Übertrag mehr"
            Expect.equal (acting.Payee, acting.Category) (Some "Roman Beispiel", Some catOwn) "Payee und Kategorie von davor"
            Expect.equal (other.Payee, other.Category) (Some "Bargeld eingezahlt", Some catChosen) "verbundene Seite: ihr Payee, gewählte Kategorie"

        testCase "Löschen nimmt die andere Seite mit, Wiederherstellen holt beide verbunden zurück" <| fun () ->
            let s = sceneWith true 1.0
            setTransfer s |> ignore
            Expect.isOk (deleteEntry (romanAt at) s.Acting |> run) "gelöscht"
            Expect.equal (entryOf s.Other).Removal (Some (CounterpartRemovedInBb PartnerDeleted)) "andere Seite mit weggenommen"
            Expect.isOk (restoreDeletedEntry (romanAt at) s.Acting |> run) "wiederhergestellt"
            Expect.isNone (entryOf s.Acting).Removal "handelnde Seite lebt"
            Expect.isNone (entryOf s.Other).Removal "andere Seite lebt"
            Expect.equal (partnerId s.Acting s.Other, partnerId s.Other s.Acting) (Some s.Other, Some s.Acting) "verbunden wie vorher"

        testCase "Historie: Verbinden und Lösen mit festen Sätzen" <| fun () ->
            let s = sceneWith true 1.0
            setTransfer s |> ignore
            Expect.contains (descriptions s.Other) $"In BB verbunden: andere Seite eines Übertrags mit {s.IngName}" "nach dem Verbinden"
            setEntryCategory (romanAt at) s.Acting None |> run |> unwrap |> ignore
            Expect.contains (descriptions s.Other) $"In BB gelöst: der Übertrag mit {s.IngName} ist aufgehoben" "nach dem Lösen"

        testCase "Bankvergleich: verbindet BB zwei Bankimporte, bleiben bestätigter Saldo und „noch nicht bei der Bank“ beider Konten" <| fun () ->
            let s = sceneWith true 1.0
            saveBankBalance s.Ing { Amount = eur -5m; ObservedAt = at } |> run
            saveBankBalance s.Comdirect { Amount = eur 5m; ObservedAt = at } |> run
            let before = comparison s.Ing, comparison s.Comdirect
            setTransfer s |> ignore
            Expect.equal (comparison s.Ing, comparison s.Comdirect) before "bestätigt und noch nicht bei der Bank unverändert"
    ]
