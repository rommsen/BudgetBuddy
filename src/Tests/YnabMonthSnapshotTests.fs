/// Der gespeicherte YNAB-Stand je Monat (budgeting-m5pqn, ADR 0101): die abgeleiteten Werte Verfügbar und Zu
/// verteilen aus Stand, Soll und Kassenbuch und das Lesen des Stands aus der Datenbank. Seit budgeting-tehy1 schreibt
/// niemand mehr einen Stand; die gespeicherten bleiben die Grundlage der Monate bis einschließlich des Ankermonats.
module YnabMonthSnapshotTests

open System
open Expecto
open Dapper
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.Domain

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private run x = Async.RunSynchronously x

let private now = DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc)

let private category (id: Guid) (name: string) (assigned: decimal) (activity: decimal) (available: decimal) : YnabMonthCategory =
    { Id = id
      Name = name
      GroupName = "Alltag"
      GroupId = None
      Assigned = eur assigned
      Activity = eur activity
      Available = eur available
      Target = None
      Hidden = false
      Deleted = false
      Internal = false }

/// Die Faltung, in der das Soll gleich YNABs Zugewiesen ist und nichts offen.
let private agreeing (snapshot: YnabMonth) : Map<Guid, AssignmentState> =
    snapshot.Categories
    |> List.map (fun c -> c.Id, { unassigned with Assigned = toMilliunits c.Assigned; Confirmed = toMilliunits c.Assigned })
    |> Map.ofList

let private withSoll (id: Guid) (milliunits: int64) (fold: Map<Guid, AssignmentState>) =
    fold |> Map.add id { (fold |> Map.tryFind id |> Option.defaultValue unassigned) with Assigned = milliunits }

let private availableIn (month: YnabMonth) (id: Guid) : Money =
    (month.Categories |> List.find (fun c -> c.Id = id)).Available

let private ynabActivity (snapshot: YnabMonth) : Map<Guid, Money> =
    snapshot.Categories |> List.map (fun c -> c.Id, c.Activity) |> Map.ofList

// ============================================
// Reine Funktionen (ADR 0101 Punkt 2 und 4)
// ============================================

