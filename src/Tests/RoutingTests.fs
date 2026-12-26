module RoutingTests

open Expecto
open Types

// design-system-k6kfw: `/` ist die Übersicht, der Sync-Ablauf liegt unter `/sync`, unbekannte Pfade landen auf der
// Übersicht. Je Seite ein Weg hin und zurück, dazu die Zuordnung Seite → Ort und das Ziel von „Zurück“ aus den
// Einstellungen.

let private entryId = System.Guid.Parse "00000000-0000-0000-0000-000000000042"

/// Jede Seite mit ihren Segmenten. Ein neuer Fall in `Page` ohne Zeile hier fällt in `allPagesCovered` auf.
let private routes : (Page * string list) list =
    [ // `/` ist die Übersicht. Den Sync-Ablauf unter `/sync` gibt es seit banking-import-d0fey nicht mehr.
      Overview, []
      // categorization-eap1c: die Regeln sind eine Unterseite des Kassenbuchs.
      LedgerRules, [ "ledger"; "rules" ]
      Settings, [ "settings" ]
      Styleguide, [ "styleguide" ]
      Ledger, [ "ledger" ]
      LedgerEntry entryId, [ "ledger"; "entry"; string entryId ]
      Budget, [ "budget" ]
      // ledger-v6s7c: das Durchgehen unter der Übersicht.
      Review, [ "review" ]
      Questions, [ "fragen" ]
      BudgetHistory, [ "budget"; "history" ]
      BudgetTargetCheck, [ "budget"; "target-check" ]
      BudgetCategories, [ "budget"; "categories" ]
      // budgeting-jjy6p: die Reports als vierter Ort.
      Reports, [ "reports" ]
      // ledger-xk67j: der zweite Report als Tab mit eigener Route.
      ReportsWealth, [ "reports"; "vermoegen" ]
      // budgeting-s0shb: der dritte Report.
      ReportsTrend, [ "reports"; "ausgabenentwicklung" ]
      // factsheets-rxszj: die Steckbriefe als fünfter Ort.
      Factsheets, [ "steckbriefe" ] ]

let private caseName (page: Page) = (Microsoft.FSharp.Reflection.FSharpValue.GetUnionFields(page, typeof<Page>) |> fst).Name

[<Tests>]
let routingTests =
    testList "Routing" [
        testList "parseUrl und toUrlSegments je Seite" [
            for page, segments in routes do
                testCase $"{caseName page}: Segmente {segments} hin und zurück" <| fun () ->
                    Expect.equal (Routing.toUrlSegments page) segments "toUrlSegments"
                    Expect.equal (Routing.parseUrl segments) page "parseUrl"
        ]

        testCase "Jeder Fall von Page steht in der Tabelle" <| fun () ->
            let all =
                Microsoft.FSharp.Reflection.FSharpType.GetUnionCases typeof<Page> |> Array.map (fun c -> c.Name) |> Set.ofArray
            let covered = routes |> List.map (fst >> caseName) |> Set.ofList
            Expect.equal covered all "jede Seite hat eine Route"

        // categorization-n3sxw: ein altes Lesezeichen auf die Regelseite führt auf die Unterseite, nicht ins Leere.
        testCase "Der alte Pfad der Regelseite öffnet die Unterseite Regeln" <| fun () ->
            Expect.equal (Routing.parseUrl [ "rules" ]) LedgerRules "alter Pfad"
            Expect.equal (placeOf (Routing.parseUrl [ "rules" ])) (Some LedgerPlace) "Kassenbuch markiert"

        // ledger-ea70s: Quick Add ist kein Ort mehr. Der alte Pfad führt auf die Übersicht und öffnet dort die
        // Neue Buchung (`opensCapture`, das Öffnen prüft `captureTests` in OverviewTodoTests).
        testCase "Der alte Pfad von Quick Add führt auf die Übersicht und öffnet die Neue Buchung" <| fun () ->
            Expect.equal (Routing.parseUrl [ "quickadd" ]) Overview "Übersicht"
            Expect.isTrue (Routing.opensCapture [ "quickadd" ]) "öffnet die Neue Buchung"
            Expect.isFalse (Routing.opensCapture []) "die Übersicht selbst nicht"
            Expect.isFalse (Routing.opensCapture [ "ledger" ]) "das Kassenbuch nicht"

        testCase "Ein unbekannter Pfad landet auf der Übersicht" <| fun () ->
            Expect.equal (Routing.parseUrl [ "unbekannt" ]) Overview "ein Segment"
            Expect.equal (Routing.parseUrl [ "foo"; "bar"; "baz" ]) Overview "mehrere Segmente"
    ]

