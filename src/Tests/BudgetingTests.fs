module Tests.BudgetingTests

// budgeting-k7wmd: Gruppieren der Kategorien, Monatsumrechnung und die Prüfung des Monats-Schlüssels an der Grenze.
// Alles ohne Netz. Die Tests der YNAB-Decoder und -Abrufe fielen mit dem YNAB-Client (ynab-sync-h9s8f).

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting

let private eur (milliunits: int64) : Shared.Domain.Money =
    { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private category groupName name hidden deleted internal' : YnabMonthCategory =
    { Id = Guid.NewGuid()
      Name = name
      GroupName = groupName
      GroupId = None
      Assigned = eur 1000L
      Activity = eur -500L
      Available = eur 500L
      Target = None
      Hidden = hidden
      Deleted = deleted
      Internal = internal' }

let private monthOf categories : YnabMonth =
    { Month = "2026-10-01"; ToBeBudgeted = eur 0L; Categories = categories }

let private groupingTests =
    testList "Gruppieren (k7wmd)" [
        test "Gruppen und Kategorien behalten YNABs Reihenfolge" {
            let month =
                monthOf [
                    category "B" "b1" false false false
                    category "A" "a1" false false false
                    category "B" "b2" false false false
                ]
            let result = BudgetEventsFixture.toBudgetMonthOfYnab Set.empty month
            Expect.equal (result.Groups |> List.map (fun g -> g.Name)) [ "B"; "A" ] "Gruppen in Reihenfolge des ersten Auftretens"
            Expect.equal (result.Groups.[0].Categories |> List.map (fun c -> c.Name)) [ "b1"; "b2" ] "Kategorien in Reihenfolge"
        }
        test "Ausgeblendete, gelöschte und interne Kategorien fehlen" {
            let month =
                monthOf [
                    category "A" "sichtbar" false false false
                    category "A" "versteckt" true false false
                    category "A" "gelöscht" false true false
                    category "A" "Inflow" false false true
                ]
            let names = (BudgetEventsFixture.toBudgetMonthOfYnab Set.empty month).Groups |> List.collect (fun g -> g.Categories |> List.map (fun c -> c.Name))
            Expect.equal names [ "sichtbar" ] "nur die sichtbare"
        }
        test "Eine Gruppe ohne sichtbare Kategorie erscheint nicht" {
            let month =
                monthOf [
                    category "Leer" "versteckt" true false false
                    category "Voll" "da" false false false
                ]
            Expect.equal ((BudgetEventsFixture.toBudgetMonthOfYnab Set.empty month).Groups |> List.map (fun g -> g.Name)) [ "Voll" ] "leere Gruppe fehlt"
        }
        // budgeting-kjsht
        // budgeting-eh8xe: die Seite zeigt BBs Regel, YNABs Goal zählt nicht.
        test "BBs Target gelangt in die angezeigte Kategorie, YNABs Goal nicht" {
            let target : Target = { Goal = eur 50000L; Rhythm = Weeks 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = Some 1; CreatedIn = None }
            let goal = { target with Goal = eur 70000L }
            let withBb = category "Alltag" "Essen" false false false
            let ynabOnly = { category "Alltag" "Miete" false false false with Target = Some goal }
            let month = monthOf [ { withBb with Target = Some goal }; ynabOnly ]
            let shown = (Domain.toBudgetMonth (Map.ofList [ withBb.Id, target ]) Set.empty month).Groups.Head.Categories
            Expect.equal (shown |> List.map (fun c -> c.Target)) [ Some target; None ] "BBs Regel, ohne Regel kein Target"
        }
        test "Ein Monat ohne Kategorien hat keine Gruppen und behält Zu verteilen" {
            let result = BudgetEventsFixture.toBudgetMonthOfYnab Set.empty { monthOf [] with ToBeBudgeted = eur -5000L }
            Expect.isEmpty result.Groups "keine Gruppen"
            Expect.equal result.ToBeBudgeted.Amount -5m "Zu verteilen bleibt"
        }
        test "Gruppennamen werden gekürzt (YNAB liefert Leerzeichen am Ende)" {
            let month = monthOf [ category "Medien + Software " "m" false false false ]
            Expect.equal (BudgetEventsFixture.toBudgetMonthOfYnab Set.empty month).Groups.[0].Name "Medien + Software" "gekürzt"
        }
    ]

let private berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"

let private monthKindTests =
    testList "Monatsart (ADR 0074)" [
        test "Vergangen, aktuell und künftig folgen aus dem Vergleich, auch über den Jahreswechsel" {
            let current = "2026-11-01"
            Expect.equal (monthKind current "2026-10-01") PastMonth "Vormonat"
            Expect.equal (monthKind current "2026-11-01") CurrentMonth "laufend"
            Expect.equal (monthKind current "2026-12-01") FutureMonth "Folgemonat"
            Expect.equal (monthKind current "2025-12-01") PastMonth "Vorjahr"
        }
        test "Targets anwenden geht nur in vergangenen Monaten nicht" {
            Expect.isFalse (targetsAllowed PastMonth) "vergangen"
            Expect.isTrue (targetsAllowed CurrentMonth) "aktuell"
            Expect.isTrue (targetsAllowed FutureMonth) "künftig"
        }
        test "Der laufende Monat ist der Erste des Kalendertags" {
            Expect.equal (Domain.currentMonthKey (DateOnly(2026, 1, 31))) "2026-01-01" "Monatsletzter"
        }
        // Bug B1: der Monat hing an `DateTime.Today`. Im UTC-Container war am Monatsersten bis
        // 02:00 Uhr Berliner Zeit noch der Vormonat "dieser Monat", Targets anwenden schrieb dorthin.
        test "Kurz nach Mitternacht in Berlin gilt schon der neue Monat, auch wenn UTC noch im alten liegt" {
            let utc = DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc)
            let today = Server.Budgeting.Domain.berlinToday berlin utc
            Expect.equal today (DateOnly(2026, 12, 1)) "Berliner Tag"
            Expect.equal (Domain.currentMonthKey today) "2026-12-01" "laufender Monat"
        }
        test "Kurz vor Mitternacht in Berlin bleibt es beim alten Monat" {
            let today = Server.Budgeting.Domain.berlinToday berlin (DateTime(2026, 11, 30, 22, 30, 0, DateTimeKind.Utc))
            Expect.equal today (DateOnly(2026, 11, 30)) "Berliner Tag"
        }
    ]

let private validationTests =
    testList "Monat an der Grenze (ADR 0074)" [
        test "Alles außer einem Monatsersten wird abgelehnt, die Meldung nennt den Wert" {
            for bad in [ "last"; "current"; ""; "2026-13-01"; "2026-11-15"; " 2026-11-01" ] do
                match Server.Validation.validateMonthKey bad with
                | Error msg ->
                    Expect.stringContains msg "Ungültiger Monat" $"'{bad}' abgelehnt"
                    Expect.stringContains msg $"'{bad}'" "nennt den Wert"
                | Ok _ -> failtest $"'{bad}' hätte abgelehnt werden müssen"
        }
        test "Ein alter Monatserster ist gültig" {
            Expect.equal (Server.Validation.validateMonthKey "2019-03-01") (Ok "2019-03-01") "2019"
        }
        test "Targets anwenden nimmt den laufenden und künftige Monate an" {
            let validate = Server.Validation.validateTargetsMonth "2026-11-01"
            Expect.equal (validate "2026-11-01") (Ok "2026-11-01") "laufend"
            Expect.equal (validate "2031-02-01") (Ok "2031-02-01") "künftig, das Fenster entscheidet YNAB"
        }
        test "Targets anwenden lehnt vergangene Monate mit Grund ab" {
            match Server.Validation.validateTargetsMonth "2026-11-01" "2026-10-01" with
            | Error msg -> Expect.stringContains msg "vergangenen Monaten" "Grund"
            | Ok _ -> failtest "Vormonat hätte abgelehnt werden müssen"
        }
        test "Targets anwenden lehnt ungültige Monate mit demselben Text wie das Lesen ab" {
            let key = "kein-monat"
            Expect.equal
                (Server.Validation.validateTargetsMonth "2026-11-01" key)
                (Server.Validation.validateMonthKey key)
                "ein Meldungstext"
        }
    ]

let private apiPathTests =
    let call key =
        // Das Lesen sucht zuerst den YNAB-Stand (budgeting-m5pqn), die Tabelle muss stehen wie nach dem Start.
        Budgeting.Persistence.initializeBudgetingSchema ()
        let day = DateOnly.FromDateTime (DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc))
        Server.Api.budgetMonthFor key (Server.Api.bbChainSourceWith Server.Api.liveRunningChainPort day) |> Async.RunSynchronously
    // Geteilt: die In-Memory-DB (der API-Weg liest YNAB-Stand, Kategorienliste und Anker aus der Datenbank der
    // Anwendung). Isolation über Monate, die kein anderer Test liest (1987).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Weg der Budget-Seite (k7wmd)" [
        // budgeting-mz7gg: ein Monat ohne Anker und ohne YNAB-Stand (1987, den kein anderer Test liest) endet mit dem
        // Satz dazu (ynab-sync-hvgyk: ohne YNAB-Stand im Satz).
        test "Ohne Anker und ohne Stand meldet das Lesen, dass BB keine Zahlen hat" {
            Expect.equal (call "1987-05-01") (Error Server.Budgeting.QueryHandlers.NoBbMonthText) "Satz zu fehlenden Zahlen"
        }
        test "Ungültiger Monat wird an der Grenze abgelehnt" {
            match call "current" with
            | Error msg -> Expect.stringContains msg "Ungültiger Monat" "Grenze"
            | Ok _ -> failtest "Fehler erwartet"
        }
    ]

