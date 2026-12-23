module Tests.TargetChangeTests

// budgeting-eh8xe, ADR 0084 Punkte 5 bis 7, ADR 0080 mit Nachtrag: Targets in BB. Die Faltung des Target-Streams je
// Monat (auch mit gespeicherten Übernahmen aus YNAB), Target ändern nur in BB mit Befehls-Id, der Wochentag, die
// Historie aus der vorigen Faltung und die Grenze. Reine Regeln ohne I/O, Abläufe gegen In-Memory-SQLite.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.TargetRules
open Budgeting.Events

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private run x = Async.RunSynchronously x

let private targetOf (kind: TargetKind) (goal: decimal) (date: string option) : Target =
    { Goal = eur goal
      Rhythm = Months 1
      Kind = kind
      Date = date
      NeedsWholeAmount = Some true
      Day = Some 15
      CreatedIn = None }

let private fifty = targetOf Need 50m None

let private draft (goal: decimal) (date: string option) : TargetDraft =
    { NewGoal = eur goal; NewDate = date; NewRhythm = KeepRhythm; NewDay = None; NewNeedsWholeAmount = None }

let private created (frequency: TargetFrequency) (goal: decimal) (date: string option) : TargetDraft =
    { NewGoal = eur goal; NewDate = date; NewRhythm = SetRhythm frequency; NewDay = None; NewNeedsWholeAmount = None }

let private request (categoryId: Guid) (shown: Target option) (wanted: TargetDraft option) : TargetChangeRequest =
    { CategoryId = categoryId; Shown = shown; Wanted = wanted; CommandId = None }

let private weekly (day: int option) : Target =
    { Goal = eur 25m; Rhythm = Weeks 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = day; CreatedIn = None }

// ============================================
// Target ändern: reine Planung
// ============================================

let private planTests =
    let k = Guid.NewGuid()
    let plan current shown wanted = planTargetChange "2026-11-01" current (request k shown wanted)
    testList "Target ändern: Planung gegen BBs Stand" [
        test "Anlegen ergibt NEED mit dem gewählten Rhythmus und Datum, ohne Rhythmus abgelehnt" {
            Expect.equal
                (plan None None (Some (created Yearly 600m (Some "2027-06-01"))))
                (Ok (SetRule { Goal = eur 600m; Rhythm = Years 1; Kind = Need; Date = Some "2027-06-01"; NeedsWholeAmount = None; Day = None; CreatedIn = Some "2026-11-01" }))
                "jährlich mit Datum in einem Ereignis"
            Expect.equal (plan None None (Some (draft 50m None))) (Error TargetRhythmMissingText) "ohne Rhythmus"
        }
        test "Ändern behält Art, Rhythmus, Tag, Auffüllen bis und Anlegemonat, Betrag und Datum kommen aus dem Wunsch" {
            // budgeting-pf8n7: der Anlegemonat bleibt, sonst begänne die erste Periode im Monat der Änderung.
            let old = { fifty with CreatedIn = Some "2025-03-01" }
            Expect.equal
                (plan (Some old) (Some old) (Some (draft 60m (Some "2027-06-01"))))
                (Ok (SetRule { old with Goal = eur 60m; Date = Some "2027-06-01" }))
                "geändert"
        }
        test "Wechsel der Art ergibt NEED mit neuem Rhythmus, ohne den alten Tag" {
            let mf = targetOf MonthlyFunding 50m None
            Expect.equal
                (plan (Some mf) (Some mf) (Some (created Monthly 70m None)))
                (Ok (SetRule { Goal = eur 70m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = Some "2026-11-01" }))
                "MF auf NEED monatlich"
        }
        test "Entfernen ergibt RemoveRule, ohne Target ist nichts zu tun" {
            Expect.equal (plan (Some fifty) (Some fifty) None) (Ok RemoveRule) "entfernen"
            Expect.equal (plan None None None) (Ok (TargetUnchanged None)) "nichts da"
        }
        test "Steht BB schon auf dem Wunsch, ist nichts festzuhalten" {
            Expect.equal (plan (Some fifty) (Some fifty) (Some (draft 50m None))) (Ok (TargetUnchanged (Some fifty))) "gleich"
        }
        test "Weicht das gezeigte Target von BBs Stand ab, ist nichts festzuhalten und der Plan trägt BBs Stand" {
            let sixty = { fifty with Goal = eur 60m }
            Expect.equal (plan (Some sixty) (Some fifty) (Some (draft 70m None))) (Ok (ShownOutdated (Some sixty))) "anderer Betrag"
            Expect.equal (plan None (Some fifty) None) (Ok (ShownOutdated None)) "inzwischen entfernt"
            Expect.equal (plan (Some fifty) None (Some (created Monthly 50m None))) (Ok (ShownOutdated (Some fifty))) "inzwischen angelegt"
        }
    ]

// ============================================
// Wochentag
// ============================================