let private domainTests =
    let a, b = Guid.NewGuid(), Guid.NewGuid()
    let snapshot : YnabMonth =
        { Month = "2026-11-01"
          ToBeBudgeted = eur 200m
          Categories = [ category a "Lebensmittel" 30m -10m 45m; category b "Urlaub" 100m 0m 160m ] }
    testList "Abgeleitete Werte aus dem YNAB-Stand" [
        testProperty "Mit Soll gleich Zugewiesen des Stands und Kassenbuch gleich Stand sind Verfügbar und Zu verteilen die Werte des Stands" <|
            fun (rows: (int16 * int16 * int16) list) (toBeBudgeted: int16) ->
                // Beträge auf 10 Milliunits wie bei YNAB.
                let money (v: int16) = eur (decimal v / 100m)
                let raw : YnabMonth =
                    { Month = "2026-11-01"
                      ToBeBudgeted = money toBeBudgeted
                      Categories =
                        rows
                        |> List.map (fun (assigned, activity, available) ->
                            category (Guid.NewGuid()) "K" (decimal assigned / 100m) (decimal activity / 100m) (decimal available / 100m)) }
                let derived = bbMonthOf (Some (agreeing raw)) (ynabActivity raw) raw
                derived.ToBeBudgeted = raw.ToBeBudgeted
                && List.forall2 (fun (d: YnabMonthCategory) (r: YnabMonthCategory) -> d.Available = r.Available) derived.Categories raw.Categories

        testCase "Auch über die Seite: ohne Abweichung zeigt jede Kategorie das Verfügbar und den Vortrag des Stands" <| fun () ->
            let page =
                bbMonthOf (Some (agreeing snapshot)) (ynabActivity snapshot) snapshot
                |> toBudgetMonthWith (Some (agreeing snapshot)) (Some Map.empty) Map.empty Map.empty Set.empty
            let shown = page.Groups |> List.collect (fun g -> g.Categories)
            Expect.equal (shown |> List.map (fun c -> c.Id, c.Available)) [ a, eur 45m; b, eur 160m ] "YNABs Verfügbar"
            Expect.equal page.ToBeBudgeted (eur 200m) "YNABs Zu verteilen"
            Expect.equal
                (shown |> List.map (fun c -> c.Id, (availableBuildup c).CarryOver))
                [ a, eur 25m; b, eur 60m ]
                "Vortrag des Stands: 45 − 30 − (−10) und 160 − 100"

        testCase "Soll 50 bei Stand-Zugewiesen 30 ergibt Verfügbar +20 und Zu verteilen −20" <| fun () ->
            let fold = agreeing snapshot |> withSoll a 50000L
            let derived = bbMonthOf (Some fold) (ynabActivity snapshot) snapshot
            Expect.equal (availableIn derived a) (eur 65m) "45 + 20"
            Expect.equal derived.ToBeBudgeted (eur 180m) "200 − 20"
            Expect.equal (availableIn derived b) (eur 160m) "die andere Kategorie bleibt"

        testCase "Eine Verschiebung zwischen zwei Kategorien lässt Zu verteilen unverändert" <| fun () ->
            // 20 von b nach a: Soll a 50, Soll b 80.
            let fold = agreeing snapshot |> withSoll a 50000L |> withSoll b 80000L
            let derived = bbMonthOf (Some fold) (ynabActivity snapshot) snapshot
            Expect.equal derived.ToBeBudgeted (eur 200m) "unverändert"
            Expect.equal (availableIn derived a, availableIn derived b) (eur 65m, eur 140m) "Verfügbar wandert mit"

        testCase "Eine Kategorie nur in der Faltung zählt in Zu verteilen mit ihrem Soll" <| fun () ->
            let elsewhere = Guid.NewGuid()
            let fold = agreeing snapshot |> withSoll elsewhere 5000L
            Expect.equal (derivedToBeBudgeted fold snapshot) (eur 195m) "200 − 5"

        testCase "Der Vortrag ist bei jedem Soll gleich" <| fun () ->
            let carryovers =
                [ 0L; 30000L; 50000L; -12340L ]
                |> List.map (fun soll ->
                    let derived = bbMonthOf (Some (agreeing snapshot |> withSoll a soll)) (ynabActivity snapshot) snapshot
                    carryoverOf (derived.Categories |> List.find (fun c -> c.Id = a)))
            Expect.equal (List.distinct carryovers) [ eur 25m ] "45 − 30 − (−10)"

        testCase "Eine Kassenbuch-Buchung von −12 ändert Verfügbar um −12" <| fun () ->
            let before = bbMonthOf (Some (agreeing snapshot)) (ynabActivity snapshot) snapshot
            let after = bbMonthOf (Some (agreeing snapshot)) (ynabActivity snapshot |> Map.add a (eur -22m)) snapshot
            Expect.equal (availableIn after a).Amount ((availableIn before a).Amount - 12m) "−12"
            Expect.equal after.ToBeBudgeted before.ToBeBudgeted "Zu verteilen hängt nicht an der Aktivität"

        testCase "Für einen Monat vor der ersten Kassenbuch-Buchung kommt die Aktivität aus dem Stand" <| fun () ->
            let ledger = Map.ofList [ a, eur -99m ]
            Expect.equal (monthActivity (Some (DateTime(2026, 12, 3))) ledger snapshot) (Map.ofList [ a, eur -10m; b, eur 0m ]) "aus dem Stand"
            Expect.equal (monthActivity None ledger snapshot) (Map.ofList [ a, eur -10m; b, eur 0m ]) "ohne Buchung aus dem Stand"
            Expect.equal
                (monthActivity (Some (DateTime(2026, 11, 28))) ledger snapshot)
                (Map.ofList [ a, eur -99m; b, eur 0m ])
                "Gegenprobe: im Monat der ersten Buchung aus dem Kassenbuch, ohne Buchung 0"

        testCase "Ohne Faltung gelten Zugewiesen und Zu verteilen des Stands" <| fun () ->
            let derived = bbMonthOf None (ynabActivity snapshot) snapshot
            Expect.equal (derived.ToBeBudgeted, availableIn derived a) (eur 200m, eur 45m) "wie der Stand"

        // Vorher als Handler-Test über Beobachten und Target-Übernahme aus YNAB; seit budgeting-tehy1 auf der reinen
        // Ebene: Vortrag aus dem Stand, Soll aus der Faltung, Aktivität aus dem Kassenbuch.
        testCase "Der Fehlbetrag rechnet mit dem Vortrag aus dem Stand" <| fun () ->
            let r = Guid.NewGuid()
            // Auffüllen bis 100: Fehlbetrag = 100 − (Vortrag + Soll).
            let refill : Target =
                { Goal = eur 100m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some false; Day = None; CreatedIn = None }
            // Vortrag 30 (Verfügbar 30, nichts zugewiesen, keine Aktivität im Stand).
            let raw : YnabMonth =
                { Month = "2026-11-01"; ToBeBudgeted = eur 0m; Categories = [ { category r "Rücklage" 0m 0m 30m with Target = Some refill } ] }
            let fold = agreeing raw
            // Eine Ausgabe im Kassenbuch ändert Verfügbar, nicht den Vortrag.
            let activity = Map.ofList [ r, eur -10m ]
            let periodActivity = Map.ofList [ r, Map.ofList [ "2026-11-01", eur -10m ] ]
            let page =
                bbMonthOf (Some fold) activity raw
                |> toBudgetMonthWith (Some fold) (Some periodActivity) Map.empty (Map.ofList [ r, refill ]) Set.empty
            let row = page.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = r)
            Expect.equal row.Underfunded (Some (eur 70m)) "100 − (30 + 0)"
            Expect.equal (row.Activity, row.Available) (eur -10m, eur 20m) "Aktivität aus dem Kassenbuch, Verfügbar 30 + 0 − 10"
    ]