let private frameTests =
    let today = DateOnly(2026, 11, 2)
    let order = [ Guid.NewGuid() ]
    testList "Rahmen der Budget-Seite" [
        test "Monate stehen aufsteigend, mit dem laufenden Monat" {
            let frame = Domain.toBudgetFrame today [ "2026-12-01"; "2019-01-01"; "2026-11-01" ] order
            Expect.equal frame.Months [ "2019-01-01"; "2026-11-01"; "2026-12-01" ] "aufsteigend"
            Expect.equal frame.CurrentMonth "2026-11-01" "laufend"
            Expect.equal frame.CategoryOrder order "Reihenfolge"
        }
    ]


let private euro amount : Shared.Domain.Money = { Amount = amount; Currency = "EUR" }

let private budgetCategory (id: Guid) (name: string) : BudgetCategory =
    { Id = id; Name = name; Assigned = euro 0m; Activity = euro 0m; Available = euro 0m
      Underfunded = None; Target = None; Pause = None; Deactivated = None }

let private orderTests =
    let ids = List.init 5 (fun _ -> Guid.NewGuid())
    let a, b, c, d, e = ids[0], ids[1], ids[2], ids[3], ids[4]
    let names (groups: BudgetGroup list) =
        groups |> List.map (fun g -> g.Name, g.Categories |> List.map (fun x -> x.Name))
    testList "Reihenfolge der Kategorien (ADR 0074)" [
        test "Gruppen und Kategorien stehen nach dem Rang, nicht in der Monatsfolge" {
            let groups =
                [ { Name = "Zwei"; Categories = [ budgetCategory d "d"; budgetCategory c "c" ] }
                  { Name = "Eins"; Categories = [ budgetCategory b "b"; budgetCategory a "a" ] } ]
            Expect.equal (names (orderGroups [ a; b; c; d ] groups)) [ "Eins", [ "a"; "b" ]; "Zwei", [ "c"; "d" ] ] "Rang"
        }
        test "Der Rang einer Gruppe ist der kleinste ihrer Kategorien" {
            let groups =
                [ { Name = "Spät"; Categories = [ budgetCategory c "c"; budgetCategory a "a" ] }
                  { Name = "Mitte"; Categories = [ budgetCategory b "b" ] } ]
            Expect.equal (names (orderGroups [ a; b; c ] groups) |> List.map fst) [ "Spät"; "Mitte" ] "a zieht die Gruppe nach vorn"
        }
        test "Ohne Rang stehen Kategorie und Gruppe am Ende nach Name, nichts fällt weg" {
            let groups =
                [ { Name = "Y neu"; Categories = [ budgetCategory (Guid.NewGuid()) "x" ] }
                  { Name = "X neu"; Categories = [ budgetCategory (Guid.NewGuid()) "y" ] }
                  { Name = "Alt"; Categories = [ budgetCategory (Guid.NewGuid()) "z neu"; budgetCategory (Guid.NewGuid()) "m neu"; budgetCategory a "a" ] } ]
            Expect.equal
                (names (orderGroups [ a ] groups))
                [ "Alt", [ "a"; "m neu"; "z neu" ]; "X neu", [ "y" ]; "Y neu", [ "x" ] ]
                "am Ende nach Name"
        }
        test "Eine Id ohne Kategorie im Monat stört nicht" {
            let groups = [ { Name = "G"; Categories = [ budgetCategory e "e"; budgetCategory a "a" ] } ]
            Expect.equal (names (orderGroups [ Guid.NewGuid(); a; Guid.NewGuid(); e ] groups)) [ "G", [ "a"; "e" ] ] "unbekannte Ids fallen nicht auf"
        }
    ]