let private weekdayTests =
    testList "Target ändern: Wochentag" [
        test "Der Wochentag eines wöchentlichen Targets lässt sich setzen und ändern" {
            let shown = weekly (Some 1)
            Expect.equal (targetAfter (Some shown) { draft 25m None with NewDay = Some 5 }) (Ok (weekly (Some 5))) "Freitag"
            Expect.equal
                (targetAfter None { created Weekly 25m None with NewDay = Some 0 })
                (Ok { weekly (Some 0) with Rhythm = Weeks 1 })
                "beim Anlegen Sonntag"
            Expect.equal
                (targetAfter (Some fifty) { created Weekly 25m None with NewDay = Some 3 })
                (Ok (weekly (Some 3)))
                "beim Wechsel auf wöchentlich"
        }
        test "Ein Wochentag an einem Target, das nicht wöchentlich ist, oder außerhalb von 0 bis 6 wird abgelehnt" {
            Expect.equal (targetAfter (Some fifty) { draft 50m None with NewDay = Some 2 }) (Error TargetWeekdayText) "monatlich"
            Expect.equal (targetAfter (Some (weekly None)) { draft 25m None with NewDay = Some 7 }) (Error TargetWeekdayText) "7"
            Expect.equal (targetAfter (Some (weekly None)) { draft 25m None with NewDay = Some -1 }) (Error TargetWeekdayText) "-1"
        }
        // Review-Fund eh8xe (Backend W3): ein Entwurf ohne `NewDay` (älterer Client) löschte den Wochentag.
        test "GIVEN ein wöchentliches Target am Montag WHEN ein Entwurf ohne Wochentag nur den Betrag ändert THEN bleibt Montag" {
            Expect.equal (targetAfter (Some (weekly (Some 1))) (draft 30m None)) (Ok { weekly (Some 1) with Goal = eur 30m }) "Montag bleibt"
        }
        // budgeting-m4r3z: „Zurücklegen“ oder „Auffüllen bis“ kommt aus dem Entwurf.
        test "Zurücklegen oder Auffüllen bis: der Entwurf setzt die Wahl, ohne Wahl bleibt sie, Anlegen übernimmt sie" {
            Expect.equal
                (targetAfter (Some fifty) { draft 50m None with NewNeedsWholeAmount = Some false })
                (Ok { fifty with NeedsWholeAmount = Some false })
                "Auffüllen bis"
            Expect.equal (targetAfter (Some fifty) (draft 60m None)) (Ok { fifty with Goal = eur 60m }) "ohne Wahl bleibt Zurücklegen"
            Expect.equal
                (targetAfter None { created Monthly 50m None with NewNeedsWholeAmount = Some true })
                (Ok { Goal = eur 50m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some true; Day = None; CreatedIn = None })
                "Anlegen mit Zurücklegen"
            Expect.equal
                (targetAfter (Some (targetOf TargetBalance 300m None)) { created Monthly 50m None with NewNeedsWholeAmount = Some false })
                (Ok { Goal = eur 50m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some false; Day = None; CreatedIn = None })
                "Wechsel der Art auf NEED nimmt den Entwurf"
            Expect.equal
                (targetAfter (Some (targetOf TargetBalance 300m None)) { draft 300m None with NewNeedsWholeAmount = Some true })
                (Error TargetSetAsideKindText)
                "TB bleibt TB"
        }
        test "Ein monatliches Target behält seinen Tag, wenn nur der Betrag sich ändert" {
            Expect.equal (targetAfter (Some fifty) (draft 60m None)) (Ok { fifty with Goal = eur 60m }) "Tag 15 bleibt"
        }
        test "underfunded rechnet mit dem in BB gesetzten Wochentag aus der Faltung" {
            // November 2026: vier Dienstage, fünf Sonntage.
            let setOn (day: int) =
                [ BudgetEvent.TargetTakenOverFromYnab { CategoryName = "Essen"; Rule = weekly None; YnabGoalType = "NEED" }
                  BudgetEvent.TargetSet { Rule = weekly (Some day); EffectiveFrom = "2026-11" } ]
            let underfundedWith (day: int) =
                match ruleAt "2026-11" (setOn day) with
                | Some rule -> Domain.underfunded rule "2026-11-01" (eur 0m) (eur 0m) (eur 0m) (eur 0m) Map.empty Map.empty
                | None -> failtest "Regel erwartet"
            Expect.equal (underfundedWith 2) (Domain.Computed (eur 100m)) "vier Dienstage zu 25 €"
            Expect.equal (underfundedWith 0) (Domain.Computed (eur 125m)) "fünf Sonntage zu 25 €"
            match ruleAt "2026-11" (setOn 1 |> List.take 1) with
            | Some rule -> Expect.equal (Domain.underfunded rule "2026-11-01" (eur 0m) (eur 0m) (eur 0m) (eur 0m) Map.empty Map.empty) (Domain.NotComputed "NEED wöchentlich ohne Wochentag") "ohne Tag"
            | None -> failtest "Regel erwartet"
        }
    ]

// ============================================
// Faltung je Monat
// ============================================

