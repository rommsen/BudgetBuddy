module SettingsSaveFailureTests

// Bestandsreview ledger 2026-12-05, Gruppe G3 (ledger-nt03p): `setDefaultBudget`, `setDefaultAccount`,
// `setQuickAddAccount`, `saveLenaFlagColor` und `saveYnabToken` gaben bei einer Ausnahme beim Speichern
// `ex.Message` an den Client. Die Seite zeigte etwa „Nicht gespeichert: Netzwerkfehler: Failed to save default
// budget: …“, englisch, roh und als Netzwerkfehler eingeordnet; bei `saveYnabToken` konnte der Text der Ausnahme
// das Token zitieren (Doktrin Punkt 14). Jetzt geht ein fester Satz hinaus, die Ausnahme ins Server-Log.

open System
open Expecto
open Shared.Domain
open Server.Api

let private run (a: Async<'T>) = Async.RunSynchronously a

/// Fängt, was der Server ins Fehler-Log schreibt, während `work` läuft.
let private serverLogOf (work: unit -> 'a) : 'a * string =
    let original = Console.Error
    use writer = new IO.StringWriter()
    Console.SetError writer
    try
        let result = work ()
        result, writer.ToString()
    finally
        Console.SetError original

/// Ein erkennbarer Text je Testfall: steht er in einer Ausnahme, darf er nur ins Server-Log.
let private secretText () = $"geheim-{Guid.NewGuid():N}"

let private throwingSetSetting (message: string) : string -> string -> bool -> Async<unit> =
    fun _ _ _ -> async { return raise (InvalidOperationException message) }

/// Hält Schlüssel, Wert und Verschlüsselungs-Flag jedes Schreibens fest.
let private recordingSetSetting () =
    let writes = ResizeArray<string * string * bool>()
    writes, (fun (key: string) (value: string) (encrypted: bool) -> async { writes.Add((key, value, encrypted)) })

let private ynabSettingCases : (string * ((string -> string -> bool -> Async<unit>) -> Async<YnabResult<unit>>) * string * string) list =
    let accountGuid = Guid.Parse "0195c000-0000-7000-8000-0000000000c1"
    [ "Standard-Budget",
      (fun set -> setDefaultBudgetWith set (YnabBudgetId "budget-nt03p")),
      "ynab_default_budget_id",
      "budget-nt03p"
      "Import-Konto",
      (fun set -> setDefaultAccountWith set (YnabAccountId accountGuid)),
      Ledger.QueryHandlers.importAccountSettingKey,
      accountGuid.ToString()
      "Quick-Add-Konto",
      (fun set -> setQuickAddAccountWith set (YnabAccountId accountGuid)),
      "ynab_quickadd_account_id",
      accountGuid.ToString() ]

[<Tests>]
let tests =
    // Geteilt: das Server-Log über `Console.SetError` (prozessweit, siehe `TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Einstellungen: Speicherfehler geben nur feste Sätze nach außen" [
        for label, save, key, value in ynabSettingCases do
            testCase $"{label}: eine Ausnahme beim Speichern ergibt den festen Satz, die Ausnahme steht im Server-Log" <| fun () ->
                let secret = secretText ()
                let result, log = serverLogOf (fun () -> save (throwingSetSetting secret) |> run)
                Expect.equal
                    result
                    (Error (YnabError.LocalWriteFailed "Datenbankfehler, der Grund steht im Server-Log."))
                    "fester Satz"
                Expect.isFalse ((sprintf "%A" result).Contains secret) "kein Text der Ausnahme in der Antwort"
                Expect.stringContains log secret "die Ausnahme steht im Server-Log"
                Expect.stringContains log "InvalidOperationException" "samt Typ und Stack"

            testCase $"{label}: gespeichert wird unter dem Schlüssel der Einstellung" <| fun () ->
                let writes, set = recordingSetSetting ()
                Expect.equal (save set |> run) (Ok ()) "gespeichert"
                Expect.equal (List.ofSeq writes) [ key, value, false ] "Schlüssel, Wert, unverschlüsselt"

        testCase "Lena-Farbe: eine Ausnahme beim Speichern ergibt den festen Satz, die Ausnahme steht im Server-Log" <| fun () ->
            let secret = secretText ()
            let result, log =
                serverLogOf (fun () ->
                    saveLenaFlagColorWith (fun _ -> async { return raise (InvalidOperationException secret) }) (Some "red")
                    |> run)
            Expect.equal
                result
                (Error (SettingsError.DatabaseError ("save_lena_flag_color", "Der Grund steht im Server-Log.")))
                "fester Satz"
            Expect.isFalse ((sprintf "%A" result).Contains secret) "kein Text der Ausnahme in der Antwort"
            Expect.stringContains log secret "die Ausnahme steht im Server-Log"
            Expect.stringContains log "InvalidOperationException" "samt Typ und Stack"

        testCase "Sync-Einstellungen: eine Ausnahme beim Speichern ergibt den festen Satz, die Ausnahme steht im Server-Log" <| fun () ->
            let secret = secretText ()
            let result, log =
                serverLogOf (fun () ->
                    saveSyncSettingsWith
                        (throwingSetSetting secret)
                        { DaysToFetch = 21; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 60 }
                    |> run)
            Expect.equal
                result
                (Error (SettingsError.DatabaseError ("save_sync_settings", "Der Grund steht im Server-Log.")))
                "fester Satz"
            Expect.isFalse ((sprintf "%A" result).Contains secret) "kein Text der Ausnahme in der Antwort"
            Expect.stringContains log secret "die Ausnahme steht im Server-Log"
            Expect.stringContains log "InvalidOperationException" "samt Typ und Stack"

        testCase "Lena-Farbe: eine Ablehnung der Prüfung bleibt der Satz der Prüfung" <| fun () ->
            let result = saveLenaFlagColorWith (fun _ -> async.Return (Error "Unbekannte Farbe")) (Some "lila") |> run
            Expect.equal result (Error (SettingsError.DatabaseError ("validation", "Unbekannte Farbe"))) "Satz der Prüfung"

        testCase "Lena-Farbe: die Farbe geht an den Befehl" <| fun () ->
            let seen = ResizeArray<string option>()
            let result = saveLenaFlagColorWith (fun color -> async { seen.Add color; return Ok () }) (Some "red") |> run
            Expect.equal result (Ok ()) "gespeichert"
            Expect.equal (List.ofSeq seen) [ Some "red" ] "Farbe"

        testCase "YNAB-Token: eine Ausnahme beim Speichern ergibt den festen Satz, das Token steht nicht in der Antwort" <| fun () ->
            let token = $"ynab-token-{Guid.NewGuid():N}"
            let result, log =
                serverLogOf (fun () ->
                    saveYnabTokenWith
                        (fun () -> async.Return false)
                        (fun _ -> async.Return (Ok []))
                        (throwingSetSetting $"UNIQUE constraint failed, Wert {token}")
                        token
                    |> run)
            Expect.equal
                result
                (Error (SettingsError.DatabaseError ("save_ynab_token", "Der Grund steht im Server-Log.")))
                "fester Satz"
            Expect.isFalse ((sprintf "%A" result).Contains token) "kein Token in der Antwort"
            Expect.stringContains log "UNIQUE constraint failed" "die Ausnahme steht im Server-Log"

        testCase "YNAB-Token: ein gültiges Token wird nach dem Test gegen YNAB verschlüsselt gespeichert" <| fun () ->
            let writes, set = recordingSetSetting ()
            let checkedWith = ResizeArray<string>()
            let token = "ynab-token-gueltig"
            let result = saveYnabTokenWith (fun () -> async.Return false) (fun t -> async { checkedWith.Add t; return Ok [] }) set token |> run
            Expect.equal result (Ok ()) "gespeichert"
            Expect.equal (List.ofSeq checkedWith) [ token ] "YNAB mit dem Token gefragt"
            Expect.equal (List.ofSeq writes) [ "ynab_token", token, true ] "verschlüsselt unter ynab_token"

        testCase "YNAB-Token: lehnt YNAB ab, wird nichts gespeichert" <| fun () ->
            let writes, set = recordingSetSetting ()
            let result = saveYnabTokenWith (fun () -> async.Return false) (fun _ -> async.Return (Error (YnabError.Unauthorized "x"))) set "ynab-token-abgelehnt" |> run
            match result with
            | Error (SettingsError.YnabConnectionFailed _) -> ()
            | other -> failtestf "YnabConnectionFailed erwartet: %A" other
            Expect.isEmpty writes "nichts gespeichert"
    ]