let private missingTests =
    let target = { Goal = euro 900m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }
    let category available under snoozed =
        { budgetCategory (Guid.NewGuid()) "k" with
            Available = euro available
            Underfunded = under |> Option.map euro
            Target = under |> Option.map (fun _ -> target)
            Pause = (if snoozed then Some PausedInBb else None); Deactivated = None }
    let missing c = missingAmount c |> Option.map (fun m -> m.Amount)
    testList "Fehlt" [
        test "Negatives Verfügbar ohne Target fehlt" {
            Expect.equal (missing (category -12.30m None false)) (Some 12.30m) "ohne Target"
        }
        test "Das Größere zählt" {
            Expect.equal (missing (category -12.30m (Some 900m) false)) (Some 900m) "Fehlbetrag größer"
            Expect.equal (missing (category -20m (Some 10m) false)) (Some 20m) "Verfügbar größer"
        }
        test "Pausiert zählt der Fehlbetrag nicht, negatives Verfügbar bleibt" {
            Expect.equal (missing (category 5m (Some 900m) true)) None "pausiert"
            Expect.equal (missing (category -20m (Some 900m) true)) (Some 20m) "pausiert und rot"
        }
        test "Beides 0 fehlt nichts" {
            Expect.equal (missing (category 0m (Some 0m) false)) None "nichts"
        }
        test "Frei ist Verfügbar minus Fehlbetrag" {
            Expect.equal (freeAmount (category 100m (Some 30m) false)).Amount 70m "offenes Target"
        }
        test "Frei darf negativ sein" {
            Expect.equal (freeAmount (category 10m (Some 30m) false)).Amount -20m "mehr offen als da"
        }
        test "Ohne Target, pausiert und ohne Fehlbetrag ist alles Verfügbare frei" {
            Expect.equal (freeAmount (category 100m None false)).Amount 100m "ohne Target"
            Expect.equal (freeAmount (category 100m (Some 30m) true)).Amount 100m "pausiert"
            Expect.equal (freeAmount (category 100m (Some 0m) false)).Amount 100m "erfüllt"
        }
    ]