let private foldTests =
    let sixty = { fifty with Goal = eur 60m }
    let takeover = BudgetEvent.TargetTakenOverFromYnab { CategoryName = "Urlaub"; Rule = fifty; YnabGoalType = "NEED" }
    let legacy =
        BudgetEvent.YnabGoalChangedFromBb
            { Month = "2026-05"; CategoryName = "Urlaub"; ChangeKind = TargetEdited; OldGoalTarget = Some 1L; NewGoalTarget = Some 2L; OldDate = None; NewDate = None }
    testList "Target-Stream: Faltung je Monat" [
        test "GIVEN ein Target, im Monat M geändert, WHEN ein Monat vor M gezeigt wird, THEN zeigt er die Regel vor der Änderung" {
            let events = [ takeover; BudgetEvent.TargetSet { Rule = sixty; EffectiveFrom = "2026-11" } ]
            Expect.equal (ruleAt "2026-10" events) (Some fifty) "Oktober: vorher"
            Expect.equal (ruleAt "2026-11" events) (Some sixty) "November: ab der Änderung"
            Expect.equal (ruleAt "2027-02" events) (Some sixty) "danach"
        }
        test "Die Übernahme gilt für alle Monate, ein Entfernen ab seinem Monat, ein Anlegen erst ab seinem Monat" {
            Expect.equal (ruleAt "2019-01" [ takeover ]) (Some fifty) "auch lange vorher"
            let removed = [ takeover; BudgetEvent.TargetRemoved { EffectiveFrom = "2026-11" } ]
            Expect.equal (ruleAt "2026-10" removed, ruleAt "2026-11" removed) (Some fifty, None) "entfernt ab November"
            let created = [ BudgetEvent.TargetSet { Rule = fifty; EffectiveFrom = "2026-11" } ]
            Expect.equal (ruleAt "2026-10" created, ruleAt "2026-11" created) (None, Some fifty) "angelegt ab November"
        }
        test "Der Altbestand vor der Übernahme ändert die Regel nicht" {
            Expect.equal (ruleAt "2026-11" [ legacy; takeover; legacy ]) (Some fifty) "Zustand beginnt bei der Übernahme"
            Expect.equal (ruleAt "2026-11" [ legacy ]) None "ohne Übernahme keine Regel"
        }
        test "Die Historie leitet Angelegt, Geändert, Wechsel und Entfernt aus der vorigen Faltung ab" {
            Expect.equal (changeKindBetween None (Some fifty)) (TargetCreated Monthly) "angelegt"
            Expect.equal (changeKindBetween (Some fifty) (Some sixty)) TargetEdited "geändert"
            Expect.equal (changeKindBetween (Some fifty) (Some (weekly None))) (TargetKindChanged Weekly) "Wechsel"
            Expect.equal (changeKindBetween (Some fifty) None) TargetChangeKind.TargetRemoved "entfernt"
            Expect.equal (changeKindBetween None (Some { fifty with Rhythm = Months 3 })) TargetEdited "Rhythmus, den BB nicht anlegt"
        }
    ]

// ============================================
// Gespeicherte Übernahmen aus YNAB
// ============================================

let private takeoverTests =
    testList "Target-Übernahme: gespeicherte Ereignisse" [
        test "Ein gespeichertes Target ohne Anlegemonat wird ohne gelesen" {
            let withoutField =
                """{ "categoryName": "x", "rule": { "goal": 1000, "rhythm": { "unit": "none" }, "kind": "TB" }, "ynabGoalType": "TB" }"""
            match decodePayload "TargetTakenOverFromYnab" 1 withoutField with
            | Ok decoded -> Expect.equal (ruleAt "2026-11" [ decoded ] |> Option.map (fun t -> t.CreatedIn)) (Some None) "ohne Anlegemonat"
            | Error e -> failtest e
        }
        // Aus TargetToYnabTests (budgeting-e2z7v): gespeicherte Ergebnisse des Schreibens nach YNAB bleiben lesbar und
        // ändern BBs Regel nicht.
        test "Gespeicherte Schreib-Ergebnisse ändern BBs Regel nicht" {
            let takeover = BudgetEvent.TargetTakenOverFromYnab { CategoryName = "Urlaub"; Rule = fifty; YnabGoalType = "NEED" }
            let written = BudgetEvent.TargetWrittenToYnab { DecisionEventId = Guid.NewGuid() }
            let failed = BudgetEvent.TargetWriteToYnabFailed ({ DecisionEventId = Guid.NewGuid() }, "HTTP 500")
            Expect.equal (ruleAt "2026-11" [ takeover; written; failed ]) (ruleAt "2026-11" [ takeover ]) "Regel gleich"
            Expect.isFalse (List.exists (fun t -> List.contains t EventTypes.targetRules) EventTypes.targetWrites) "nicht in targetRules"
        }
    ]

// ============================================
// Abläufe
// ============================================

let private current = "2026-11-01"
let private now = DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc)

/// Die Ereignistypen im Target-Stream der Kategorie, ohne gespeicherte Ergebnisse des Schreibens nach YNAB.
let private streamTypes (k: Guid) : string list =
    use conn = global.Persistence.getConnection ()
    match Budgeting.Persistence.loadBudgetEventsOn conn (Budgeting.Persistence.InStream (streamIdOf (TargetStream k))) with
    | Ok events ->
        events
        |> List.map (fun e -> eventTypeName e.Event)
        |> List.filter (fun t -> not (List.contains t EventTypes.targetWrites))
    | Error e -> failtest e

/// Hängt eine Übernahme aus YNAB an den Target-Stream, wie sie bis budgeting-tehy1 entstand.
let private takeOverOn (conn: Microsoft.Data.Sqlite.SqliteConnection) (at: DateTime) (k: Guid) (target: Target) : unit =
    Budgeting.Persistence.appendOn
        conn
        (TargetStream k)
        [ romanAt at, BudgetEvent.TargetTakenOverFromYnab { CategoryName = "Urlaub"; Rule = target; YnabGoalType = goalTypeText target.Kind } ]
    |> ignore

let private takeOver (k: Guid) (target: Target) =
    use conn = global.Persistence.getConnection ()
    takeOverOn conn (DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc)) k target

let private change (month: string) (r: TargetChangeRequest) =
    CommandHandlers.changeTargetIn global.Persistence.getConnection (romanAt now) current month r |> run

let private changeOk month r : Target option =
    match change month r with
    | Ok (Ok (TargetWritten after)) -> after
    | other -> failtest $"geschrieben erwartet: {other}"

