module YnabTargetTests

// Die eine Entscheidung „YNAB-Ziel aktiv“ (ledger-p4n7c, ADR 0112 Punkt 1): `YnabTarget.explain` rein,
// `YnabTarget.readWith` mit Fake-Einstellungen. Seit ynab-sync-t62zr hängt die Entscheidung am Schalter „ohne YNAB“
// (dritter Wert). Die Split- und Übertrags-Werkzeuge laufen seit ledger-h5d2n über `Api.ynabPushWith` (belegt in
// LedgerPayeeTests). Kein Netz, keine Datenbank.

open Expecto
open Shared.Domain
open Server

let private lookupOf (settings: (string * string) list) =
    fun key -> async.Return (settings |> List.tryFind (fun (k, _) -> k = key) |> Option.map snd)

let private since = Some "2027-01-20T08:00:00Z"

[<Tests>]
let ynabTargetTests =
    testList "YNAB-Ziel: eine Entscheidung" [
        testCase "mit Token und Budget ist das Ziel aktiv, mit genau diesen Werten" <| fun () ->
            Expect.equal
                (YnabTarget.explain (Some "t-1") (Some "b-1") None |> Result.toOption)
                (Some { Token = "t-1"; Budget = YnabBudgetId "b-1" })
                "Ziel"

        testCase "fehlt Token oder Budget, gibt es kein Ziel" <| fun () ->
            Expect.isNone (YnabTarget.explain None (Some "b-1") None |> Result.toOption) "ohne Token"
            Expect.isNone (YnabTarget.explain (Some "t-1") None None |> Result.toOption) "ohne Budget"
            Expect.isNone (YnabTarget.explain None None None |> Result.toOption) "ohne beides"

        testCase "ein leerer Token oder ein leeres Budget gilt als kein Ziel" <| fun () ->
            Expect.isNone (YnabTarget.explain (Some "") (Some "b-1") None |> Result.toOption) "Token leer"
            Expect.isNone (YnabTarget.explain (Some "t-1") (Some "") None |> Result.toOption) "Budget leer"

        testCase "ein Token oder Budget nur aus Leerzeichen gilt als kein Ziel" <| fun () ->
            Expect.isNone (YnabTarget.explain (Some "   ") (Some "b-1") None |> Result.toOption) "Token aus Leerzeichen"
            Expect.isNone (YnabTarget.explain (Some "t-1") (Some " \t") None |> Result.toOption) "Budget aus Leerzeichen"

        // ynab-sync-t62zr: alle Kombinationen aus Token, Budget und Schalter. Mit „ohne YNAB“ gibt es nie ein Ziel,
        // ohne den Schalter (fehlt, leer oder nur Leerzeichen) entscheidet `explain` wie vorher.
        testCase "mit „ohne YNAB“ gibt es kein Ziel, egal was in Token und Budget steht; ohne den Schalter wie vorher" <| fun () ->
            let tokens = [ None; Some ""; Some "t-1" ]
            let budgets = [ None; Some " "; Some "b-1" ]
            for token in tokens do
                for budget in budgets do
                    Expect.equal
                        (YnabTarget.explain token budget since)
                        (Error YnabTarget.NoTarget.WithoutYnab)
                        $"Grund ohne YNAB: {token} {budget}"
                    let expected =
                        match token, budget with
                        | Some "t-1", Some "b-1" -> Some ({ Token = "t-1"; Budget = YnabBudgetId "b-1" } : YnabTarget.YnabTarget)
                        | _ -> None
                    for off in [ None; Some ""; Some "  " ] do
                        Expect.equal (YnabTarget.explain token budget off |> Result.toOption) expected $"Schalter {off}: {token} {budget}"

        testCase "ohne Ziel nennt explain den Grund: erst der Token, dann das Budget" <| fun () ->
            Expect.equal (YnabTarget.explain None None None) (Error YnabTarget.NoTarget.TokenMissing) "ohne beides"
            Expect.equal (YnabTarget.explain (Some " ") (Some "b-1") None) (Error YnabTarget.NoTarget.TokenMissing) "Token leer"
            Expect.equal (YnabTarget.explain (Some "t-1") None None) (Error YnabTarget.NoTarget.BudgetMissing) "ohne Budget"

        testCase "readWith liest ynab_token, ynab_default_budget_id und without_ynab_since und entscheidet" <| fun () ->
            let read settings = YnabTarget.readWith (lookupOf settings) |> Async.RunSynchronously
            Expect.equal
                (read [ "ynab_token", "t-2"; "ynab_default_budget_id", "b-2" ])
                (Some { Token = "t-2"; Budget = YnabBudgetId "b-2" })
                "beide gesetzt"
            Expect.isNone (read [ "ynab_default_budget_id", "b-2" ]) "ohne Token"
            Expect.isNone (read [ "ynab_token", "t-2" ]) "ohne Budget"
            Expect.isNone (read [ "ynab_token", " "; "ynab_default_budget_id", "b-2" ]) "Token aus Leerzeichen"
            Expect.isNone
                (read [ "ynab_token", "t-2"; "ynab_default_budget_id", "b-2"; "without_ynab_since", "2027-01-20T08:00:00Z" ])
                "ohne YNAB"
            Expect.isFalse
                (YnabTarget.activeWith (lookupOf [ "ynab_token", "t-2"; "ynab_default_budget_id", "b-2"; "without_ynab_since", "x" ])
                 |> Async.RunSynchronously)
                "activeWith folgt"

        testCase "tokenWith liefert den Token ohne Budget, mit „ohne YNAB“ den Grund statt des Tokens" <| fun () ->
            let read settings = YnabTarget.tokenWith (lookupOf settings) |> Async.RunSynchronously
            Expect.equal (read [ "ynab_token", "t-3" ]) (Ok "t-3") "nur Token"
            Expect.equal (read []) (Error YnabTarget.NoTarget.TokenMissing) "ohne Token"
            Expect.equal
                (read [ "ynab_token", "t-3"; "without_ynab_since", "2027-01-20T08:00:00Z" ])
                (Error YnabTarget.NoTarget.WithoutYnab)
                "ohne YNAB"

        // Bug (Review zu ynab-sync-t62zr): `tokenWith` gab einen Token aus Leerzeichen als `Ok "  "` zurück, während
        // `explain` ihn als fehlend wertet. Budget-Liste und Verbindungstest fragten YNAB dann mit einem leeren Token.
        testCase "tokenWith wertet einen leeren Token oder einen nur aus Leerzeichen als fehlend, wie explain" <| fun () ->
            let read settings = YnabTarget.tokenWith (lookupOf settings) |> Async.RunSynchronously
            Expect.equal (read [ "ynab_token", "" ]) (Error YnabTarget.NoTarget.TokenMissing) "leer"
            Expect.equal (read [ "ynab_token", "  \t" ]) (Error YnabTarget.NoTarget.TokenMissing) "nur Leerzeichen"
    ]
