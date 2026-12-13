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
open WithoutYnabFixture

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
        { EntryId = newEntryId (); OccurredAt = at; Actor = UserInBb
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

        testCase "falscher Betrag, gleiches Vorzeichen und ein anderes Konto treffen nicht" <| fun () ->
            Expect.isNone (linkOf [ candidate 1L (entryIn targetAccount 6m day) ]) "falscher Betrag"
            Expect.isNone (linkOf [ candidate 1L (entryIn targetAccount -5m day) ]) "gleiches Vorzeichen"
            Expect.isNone (linkOf [ candidate 1L (entryIn ownAccount 5m day) ]) "anderes Konto"

        testCase "gelöscht, zusammengelegt, schon Übertrag, aufgeteilt, „doppelt?“, als doppelt verworfen und die Buchung selbst treffen nicht" <| fun () ->
            let fitting () = entryIn targetAccount 5m day
            let split : TransactionSplit = { Target = ToCategory (catBefore.CategoryId, catBefore.CategoryName); Amount = eur 5m; Memo = None }
            let cases =
                [ "gelöscht", { fitting () with Removal = Some DeletedInBb }
                  "verworfen", { fitting () with Removal = Some DiscardedInBb }
                  "zusammengelegt", { fitting () with Removal = Some MergedIntoOtherInYnab; MergedIntoEntryId = Some (newEntryId ()) }
                  "mit Gegenkonto", { fitting () with TransferAccountId = Some (YnabAccountId (Guid.NewGuid())) }
                  "mit Gegenbuchung", { fitting () with TransferEntryId = Some (newEntryId ()) }
                  "aufgeteilt", { fitting () with Category = None; Splits = [ split ] }
                  "als vielleicht doppelt gehalten", { fitting () with PossibleDuplicate = Some hold }
                  "als doppelt verworfen", { fitting () with PossibleDuplicate = Some hold; Removal = Some DiscardedAsDuplicateInBb }
                  "die Buchung selbst", { side with AccountId = targetAccount; Amount = eur 5m } ]
            for label, e in cases do
                Expect.isNone (linkOf [ candidate 1L e ]) label

        testCase "bei zwei Treffern gewinnt der kleinere Abstand, bei Gleichstand die früher angelegte" <| fun () ->
            let far, near = entryIn targetAccount 5m (day.AddDays 3.0), entryIn targetAccount 5m (day.AddDays -1.0)
            Expect.equal (linkOf [ candidate 1L far; candidate 2L near ]) (Some near.Id) "kleinerer Abstand"
            let later, earlier = entryIn targetAccount 5m (day.AddDays 2.0), entryIn targetAccount 5m (day.AddDays -2.0)
            Expect.equal (linkOf [ candidate 9L later; candidate 3L earlier ]) (Some earlier.Id) "früher angelegt"

        testCase "apply: die verbundene Buchung ist Übertrag ohne Kategorie, Payee, Memo, Prüfvermerk bleiben, beide gegenseitig Partner" <| fun () ->
            let other = { entryIn targetAccount 5m (day.AddDays 1.0) with Memo = Some "Eingang" }
            let ownYnab = YnabAccountId (Guid.NewGuid())
            let linked =
                match transferPairEvents at side (Some other) (CounterpartLinked (Some ownYnab, "ING")) with
                | [ e ] -> apply (Some other) e
                | events -> failtest $"genau ein Ereignis erwartet, waren {events.Length}"
            Expect.equal (linked.TransferEntryId, linked.TransferAccountId) (Some side.Id, Some ownYnab) "Partner und Gegenkonto"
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
// Befehle und Lesesichten
// ============================================

/// Zwei Konten (ING und Comdirect) und darin je eine Seite: die ING-Seite als Import über −5 am `day` (an ihr handelt
/// Roman), die Comdirect-Seite über +5 am `day` + `offset`, als Import oder als Erfassung mit Kategorie.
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

let private sceneWith (otherIsImport: bool) (offset: float) : Scene =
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
    appendAndApply [
        { EntryId = acting; OccurredAt = at; Actor = IngImport
          Body =
            EntryImportedFromIng {
                AccountId = ing; ImportId = $"ING:g4d0b-{Guid.NewGuid():N}"; Date = day; Amount = eur -5m
                Payee = Some "Roman Beispiel"; Memo = Some "Umbuchung"; Cleared = Uncleared; Approved = false } }
        { EntryId = other; OccurredAt = at; Actor = (if otherIsImport then ComdirectImport else UserInBb); Body = otherBody }
    ]
    |> run
    { Ing = ing; IngYnab = ingYnab; IngName = ingName; Comdirect = comdirect; ComdirectYnab = comdirectYnab
      ComdirectName = comdirectName; Acting = acting; Other = other }

/// Übertrag ohne YNAB-Ziel von der ING-Seite auf Comdirect.
let private setTransfer (s: Scene) : CategoryChangeOutcome =
    setEntryTransfer at None ignore s.Acting s.ComdirectYnab |> run |> unwrap

let private liveIn (account: LedgerAccountId) : Entry list =
    loadEntriesForAccount account |> run |> List.filter (fun e -> e.Removal.IsNone)

let private descriptions (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> run |> List.map (fun r -> Ledger.QueryHandlers.ReadModel.describe r.Event.Body)

let private viewOf (entryId: EntryId) : LedgerEntryView =
    let (EntryId g) = entryId
    Ledger.QueryHandlers.getLedgerEntry false true g |> run |> Option.get

let private partnerId (a: EntryId) (b: EntryId) : EntryId option =
    wholeTransferPartner (entryOf a) (Some (entryOf b)) |> Option.map (fun e -> e.Id)

let private confirmed (account: LedgerAccountId) : Money =
    let (LedgerAccountId raw) = account
    (Ledger.QueryHandlers.getBankComparison () |> run |> List.find (fun c -> c.AccountId = raw)).ConfirmedBalance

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
            Expect.equal linked.Event.OccurredAt recorded.Event.OccurredAt "im selben Befehl geschrieben"
            Expect.equal (liveIn s.Comdirect).Length countBefore "keine neue Buchung im Zielkonto"
            Expect.equal (balanceOf s.Comdirect) balanceBefore "Saldo des Zielkontos unverändert"

        testCase "die verbundene Buchung: Gegenkonto, Partner, keine Kategorie, Payee, Memo, Prüfvermerk wie vorher; Lesemodell" <| fun () ->
            let s = sceneWith false 1.0
            let before = entryOf s.Other
            setTransfer s |> ignore
            let after = entryOf s.Other
            Expect.equal (after.TransferAccountId, after.TransferEntryId) (Some s.IngYnab, Some s.Acting) "Gegenkonto und Partner"
            Expect.isNone after.Category "keine Kategorie"
            Expect.equal (after.Payee, after.Memo, after.Cleared, after.Approved) (before.Payee, before.Memo, before.Cleared, before.Approved) "wie vorher"
            Expect.equal (partnerId s.Acting s.Other, partnerId s.Other s.Acting) (Some s.Other, Some s.Acting) "gegenseitig Partner"
            Expect.equal (entryOf s.Acting).Payee (Some $"Transfer : {s.ComdirectName}") "handelnde Seite mit Übertrags-Payee"
            let view = viewOf s.Other
            Expect.isTrue view.IsTransfer "Lesemodell: Übertrag"
            Expect.equal (view.Payee, view.Memo, view.CategoryId) (Some "Bargeld eingezahlt", Some "Eingang", None) "Lesemodell: Payee, Memo, keine Kategorie"
            Expect.equal (view.TransferAccountId) (let (YnabAccountId g) = s.IngYnab in Some g) "Lesemodell: Gegenkonto"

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

        testCase "Ziel wechseln an einer Seite eines verbundenen Paars mit Bankimport lehnt mit R1 ab" <| fun () ->
            withWithoutYnab (fun () ->
                let s = sceneWith true 1.0
                setTransfer s |> ignore
                let third, thirdYnab = LedgerAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
                saveAccount third thirdYnab $"Tagesgeld {Guid.NewGuid():N}"
                let before = eventTypesOf s.Acting, eventTypesOf s.Other
                Expect.equal (setEntryTransfer at None ignore s.Acting thirdYnab |> run |> Result.map ignore) (Error transferPartnerBankImportReason) "R1"
                Expect.equal (eventTypesOf s.Acting, eventTypesOf s.Other) before "kein Ereignis")

        testCase "Aufheben an der handelnden Seite löst, auch wenn die verbundene Seite kein Bankimport ist; sie trägt ihre Kategorie davor" <| fun () ->
            withWithoutYnab (fun () ->
                let s = sceneWith false 1.0
                setTransfer s |> ignore
                Expect.isOk (setEntryCategory at None None s.Acting (Some catChosen.CategoryId) |> run) "aufgehoben"
                let acting, other = entryOf s.Acting, entryOf s.Other
                Expect.equal (eventTypesOf s.Other |> List.last) "TransferCounterpartUnlinkedInBb" "gelöst"
                Expect.isNone other.Removal "verbundene Seite lebt"
                Expect.equal (other.TransferEntryId, other.TransferAccountId) (None, None) "kein Übertrag mehr"
                Expect.equal (other.Payee, other.Category) (Some "Bargeld eingezahlt", Some catBefore) "ihr Payee und die Kategorie davor"
                Expect.equal (acting.Payee, acting.Category) (Some "Roman Beispiel", Some catChosen) "handelnde Seite: Payee davor, gewählte Kategorie"
                Expect.equal (acting.TransferEntryId, acting.TransferAccountId) (None, None) "handelnde Seite kein Übertrag")

        testCase "Aufheben an der verbundenen Seite löst: die handelnde Seite trägt Payee und Kategorie von davor" <| fun () ->
            withWithoutYnab (fun () ->
                let s = sceneWith false 1.0
                // Die ING-Seite hat vor dem Übertrag eine Kategorie.
                setEntryCategory at None None s.Acting (Some catOwn.CategoryId) |> run |> unwrap |> ignore
                setTransfer s |> ignore
                Expect.isOk (setEntryCategory at None None s.Other (Some catChosen.CategoryId) |> run) "aufgehoben"
                let acting, other = entryOf s.Acting, entryOf s.Other
                Expect.equal (eventTypesOf s.Acting |> List.last) "TransferCounterpartUnlinkedInBb" "gelöst"
                Expect.isNone acting.Removal "handelnde Seite lebt"
                Expect.equal (acting.TransferEntryId, acting.TransferAccountId) (None, None) "kein Übertrag mehr"
                Expect.equal (acting.Payee, acting.Category) (Some "Roman Beispiel", Some catOwn) "Payee und Kategorie von davor"
                Expect.equal (other.Payee, other.Category) (Some "Bargeld eingezahlt", Some catChosen) "verbundene Seite: ihr Payee, gewählte Kategorie")

        testCase "Löschen nimmt die andere Seite mit, Wiederherstellen holt beide verbunden zurück" <| fun () ->
            withWithoutYnab (fun () ->
                let s = sceneWith true 1.0
                setTransfer s |> ignore
                Expect.isOk (deleteEntry at None ignore s.Acting |> run) "gelöscht"
                Expect.equal (entryOf s.Other).Removal (Some (CounterpartRemovedInBb PartnerDeleted)) "andere Seite mit weggenommen"
                Expect.isOk (restoreDeletedEntry at None ignore s.Acting |> run) "wiederhergestellt"
                Expect.isNone (entryOf s.Acting).Removal "handelnde Seite lebt"
                Expect.isNone (entryOf s.Other).Removal "andere Seite lebt"
                Expect.equal (partnerId s.Acting s.Other, partnerId s.Other s.Acting) (Some s.Other, Some s.Acting) "verbunden wie vorher")

        testCase "Historie: Verbinden und Lösen mit festen Sätzen" <| fun () ->
            withWithoutYnab (fun () ->
                let s = sceneWith true 1.0
                setTransfer s |> ignore
                Expect.contains (descriptions s.Other) $"In BB verbunden: andere Seite eines Übertrags mit {s.IngName}" "nach dem Verbinden"
                setEntryCategory at None None s.Acting None |> run |> unwrap |> ignore
                Expect.contains (descriptions s.Other) $"In BB gelöst: der Übertrag mit {s.IngName} ist aufgehoben" "nach dem Lösen")

        testCase "Bankvergleich: verbindet BB zwei Bankimporte, bleibt der bestätigte Saldo beider Konten" <| fun () ->
            let s = sceneWith true 1.0
            saveBankBalance s.Ing { Amount = eur -5m; ObservedAt = at } |> run
            saveBankBalance s.Comdirect { Amount = eur 5m; ObservedAt = at } |> run
            let before = confirmed s.Ing, confirmed s.Comdirect
            setTransfer s |> ignore
            Expect.equal (confirmed s.Ing, confirmed s.Comdirect) before "bestätigte Salden unverändert"
    ]