// ============================================
// Stand lesen (ADR 0101 Punkt 3)
// ============================================

let private persistenceTests =
    testList "YNAB-Stand aus der Datenbank" [
        // Review-Fund ffjk9: ein unbekannter Wert in `stale` wurde still als aktuell gelesen. Vorher in
        // BudgetMonthSyncTests über das Nachziehen; seit budgeting-tehy1 nur noch das Lesen des Stands.
        testCase "Eine unbekannte Markierung im Stand wird gemeldet und nicht als aktuell gelesen" <| fun () ->
            let anchor, _ = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            let key = "2026-11-01"
            let raw : YnabMonth = { Month = key; ToBeBudgeted = eur 100m; Categories = [ category (Guid.NewGuid()) "Lebensmittel" 30m 0m 30m ] }
            do
                use tx = anchor.BeginTransaction()
                Budgeting.Persistence.writeYnabMonthSnapshotOn anchor tx { Raw = raw; FetchedAt = now; Validity = SnapshotValidity.Current }
                tx.Commit()
            match Budgeting.Persistence.loadYnabMonthSnapshotOn anchor key with
            | Ok found -> Expect.equal found (Some { Raw = raw; FetchedAt = now; Validity = SnapshotValidity.Current }) "Gegenprobe: mit 0 lesbar"
            | Error e -> failtest $"Stand lesbar erwartet: {e}"
            anchor.Execute("UPDATE ynab_month_snapshot SET stale = 2 WHERE month = @month", {| month = key |}) |> ignore
            match Budgeting.Persistence.loadYnabMonthSnapshotOn anchor key with
            | Error reason -> Expect.stringContains reason "unbekannt: 2" "Grund mit dem Wert"
            | Ok other -> failtest $"Fehler erwartet: {other}"
    ]

// budgeting-m5pqn
[<Tests>]
let tests = testList "YNAB-Stand und Budget aus BB" [ domainTests; persistenceTests ]