let private flowTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Target ändern: Abläufe nur in BB" [
        testCase "Anlegen, Ändern, Wechsel der Art und Entfernen hängen je genau ein Ereignis an" <| fun () ->
            let k = Guid.NewGuid()
            let monthly = changeOk current (request k None (Some (created Monthly 50m None)))
            Expect.equal (streamTypes k) [ "TargetSet" ] "angelegt"
            let changed = changeOk current (request k monthly (Some (draft 60m None)))
            Expect.equal (changed |> Option.map (fun t -> t.Goal)) (Some (eur 60m)) "60 €"
            let weeklyNow = changeOk current (request k changed (Some { created Weekly 25m None with NewDay = Some 1 }))
            // budgeting-pf8n7: der Wechsel der Art legt eine neue Regel an, ihr Anlegemonat ist der laufende Monat.
            Expect.equal weeklyNow (Some { weekly (Some 1) with CreatedIn = Some current }) "wöchentlich am Montag"
            Expect.equal (changeOk current (request k weeklyNow None)) None "entfernt"
            Expect.equal (streamTypes k) [ "TargetSet"; "TargetSet"; "TargetSet"; "TargetRemoved" ] "je eins"

        testCase "Speichern mit Auffüllen bis hält ein TargetSet mit NeedsWholeAmount = Some false fest" <| fun () ->
            // budgeting-m4r3z: die Wahl aus dem Formular landet in BBs Regel.
            let k = Guid.NewGuid()
            let quarterly = { fifty with Rhythm = Months 3; Day = None; Date = Some "2027-02-01" }
            takeOver k quarterly
            changeOk current (request k (Some quarterly) (Some { draft 365m (Some "2027-02-01") with NewNeedsWholeAmount = Some false }))
            |> ignore
            use conn = global.Persistence.getConnection ()
            let rules =
                match Budgeting.Persistence.loadBudgetEventsOn conn (Budgeting.Persistence.InStream (streamIdOf (TargetStream k))) with
                | Ok events ->
                    events
                    |> List.choose (fun e ->
                        match e.Event with
                        | BudgetEvent.TargetSet p -> Some p.Rule.NeedsWholeAmount
                        | _ -> None)
                | Error e -> failtest e
            Expect.equal rules [ Some false ] "ein TargetSet mit Auffüllen bis"

        testCase "Steht BB schon auf dem Wunsch, hängt nichts an" <| fun () ->
            let k = Guid.NewGuid()
            takeOver k fifty
            Expect.equal (changeOk current (request k (Some fifty) (Some (draft 50m None)))) (Some fifty) "Stand"
            Expect.equal (streamTypes k) [ "TargetTakenOverFromYnab" ] "nichts angehängt"

        testCase "Weicht das gezeigte Target von der Faltung ab, hängt nichts an und die Antwort trägt BBs Stand" <| fun () ->
            let k = Guid.NewGuid()
            takeOver k fifty
            let stale = { fifty with Goal = eur 55m }
            Expect.equal (change current (request k (Some stale) (Some (draft 70m None)))) (Ok (Ok (TargetChangedMeanwhile (Some fifty)))) "BBs Stand"
            Expect.equal (streamTypes k) [ "TargetTakenOverFromYnab" ] "nichts angehängt"

        testCase "Außerhalb des laufenden Monats wird abgelehnt wie bisher" <| fun () ->
            let k = Guid.NewGuid()
            takeOver k fifty
            for month in [ "2026-10-01"; "2026-12-01" ] do
                Expect.equal (change month (request k (Some fifty) (Some (draft 60m None)))) (Ok (Error TargetEditMonthText)) month
            Expect.equal (change "2026-10-01" (request k None (Some (created Monthly 60m None)))) (Ok (Error TargetCreateMonthText)) "anlegen"
            Expect.equal (streamTypes k) [ "TargetTakenOverFromYnab" ] "nichts angehängt"

        testCase "GIVEN ein gespeichertes Target ändern mit Id X WHEN derselbe Befehl mit Id X wiederkommt THEN hängt er nichts an und antwortet wie beim ersten Mal" <| fun () ->
            let k = Guid.NewGuid()
            takeOver k fifty
            let r = { request k (Some fifty) (Some (draft 60m None)) with CommandId = Some (Guid.NewGuid()) }
            let first = change current r
            Expect.equal first (Ok (Ok (TargetWritten (Some { fifty with Goal = eur 60m })))) "erstes Mal"
            Expect.equal (change current r) first "dieselbe Antwort"
            Expect.equal (streamTypes k) [ "TargetTakenOverFromYnab"; "TargetSet" ] "nur ein TargetSet"
            let removal = { request k (Some { fifty with Goal = eur 60m }) None with CommandId = Some (Guid.NewGuid()) }
            Expect.equal (change current removal) (Ok (Ok (TargetWritten None))) "entfernt"
            Expect.equal (change current removal) (Ok (Ok (TargetWritten None))) "Wiederholung des Entfernens"
            Expect.equal (streamTypes k |> List.length) 3 "kein zweites TargetRemoved"

        testCase "Ein Befehl mit neuer Id und veraltetem Shown wird abgelehnt" <| fun () ->
            let k = Guid.NewGuid()
            takeOver k fifty
            changeOk current { request k (Some fifty) (Some (draft 60m None)) with CommandId = Some (Guid.NewGuid()) } |> ignore
            let late = { request k (Some fifty) (Some (draft 60m None)) with CommandId = Some (Guid.NewGuid()) }
            Expect.equal (change current late) (Ok (Ok (TargetChangedMeanwhile (Some { fifty with Goal = eur 60m })))) "veraltet"

        testCase "Eine Id, die zu einem anderen Auftrag gehört, wird abgelehnt" <| fun () ->
            let k, other = Guid.NewGuid(), Guid.NewGuid()
            takeOver k fifty
            takeOver other fifty
            let id = Guid.NewGuid()
            changeOk current { request other (Some fifty) (Some (draft 60m None)) with CommandId = Some id } |> ignore
            let foreign = { request k (Some fifty) (Some (draft 70m None)) with CommandId = Some id }
            Expect.equal (change current foreign) (Ok (Error CommandHandlers.ForeignCommandText)) "andere Kategorie"
            Expect.equal (streamTypes k) [ "TargetTakenOverFromYnab" ] "nichts angehängt"

        testCase "Die Historie zeigt Angelegt und 50 → 60 aus der vorigen Faltung, ohne Stand" <| fun () ->
            let k = Guid.NewGuid()
            let monthly = changeOk current (request k None (Some (created Monthly 50m None)))
            changeOk current (request k monthly (Some (draft 60m None))) |> ignore
            match Budgeting.Persistence.loadTargetChanges k current |> run with
            | Ok changes ->
                let lines = changes |> List.map (fun c -> historyEntryLine (TargetChanged c))
                Expect.equal
                    (lines |> List.map (fun l -> l.Text, l.Status))
                    [ "Target 50,00 € → 60,00 €", None; "Target angelegt, 50,00 € monatlich", None ]
                    "neueste zuerst"
            | Error e -> failtest e
            Expect.equal (Budgeting.Persistence.loadTargetChanges k "2026-10-01" |> run) (Ok []) "anderer Monat"

        // Review-Fund eh8xe (QA D2): der Test hieß nach der Sperre, lief aber nacheinander. Jetzt warten beide
        // Änderungen an der gehaltenen Sperre und laufen erst nach ihrer Freigabe.
        testCase "Zwei Änderungen derselben Kategorie laufen unter TargetGuard nacheinander: eine hält fest, die andere sieht BBs neuen Stand" <| fun () ->
            let k = Guid.NewGuid()
            takeOver k fifty
            let holder = new Threading.SemaphoreSlim(0, 1)
            let release = new Threading.SemaphoreSlim(0, 1)
            let held =
                CommandHandlers.TargetGuard.exclusive k (async {
                    holder.Release() |> ignore
                    do! release.WaitAsync() |> Async.AwaitTask
                })
                |> Async.StartAsTask
            holder.Wait()
            let sixty = CommandHandlers.changeTargetIn global.Persistence.getConnection (romanAt now) current current (request k (Some fifty) (Some (draft 60m None))) |> Async.StartAsTask
            let seventy = CommandHandlers.changeTargetIn global.Persistence.getConnection (romanAt now) current current (request k (Some fifty) (Some (draft 70m None))) |> Async.StartAsTask
            Expect.isFalse (sixty.Wait 200 || seventy.Wait 0) "beide warten an der Sperre"
            release.Release() |> ignore
            held.Wait()
            let results = [ sixty.Result; seventy.Result ]
            let written = results |> List.filter (function Ok (Ok (TargetWritten _)) -> true | _ -> false)
            let meanwhile = results |> List.filter (function Ok (Ok (TargetChangedMeanwhile (Some _))) -> true | _ -> false)
            Expect.equal (written.Length, meanwhile.Length) (1, 1) $"eine festgehalten, eine inzwischen geändert: {results}"
            Expect.equal (streamTypes k) [ "TargetTakenOverFromYnab"; "TargetSet" ] "genau ein TargetSet"

        testCase "Die Sperre einer anderen Kategorie hält Target ändern nicht auf" <| fun () ->
            let a, b = Guid.NewGuid(), Guid.NewGuid()
            takeOver a fifty
            takeOver b fifty
            let holder = new Threading.SemaphoreSlim(0, 1)
            let release = new Threading.SemaphoreSlim(0, 1)
            let held =
                CommandHandlers.TargetGuard.exclusive a (async {
                    holder.Release() |> ignore
                    do! release.WaitAsync() |> Async.AwaitTask
                })
                |> Async.StartAsTask
            holder.Wait()
            let blocked = CommandHandlers.changeTargetIn global.Persistence.getConnection (romanAt now) current current (request a (Some fifty) (Some (draft 60m None))) |> Async.StartAsTask
            // Mit Zeitgrenze: eine globale Sperre macht den Test rot, statt ihn hängen zu lassen.
            let free = CommandHandlers.changeTargetIn global.Persistence.getConnection (romanAt now) current current (request b (Some fifty) (Some (draft 60m None))) |> Async.StartAsTask
            let finished = free.Wait(TimeSpan.FromSeconds 10.0)
            if not finished then release.Release() |> ignore
            Expect.isTrue finished "b endet, obwohl a gesperrt ist"
            Expect.equal free.Result (Ok (Ok (TargetWritten (Some { fifty with Goal = eur 60m })))) "b festgehalten"
            Expect.isFalse blocked.IsCompleted "a wartet auf seine Sperre"
            release.Release() |> ignore
            held.Wait()
            Expect.equal blocked.Result (Ok (Ok (TargetWritten (Some { fifty with Goal = eur 60m })))) "danach a"

        // Review-Fund eh8xe (QA D5): die Historie leitet den Wochentag aus der vorigen Faltung ab.
        testCase "Die Historie zeigt den Wechsel des Wochentags von Montag auf Freitag" <| fun () ->
            let k = Guid.NewGuid()
            takeOver k (weekly (Some 1))
            changeOk current (request k (Some (weekly (Some 1))) (Some { draft 25m None with NewDay = Some 5 })) |> ignore
            match Budgeting.Persistence.loadTargetChanges k current |> run with
            | Ok [ c ] ->
                Expect.equal (c.DayBefore, c.DayAfter) (Some 1, Some 5) "Tag vorher und nachher"
                Expect.stringContains (historyEntryLine (TargetChanged c)).Text "Freitag" "Zeile nennt Freitag"
            | other -> failtest $"eine Änderung erwartet: {other}"

        // Review-Fund eh8xe (Backend V5): ein Fehler beim Anhängen kam als Ausnahme statt als Fehler.
        testCase "GIVEN das Anhängen scheitert WHEN Target ändern THEN kommt LocalWriteFailed, nichts ist angehängt" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            let k = Guid.NewGuid()
            Dapper.SqlMapper.Execute(anchor, "CREATE TRIGGER no_events BEFORE INSERT ON events BEGIN SELECT RAISE(ABORT, 'Platte voll'); END") |> ignore
            let result =
                CommandHandlers.changeTargetIn connect (romanAt now) current current
                    { request k None (Some (created Monthly 50m None)) with CommandId = Some (Guid.NewGuid()) }
                |> run
            Expect.equal result (Error (YnabError.LocalWriteFailed CommandHandlers.TargetChangeNotRecordedText)) "sauberer Fehler"
            Expect.equal (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM events")) 0L "nichts angehängt"

        // Review-Fund eh8xe (QA D6a), Vorlage: der entfallene Test zum unbekannten Ereignistyp beim Lesen.
        testCase "Ein unlesbarer Target-Stream wird gemeldet, Target ändern hängt nichts an" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            let k = Guid.NewGuid()
            BudgetEventsFixture.appendUnreadable anchor (TargetStream k) "TargetSet"
            let result = CommandHandlers.changeTargetIn connect (romanAt now) current current (request k None (Some (created Monthly 50m None))) |> run
            Expect.equal result (Error (YnabError.LocalReadFailed Budgeting.Persistence.TargetRulesUnreadableText)) "gemeldet"
            Expect.equal (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM events")) 1L "nichts angehängt"
    ]

// ============================================
// BBs Regeln eines Monats lesen
// ============================================

let private readTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Targets in BB: Regeln eines Monats lesen" [
        // Review-Fund eh8xe (QA D6b). Seite und Befehle lesen BBs Regeln über `loadTargetRulesWith`.
        testCase "Sind BBs Regeln nicht lesbar, scheitert das Lesen mit TargetRulesUnreadableText" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            BudgetEventsFixture.appendUnreadable anchor (TargetStream (Guid.NewGuid())) "TargetSet"
            Expect.equal
                (Budgeting.Persistence.loadTargetRulesWith connect current |> run)
                (Error Budgeting.Persistence.TargetRulesUnreadableText)
                "nicht lesbar"

        // Review-Fund eh8xe (QA D3): ein vergangener Monat liest die damals gültige Regel.
        testCase "Übernahme 50 und ab November 60: Oktober liest 50, November 60" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            let k = Guid.NewGuid()
            takeOverOn anchor now k fifty
            let sixty = { fifty with Goal = eur 60m }
            Expect.equal
                (CommandHandlers.changeTargetIn connect (romanAt now) current current (request k (Some fifty) (Some (draft 60m None))) |> run)
                (Ok (Ok (TargetWritten (Some sixty))))
                "ab November 60"
            let targetIn monthKey =
                match Budgeting.Persistence.loadTargetRulesWith connect monthKey |> run with
                | Ok rules -> rules |> Map.tryFind k |> Option.map (fun t -> t.Goal)
                | Error e -> failtest e
            Expect.equal (targetIn "2026-10-01", targetIn current) (Some (eur 50m), Some (eur 60m)) "Oktober 50, November 60"
    ]

