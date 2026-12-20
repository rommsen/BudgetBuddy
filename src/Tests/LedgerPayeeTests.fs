module LedgerPayeeTests

// Payee ändern in BB (ledger-fxt09, Muster Memo ADR 0062):
//
//  * Regeln `normalizePayee`, `payeeKey`, `payeeLockReason` und die Prüfung an der API-Grenze;
//  * Ereignisse: Codec, Namen, Schema-Version, Replay;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall), seit ledger-cmd1j
//    ohne Rückschreibung nach YNAB (ADR 0119);
//  * Historie;
//  * PUT an YNAB gegen einen Fake-`HttpMessageHandler`.

open System
open System.Net
open System.Net.Http

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Ledger.QueryHandlers
open Server.YnabClient

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 11, 11, 10, 0, 0, DateTimeKind.Utc)

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private freshAccount () = LedgerAccountId (Guid.NewGuid())

let private bankPayee = "REWE SAGT DANKE 4711"

let private observedPayload (account: LedgerAccountId) (payee: string option) : EntryObservedInYnabPayload = {
    AccountId = account
    YnabTransactionId = $"ynab-fxt09-{Guid.NewGuid()}"
    ImportId = None
    Date = DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -23.40m
    Payee = payee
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

let private seedWith (payload: EntryObservedInYnabPayload) : EntryId * string =
    let entryId = newEntryId ()
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
    entryId, payload.YnabTransactionId

/// Eine mit YNAB verknüpfte Buchung mit gegebenem Payee.
let private seedLinked (account: LedgerAccountId) (payee: string option) : EntryId * string =
    seedWith (observedPayload account payee)

/// Eine Barbuchung aus BB ohne YNAB-Verknüpfung (Noch nicht in YNAB).
let private seedUnlinked (account: LedgerAccountId) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        eventOn entryId QuickAdd (
            CashExpenseAdded {
                AccountId = account
                Date = DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -3.00m
                Payee = Some "Kiosk fxt09"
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

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private eventsOf (entryId: EntryId) = loadEventsForEntry entryId |> Async.RunSynchronously

let private eventTypesOf (entryId: EntryId) : string list = eventsOf entryId |> List.map (fun r -> r.EventType)

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private setPayee (entryId: EntryId) (text: string) =
    setEntryPayee at entryId (Some text) |> Async.RunSynchronously

/// "Payee entfernen" (ledger-pkrwd): derselbe Befehl mit `None`.
let private removePayee (entryId: EntryId) =
    setEntryPayee at entryId None |> Async.RunSynchronously

// ============================================
// Regeln
// ============================================

[<Tests>]
let ruleTests =
    testList "Payee: Eingabe prüfen und Sperren" [

        testCase "der Payee wird getrimmt, leer und nur Leerraum werden abgelehnt" <| fun () ->
            Expect.equal (normalizePayee "  Rewe  ") (Ok "Rewe") "getrimmt"
            Expect.equal (normalizePayee "") (Error payeeEmptyReason) "leer"
            Expect.equal (normalizePayee " \t ") (Error payeeEmptyReason) "nur Leerraum"
            Expect.equal (normalizePayee null) (Error payeeEmptyReason) "null"

        testCase "die Grenze von YNAB: genau 200 Zeichen gehen, 201 werden abgelehnt, gezählt nach dem Trimmen" <| fun () ->
            Expect.equal ynabPayeeMaxLength 200 "Grenze aus der OpenAPI"
            let atLimit = String('a', ynabPayeeMaxLength)
            Expect.equal (normalizePayee atLimit) (Ok atLimit) "genau an der Grenze"
            Expect.equal (normalizePayee (atLimit + "a")) (Error payeeTooLongReason) "eins darüber"
            Expect.equal (normalizePayee ("  " + atLimit + "  ")) (Ok atLimit) "Leerraum am Rand zählt nicht"

        testCase "payeeKey: getrimmt und ohne Groß- und Kleinschreibung, Leerraum heißt kein Payee" <| fun () ->
            Expect.equal (payeeKey (Some " Rewe ")) (payeeKey (Some "REWE")) "gleich"
            Expect.notEqual (payeeKey (Some "Rewe")) (payeeKey (Some "Rewe Markt")) "anders"
            Expect.equal (payeeKey (Some "  ")) None "Leerraum"
            Expect.equal (payeeKey None) None "kein Payee"

        // ledger-cmd1j: „wartet auf YNAB“ sperrt nicht mehr (ADR 0119), es bleiben gelöscht und Übertrag.
        testCase "gesperrt sind gelöscht und Übertrag, je mit eigenem Satz" <| fun () ->
            Expect.equal
                (payeeLockReason (Some RemovedDeleted) false)
                (Some "Gelöscht, der Payee lässt sich nicht ändern")
                "gelöscht"
            Expect.equal (payeeLockReason None true) (Some "Ein Übertrag, der Payee ist dort das Zielkonto") "Übertrag"
            Expect.equal (payeeLockReason None false) None "frei"


        testCase "API-Grenze: leer, zu lang und fehlende Buchung, alle Fehler gesammelt" <| fun () ->
            let id = Guid.NewGuid()
            Expect.equal (Server.Validation.validatePayeeChange id (Some "  Rewe ")) (Ok (Some "Rewe")) "gültig, getrimmt"
            Expect.equal (Server.Validation.validatePayeeChange id (Some " ")) (Error [ payeeEmptyReason ]) "leer"
            Expect.equal
                (Server.Validation.validatePayeeChange id (Some (String('x', ynabPayeeMaxLength + 1))))
                (Error [ payeeTooLongReason ])
                "zu lang"
            Expect.equal
                (Server.Validation.validatePayeeChange Guid.Empty (Some ""))
                (Error [ Server.Validation.payeeEntryMissingText; payeeEmptyReason ])
                "beide Fehler"
            Expect.equal
                (Server.Validation.validatePayeeChange Guid.Empty (Some (String('x', ynabPayeeMaxLength + 1))))
                (Error [ Server.Validation.payeeEntryMissingText; payeeTooLongReason ])
                "Buchung fehlt und zu lang"

        // ledger-pkrwd: `None` heißt "Payee entfernen" und ist gültig; nur die Buchung kann fehlen.
        testCase "API-Grenze: ohne Payee ist ein gültiges Ziel, eine fehlende Buchung bleibt ein Fehler" <| fun () ->
            Expect.equal (Server.Validation.validatePayeeChange (Guid.NewGuid()) None) (Ok None) "entfernen gültig"
            Expect.equal
                (Server.Validation.validatePayeeChange Guid.Empty None)
                (Error [ Server.Validation.payeeEntryMissingText ])
                "Buchung fehlt"
            Expect.equal (normalizePayeeTarget (Some "  ")) (Error payeeEmptyReason) "ein leerer Text bleibt ein Fehler"
    ]

// ============================================
// Ereignisse
// ============================================

let private changedBody : LedgerEventBody = EntryPayeeChangedInBb { OldPayee = Some bankPayee; NewPayee = Some "Rewe" }

let private failedBody : LedgerEventBody =
    EntryPayeeWriteBackFailed { Reason = "Verbindung weg"; BaselinePayee = Some bankPayee }

[<Tests>]
let eventTests =
    testList "Payee: Ereignisse" [

        testCase "Rundreise des Codecs, Namen und Schema-Version für alle drei Typen" <| fun () ->
            for body, name, version in
                [ changedBody, "EntryPayeeChangedInBb", 2
                  failedBody, "EntryPayeeWriteBackFailed", 1
                  EntryPayeeWrittenBackToYnab, "EntryPayeeWrittenBackToYnab", 1 ] do
                Expect.equal (eventTypeName body) name "Typname"
                Expect.equal (schemaVersion body) version $"Version von {name}"
                Expect.equal (decodePayload noYnabAccountResolution name version (encodePayload body)) (Ok body) $"Rundreise {name}"

        testCase "ohne alten Payee und ohne Baseline laufen die Ereignisse heil durch den Codec" <| fun () ->
            let noOld = EntryPayeeChangedInBb { OldPayee = None; NewPayee = Some "Neu" }
            Expect.equal (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" 2 (encodePayload noOld)) (Ok noOld) "ohne Alt"
            let noBaseline = EntryPayeeWriteBackFailed { Reason = "x"; BaselinePayee = None }
            Expect.equal (decodePayload noYnabAccountResolution "EntryPayeeWriteBackFailed" 1 (encodePayload noBaseline)) (Ok noBaseline) "ohne Baseline"

        testCase "eine unbekannte Version und ein fehlender neuer Payee bleiben Fehler" <| fun () ->
            Expect.isError (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" 3 "{}") "Version 3 gibt es nicht"
            Expect.isError (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" 1 "{\"oldPayee\":\"a\"}") "newPayee ist Pflicht"
            // Review ledger-pkrwd: Version 2 las ein fehlendes Feld still als „Payee entfernt“, ein Replay hätte
            // den Payee gelöscht. Der Encoder schreibt `null` immer ausdrücklich, das Feld bleibt Pflicht.
            Expect.isError (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" 2 "{\"oldPayee\":\"a\"}") "newPayee ist auch in Version 2 Pflicht"

        // ledger-pkrwd: Version 2 erlaubt `newPayee: null`. Gespeicherte Ereignisse der Version 1
        // (immer mit Text) lesen sich unverändert.
        testCase "Codec: ein Ereignis im alten Format (Version 1, Text) und eins mit newPayee null (Version 2) lesen sich" <| fun () ->
            Expect.equal
                (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" 1 "{\"oldPayee\":\"REWE SAGT DANKE 4711\",\"newPayee\":\"Rewe\"}")
                (Ok (EntryPayeeChangedInBb { OldPayee = Some bankPayee; NewPayee = Some "Rewe" }))
                "Version 1 mit Text"
            Expect.equal
                (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" 2 "{\"oldPayee\":\"Rewe\",\"newPayee\":null}")
                (Ok (EntryPayeeChangedInBb { OldPayee = Some "Rewe"; NewPayee = None }))
                "Version 2 ohne Payee"
            Expect.isError
                (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" 1 "{\"oldPayee\":\"Rewe\",\"newPayee\":null}")
                "Version 1 kannte kein Entfernen"
            let removed = EntryPayeeChangedInBb { OldPayee = Some "Rewe"; NewPayee = None }
            Expect.equal (encodePayload removed) "{\"oldPayee\":\"Rewe\",\"newPayee\":null}" "newPayee wörtlich null"
            Expect.equal (decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" (schemaVersion removed) (encodePayload removed)) (Ok removed) "Rundreise"

        testCase "Replay: ein altes Ereignis (Version 1) und ein Entfernen (Version 2) ergeben eine Buchung ohne Payee" <| fun () ->
            let entryId = newEntryId ()
            let decoded (version: int) (json: string) =
                match decodePayload noYnabAccountResolution "EntryPayeeChangedInBb" version json with
                | Ok body -> eventOn entryId UserInBb body
                | Error e -> failtest e
            let events = [
                eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload (freshAccount ()) (Some bankPayee)))
                decoded 1 "{\"oldPayee\":\"REWE SAGT DANKE 4711\",\"newPayee\":\"Rewe\"}"
            ]
            Expect.equal (replay events |> Option.get).Payee (Some "Rewe") "nach Version 1"
            let removed = events @ [ decoded 2 "{\"oldPayee\":\"Rewe\",\"newPayee\":null}" ]
            Expect.equal (replay removed |> Option.get).Payee None "nach dem Entfernen"

        testCase "Replay: das Log mit allen drei Ereignissen ergibt denselben Zustand wie apply nacheinander" <| fun () ->
            let entryId = newEntryId ()
            let events = [
                eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload (freshAccount ()) (Some bankPayee)))
                eventOn entryId UserInBb changedBody
                eventOn entryId UserInBb failedBody
                eventOn entryId UserInBb (EntryPayeeChangedInBb { OldPayee = Some "Rewe"; NewPayee = Some "Rewe Markt" })
                eventOn entryId UserInBb (EntryPayeeWriteBackFailed { Reason = "zwei"; BaselinePayee = Some "Rewe" })
                eventOn entryId YnabMirror EntryPayeeWrittenBackToYnab
                eventOn entryId UserInBb (EntryPayeeChangedInBb { OldPayee = Some "Rewe Markt"; NewPayee = Some "Rewe City" })
                eventOn entryId UserInBb (EntryPayeeWriteBackFailed { Reason = "drei"; BaselinePayee = Some "Rewe Markt" })
            ]
            let folded = events |> List.fold (fun s ev -> Some (apply s ev)) None
            Expect.equal (replay events) folded "Replay gleich Faltung"
            let entry = replay events |> Option.get
            Expect.equal entry.Payee (Some "Rewe City") "BB-Stand"
            Expect.equal entry.PayeeWriteBackFailure (Some { Reason = "drei"; BaselinePayee = Some "Rewe Markt" }) "Fehlschlag nach dem Ende neu"

        testCase "apply: ein zweiter Fehlschlag behält die erste Baseline" <| fun () ->
            let entryId = newEntryId ()
            let entry =
                [ eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload (freshAccount ()) (Some bankPayee)))
                  eventOn entryId UserInBb changedBody
                  eventOn entryId UserInBb failedBody
                  eventOn entryId UserInBb (EntryPayeeWriteBackFailed { Reason = "zwei"; BaselinePayee = Some "Rewe" }) ]
                |> replay
                |> Option.get
            Expect.equal entry.PayeeWriteBackFailure (Some { Reason = "zwei"; BaselinePayee = Some bankPayee }) "erste Baseline"
    ]

// ============================================
// Befehle
// ============================================

[<Tests>]
let commandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Payee: Befehle" [

        testCase "verknüpfte Buchung: EntryPayeeChangedInBb mit Alt und Neu, der Zustand trägt den neuen Payee" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some bankPayee)
            let outcome = setPayee entryId "Rewe" |> unwrap

            Expect.equal outcome.PayeeChange PayeeChanged "geändert"
            Expect.equal outcome.PayeeWriteBack PayeeNotSent "nicht gesendet"
            Expect.equal outcome.PreviousPayee (Some bankPayee) "Vorzustand für Rückgängig"
            Expect.equal outcome.CurrentPayee (Some "Rewe") "neuer Payee"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryPayeeChangedInBb" ] "ein Ereignis"
            match (eventsOf entryId |> List.last).Event with
            | { Actor = UserInBb; Body = EntryPayeeChangedInBb p } ->
                Expect.equal (p.OldPayee, p.NewPayee) (Some bankPayee, Some "Rewe") "Alt und Neu"
            | other -> failtest $"erwartet EntryPayeeChangedInBb von UserInBb, war {other}"
            Expect.equal (entryOf entryId).Payee (Some "Rewe") "Zustand"

        testCase "die Eingabe wird getrimmt gespeichert" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some bankPayee)
            setPayee entryId "  Rewe Markt  " |> unwrap |> ignore
            Expect.equal (entryOf entryId).Payee (Some "Rewe Markt") "getrimmt"

        testCase "derselbe Payee mit Leerzeichen am Rand oder anderer Schreibweise: PayeeUnchanged, kein Ereignis" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some "Rewe")
            for text in [ "  Rewe "; "rewe"; " REWE" ] do
                let outcome = setPayee entryId text |> unwrap
                Expect.equal (outcome.PayeeChange, outcome.PayeeWriteBack) (PayeeUnchanged, PayeeNotSent) $"unverändert: '{text}'"
                Expect.equal outcome.CurrentPayee (Some "Rewe") "der Stand bleibt"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "leerer und zu langer Payee werden abgelehnt, ohne Ereignis; an der Grenze geht es" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some bankPayee)
            Expect.equal (setPayee entryId "   ") (Error payeeEmptyReason) "leer"
            Expect.equal (setPayee entryId (String('x', ynabPayeeMaxLength + 1))) (Error payeeTooLongReason) "zu lang"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"
            Expect.isOk (setPayee entryId (String('x', ynabPayeeMaxLength))) "an der Grenze geht es"

        testCase "unbekannte, in YNAB gelöschte Buchung und ein Übertrag: Fehler mit Satz, kein Ereignis" <| fun () ->
            let account = freshAccount ()
            let deleted, _ = seedLinked account (Some bankPayee)
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let transfer, _ =
                seedWith {
                    observedPayload account (Some "Transfer : Sparkonto") with
                        TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid()))
                }
            Expect.equal (setPayee (newEntryId ()) "Rewe") (Error "Buchung nicht gefunden") "unbekannt"
            Expect.equal (setPayee deleted "Rewe") (Error (payeeRemovedReason RemovedDeleted)) "gelöscht"
            Expect.equal (setPayee transfer "Rewe") (Error payeeTransferReason) "Übertrag"
            Expect.equal (eventTypesOf deleted) [ "EntryObservedInYnab"; "EntryDeletionObservedInYnab" ] "kein Ereignis (gelöscht)"
            Expect.equal (eventTypesOf transfer) [ "EntryObservedInYnab" ] "kein Ereignis (Übertrag)"

        // ledger-p4n7c (ADR 0112 Punkt 3): es schreibt nur BB. Seit ledger-w3r9d (Punkt 4) wartet keine Buchung auf
        // YNAB: auch eine nicht verknüpfte ist änderbar.
        testCase "verknüpft und nicht verknüpft nur EntryPayeeChangedInBb, PayeeNotSent, kein Fehlschlag" <| fun () ->
            let account = freshAccount ()
            let linked, _ = seedLinked account (Some bankPayee)
            let outcome = setPayee linked "Rewe" |> unwrap
            Expect.equal outcome.PayeeWriteBack PayeeNotSent "nicht gesendet"
            Expect.equal outcome.PayeeChange PayeeChanged "geändert"
            Expect.equal (eventTypesOf linked) [ "EntryObservedInYnab"; "EntryPayeeChangedInBb" ] "nur das Entscheidungs-Ereignis"
            Expect.isNone (entryOf linked).PayeeWriteBackFailure "kein Fehlschlag"
            let unlinked = seedUnlinked account
            let unlinkedOutcome = setPayee unlinked "Rewe" |> unwrap
            Expect.equal unlinkedOutcome.PayeeChange PayeeChanged "nicht verknüpft: geändert"
            Expect.equal unlinkedOutcome.PayeeWriteBack PayeeNotSent "nicht verknüpft: nicht gesendet"
            Expect.equal (eventTypesOf unlinked) [ "CashExpenseAdded"; "EntryPayeeChangedInBb" ] "nicht verknüpft: nur das Entscheidungs-Ereignis"
            Expect.isNone (entryOf unlinked).PayeeWriteBackFailure "nicht verknüpft: kein Fehlschlag"
            Expect.equal (entryOf unlinked).Payee (Some "Rewe") "nicht verknüpft: Payee gesetzt"

        testCase "eine abgeglichene Buchung bleibt änderbar" <| fun () ->
            let entryId, _ = seedWith { observedPayload (freshAccount ()) (Some bankPayee) with Cleared = Reconciled }
            let outcome = setPayee entryId "Rewe" |> unwrap
            Expect.equal outcome.PayeeChange PayeeChanged "geändert"
            Expect.equal (entryOf entryId).Payee (Some "Rewe") "Zustand"

        testCase "eine Buchung ohne Payee bekommt einen, Alt ist dann kein Payee" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) None
            let outcome = setPayee entryId "Rewe" |> unwrap
            Expect.equal outcome.PreviousPayee None "kein Payee vorher"
            match (eventsOf entryId |> List.last).Event.Body with
            | EntryPayeeChangedInBb p -> Expect.equal p.OldPayee None "Alt"
            | other -> failtest $"{other}"

        testCase "Rückgängig ist derselbe Befehl mit dem alten Payee und stellt ihn wieder her" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some bankPayee)
            let outcome = setPayee entryId "Rewe" |> unwrap
            let undone = setPayee entryId (outcome.PreviousPayee |> Option.get) |> unwrap
            Expect.equal undone.PayeeChange PayeeChanged "zurückgesetzt"
            Expect.equal (entryOf entryId).Payee (Some bankPayee) "alter Payee"

        // ledger-pkrwd: Payee entfernen.
        testCase "Payee entfernen: EntryPayeeChangedInBb mit Alt „Rewe“ und ohne Neu, die Buchung hat keinen Payee" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some "Rewe")
            let outcome = removePayee entryId |> unwrap
            Expect.equal (outcome.PayeeChange, outcome.PayeeWriteBack) (PayeeChanged, PayeeNotSent) "entfernt, nicht gesendet"
            Expect.equal (outcome.PreviousPayee, outcome.CurrentPayee) (Some "Rewe", None) "Alt und Neu in der Antwort"
            match (eventsOf entryId |> List.last).Event with
            | { Actor = UserInBb; Body = EntryPayeeChangedInBb p } ->
                Expect.equal (p.OldPayee, p.NewPayee) (Some "Rewe", None) "Alt und Neu"
            | other -> failtest $"erwartet EntryPayeeChangedInBb von UserInBb, war {other}"
            Expect.equal (entryOf entryId).Payee None "ohne Payee"
            let (EntryId guid) = entryId
            let lines = getEntryHistory guid |> Async.RunSynchronously |> List.map (fun l -> l.Description)
            Expect.equal (List.last lines) "Payee entfernt, vorher Rewe" "Historie"

        testCase "Payee entfernen bei einer Buchung ohne Payee: PayeeUnchanged, kein Ereignis" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) None
            let outcome = removePayee entryId |> unwrap
            Expect.equal (outcome.PayeeChange, outcome.PayeeWriteBack) (PayeeUnchanged, PayeeNotSent) "unverändert"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "Payee entfernen bei unbekannter, gelöschter Buchung und Übertrag: Fehler, kein Ereignis" <| fun () ->
            let account = freshAccount ()
            let deleted, _ = seedLinked account (Some "Rewe")
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let transfer, _ =
                seedWith {
                    observedPayload account (Some "Transfer : Sparkonto") with
                        TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid()))
                }
            Expect.equal (removePayee (newEntryId ())) (Error "Buchung nicht gefunden") "unbekannt"
            Expect.equal (removePayee deleted) (Error (payeeRemovedReason RemovedDeleted)) "gelöscht"
            Expect.equal (removePayee transfer) (Error payeeTransferReason) "Übertrag"
            Expect.equal (eventTypesOf deleted) [ "EntryObservedInYnab"; "EntryDeletionObservedInYnab" ] "kein Ereignis (gelöscht)"
            Expect.equal (eventTypesOf transfer) [ "EntryObservedInYnab" ] "kein Ereignis (Übertrag)"

        testCase "Payee entfernen bei einer abgeglichenen Buchung geht" <| fun () ->
            let entryId, _ = seedWith { observedPayload (freshAccount ()) (Some "Rewe") with Cleared = Reconciled }
            Expect.equal (removePayee entryId |> unwrap).PayeeChange PayeeChanged "entfernt"
            Expect.equal (entryOf entryId).Payee None "ohne Payee"

        testCase "Rückgängig nach dem Entfernen setzt „Rewe“ mit demselben Befehl" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some "Rewe")
            let removed = removePayee entryId |> unwrap
            setPayee entryId (removed.PreviousPayee |> Option.get) |> unwrap |> ignore
            Expect.equal (entryOf entryId).Payee (Some "Rewe") "wieder Rewe"

        testCase "ein alter offener Fehlschlag überlebt das Speichern, der Zustand gleicht dem Replay" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some bankPayee)
            setPayee entryId "Rewe" |> unwrap |> ignore
            appendAndApply [
                eventOn entryId UserInBb (EntryPayeeWriteBackFailed { Reason = "Netzwerkfehler: weg"; BaselinePayee = Some bankPayee })
            ]
            |> Async.RunSynchronously
            let loaded = entryOf entryId
            Expect.equal loaded.PayeeWriteBackFailure.Value.BaselinePayee (Some bankPayee) "Baseline aus der Datenbank"
            let view = ReadModel.toEntryView Map.empty Map.empty DecidedInBb loaded
            Expect.equal view.Payee (Some "Rewe") "die Sicht trägt den neuen Payee"
            let replayed = eventsOf entryId |> List.map (fun r -> r.Event) |> replay |> Option.get
            Expect.equal loaded replayed "gelesener Zustand gleich Replay des Logs"
    ]