[<Tests>]
let placeTests =
    testList "Ort einer Seite" [
        testCase "Jede Seite hängt unter ihrem Ort, Einstellungen und Styleguide unter keinem" <| fun () ->
            let expected =
                [ Overview, Some OverviewPlace
                  Review, Some OverviewPlace
                  Questions, Some OverviewPlace
                  Ledger, Some LedgerPlace
                  LedgerEntry entryId, Some LedgerPlace
                  LedgerRules, Some LedgerPlace
                  Budget, Some BudgetPlace
                  BudgetHistory, Some BudgetPlace
                  BudgetTargetCheck, Some BudgetPlace
                  BudgetCategories, Some BudgetPlace
                  Reports, Some ReportsPlace
                  ReportsWealth, Some ReportsPlace
                  ReportsTrend, Some ReportsPlace
                  Factsheets, Some FactsheetsPlace
                  Settings, None
                  Styleguide, None ]
            for page, place in expected do
                Expect.equal (placeOf page) place (caseName page)

        testCase "Ein Ort führt zu seiner Seite und markiert sich dort selbst" <| fun () ->
            for place in [ OverviewPlace; LedgerPlace; BudgetPlace; ReportsPlace; FactsheetsPlace ] do
                Expect.equal (placeOf (placePage place)) (Some place) (string place)
    ]

[<Tests>]
let backTargetTests =
    testList "Ziel von Zurück" [
        testCase "Jede Unterseite führt zu ihrem Ort, die Einstellungen zur Seite davor, Orte haben kein Zurück" <| fun () ->
            let expected =
                [ Styleguide, Some (Settings, "Zurück zu den Einstellungen")
                  Settings, Some (Budget, "Zurück zum Budget")
                  Overview, None
                  Ledger, None
                  LedgerEntry entryId, None
                  LedgerRules, Some (Ledger, "Zurück zum Kassenbuch")
                  Budget, None
                  // Die Budget-Unterseiten führen ihr Zurück selbst (Browser-Schritt oder Budget-Seite).
                  BudgetHistory, None
                  BudgetTargetCheck, None
                  BudgetCategories, None ]
            for page, target in expected do
                let actual = backTarget page Budget |> Option.map (fun t -> t.Target, t.Label)
                Expect.equal actual target (caseName page)

        testCase "Zurück aus den Einstellungen nennt die gemerkte Seite" <| fun () ->
            let label settingsReturnPage = (backTarget Settings settingsReturnPage |> Option.get).Label
            Expect.equal (label (LedgerEntry entryId)) "Zurück zum Kassenbuch" "Buchung"
            Expect.equal (label Overview) "Zurück zur Übersicht" "Übersicht"
    ]

[<Tests>]
let settingsReturnTests =
    testList "Zurück aus den Einstellungen" [
        testCase "Wer aus dem Budget in die Einstellungen geht, kommt ins Budget zurück" <| fun () ->
            Expect.equal (settingsReturn Budget Settings Overview) Budget "Budget gemerkt"

        testCase "Der Styleguide unter den Einstellungen ändert das Ziel nicht" <| fun () ->
            let afterSettings = settingsReturn (LedgerEntry entryId) Settings Overview
            let afterStyleguide = settingsReturn Settings Styleguide afterSettings
            let backToSettings = settingsReturn Styleguide Settings afterStyleguide
            Expect.equal backToSettings (LedgerEntry entryId) "die Buchung bleibt das Ziel"

        testCase "Ein Wechsel zwischen anderen Seiten lässt das Ziel stehen" <| fun () ->
            Expect.equal (settingsReturn Budget Ledger LedgerRules) LedgerRules "unverändert"
    ]