let private windowTests =
    let line outcome amount : ApplyLineResult =
        { CategoryId = Guid.NewGuid(); CategoryName = "k"; OldAssigned = euro 0m; NewAssigned = euro amount; Outcome = outcome }
    let report month lines : ApplyReport =
        { ApplicationId = "a"; Month = month; Lines = lines; ActualToBeBudgeted = None }
    let months = [ "2026-11-01"; "2026-12-01" ]
    testList "Fenster wächst (ADR 0074)" [
        test "Geschrieben, ungleich 0, im letzten Monat: das Fenster kann gewachsen sein" {
            Expect.isTrue (windowMayHaveGrown months (report "2026-12-01" [ line Written 10m ])) "gewachsen"
        }
        test "Mit neuem Zugewiesen 0 wächst es nicht" {
            Expect.isFalse (windowMayHaveGrown months (report "2026-12-01" [ line Written 0m ])) "0"
        }
        test "Nur fehlgeschlagene Zeilen öffnen nichts" {
            Expect.isFalse (windowMayHaveGrown months (report "2026-12-01" [ line (Failed "x") 10m; line ChangedInYnab 5m ])) "nichts geschrieben"
        }
        test "In einem anderen Monat wächst es nicht" {
            Expect.isFalse (windowMayHaveGrown months (report "2026-11-01" [ line Written 10m ])) "nicht der letzte"
        }
    ]