// ============================================
// Comdirect-Import: Importschlüssel bleiben
// ============================================

let private importCandidate (txId: string) (importId: string) (reference: string) : ImportCandidate =
    { Prepared = { TransactionId = TransactionId txId; ImportId = importId; PayeeName = bankPayee; Memo = "" }
      Origin = FromComdirect reference
      Date = DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)
      Amount = eur -23.40m
      Payee = Some bankPayee
      RawPayee = Some bankPayee
      Memo = None
      ReviewSteps = []
      Hold = None; MayReplaceCounterpart = false }

[<Tests>]
let importTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Payee: Comdirect-Import" [

        testCase "ein geänderter Payee lässt import_id und Bank-Referenz stehen; derselbe Abruf legt keine zweite Buchung an" <| fun () ->
            initializeLedgerSchema ()
            let account = freshAccount ()
            let suffix = Guid.NewGuid().ToString("N").Substring(0, 8)
            let txId = $"tx-fxt09-{suffix}"
            let importId = $"BB:fxt09-{suffix}"
            let reference = $"ref-fxt09-{suffix}"
            let candidate = importCandidate txId importId reference
            let first = pushBankImports at account [ candidate ] |> Async.RunSynchronously
            let entryId =
                match Map.tryFind (TransactionId txId) first.Outcomes with
                | Some (BookedInBbOnly entryId) -> entryId
                | other -> failtest $"erwartet BookedInBbOnly, war {other}"
            let linksBefore = linksForEntry entryId |> Async.RunSynchronously

            setEntryPayee at entryId (Some "Rewe") |> Async.RunSynchronously |> unwrap |> ignore
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (Set.ofList links) (Set.ofList linksBefore) "Verknüpfungen unverändert"
            Expect.isTrue (links |> List.exists (fun l -> l.System = ImportIdSystem && l.Value = importId)) "import_id bleibt"
            Expect.isTrue (links |> List.exists (fun l -> l.System = ComdirectSystem && l.Value = reference)) "Bank-Referenz bleibt"

            let second = pushBankImports at account [ candidate ] |> Async.RunSynchronously
            match Map.tryFind (TransactionId txId) second.Outcomes with
            | Some (SkippedKnownImport again) -> Expect.equal again entryId "dieselbe Buchung"
            | other -> failtest $"erwartet SkippedKnownImport, war {other}"
            Expect.equal (findEntryByLink ComdirectSystem reference |> Async.RunSynchronously) (Some entryId) "eine Buchung je Reference"
            Expect.equal (entryOf entryId).Payee (Some "Rewe") "der Payee in BB bleibt der geänderte"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6)
