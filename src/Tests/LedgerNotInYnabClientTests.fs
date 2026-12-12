module LedgerNotInYnabClientTests

// ledger-cks06: "Noch nicht in YNAB" vollständig. Kennzeichen in der Liste (Rangfolge),
// "Erneut senden" in der Hinweisleiste (Reducer, Anwendung des Ergebnisses) und die
// Quelltext-Zusicherung zur Liste. Die gerenderte Fassung prüft
// `scripts/ledger-not-in-ynab.test.mjs`.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.View

/// Eine Buchung mit YNAB-Ziel: nicht verknüpft heißt dann „wartet auf YNAB“ (ledger-w3r9d).
let private entry (n: int) (linked: bool) : LedgerEntryView =
    { LedgerSelectionTests.entryOf n (-10m * decimal n) false false with LinkedToYnab = linked; AwaitsYnab = not linked }

/// Dieselbe nicht verknüpfte Buchung ohne YNAB-Ziel: sie wartet nicht (ADR 0112 Punkt 4, ledger-w3r9d).
let private withoutTarget (n: int) : LedgerEntryView =
    { entry n false with AwaitsYnab = false }

let private modelWith (loaded: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success loaded
        NextPage = 1
        TotalCount = List.length loaded
        HasMoreEntries = false }

let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        sub sent.Add
    model', List.ofSeq sent, external

let private entryOf (model: Model) (id: Guid) =
    match model.Entries with
    | Success entries -> entries |> List.find (fun e -> e.Id = id)
    | _ -> failtest "Liste nicht geladen"

let private failedAt = DateTime(2026, 10, 25, 9, 0, 0, DateTimeKind.Utc)
let private later = DateTime(2026, 10, 25, 11, 30, 0, DateTimeKind.Utc)

[<Tests>]
let statusMarkTests =
    testList "Noch nicht in YNAB: Kennzeichen in der Liste (ledger-cks06)" [
        testCase "eine nicht verknüpfte Buchung trägt das Kennzeichen Nicht in YNAB" <| fun () ->
            Expect.equal (rowStatusMark (entry 1 false)) RowNotInYnab "Kennzeichen"

        testCase "eine verknüpfte Buchung trägt kein Kennzeichen" <| fun () ->
            Expect.equal (rowStatusMark (entry 1 true)) RowOtherStates "ohne Kennzeichen"

        testCase "eine gelöschte Buchung bleibt gelöscht, auch wenn sie nicht verknüpft ist" <| fun () ->
            Expect.equal
                (rowStatusMark { entry 1 false with Removal = Some RemovedInYnab })
                (RowRemoved RemovedInYnab)
                "gelöscht vor Nicht in YNAB"
    ]

