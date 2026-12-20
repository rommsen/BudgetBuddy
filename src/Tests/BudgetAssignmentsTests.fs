module Tests.BudgetAssignmentsTests

// budgeting-dgrp7, ADR 0084 (Nachtrag zur Verfeinerung von qm5x9 und dgrp7): BB führt das Zugewiesen. Die reinen
// Regeln der Faltung zu Soll und Weggeschoben, auch über gespeicherte Ereignisse aus der Zeit mit YNAB (Übernahme,
// Beobachtung, Rückschreibung, Zurückziehen); danach ist nichts offen (budgeting-tehy1). Kein I/O.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.Domain
open Server.Budgeting.Assignments
open Budgeting.Events

let private monthId = "2026-11"

let private eur (milliunits: int64) : Money =
    { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private raw (categories: (Guid * int64) list) : YnabMonth =
    { Month = "2026-11-01"
      ToBeBudgeted = eur 0L
      Categories =
        categories
        |> List.map (fun (id, assigned) ->
            { Id = id
              Name = "K"
              GroupName = "G"
              GroupId = None
              Assigned = eur assigned
              Activity = eur 0L
              Available = eur assigned
              Target = None
              Hidden = false
              Deleted = false
              Internal = false }) }

let private takeover (categories: (Guid * int64) list) : BudgetEvent =
    BudgetEvent.BudgetTakenOverFromYnab
        { Month = monthId
          Categories = categories |> List.map (fun (id, v) -> { CategoryId = id; CategoryName = "K"; Assigned = v }) }

let private assigned (category: Guid) (previous: int64) (value: int64) : BudgetEvent =
    BudgetEvent.AssignmentChangedInBb
        { Month = monthId
          Lines = [ { LineId = Guid.NewGuid(); CategoryId = category; CategoryName = "K"; PreviousAssigned = previous; Assigned = value } ] }

let private ref' (decision: Guid) (category: Guid) : WriteBackRef = { DecisionEventId = decision; CategoryId = category }

let private withIds (events: BudgetEvent list) : (Guid * BudgetEvent) list =
    events |> List.map (fun e -> Guid.NewGuid(), e)

/// Der Stand nach der Faltung: bestätigt auf Soll und Weggeschoben, nichts offen (budgeting-tehy1).
let private settled (soll: int64) (movedAway: int64) : AssignmentState =
    { unassigned with Assigned = soll; Confirmed = soll; MovedAway = movedAway; ConfirmedMovedAway = movedAway }

let private foldTests =
    let c = Guid.NewGuid()
    let decide value previous = Guid.NewGuid(), assigned c previous value
    let after events = stateOf (foldMonth events) c
    let start = Guid.Empty, takeover [ c, 10000L ]
    testList "Faltung" [
        test "Übernahme: Soll und bestätigter Stand sind der übernommene Wert, nichts offen" {
            Expect.equal (after [ start ]) (settled 10000L 0L) "Startstand"
        }
        // Regressionstest (Review hbhzf): seit budgeting-eh8xe gibt es Target-Ereignisse, `applyEvent` kannte sie nicht
        // und brach mit MatchFailureException ab. Sie gehören in den Target-Stream und ändern das Zugewiesen nicht.
        test "Target-Ereignisse ändern das Zugewiesen nicht" {
            let rule : Target = { Goal = { Amount = 50m; Currency = "EUR" }; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }
            let targetEvents =
                [ BudgetEvent.TargetTakenOverFromYnab { CategoryName = "K"; Rule = rule; YnabGoalType = "NEED" }
                  BudgetEvent.TargetSet { Rule = rule; EffectiveFrom = monthId }
                  BudgetEvent.TargetRemoved { EffectiveFrom = monthId } ]
            Expect.equal (after (start :: withIds targetEvents)) (settled 10000L 0L) "unverändert"
        }
        test "Entscheidung: Soll ist der neue Wert, nichts bleibt offen" {
            let id, e = decide 20000L 10000L
            Expect.equal (after [ start; id, e ]) (settled 20000L 0L) "Soll"
        }
        test "Verschieben wirkt je Seite, Targets anwenden je Zeile" {
            let d = Guid.NewGuid()
            let move =
                BudgetEvent.MoneyMoved
                    { Month = monthId
                      From = { LineId = Guid.NewGuid(); CategoryId = c; CategoryName = "K"; PreviousAssigned = 10000L; Assigned = 5000L }
                      To = { LineId = Guid.NewGuid(); CategoryId = d; CategoryName = "L"; PreviousAssigned = 0L; Assigned = 5000L }
                      Amount = 5000L }
            let moveId = Guid.NewGuid()
            let fold = foldMonth [ start; moveId, move ]
            // Weggeschoben (budgeting-pb4wf): die Quelle plus Betrag, das Ziel minus Betrag.
            Expect.equal (stateOf fold c) (settled 5000L 5000L) "Quelle"
            Expect.equal (stateOf fold d) (settled 5000L -5000L) "Ziel"
            let applyId = Guid.NewGuid()
            let applied =
                BudgetEvent.TargetsApplied
                    { Month = monthId
                      Lines = [ { LineId = Guid.NewGuid(); CategoryId = d; CategoryName = "L"; PreviousAssigned = 0L; Assigned = 7000L } ]
                      SkippedPaused = [] }
            Expect.equal (stateOf (foldMonth [ start; applyId, applied ]) d) (settled 7000L 0L) "Zeile"
        }
        test "Eine gespeicherte Rückschreibung ändert das Soll nicht" {
            let id, e = decide 20000L 10000L
            Expect.equal (after [ start; id, e; Guid.Empty, BudgetEvent.AssignmentWrittenBackToYnab (ref' id c) ]) (settled 20000L 0L) "Soll"
        }
        test "Ein gespeicherter Fehlschlag ändert das Soll nicht" {
            let id, e = decide 20000L 10000L
            Expect.equal
                (after [ start; id, e; Guid.Empty, BudgetEvent.AssignmentWriteBackFailed (ref' id c, "weg") ])
                (settled 20000L 0L)
                "Soll"
        }
        test "Eine gespeicherte Beobachtung setzt das Soll auf den YNAB-Wert" {
            let id, e = decide 20000L 10000L
            let observed =
                BudgetEvent.AssignmentChangeObservedInYnab
                    { Month = monthId; CategoryId = c; CategoryName = "K"; PreviousAssigned = 20000L; Assigned = 33000L }
            Expect.equal (after [ start; id, e; Guid.Empty, observed ]) (settled 33000L 0L) "YNAB gewinnt"
        }
        test "Ersetzt in YNAB hat keine eigene Wirkung" {
            let id, e = decide 20000L 10000L
            Expect.equal
                (after [ start; id, e; Guid.Empty, BudgetEvent.AssignmentWriteBackSupersededInYnab (ref' id c) ])
                (settled 20000L 0L)
                "unverändert"
        }
        test "Ein gespeichertes Zurückziehen der offenen Entscheidung setzt das Soll auf den bestätigten Stand zurück" {
            let id, e = decide 20000L 10000L
            Expect.equal (after [ start; id, e; Guid.Empty, BudgetEvent.AssignmentWriteBackWithdrawn (ref' id c) ]) (settled 10000L 0L) "zurück"
        }
        test "Ein gespeichertes Ergebnis zu einer anderen als der jüngsten Entscheidung wirkt nicht" {
            let a, ea = decide 20000L 10000L
            let b, eb = decide 30000L 20000L
            let results =
                [ BudgetEvent.AssignmentWrittenBackToYnab (ref' a c)
                  BudgetEvent.AssignmentWriteBackWithdrawn (ref' a c)
                  BudgetEvent.AssignmentWriteBackFailed (ref' a c, "x") ]
            for r in results do
                Expect.equal (after [ start; a, ea; b, eb; Guid.Empty, r ]) (settled 30000L 0L) (eventTypeName r)
        }
        test "Eine Kategorie ohne Eintrag hat Soll und bestätigten Stand 0" {
            Expect.equal (stateOf (foldMonth [ start ]) (Guid.NewGuid())) unassigned "leer"
        }
        test "Ereignisse vor der Übernahme sind Historie und wirken nicht" {
            let id, e = decide 50000L 0L
            Expect.equal (after [ id, e; start ]) (settled 10000L 0L) "nur ab der Übernahme"
        }
        // budgeting-mz7gg: So beginnt ein Monat, den BB ohne YNAB-Ziel zum ersten Mal schreibt. Gegenprobe: Mit der
        // alten Regel („ohne Übernahme ist alles Historie“) wäre die Faltung leer.
        test "Ein Stream ohne Übernahme faltet von Anfang an, jede Kategorie beginnt bei Soll 0" {
            let id, e = decide 50000L 0L
            Expect.equal (stateOf (foldMonth [ id, e ]) c) (settled 50000L 0L) "Soll aus der Entscheidung"
            Expect.isEmpty (foldMonth []).Categories "ohne Ereignis leer"
        }
    ]

let private monthTests =
    let category (id: Guid) : YnabMonthCategory =
        (raw [ id, 10000L ]).Categories.Head
    testList "Monat mit BBs Soll" [
        test "Zugewiesen ist das Soll, ohne Eintrag 0; Verfügbar bleibt das des gelesenen Monats" {
            let c, d = Guid.NewGuid(), Guid.NewGuid()
            let fold = Map.ofList [ c, settled 25000L 0L ]
            let month = toBudgetMonthWith (Some fold) (Some Map.empty) Map.empty Map.empty Set.empty { raw [] with Categories = [ category c; category d ] }
            let byId id = month.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun x -> x.Id = id)
            Expect.equal ((byId c).Assigned, (byId c).Available) (eur 25000L, eur 10000L) "Soll"
            Expect.equal (byId d).Assigned (eur 0L) "ohne Eintrag 0"
            let plain = toBudgetMonth Map.empty Set.empty { raw [] with Categories = [ category c ] }
            Expect.equal plain.Groups.Head.Categories.Head.Assigned (eur 10000L) "ohne Faltung der Wert des Monats"
        }
    ]

// ============================================
// Weggeschoben (budgeting-pb4wf, ADR 0084 Punkt 7, Nachtrag 2026-12-01)
// ============================================

let private move (source: Guid) (sourceBefore: int64) (destination: Guid) (destinationBefore: int64) (amount: int64) : BudgetEvent =
    BudgetEvent.MoneyMoved
        { Month = monthId
          From = { LineId = Guid.NewGuid(); CategoryId = source; CategoryName = "Beate"; PreviousAssigned = sourceBefore; Assigned = sourceBefore - amount }
          To = { LineId = Guid.NewGuid(); CategoryId = destination; CategoryName = "Andere"; PreviousAssigned = destinationBefore; Assigned = destinationBefore + amount }
          Amount = amount }

let private monthly60 : Target =
    { Goal = { Amount = 60m; Currency = "EUR" }; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }

let private movedAwayTests =
    let beate, other = Guid.NewGuid(), Guid.NewGuid()
    let start = Guid.Empty, takeover [ beate, 0L; other, 0L ]
    let monthOf (fold: MonthFold) =
        toBudgetMonthWith (Some fold.Categories) (Some Map.empty) Map.empty (Map.ofList [ beate, monthly60 ]) Set.empty (raw [ beate, 0L; other, 0L ])
    let rowOf (month: BudgetMonth) (id: Guid) =
        month.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun x -> x.Id = id)
    testList "Weggeschoben (pb4wf)" [
        // Regressionstest budgeting-pb4wf: 606,75 € aus Beate (Target 60 €/Monat) verschoben ergab "fehlt 666,75 €",
        // weil Monatlich Target − Zugewiesen rechnete. Weggeschobenes zählt nicht in den Fehlbetrag.
        test "Beate: 606,75 € weggeschoben, Zugewiesen −606,75 €, es fehlen 60 €, nicht 666,75 €" {
            let month = monthOf (foldMonth [ start; Guid.NewGuid(), move beate 0L other 0L 606750L ])
            let row = rowOf month beate
            Expect.equal row.Assigned (eur -606750L) "Zugewiesen"
            Expect.equal row.Underfunded (Some (eur 60000L)) "fehlt 60 €"
        }
        test "Mit 60 € zugewiesen und 666,75 € weggeschoben fehlt nichts" {
            let start60 = Guid.Empty, takeover [ beate, 60000L; other, 0L ]
            let row = rowOf (monthOf (foldMonth [ start60; Guid.NewGuid(), move beate 60000L other 0L 666750L ])) beate
            Expect.equal (row.Assigned, row.Underfunded) (eur -606750L, Some (eur 0L)) "0"
        }
        test "100 € weg und mit Rückgängig zurück: der Fehlbetrag ist wie ohne beide Verschiebungen" {
            let fold = foldMonth [ start; Guid.NewGuid(), move beate 0L other 0L 100000L; Guid.NewGuid(), move other 100000L beate -100000L 100000L ]
            Expect.equal ((stateOf fold beate).MovedAway, (stateOf fold other).MovedAway) (0L, 0L) "netto 0"
            Expect.equal (rowOf (monthOf fold) beate).Underfunded (Some (eur 60000L)) "60 € wie ohne Verschiebung"
        }
        test "50 € in die Kategorie verschoben: es fehlen 10 €" {
            let fold = foldMonth [ start; Guid.NewGuid(), move other 0L beate 0L 50000L ]
            Expect.equal (stateOf fold beate).MovedAway -50000L "hereingeschoben, netto unter 0"
            let row = rowOf (monthOf fold) beate
            Expect.equal (row.Assigned, row.Underfunded) (eur 50000L, Some (eur 10000L)) "60 − 50"
        }
        test "Abgeben an Zu verteilen zählt wie bisher: 60 € zugewiesen, 100 € abgegeben, es fehlen 100 €" {
            let start60 = Guid.Empty, takeover [ beate, 60000L; other, 0L ]
            let fold = foldMonth [ start60; Guid.NewGuid(), assigned beate 60000L -40000L ]
            Expect.equal (stateOf fold beate).MovedAway 0L "keine Verschiebung"
            Expect.equal (rowOf (monthOf fold) beate).Underfunded (Some (eur 100000L)) "60 − (−40)"
        }
        test "Zurückgezogen: Weggeschoben von Quelle und Ziel ist wieder der bestätigte Wert" {
            let moveId = Guid.NewGuid()
            let fold =
                foldMonth
                    [ start
                      moveId, move beate 0L other 0L 606750L
                      Guid.Empty, BudgetEvent.AssignmentWriteBackWithdrawn (ref' moveId beate)
                      Guid.Empty, BudgetEvent.AssignmentWriteBackWithdrawn (ref' moveId other) ]
            Expect.equal (stateOf fold beate, stateOf fold other) (settled 0L 0L, settled 0L 0L) "wie vor der Verschiebung"
        }
        // Zurückziehen fällt auf den bestätigten Wert, nicht auf 0: nach einer geschriebenen Verschiebung muss das
        // Weggeschoben bleiben, sonst springt der Fehlbetrag wieder auf 666,75 € (Review-Lauf budgeting-pb4wf).
        test "Eine zurückgezogene Zuweisung nach einer geschriebenen Verschiebung behält das Weggeschoben" {
            let moveId, decisionId = Guid.NewGuid(), Guid.NewGuid()
            let fold =
                foldMonth
                    [ start
                      moveId, move beate 0L other 0L 606750L
                      Guid.Empty, BudgetEvent.AssignmentWrittenBackToYnab (ref' moveId beate)
                      decisionId, assigned beate -606750L -500000L
                      Guid.Empty, BudgetEvent.AssignmentWriteBackWithdrawn (ref' decisionId beate) ]
            Expect.equal (stateOf fold beate) (settled -606750L 606750L) "bestätigt"
            Expect.equal (rowOf (monthOf fold) beate).Underfunded (Some (eur 60000L)) "fehlt 60 €"
        }
        test "Eine Zuweisung derselben Kategorie zieht die Verschiebung zurück, die Verschiebung zählt weiter" {
            let moveId, decisionId = Guid.NewGuid(), Guid.NewGuid()
            let fold =
                foldMonth
                    [ start
                      moveId, move beate 0L other 0L 606750L
                      decisionId, assigned beate -606750L -500000L
                      Guid.Empty, BudgetEvent.AssignmentWriteBackWithdrawn (ref' moveId beate) ]
            Expect.equal (stateOf fold beate) (settled -500000L 606750L) "zählt"
        }
        test "Geschrieben, danach ändert YNAB die Kategorie: die Verschiebung zählt weiter" {
            let moveId = Guid.NewGuid()
            let fold =
                foldMonth
                    [ start
                      moveId, move beate 0L other 0L 606750L
                      Guid.Empty, BudgetEvent.AssignmentWrittenBackToYnab (ref' moveId beate)
                      Guid.Empty,
                      BudgetEvent.AssignmentChangeObservedInYnab
                          { Month = monthId; CategoryId = beate; CategoryName = "Beate"; PreviousAssigned = -606750L; Assigned = -600000L } ]
            Expect.equal (stateOf fold beate) (settled -600000L 606750L) "zählt"
        }
        test "Offen, danach eine gespeicherte Beobachtung mit Ersetzt: die Verschiebung zählt nicht" {
            let moveId = Guid.NewGuid()
            let fold =
                foldMonth
                    [ start
                      moveId, move beate 0L other 0L 606750L
                      Guid.Empty,
                      BudgetEvent.AssignmentChangeObservedInYnab
                          { Month = monthId; CategoryId = beate; CategoryName = "Beate"; PreviousAssigned = -606750L; Assigned = -10000L }
                      Guid.Empty, BudgetEvent.AssignmentWriteBackSupersededInYnab (ref' moveId beate) ]
            Expect.equal (stateOf fold beate) (settled -10000L 0L) "zählt nicht"
        }
        test "Gespeichert fehlgeschlagen: die Verschiebung zählt" {
            let moveId = Guid.NewGuid()
            let fold =
                foldMonth
                    [ start
                      moveId, move beate 0L other 0L 606750L
                      Guid.Empty, BudgetEvent.AssignmentWriteBackFailed (ref' moveId beate, "weg") ]
            Expect.equal (stateOf fold beate) (settled -606750L 606750L) "zählt"
        }
        test "Targets anwenden plant Beate von −606,75 € auf −546,75 €" {
            let month = monthOf (foldMonth [ start; Guid.NewGuid(), move beate 0L other 0L 606750L ])
            match planTargetApplication month with
            | Ok preview ->
                let line = preview.Lines |> List.find (fun l -> l.CategoryId = beate)
                Expect.equal (line.OldAssigned, line.Underfunded, line.NewAssigned) (eur -606750L, eur 60000L, eur -546750L) "60 €"
            | Error message -> failtest message
        }
    ]

// ============================================
// Zuweisungen der Periode (budgeting-m4r3z)
// ============================================

let private periodAssignedTests =
    testList "Zuweisungen der Periode" [
        test "Je Kategorie und gefaltetem Monat das Soll, Verschiebungen eingerechnet, ein Monat ohne Ereignis fehlt" {
            let a, b, other = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let events =
                Map.ofList
                    [ "2026-10-01", []
                      "2026-11-01", withIds [ takeover [ a, 0L; b, 0L ]; assigned b 0L 50000L ]
                      "2026-12-01", withIds [ takeover [ a, 0L; b, 0L ]; assigned a 0L 100000L; move a 100000L b 0L 30000L ] ]
            let money (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
            Expect.equal
                (periodAssignedOf None [ a; b; a ] events)
                (Map.ofList
                    [ a, Map.ofList [ "2026-11-01", money 0m; "2026-12-01", money 70m ]
                      b, Map.ofList [ "2026-11-01", money 50m; "2026-12-01", money 30m ] ])
                "a: 100 − 30 verschoben, b: 30 hereingeschoben; Oktober fehlt, eine fremde Kategorie steht nicht drin"
            Expect.isFalse ((periodAssignedOf None [ other ] events).[other] |> Map.containsKey "2026-10-01") "ohne Ereignis kein Eintrag"
        }

        // Bug budgeting-wjcqg: ein leerer Monat nach dem Anker fehlte, „Zurücklegen“ rechnete dann bis zum Ende der Periode
        // keinen Fehlbetrag.
        test "Ein Monat ohne Ereignis zählt nach dem Ankermonat als 0, bis einschließlich des Ankermonats fehlt er" {
            let a = Guid.NewGuid()
            let events =
                Map.ofList
                    [ "2026-10-01", []
                      "2026-11-01", []
                      "2026-12-01", []
                      "2027-01-01", withIds [ assigned a 0L 50000L ] ]
            let money (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
            Expect.equal
                (periodAssignedOf (Some "2026-11-01") [ a ] events)
                (Map.ofList [ a, Map.ofList [ "2026-12-01", money 0m; "2027-01-01", money 50m ] ])
                "Oktober und der Ankermonat November fehlen, der Dezember zählt 0"
        }
    ]

[<Tests>]
let tests =
    testList "Budget führen (dgrp7)" [ foldTests; monthTests; movedAwayTests; periodAssignedTests ]
