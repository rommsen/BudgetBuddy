module YnabTargetTests

// Die eine Entscheidung „YNAB-Ziel aktiv“ (ledger-p4n7c, ADR 0112 Punkt 1): `YnabTarget.decide` rein,
// `YnabTarget.readWith` mit Fake-Einstellungen. Die Split- und Übertrags-Werkzeuge laufen seit ledger-h5d2n über
// `Api.ynabPushWith` (belegt in LedgerPayeeTests). Kein Netz, keine Datenbank.

open Expecto
open Shared.Domain
open Server

let private lookupOf (settings: (string * string) list) =
    fun key -> async.Return (settings |> List.tryFind (fun (k, _) -> k = key) |> Option.map snd)

[<Tests>]
let ynabTargetTests =
    testList "YNAB-Ziel: eine Entscheidung" [
        testCase "mit Token und Budget ist das Ziel aktiv, mit genau diesen Werten" <| fun () ->
            Expect.equal
                (YnabTarget.decide (Some "t-1") (Some "b-1"))
                (Some { Token = "t-1"; Budget = YnabBudgetId "b-1" })
                "Ziel"

        testCase "fehlt Token oder Budget, gibt es kein Ziel" <| fun () ->
            Expect.isNone (YnabTarget.decide None (Some "b-1")) "ohne Token"
            Expect.isNone (YnabTarget.decide (Some "t-1") None) "ohne Budget"
            Expect.isNone (YnabTarget.decide None None) "ohne beides"

        testCase "ein leerer Token oder ein leeres Budget gilt als kein Ziel" <| fun () ->
            Expect.isNone (YnabTarget.decide (Some "") (Some "b-1")) "Token leer"
            Expect.isNone (YnabTarget.decide (Some "t-1") (Some "")) "Budget leer"

        testCase "ein Token oder Budget nur aus Leerzeichen gilt als kein Ziel" <| fun () ->
            Expect.isNone (YnabTarget.decide (Some "   ") (Some "b-1")) "Token aus Leerzeichen"
            Expect.isNone (YnabTarget.decide (Some "t-1") (Some " \t")) "Budget aus Leerzeichen"

        testCase "readWith liest ynab_token und ynab_default_budget_id und entscheidet" <| fun () ->
            let read settings = YnabTarget.readWith (lookupOf settings) |> Async.RunSynchronously
            Expect.equal
                (read [ "ynab_token", "t-2"; "ynab_default_budget_id", "b-2" ])
                (Some { Token = "t-2"; Budget = YnabBudgetId "b-2" })
                "beide gesetzt"
            Expect.isNone (read [ "ynab_default_budget_id", "b-2" ]) "ohne Token"
            Expect.isNone (read [ "ynab_token", "t-2" ]) "ohne Budget"
            Expect.isNone (read [ "ynab_token", " "; "ynab_default_budget_id", "b-2" ]) "Token aus Leerzeichen"

    ]