[<Tests>]
let retryPushTests =
    testList "Noch nicht in YNAB: Erneut senden (ledger-cks06)" [
        testCase "Erneut senden setzt den Sende-Zustand und ruft den Push dieser Buchung" <| fun () ->
            let e = entry 1 false
            let model, sent, _ = run (StartRetryPush e.Id) (modelWith [ e; entry 2 false ])
            Expect.equal model.PushRetryRows.[e.Id] PushSending "sendet"
            Expect.equal sent [ RunRetryPush e.Id ] "Befehl"
            Expect.isFalse (model.PushRetryRows.ContainsKey (entry 2 false).Id) "nur diese Zeile"

        testCase "Erfolg verknüpft die Buchung in Liste und Detail, die Leiste verschwindet" <| fun () ->
            let e = { entry 1 false with PushToYnabFailure = Some { Reason = "Timeout"; FailedAt = failedAt } }
            let start = { modelWith [ e ] with DetailFor = Some e }
            let sending, _, _ = run (StartRetryPush e.Id) start
            let model, _, external = run (PushRetried (e.Id, Ok PushToYnabSent)) sending
            let updated = entryOf model e.Id
            Expect.isFalse updated.AwaitsYnab "wartet nicht mehr"
            Expect.isNone updated.PushToYnabFailure "Fehlschlag gelöscht"
            Expect.isEmpty model.PushRetryRows "Sende-Zustand weg"
            Expect.isNone (detailNoticeFor None NotAsked updated) "keine Leiste mehr"
            Expect.equal (rowStatusMark updated) RowOtherStates "kein Kennzeichen mehr"
            Expect.equal (model.DetailFor |> Option.map (fun d -> d.AwaitsYnab)) (Some false) "Detail folgt"
            // ledger-enjex: im offenen Detail entfällt „Buchung an YNAB gesendet“, Hinweisleiste und Marke verschwinden.
            Expect.equal external NoOp "kein Toast"
            let _, _, closedExternal = run (PushRetried (e.Id, Ok PushToYnabSent)) { sending with DetailFor = None }
            match closedExternal with
            | ShowToast (text, ToastSuccess) -> Expect.equal text "Buchung an YNAB gesendet" "Detail zu: Toast"
            | other -> failtestf "Erwartet Erfolgs-Toast, war %A" other

        testCase "im offenen Detail meldet ein neuer Fehlschlag nichts: die Hinweisleiste zeigt den neuen Grund (ledger-enjex)" <| fun () ->
            let e = { entry 1 false with PushToYnabFailure = Some { Reason = "alter Grund"; FailedAt = failedAt } }
            let start = { modelWith [ e ] with DetailFor = Some e }
            let sending, _, _ = run (StartRetryPush e.Id) start
            let failed, _, external = run (PushRetried (e.Id, Ok (PushToYnabFailed "Timeout"))) sending
            Expect.equal external NoOp "kein Toast"
            Expect.equal ((entryOf failed e.Id).PushToYnabFailure |> Option.map (fun f -> f.Reason)) (Some "Timeout") "neuer Grund"
            let rejected, _, rejectedExternal = run (PushRetried (e.Id, Error "Die Buchung ist schon in YNAB")) sending
            Expect.equal rejectedExternal NoOp "auch ein abgelehnter Befehl ohne Toast"
            Expect.isEmpty rejected.PushRetryRows "Sende-Zustand weg"
            match detailNoticeFor None NotAsked (entryOf rejected e.Id) with
            | Some (NotInYnabNotice reason) -> Expect.stringContains reason "schon in YNAB" "der Grund steht in der Hinweisleiste"
            | other -> failtestf "Erwartet NotInYnabNotice, war %A" other

        testCase "Fehlschlag zeigt den neuen Grund in der Leiste" <| fun () ->
            let e = { entry 1 false with PushToYnabFailure = Some { Reason = "alter Grund"; FailedAt = failedAt } }
            let sending, _, _ = run (StartRetryPush e.Id) (modelWith [ e ])
            let applied =
                Components.Ledger.State.applyPushRetryResult e.Id later (PushToYnabFailed "Netzwerkfehler: Timeout") sending
            let updated = entryOf applied e.Id
            Expect.isTrue updated.AwaitsYnab "wartet weiter"
            Expect.equal updated.PushToYnabFailure (Some { Reason = "Netzwerkfehler: Timeout"; FailedAt = later }) "neuer Grund und Zeitpunkt"
            Expect.isEmpty applied.PushRetryRows "Sende-Zustand weg"
            match detailNoticeFor None NotAsked updated with
            | Some (NotInYnabNotice reason) ->
                Expect.stringContains reason "Netzwerkfehler: Timeout" "neuer Grund"
                Expect.isFalse (reason.Contains "alter Grund") "alter Grund ersetzt"
            | other -> failtestf "Erwartet NotInYnabNotice, war %A" other

        testCase "der Reducer meldet den Fehlschlag aus der Antwort als Toast" <| fun () ->
            let e = entry 1 false
            let _, _, external = run (PushRetried (e.Id, Ok (PushToYnabFailed "Timeout"))) (modelWith [ e ])
            match external with
            | ShowToast (text, ToastError) -> Expect.stringContains text "Timeout" "Grund im Toast"
            | other -> failtestf "Erwartet Fehler-Toast, war %A" other

        testCase "ein abgelehnter Befehl setzt den Sende-Zustand zurück und meldet den Grund" <| fun () ->
            let e = entry 1 false
            let sending, _, _ = run (StartRetryPush e.Id) (modelWith [ e ])
            let model, _, external = run (PushRetried (e.Id, Error "Die Buchung ist schon in YNAB")) sending
            Expect.isEmpty model.PushRetryRows "Sende-Zustand weg"
            match external with
            | ShowToast (text, ToastError) -> Expect.stringContains text "schon in YNAB" "Grund"
            | other -> failtestf "Erwartet Fehler-Toast, war %A" other

        testCase "der Satz der Leiste verspricht keinen Versuch beim nächsten Lauf" <| fun () ->
            // Der Spiegel-Lauf pusht nichts (`MirrorFetchers` kennt keinen Schreibaufruf), der Satz darf es nicht behaupten.
            let failure : LedgerPushFailure = { Reason = "Timeout"; FailedAt = failedAt }
            Expect.isFalse ((notInYnabNoticeReason (Some failure)).Contains "nächsten Lauf") "mit Fehlschlag"
            Expect.isFalse ((notInYnabNoticeReason None).Contains "nächsten Lauf") "ohne Fehlschlag"
    ]

