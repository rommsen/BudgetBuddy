module Tests.BudgetCommandCmdTests

// budgeting-qm5x9, ADR 0084 Punkt 8: Die vier Budget-Entscheidungen (Übernehmen, Verschieben, Zuweisen,
// Pausieren, seit budgeting-eh8xe auch Target ändern) schicken eine Befehls-Id mit, und nach Status 0 wiederholt der Client den Aufruf einmal mit
// derselben Id. Geprüft wird der echte Cmd aus `Components.Budget.State`; der Remoting-Aufruf ist ein
// Fake, der beim ersten Mal mit Status 0 scheitert und beim zweiten Mal antwortet. Die Pause vor dem
// zweiten Versuch ist die echte aus `Retry.command` (400 ms).

open System
open System.Collections.Concurrent
open Expecto
open Fable.Remoting.Client
open Shared.Domain
open Shared.Budgeting
open Components.Budget.Types
open Components.Budget.TargetsPause
open Components.Budget.State
open Tests.CmdTiming

let private statusZero () : exn =
    ProxyRequestException({ StatusCode = 0; ResponseBody = "" }, "Http error (0)", "") :> exn

/// Fake-Aufruf: scheitert beim ersten Mal mit Status 0, antwortet danach mit `answer`. Zeichnet jede
/// Anfrage auf.
let private flakyCall (answer: 'response) =
    let seen = ConcurrentQueue<string * 'request>()
    let call (month: string) (request: 'request) : Async<'response> =
        async {
            seen.Enqueue((month, request))
            if seen.Count = 1 then return raise (statusZero ())
            else return answer
        }
    seen, call

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private monthKey = "2026-11-01"
let private report : ApplyReport =
    { ApplicationId = "a1"; Month = monthKey; Lines = []; ActualToBeBudgeted = None }

/// Erwartet zwei Aufrufe für den Monat, beide mit derselben gesetzten Befehls-Id.
let private expectSameIdTwice (seen: ConcurrentQueue<string * 'request>) (commandId: 'request -> Guid option) =
    let calls = List.ofSeq seen
    Expect.equal (calls |> List.map fst) [ monthKey; monthKey ] "zwei Aufrufe für den Monat"
    let ids = calls |> List.map (snd >> commandId)
    Expect.isSome ids[0] "der erste Versuch trägt eine Befehls-Id"
    Expect.equal ids[1] ids[0] "der zweite Versuch trägt dieselbe Id"

[<Tests>]
let tests =
    testList "Budget-Entscheidungen wiederholen nach Status 0 mit derselben Befehls-Id" [
        test "Übernehmen schickt beide Versuche mit derselben Befehls-Id und meldet die Antwort" {
            let preview : TargetPreview =
                { Month = monthKey; Lines = []; Skipped = []; Total = eur 0m
                  ToBeBudgeted = eur 0m; ToBeBudgetedAfter = eur 0m; CommandId = None }
            let seen, call = flakyCall (Ok (Applied report))
            expectAfter 400 (TargetsApplied (Ok (Applied report))) (applyCmdWith call preview)
            expectSameIdTwice seen (fun (p: TargetPreview) -> p.CommandId)
        }

        test "Verschieben schickt beide Versuche mit derselben Befehls-Id und meldet die Antwort" {
            let request : MoveRequest =
                { Source = ToBeBudgetedSide; Target = CategorySide (Guid.NewGuid()); Amount = eur 20m; CommandId = None }
            let seen, call = flakyCall (Ok report)
            expectAfter 400 (MoveAnswered (Ok report)) (moveCmdWith call monthKey request)
            expectSameIdTwice seen (fun (r: MoveRequest) -> r.CommandId)
        }

        test "Zuweisen schickt beide Versuche mit derselben Befehls-Id und meldet die Antwort" {
            let write : AssignWrite =
                { CategoryId = Guid.NewGuid(); Month = monthKey; Assigned = eur 50m; State = WriteRunning }
            let seen, call = flakyCall (Ok report)
            expectAfter 400 (AssignAnswered (Ok report)) (assignCmdWith call write)
            expectSameIdTwice seen (fun (r: AssignRequest) -> r.CommandId)
            let _, sent = Seq.head seen
            Expect.equal (sent.CategoryId, sent.Assigned) (write.CategoryId, write.Assigned) "Kategorie und Betrag aus der Schlange"
        }

        test "Pausieren schickt beide Versuche mit derselben Befehls-Id und meldet die Antwort" {
            let request : TargetPauseRequest =
                { CategoryId = Guid.NewGuid(); Intent = PauseTarget; CommandId = None }
            let seen, call = flakyCall (Ok (Some PausedInBb))
            let expected = TargetPauseAnswered (request.CategoryId, monthKey, Ok (Some PausedInBb))
            expectAfter 400 expected (pauseCmdWith call monthKey request)
            expectSameIdTwice seen (fun (r: TargetPauseRequest) -> r.CommandId)
        }

        // budgeting-z3we7: Pausieren und Rückgängig aus der Vorschau Targets anwenden, je eine eigene Befehls-Id.
        test "Pausieren und Rückgängig aus der Vorschau tragen je eine eigene Befehls-Id, eine Wiederholung nach Status 0 dieselbe" {
            let categoryId = Guid.NewGuid()
            let pauseRequest : TargetPauseRequest = { CategoryId = categoryId; Intent = PauseTarget; CommandId = None }
            let pauseSeen, pauseCall = flakyCall (Ok (Some PausedInBb))
            expectAfter 400 (PreviewPauseAnswered (3, monthKey, categoryId, PauseTarget, Ok (Some PausedInBb))) (previewPauseCmdWith pauseCall { Generation = 3; Month = monthKey; Request = pauseRequest })
            expectSameIdTwice pauseSeen (fun (r: TargetPauseRequest) -> r.CommandId)
            let liftRequest = { pauseRequest with Intent = LiftPause }
            let liftSeen, liftCall = flakyCall (Ok None)
            expectAfter 400 (PreviewPauseAnswered (3, monthKey, categoryId, LiftPause, Ok None)) (previewPauseCmdWith liftCall { Generation = 3; Month = monthKey; Request = liftRequest })
            expectSameIdTwice liftSeen (fun (r: TargetPauseRequest) -> r.CommandId)
            let idOf (seen: ConcurrentQueue<string * TargetPauseRequest>) = (snd (Seq.head seen)).CommandId
            Expect.notEqual (idOf liftSeen) (idOf pauseSeen) "Rückgängig ist eine eigene Absicht"
            Expect.isTrue (liftSeen |> Seq.forall (fun (_, r) -> r.Intent = LiftPause && r.CategoryId = categoryId)) "Aufheben für die Kategorie"
        }

        test "Pausieren aus der Vorschau meldet einen Abbruch auch im zweiten Versuch als eigene Nachricht" {
            let categoryId = Guid.NewGuid()
            let call (_: string) (_: TargetPauseRequest) : Async<Result<PauseSource option, string>> =
                async { return raise (statusZero ()) }
            let request : TargetPauseRequest = { CategoryId = categoryId; Intent = PauseTarget; CommandId = None }
            expectAfter 400 (PreviewPauseCallLost (2, monthKey, categoryId, PauseTarget, "Http error (0)")) (previewPauseCmdWith call { Generation = 2; Month = monthKey; Request = request })
        }

        // budgeting-eh8xe: Target ändern bekommt seine Befehls-Id.
        test "Target ändern schickt beide Versuche mit derselben Befehls-Id und meldet die Antwort" {
            let request : TargetChangeRequest =
                { CategoryId = Guid.NewGuid(); Shown = None; Wanted = None; CommandId = None }
            let seen, call = flakyCall (Ok (TargetWritten None))
            let expected = TargetChangeAnswered (request.CategoryId, monthKey, Ok (TargetWritten None))
            expectAfter 400 expected (targetChangeCmdWith call monthKey request)
            expectSameIdTwice seen (fun (r: TargetChangeRequest) -> r.CommandId)
        }

        // Review-Fund eh8xe (Frontend W1): ein Abbruch auch im zweiten Versuch kam als Ablehnung an.
        test "Target ändern meldet einen Abbruch auch im zweiten Versuch als eigene Nachricht, nicht als Ablehnung" {
            let request : TargetChangeRequest =
                { CategoryId = Guid.NewGuid(); Shown = None; Wanted = None; CommandId = None }
            let call (_: string) (_: TargetChangeRequest) : Async<Result<TargetChangeResult, string>> =
                async { return raise (statusZero ()) }
            expectAfter 400 (TargetChangeCallLost (request.CategoryId, monthKey, "Http error (0)")) (targetChangeCmdWith call monthKey request)
        }

        // Review-Fund budgeting-q8m4z: das Ausgleichen hatte keinen Test für die Wiederholung nach Status 0.
        test "Ausgleichen schickt beide Versuche mit derselben Befehls-Id und meldet die Antwort mit der Nummer des Aufrufs" {
            let request : AssignManyRequest =
                { Direction = ToToBeBudgeted; Lines = [ { CategoryId = Guid.NewGuid(); Amount = eur 20m } ]; CommandId = None }
            let seen, call = flakyCall (Ok report)
            expectAfter 400 (BalanceMsg (Components.Budget.Balance.Answered (3, Ok report))) (assignManyCmdWith call 3 monthKey request)
            expectSameIdTwice seen (fun (r: AssignManyRequest) -> r.CommandId)
        }

        test "Rückgängig im Sheet Ausgleichen schickt beide Versuche mit derselben Befehls-Id in die Gegenrichtung" {
            let request : AssignManyRequest =
                { Direction = ToToBeBudgeted; Lines = [ { CategoryId = Guid.NewGuid(); Amount = eur 20m } ]; CommandId = None }
            let run : Components.Budget.Balance.BalanceRun =
                { Month = monthKey; ToBeBudgetedBefore = eur -20m; Request = request; Report = report; Retried = false; Undo = None; FollowUp = None }
            let seen, call = flakyCall (Ok report)
            expectAfter 400 (BalanceMsg (Components.Budget.Balance.UndoAnswered (4, Ok report))) (balanceUndoCmdWith call 4 run)
            expectSameIdTwice seen (fun (r: AssignManyRequest) -> r.CommandId)
            Expect.isTrue (seen |> Seq.forall (fun (_, r) -> r.Direction = FromToBeBudgeted && r.Lines = request.Lines)) "Gegenrichtung, dieselben Zeilen"
        }

        // Review-Fund budgeting-hv4t8: „decken“ in der Erklärung zur Überziehung hatte keinen Test für die Wiederholung
        // nach Status 0. Ohne gesetzte Befehls-Id schriebe der zweite Versuch ein zweites Mal.
        test "decken schickt beide Versuche mit derselben Befehls-Id und meldet die Antwort mit der Nummer des Aufrufs" {
            let request : AssignManyRequest =
                { Direction = FromToBeBudgeted; Lines = [ { CategoryId = Guid.NewGuid(); Amount = eur 58m } ]; CommandId = None }
            let seen, call = flakyCall (Ok report)
            let cmd = Elmish.Cmd.batch (explanationCmdsWith call [ Components.Budget.Overspent.SendCover (6, monthKey, request) ])
            expectAfter 400 (ExplanationMsg (Components.Budget.Overspent.CoverAnswered (6, Ok report))) cmd
            expectSameIdTwice seen (fun (r: AssignManyRequest) -> r.CommandId)
            Expect.isTrue (seen |> Seq.forall (fun (_, r) -> r.Direction = FromToBeBudgeted && r.Lines = request.Lines)) "aus Zu verteilen, dieselben Zeilen"
        }

        test "Rückgängig von decken schickt beide Versuche mit derselben Befehls-Id in die Gegenrichtung" {
            let request : AssignManyRequest =
                { Direction = FromToBeBudgeted; Lines = [ { CategoryId = Guid.NewGuid(); Amount = eur 58m } ]; CommandId = Some (Guid.NewGuid()) }
            let run : Components.Budget.Overspent.CoverRun = { Month = monthKey; Request = request; Report = report; Undo = None }
            let seen, call = flakyCall (Ok report)
            let cmd = Elmish.Cmd.batch (explanationCmdsWith call [ Components.Budget.Overspent.SendUndo (7, run) ])
            expectAfter 400 (ExplanationMsg (Components.Budget.Overspent.UndoAnswered (7, Ok report))) cmd
            expectSameIdTwice seen (fun (r: AssignManyRequest) -> r.CommandId)
            Expect.notEqual (snd (Seq.head seen)).CommandId request.CommandId "eigene Id, nicht die des Laufs"
            Expect.isTrue (seen |> Seq.forall (fun (_, r) -> r.Direction = ToToBeBudgeted && r.Lines = request.Lines)) "Gegenrichtung, dieselben Zeilen"
        }

        test "decken und sein Rückgängig melden einen Abbruch auch im zweiten Versuch als eigene Nachricht" {
            let call (_: string) (_: AssignManyRequest) : Async<Result<ApplyReport, string>> = async { return raise (statusZero ()) }
            let request : AssignManyRequest = { Direction = FromToBeBudgeted; Lines = []; CommandId = None }
            let run : Components.Budget.Overspent.CoverRun = { Month = monthKey; Request = request; Report = report; Undo = None }
            expectAfter 400 (ExplanationMsg (Components.Budget.Overspent.CoverCallLost 8)) (Elmish.Cmd.batch (explanationCmdsWith call [ Components.Budget.Overspent.SendCover (8, monthKey, request) ]))
            expectAfter 400 (ExplanationMsg (Components.Budget.Overspent.UndoLost 9)) (Elmish.Cmd.batch (explanationCmdsWith call [ Components.Budget.Overspent.SendUndo (9, run) ]))
        }

        // Review-Fund budgeting-q8m4z: ein Abbruch von Erneut senden kam als Ablehnung an und las den Monat nicht neu.
        test "Erneut senden im Sheet Ausgleichen meldet einen Abbruch als eigene Nachricht, nicht als Ablehnung" {
            let call (_: string) : Async<Result<ApplyReport, string>> = async { return raise (statusZero ()) }
            let msg, _ = firstDispatchedAfter 3000 (balanceRetryCmdWith call 5 "app-1")
            Expect.equal msg (BalanceMsg (Components.Budget.Balance.RetryLost (5, "Http error (0)"))) "Abbruch"
        }
    ]