// ============================================
//
// Ohne Sperre sähe ein Lauf zwischen Ereignis und PUT den alten Payee in YNAB als Änderung und
// drehte den BB-Payee zurück.

[<Tests>]
let payeeWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Payee: Schreib-Sperre" [

        testCase "Payee ändern während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) (Some bankPayee)
            let before = eventTypesOf entryId
            LedgerWriteGuardProbe.commandWaitsForWriteGuard
                (fun () -> Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während der Sperre")
                (setEntryPayee at entryId (Some "Rewe"))
            |> unwrap
            |> ignore
            Expect.equal (eventTypesOf entryId |> List.length) 2 "ein neues Ereignis erst nach der Freigabe"
    ]

// ============================================
// Historie
// ============================================

[<Tests>]
let historyTests =
    testList "Payee: Historie" [

        testCase "Änderung, Fehlschlag und Ankunft haben eigene Sätze" <| fun () ->
            Expect.equal (ReadModel.describe changedBody) $"Payee geändert auf Rewe, vorher {bankPayee}" "geändert"
            Expect.equal
                (ReadModel.describe (EntryPayeeChangedInBb { OldPayee = None; NewPayee = Some "Rewe" }))
                "Payee geändert auf Rewe, vorher ohne Payee"
                "ohne alten Payee"
            Expect.equal (ReadModel.describe failedBody) "Payee nicht in YNAB: Verbindung weg" "Fehlschlag"
            Expect.equal (ReadModel.describe EntryPayeeWrittenBackToYnab) "Payee in YNAB angekommen" "angekommen"
            Expect.equal
                (ReadModel.describe (EntryPayeeChangedInBb { OldPayee = Some "Rewe"; NewPayee = None }))
                "Payee entfernt, vorher Rewe"
                "entfernt (ledger-pkrwd)"

        testCase "die Historie einer Buchung trägt die Payee-Zeilen in der Reihenfolge des Logs" <| fun () ->
            initializeLedgerSchema ()
            let entryId, _ = seedLinked (freshAccount ()) (Some bankPayee)
            setPayee entryId "Rewe" |> unwrap |> ignore
            removePayee entryId |> unwrap |> ignore
            let (EntryId guid) = entryId
            let lines = getEntryHistory guid |> Async.RunSynchronously |> List.map (fun l -> l.Description)
            Expect.equal
                (lines |> List.skip 1)
                [ $"Payee geändert auf Rewe, vorher {bankPayee}"; "Payee entfernt, vorher Rewe" ]
                "Payee-Zeilen"
    ]