let private roundingTests =
    // Review zu e86f8d2 (budgeting-q4v8n): `Math.Round` mit `MidpointRounding.AwayFromZero` rundet im
    // Fable-Kompilat zur geraden Zahl. `roundHalfUp` rechnet von Hand, gleich auf beiden Seiten; der Beleg im
    // Kompilat ist der `[fable]`-Test in scripts/target-check.test.mjs.
    let month (m: string) (spent: decimal) : MonthSpending = { Month = m; Activity = euro -spent }
    testList "Kaufmännisch runden" [
        test "Ein genauer Mittelwert geht weg von null, auch eine gerade Zahl darunter" {
            Expect.equal (roundHalfUp 12.5m) 13m "12,5"
            Expect.equal (roundHalfUp 84.5m) 85m "84,5"
            Expect.equal (roundHalfUp 0.5m) 1m "0,5"
            Expect.equal (roundHalfUp -12.5m) -13m "-12,5"
            Expect.equal (roundHalfUp -0.5m) -1m "-0,5"
        }
        test "Knapp unter und über dem Mittelwert rundet zur nächsten Zahl" {
            Expect.equal (roundHalfUp 12.4999m) 12m "unter"
            Expect.equal (roundHalfUp 12.5001m) 13m "über"
            Expect.equal (roundHalfUp -12.4999m) -12m "negativ unter"
            Expect.equal (roundHalfUp -12.5001m) -13m "negativ über"
            Expect.equal (roundHalfUp 0m) 0m "null"
            Expect.equal (roundHalfUp 7m) 7m "ganz"
            Expect.equal (roundHalfUp -0.4m) 0m "negativ zu null"
        }
        test "Ein halber Cent im Betragstext wird aufgerundet, negativ mit Minus" {
            Expect.equal (euroText (euro 1.225m)) "1,23 €" "1,225"
            Expect.equal (euroText (euro -1.225m)) "-1,23 €" "-1,225"
            Expect.equal (euroText (euro 1.224m)) "1,22 €" "darunter"
            Expect.equal (euroText (euro -0.004m)) "0,00 €" "gerundet null ohne Minus"
        }
        test "Ein Balken bei genau 12,5 Prozent des größten ist 13 hoch" {
            let bars = spendingBars "2026-11-01" [ month "2026-09-01" 200m; month "2026-10-01" 25m ]
            Expect.equal (bars |> List.map (fun b -> b.Percent)) [ 100; 13 ] "12,5 aufgerundet"
        }
    ]

[<Tests>]
let tests =
    testList "Budgeting (k7wmd)" [ groupingTests; monthKindTests; validationTests; apiPathTests; frameTests; orderTests; missingTests; windowTests; roundingTests ]