// ledger-w3r9d (ADR 0112 Punkt 4): Zeilenmarke, Payee-Kennzeichen, Detailleiste, Löschen-Knopf und Payee-Sperre lesen
// „wartet auf YNAB“ (`AwaitsYnab`), nicht die Verknüpfung. Gegenprobe gegen „liest noch `LinkedToYnab`“: dieselbe nicht
// verknüpfte Buchung, nur `AwaitsYnab` wechselt.
[<Tests>]
let awaitsYnabTests =
    testList "Wartet auf YNAB: die Lesesicht folgt AwaitsYnab, nicht LinkedToYnab" [
        testCase "ohne YNAB-Ziel trägt eine nicht verknüpfte Buchung keine Marke, keine Leiste und keine Sperre" <| fun () ->
            let e = withoutTarget 1
            Expect.isFalse e.LinkedToYnab "nicht verknüpft"
            Expect.equal (rowStatusMark e) RowOtherStates "Zeilenmarke"
            Expect.isFalse (payeeMarks e |> List.contains PayeeNotInYnab) "Payee-Kennzeichen"
            Expect.isNone (detailNoticeFor None NotAsked e) "Detailleiste"
            Expect.isTrue (detailDeleteVisible e) "Löschen-Knopf"
            Expect.isNone (payeeLockFor e) "Payee-Sperre"

        testCase "mit YNAB-Ziel trägt dieselbe Buchung Marke, Leiste und Sperre wie bisher" <| fun () ->
            let e = { withoutTarget 1 with AwaitsYnab = true }
            Expect.equal (rowStatusMark e) RowNotInYnab "Zeilenmarke"
            Expect.isTrue (payeeMarks e |> List.contains PayeeNotInYnab) "Payee-Kennzeichen"
            match detailNoticeFor None NotAsked e with
            | Some (NotInYnabNotice _) -> ()
            | other -> failtestf "Erwartet NotInYnabNotice, war %A" other
            Expect.isFalse (detailDeleteVisible e) "Löschen-Knopf"
            Expect.equal (payeeLockFor e) (Some payeeNotInYnabReason) "Payee-Sperre"

        testCase "Erfolg von Erneut senden setzt AwaitsYnab auf false und lässt LinkedToYnab unberührt" <| fun () ->
            let e = entry 1 false
            let applied = Components.Ledger.State.applyPushRetryResult e.Id later PushToYnabSent (modelWith [ e ])
            let updated = entryOf applied e.Id
            Expect.isFalse updated.AwaitsYnab "wartet nicht mehr"
            Expect.isFalse updated.LinkedToYnab "der Client schreibt LinkedToYnab nicht"
    ]