// ============================================
// Historie: Texte
// ============================================

let private historyTextTests =
    let change kind goals dates : HistoryTargetChange =
        { UserName = None; ChangeId = Guid.NewGuid()
          OccurredAt = DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc)
          Month = "2026-11-01"
          CategoryId = Guid.NewGuid()
          CategoryName = "Urlaub"
          ChangeKind = kind
          GoalBefore = fst goals |> Option.map eur
          GoalAfter = snd goals |> Option.map eur
          DateBefore = fst dates
          DateAfter = snd dates
          DayBefore = None
          DayAfter = None
          Latest = Some Written
          DateStep = None
          SentToYnab = true }
    testList "Target ändern: Texte der Historie" [
        test "Betrag, Datum gesetzt, Datum entfernt und Entfernen haben ihren Text, ohne Betrag in der Spalte" {
            let line c = historyEntryLine (TargetChanged c)
            let amount = line (change TargetEdited (Some 50m, Some 60m) (None, None))
            Expect.equal (amount.Text, amount.Change) ("Target 50,00 € → 60,00 €", None) "Betrag"
            Expect.equal (line (change TargetEdited (Some 50m, Some 50m) (None, Some "2027-06-01"))).Text "Datum 01.06.2027" "Datum"
            Expect.equal (line (change TargetEdited (Some 50m, Some 50m) (Some "2027-06-01", None))).Text "Datum entfernt" "Datum weg"
            Expect.equal
                (line (change TargetEdited (Some 1200m, Some 1500.5m) (None, Some "2027-06-01"))).Text
                "Target 1.200,00 € → 1.500,50 €, Datum 01.06.2027"
                "beides"
            Expect.equal (line (change TargetChangeKind.TargetRemoved (Some 50m, None) (None, None))).Text "Target entfernt" "entfernt"
        }
        test "Der Wochentag hat seinen Text beim Ändern, Anlegen und Wechsel" {
            let line c = (historyEntryLine (TargetChanged c)).Text
            let base' = change TargetEdited (Some 25m, Some 25m) (None, None)
            Expect.equal (line { base' with DayBefore = Some 1; DayAfter = Some 5 }) "Wochentag Freitag" "geändert"
            Expect.equal (line { base' with DayBefore = Some 1; DayAfter = None }) "Wochentag entfernt" "entfernt"
            Expect.equal
                (line { change (TargetCreated Weekly) (None, Some 25m) (None, None) with DayAfter = Some 1 })
                "Target angelegt, 25,00 € wöchentlich, Wochentag Montag"
                "angelegt"
            Expect.equal
                (line { change (TargetKindChanged Weekly) (Some 50m, Some 25m) (None, None) with DayBefore = Some 15; DayAfter = Some 0 })
                "Rhythmus wöchentlich, Wochentag Sonntag, Target 50,00 € → 25,00 €"
                "Wechsel"
        }
        test "Eine Änderung nur in BB hat keinen Stand, der Altbestand folgt dem jüngsten Ergebnis" {
            let status c = (historyEntryLine (TargetChanged c)).Status
            let removed = change TargetChangeKind.TargetRemoved (Some 50m, None) (None, None)
            Expect.equal (status { removed with SentToYnab = false; Latest = None }) None "nur in BB"
            Expect.equal (status removed) (Some HistoryWritten) "geschrieben"
            Expect.equal (status { removed with Latest = Some (Failed "kaputt") }) (Some (HistoryFailed "kaputt")) "fehlgeschlagen"
            Expect.equal (status { removed with Latest = None }) (Some HistoryOpen) "offen"
        }
        // budgeting-g2ty9 (X7): eine Änderung des Altbestands in zwei Schritten hat einen Stand aus beiden.
        test "Altbestand: Schritt 1 geschrieben und Schritt 2 fehlgeschlagen ist teilweise geschrieben" {
            let dated = change (TargetCreated Yearly) (None, Some 600m) (None, Some "2027-06-01")
            let line c = historyEntryLine (TargetChanged c)
            let partly = line { dated with DateStep = Some (Failed "kaputt") }
            Expect.equal
                (partly.Text, partly.Status)
                ("Target angelegt, 600,00 € jährlich, Datum 01.06.2027 nicht gesetzt", Some (HistoryPartlyWritten "kaputt"))
                "teilweise"
            Expect.equal (line { dated with DateStep = Some Written }).Status (Some HistoryWritten) "beide geschrieben"
            Expect.equal (line dated).Status (Some HistoryOpen) "Schritt 2 ohne Ergebnis"
        }
    ]

// ============================================
// Verluste beim Wechsel der Art
// ============================================

let private lossTests =
    let need = targetOf Need 50m None
    testList "Target ändern: Verluste beim Wechsel der Art" [
        test "Tag gesetzt und Wechsel ohne Wochentag ergibt LosesDay, mit Wochentag nicht" {
            Expect.equal (targetChangeLosses need (created Weekly 50m None)) [ LosesDay ] "Tag"
            Expect.isEmpty (targetChangeLosses need { created Weekly 50m None with NewDay = Some 2 }) "neuer Wochentag"
        }
        test "Datum gesetzt und Wechsel ohne Datum ergibt LosesDate" {
            let dated = { need with Day = None; Date = Some "2027-06-01" }
            Expect.equal (targetChangeLosses dated (created Yearly 50m None)) [ LosesDate ] "anderer Rhythmus"
            Expect.isEmpty (targetChangeLosses dated (created Yearly 50m (Some "2027-07-01"))) "neues Datum im Entwurf"
        }
        test "MF ergibt LosesKind, alle 3 Monate LosesRhythm, reine Betragsänderung nichts" {
            let plain = { need with Day = None }
            Expect.equal (targetChangeLosses { plain with Kind = MonthlyFunding } (created Weekly 50m None)) [ LosesKind ] "MF"
            Expect.equal (targetChangeLosses { plain with Rhythm = Months 3 } (created Monthly 50m None)) [ LosesRhythm ] "alle 3 Monate"
            Expect.isEmpty (targetChangeLosses need (draft 60m None)) "nur Betrag"
        }
    ]

// ============================================
// Grenze
// ============================================

let private boundaryTests =
    let wanted goal date = Some { NewGoal = goal; NewDate = date; NewRhythm = KeepRhythm; NewDay = None; NewNeedsWholeAmount = None }
    let req goal date : TargetChangeRequest = request (Guid.NewGuid()) (Some fifty) (wanted goal date)
    let errorsOf month r =
        match Server.Validation.validateTargetChange current month r with
        | Error errors -> errors
        | Ok () -> []
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Target ändern: Grenze" [
        test "Ungültiger, vergangener und künftiger Monat werden abgelehnt" {
            Expect.equal
                (errorsOf "kein-monat" (req (eur 1m) None))
                [ "Ungültiger Monat: 'kein-monat'. Erwartet wird der Monatserste als JJJJ-MM-01." ]
                "ungültig"
            Expect.equal (errorsOf "2026-10-01" (req (eur 1m) None)) [ TargetEditMonthText ] "vergangen"
            Expect.equal (errorsOf "2026-12-01" (req (eur 1m) None)) [ TargetEditMonthText ] "künftig"
            Expect.isOk (Server.Validation.validateTargetChange current current (req (eur 1m) None)) "laufend"
            let create = { req (eur 1m) None with Shown = None; Wanted = Some (created Monthly 1m None) }
            Expect.equal (errorsOf "2026-10-01" create) [ TargetCreateMonthText ] "anlegen im Vormonat"
        }
        test "Alle Fehler werden gesammelt, auch Wochentag und leere Befehls-Id" {
            let r =
                { req { Amount = -1m; Currency = "USD" } (Some "01.06.2027") with
                    CategoryId = Guid.Empty
                    CommandId = Some Guid.Empty }
            let r = { r with Wanted = r.Wanted |> Option.map (fun d -> { d with NewDay = Some 9 }) }
            let errors = errorsOf "2026-10-01" r
            Expect.equal errors.Length 7 $"Monat, Kategorie, Währung, Betrag, Datum, Wochentag, Befehls-Id: {errors}"
            Expect.contains errors TargetWeekdayText "Wochentag"
        }
        test "Betrag negativ, nicht auf den Cent, über der Obergrenze und Datum falsch werden je gemeldet" {
            let one goal date = errorsOf current (req goal date)
            Expect.stringContains (one (eur -0.01m) None |> String.concat "") "negativ" "negativ"
            Expect.stringContains (one (eur 1.005m) None |> String.concat "") "Cent" "Cent"
            Expect.stringContains (one (eur 1000000.01m) None |> String.concat "") "zu groß" "Obergrenze"
            Expect.stringContains (one (eur 1m) (Some "2027-02-30") |> String.concat "") "Datum" "kein Kalendertag"
            Expect.isEmpty (one (eur 0m) (Some "2027-02-28")) "0 und ein echtes Datum gehen"
        }
        test "Anlegen ohne Rhythmus und Anlegen mit 0 € werden an der Grenze mitgesammelt" {
            let create goal rhythm : TargetChangeRequest =
                request (Guid.NewGuid()) None (Some { NewGoal = goal; NewDate = None; NewRhythm = rhythm; NewDay = None; NewNeedsWholeAmount = None })
            Expect.equal (errorsOf current (create (eur 0m) KeepRhythm)) [ TargetRhythmMissingText; TargetCreateZeroText ] "beide"
            Expect.isEmpty (errorsOf current (create (eur 50m) (SetRhythm Monthly))) "50 € monatlich geht"
        }
        // budgeting-eh8xe: verhindert, dass ein Client am Formular vorbei ein wöchentliches Target ohne
        // Wochentag speichert. Vor dem Fix ließ die Grenze den Wunsch durch.
        test "Ein Target, das nach dem Speichern wöchentlich ohne Wochentag wäre, lehnt die Grenze ab" {
            let one shown wanted = errorsOf current (request (Guid.NewGuid()) shown (Some wanted))
            Expect.equal (one None (created Weekly 25m None)) [ TargetWeekdayMissingText ] "neu wöchentlich ohne Tag"
            Expect.equal (one (Some fifty) (created Weekly 25m None)) [ TargetWeekdayMissingText ] "monatlich auf wöchentlich ohne Tag"
            Expect.isEmpty (one (Some (weekly (Some 3))) (draft 40m None)) "Betrag ändern behält den Tag"
            Expect.isEmpty (one None { created Weekly 25m None with NewDay = Some 3 }) "neu wöchentlich mit Tag"
            Expect.isEmpty (one (Some fifty) { created Weekly 25m None with NewDay = Some 0 }) "Wechsel auf wöchentlich mit Tag"
            Expect.isEmpty (errorsOf current (request (Guid.NewGuid()) (Some (weekly None)) None)) "entfernen geht immer"
        }
        // budgeting-m4r3z: verhindert eine Wahl „Zurücklegen“ oder „Auffüllen bis“ an einem Target, das kein NEED ist.
        test "Zurücklegen oder Auffüllen bis an einem TB- oder MF-Target lehnt die Grenze ab" {
            let one kind wanted = errorsOf current (request (Guid.NewGuid()) (Some (targetOf kind 300m None)) (Some wanted))
            Expect.equal (one TargetBalance { draft 300m None with NewNeedsWholeAmount = Some false }) [ TargetSetAsideKindText ] "TB"
            Expect.equal (one MonthlyFunding { draft 300m None with NewNeedsWholeAmount = Some true }) [ TargetSetAsideKindText ] "MF"
            Expect.isEmpty (one MonthlyFunding { created Monthly 300m None with NewNeedsWholeAmount = Some true }) "Wechsel auf NEED geht"
            Expect.isEmpty (one Need { draft 300m None with NewNeedsWholeAmount = Some false }) "NEED geht"
        }
        test "Über die BudgetApi: Target ändern ohne Einrichtung, mit Uhr und Monatsart aus Berlin" {
            Budgeting.Persistence.initializeBudgetingSchema ()
            let k = Guid.NewGuid()
            takeOver k fifty
            // In Berlin schon der 1. Dezember: der November ist vergangen.
            let lateUtc = DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc)
            let api =
                Server.Api.budgetApiWith asRoman
                    (fun _ -> failwith "Target ändern braucht keinen Monat der Befehle")
                    (fun () -> lateUtc)
                    (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            let r = { req (eur 60m) None with CategoryId = k }
            Expect.equal (api.changeCategoryTarget "2026-11-01" r |> run) (Error TargetEditMonthText) "November vergangen"
            Expect.equal (api.changeCategoryTarget "2026-12-01" r |> run) (Ok (TargetWritten (Some { fifty with Goal = eur 60m }))) "Dezember"
            use conn = global.Persistence.getConnection ()
            let stamped =
                Dapper.SqlMapper.ExecuteScalar<string>(
                    conn,
                    "SELECT occurred_at FROM events WHERE stream_id = @stream AND event_type = 'TargetSet'",
                    {| stream = streamIdOf (TargetStream k) |})
            Expect.equal stamped "2026-11-30T23:30:00.0000000Z" "mit der Uhr gestempelt"
            match Budgeting.Persistence.loadTargetChanges k "2026-12-01" |> run with
            | Ok [ read ] -> Expect.equal read.Month "2026-12-01" "gültig ab dem laufenden Monat"
            | other -> failtest $"eine Änderung im Dezember erwartet: {other}"
        }
    ]

[<Tests>]
let tests =
    testList "Targets in BB" [
        planTests
        weekdayTests
        foldTests
        takeoverTests
        flowTests
        readTests
        historyTextTests
        lossTests
        boundaryTests ]