// ============================================
// PUT an YNAB (Fake-Handler, kein echter Aufruf)
// ============================================

type private FakeHandler(status: HttpStatusCode, responseBody: string) =
    inherit HttpMessageHandler()
    member val Method : HttpMethod = null with get, set
    member val Url : string = "" with get, set
    member val Body : string = "" with get, set
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            this.Method <- request.Method
            this.Url <- request.RequestUri.ToString()
            let! body = request.Content.ReadAsStringAsync()
            this.Body <- body
            return new HttpResponseMessage(status, Content = new StringContent(responseBody))
        }

let private sendWith (status: HttpStatusCode) (payee: string option) =
    let handler = new FakeHandler(status, "{}")
    use client = new HttpClient(handler)
    let result = sendPayee client (YnabBudgetId "budget-1") "tx-1" payee |> Async.RunSynchronously
    handler, result

module JD = Thoth.Json.Net.Decode

[<Tests>]
let ynabClientTests =
    let keysOf (body: string) =
        match JD.fromString (JD.field "transaction" (JD.keyValuePairs JD.value)) body with
        | Ok pairs -> pairs |> List.map fst
        | Error e -> failtest e

    testList "YnabClient Payee (Fake-Handler)" [

        testCase "der Rumpf trägt payee_id null und payee_name, sonst nichts" <| fun () ->
            let body = buildPayeeBody (Some "Rewe")
            Expect.equal (keysOf body) [ "payee_id"; "payee_name" ] "nur die beiden Felder"
            Expect.stringContains body "\"payee_id\": null" "payee_id wörtlich null"
            let name = JD.fromString (JD.at [ "transaction"; "payee_name" ] JD.string) body
            Expect.equal name (Ok "Rewe") "der Name"
            for forbidden in [ "memo"; "category_id"; "approved"; "cleared"; "import_id"; "flag_color"; "amount" ] do
                Expect.isFalse (body.Contains $"\"{forbidden}\"") $"kein {forbidden} im Rumpf"

        // ledger-pkrwd: "Payee entfernen" schickt beide Felder als null (Probelauf gegen das Budget Test).
        testCase "ohne Payee trägt der Rumpf payee_id null und payee_name null, sonst nichts" <| fun () ->
            let body = buildPayeeBody None
            Expect.equal (keysOf body) [ "payee_id"; "payee_name" ] "nur die beiden Felder"
            Expect.stringContains body "\"payee_id\": null" "payee_id wörtlich null"
            Expect.stringContains body "\"payee_name\": null" "payee_name wörtlich null"
            let handler, result = sendWith HttpStatusCode.OK None
            Expect.equal result (Ok ()) "200 ist Erfolg"
            Expect.equal handler.Body body "gesendet wie gebaut"

        testCase "Methode, Pfad und Rumpf stimmen" <| fun () ->
            let handler, result = sendWith HttpStatusCode.OK (Some "Rewe")
            Expect.equal result (Ok ()) "200 ist Erfolg"
            Expect.equal handler.Method HttpMethod.Put "einzelne Buchung ändern ist PUT"
            Expect.stringEnds handler.Url "/budgets/budget-1/transactions/tx-1" "Pfad"
            Expect.equal handler.Body (buildPayeeBody (Some "Rewe")) "der Rumpf aus buildPayeeBody"

        testCase "Fehlerzuordnung 400, 401, 404, 429 wie sendMemo" <| fun () ->
            let result status = sendWith status (Some "Rewe") |> snd
            match result HttpStatusCode.BadRequest with
            | Error (YnabError.InvalidResponse _) -> ()
            | other -> failtest $"400: {other}"
            match result HttpStatusCode.Unauthorized with
            | Error (YnabError.Unauthorized _) -> ()
            | other -> failtest $"401: {other}"
            match result HttpStatusCode.NotFound with
            | Error (YnabError.InvalidResponse msg) -> Expect.stringContains msg "not found" "404"
            | other -> failtest $"404: {other}"
            match result (enum<HttpStatusCode> 429) with
            | Error (YnabError.RateLimitExceeded _) -> ()
            | other -> failtest $"429: {other}"

        testCase "eine Ausnahme im Handler wird zum Netzfehler" <| fun () ->
            let handler =
                { new HttpMessageHandler() with
                    member _.SendAsync(_, _) = raise (HttpRequestException "kaputt") }
            use client = new HttpClient(handler)
            match sendPayee client (YnabBudgetId "b") "t" (Some "Rewe") |> Async.RunSynchronously with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"erwartet Netzfehler, war {other}"
    ]
