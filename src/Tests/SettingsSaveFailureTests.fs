module SettingsSaveFailureTests

// Bestandsreview ledger 2026-12-05, Gruppe G3 (ledger-nt03p): `setDefaultAccount`, `setQuickAddAccount` und
// `saveLenaFlagColor` gaben bei einer Ausnahme beim Speichern `ex.Message` an den Client. Die Seite zeigte etwa „Nicht
// gespeichert: Netzwerkfehler: Failed to save …“, englisch, roh und als Netzwerkfehler eingeordnet. Jetzt geht ein
// fester Satz hinaus, die Ausnahme ins Server-Log. Standard-Budget und YNAB-Token gibt es seit ynab-sync-km6rx nicht mehr.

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
    [ "Import-Konto",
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
    ]
