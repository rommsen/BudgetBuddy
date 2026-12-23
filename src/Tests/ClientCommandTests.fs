module Tests.ClientCommandTests

// infrastructure-t5m2b: was bisher nur ein Browser-Wächter belegte, weil der Fable.Remoting-Proxy
// unter .NET nicht läuft. Die Cmds nehmen den Aufruf jetzt als Funktion, hier steht ein Ersatz.
// Unter .NET startet Elmish `Cmd.OfAsync` per `Async.Start`: die erste Nachricht kommt auf einem
// anderen Thread an, deshalb mit Frist.

open System.Collections.Concurrent
open Expecto
open Shared.Domain
open Types

/// Führt die Effekte eines Cmd aus und gibt die erste abgeschickte Nachricht zurück, höchstens nach `ms`.
let private firstDispatchedWithin (ms: int) (cmd: Elmish.Cmd<'msg>) : 'msg =
    let collected = new BlockingCollection<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    let mutable msg = Unchecked.defaultof<'msg>
    if collected.TryTake(&msg, ms) then msg else failtest $"keine Nachricht innerhalb von {ms} ms"

/// Wie `firstDispatchedWithin`, höchstens nach 5 s.
let private firstDispatched (cmd: Elmish.Cmd<'msg>) : 'msg = firstDispatchedWithin 5000 cmd

/// Ein Aufruf, dessen Antwort ausbleibt (im Browser Status 0).
let private lost (_: 'a) : Async<'b> = async { return failwith "Http error (0)" }

let private ruleTest : Components.Rules.Types.TestRequest =
    { Pattern = "rewe"; PatternType = Exact; TargetField = Payee; Input = "REWE Markt" }

[<Tests>]
let tests =
    testList "Ausgehende Aufrufe im Client" [
        testList "Muster testen im Regel-Formular" [
            // categorization-n3sxw: die Antwort trägt ihre Anfrage, damit eine späte Antwort nichts aus ihr zeigt.
            test "der Aufruf bekommt Muster, Art, Feld und Text, die Antwort kommt mit ihrer Anfrage an" {
                let seen = ref None
                let call args = async { seen.Value <- Some args; return Ok false }
                let msg = firstDispatched (Components.Rules.State.testPatternCmd call ruleTest)
                Expect.equal seen.Value (Some ("rewe", Exact, Payee, "REWE Markt")) "Argumente"
                Expect.equal msg (Components.Rules.Types.PatternTested (ruleTest, Ok false)) "Urteil"
            }
            // Bug categorization-f955d: ein Netzfehler erschien als ungültiges Muster.
            test "bleibt die Antwort aus, ist das ein Netzfehler und kein Urteil über das Muster" {
                let msg = firstDispatched (Components.Rules.State.testPatternCmd lost ruleTest)
                Expect.equal msg (Components.Rules.Types.PatternTestLost ruleTest) "Netzfehler"
            }
        ]
        // categorization-enp54: die Zeile „Greift auf diese Buchung“ schickt Payee und Memo getrennt.
        testList "Regel an der Buchung prüfen" [
            let request : Components.Rules.Types.EntryCheckRequest =
                { Pattern = "rewe"; PatternType = Exact; TargetField = Memo; Payee = "REWE Markt"; Memo = "Karte" }
            test "der Aufruf bekommt Muster, Art, Feld, Payee und Memo, die Antwort kommt mit ihrer Anfrage an" {
                let seen = ref None
                let call args = async { seen.Value <- Some args; return Ok true }
                let msg = firstDispatched (Components.Rules.State.testEntryCmd call request)
                Expect.equal seen.Value (Some ("rewe", Exact, Memo, "REWE Markt", "Karte")) "Argumente"
                Expect.equal msg (Components.Rules.Types.EntryTested (request, Ok true)) "Urteil"
            }
            test "bleibt die Antwort aus, ist das ein Netzfehler und kein Urteil über die Buchung" {
                let msg = firstDispatched (Components.Rules.State.testEntryCmd lost request)
                Expect.equal msg (Components.Rules.Types.EntryTestLost request) "Netzfehler"
            }
        ]
        // Review-Fund categorization-n3sxw: Löschen, Rückgängig und Umordnen riefen `Client.Api` direkt, die
        // übergebene Stelle und Reihenfolge waren ungetestet. Jetzt über `updateWith` mit einem Ersatz.
        testList "Regeln löschen, zurückholen, umordnen" [
            let rule (n: int) : Rule =
                { Id = RuleId (System.Guid($"20000000-0000-0000-0000-{n:D12}"))
                  Name = $"Regel {n}"; Pattern = $"m{n}"; PatternType = Contains; TargetField = Payee
                  CategoryId = YnabCategoryId (System.Guid($"30000000-0000-0000-0000-{n:D12}")); CategoryName = "K"
                  PayeeOverride = None; Priority = 10 - n; Enabled = true
                  CreatedAt = System.DateTime(2026, 1, 1); UpdatedAt = System.DateTime(2026, 1, 1) }
            let a, b, c = rule 1, rule 2, rule 3
            let shown = { fst (Components.Rules.State.init ()) with Rules = Success [ a; b; c ]; LoadVersion = 1 }
            let unused _ = async { return failtest "nicht erwartet" }
            let portsWith (seen: obj option ref) : Components.Rules.State.RulesPorts =
                { GetAll = unused
                  Test = unused
                  TestOnEntry = unused
                  Create = unused
                  Change = unused
                  Delete = fun id -> async { seen.Value <- Some (box id); return Ok () }
                  Restore = fun request -> async { seen.Value <- Some (box request); return Ok [ a; b; c ] }
                  Reorder = fun ids -> async { seen.Value <- Some (box ids); return Ok () } }
            let run msg model =
                let seen = ref None
                let _, cmd, _ = Components.Rules.State.updateWith (portsWith seen) msg model
                let answer = firstDispatched cmd
                seen.Value, answer
            test "Löschen schickt die Id der offenen Regel, die Antwort kommt mit ihrer Stelle" {
                let opened, _, _ = Components.Rules.State.update (Components.Rules.Types.RuleChosen b.Id) shown
                let seen, answer = run Components.Rules.Types.DeleteRequested opened
                Expect.equal seen (Some (box b.Id)) "Id"
                Expect.equal answer (Components.Rules.Types.RuleDeleted (b, 1, Ok ())) "Stelle 1"
            }
            test "Rückgängig schickt Regel und Stelle der Zeile „gelöscht“, die Antwort ist die Liste des Servers" {
                let deleted : Components.Rules.Types.RemovedRule = { Rule = c; Position = 2; Phase = Components.Rules.Types.Removed }
                let seen, answer = run Components.Rules.Types.RestoreRequested { shown with Removed = Some deleted }
                Expect.equal seen (Some (box ({ Rule = c; Position = 2 } : RuleRestore))) "Regel und Stelle"
                Expect.equal answer (Components.Rules.Types.RuleRestored (c, Ok [ a; b; c ])) "Liste"
            }
            test "Ein Pfeil schickt die neue Reihenfolge" {
                let seen, answer = run (Components.Rules.Types.MoveRequested (b.Id, Components.Rules.Types.Up)) shown
                Expect.equal seen (Some (box [ b.Id; a.Id; c.Id ])) "neue Reihenfolge"
                Expect.equal answer (Components.Rules.Types.RulesReordered (Ok ())) "Antwort"
            }
        ]
        testList "Bank trennen" [
            // banking-import-fw53m: die fehlende Antwort ist ein eigener Fall im Typ, kein Text, den `bankDisconnectNote`
            // vergleicht.
            test "geht die Antwort verloren, ist das ein eigener Fall und gelb der feste Satz statt des technischen Fehlers" {
                let msg = firstDispatched (Components.Settings.State.disconnectBankCmd lost)
                Expect.equal msg Components.Settings.Types.BankDisconnectAnswerLost "eigene Nachricht"
                let model, _ = Components.Settings.State.init ()
                let settled, _, _ = Components.Settings.State.update msg { model with BankDisconnect = Components.Settings.Types.DisconnectRunning }
                Expect.equal settled.BankDisconnect (Components.Settings.Types.DisconnectReady (Some Components.Settings.Types.DisconnectFailure.AnswerMissing)) "Fall im Typ"
                Expect.equal
                    (Components.Settings.Types.bankDisconnectNote settled)
                    (Some (Components.Settings.Types.SettingsNote.Uncertain "Antwort auf das Trennen fehlt. Die Verbindung kann trotzdem getrennt sein, BB liest den Stand neu."))
                    "Hinweis"
            }
            test "ein gelungenes Trennen kommt als Erfolg an" {
                let msg = firstDispatched (Components.Settings.State.disconnectBankCmd (fun () -> async { return Ok () }))
                Expect.equal msg (Components.Settings.Types.BankDisconnectFinished (Ok ())) "Erfolg"
            }
            test "während des Trennens sind Bearbeiten und Verbindung testen gesperrt, sonst nicht" {
                let model, _ = Components.Settings.State.init ()
                Expect.isTrue (Components.Settings.Types.comdirectActionsLocked { model with BankDisconnect = Components.Settings.Types.DisconnectRunning }) "gesperrt"
                for idle in
                    [ Components.Settings.Types.DisconnectReady None
                      Components.Settings.Types.DisconnectReady (Some (Components.Settings.Types.DisconnectFailure.Refused "x"))
                      Components.Settings.Types.DisconnectReady (Some Components.Settings.Types.DisconnectFailure.AnswerMissing) ] do
                    Expect.isFalse (Components.Settings.Types.comdirectActionsLocked { model with BankDisconnect = idle }) $"%A{idle}"
            }
            test "die Rückfrage stellt scharf, ohne etwas zu senden" {
                let model, _ = Components.Settings.State.init ()
                let armed, _, _ = Components.Settings.State.update Components.Settings.Types.RequestBankDisconnect model
                Expect.isTrue armed.ConfirmingBankDisconnect "scharf"
                Expect.equal armed.BankDisconnect (Components.Settings.Types.DisconnectReady None) "noch kein Aufruf"
            }
            // Review-Fund zu banking-import-kqj13: die Rückfrage schloss nach 3 s von selbst (`Debounce.delayed`), der
            // DS-Vertrag von `confirmDanger` kennt kein Zeitlimit (Zugänglichkeit). Sie schließt über Abbrechen, Escape,
            // „Bearbeiten“ oder „Trennen“.
            test "die Rückfrage startet keinen Zeitgeber und bleibt offen, bis der Nutzer sie schließt" {
                let model, _ = Components.Settings.State.init ()
                let armed, cmd, _ = Components.Settings.State.update Components.Settings.Types.RequestBankDisconnect model
                Expect.isEmpty cmd "kein Zeitgeber, kein Aufruf"
                Expect.isTrue armed.ConfirmingBankDisconnect "offen"
                let closed, _, _ = Components.Settings.State.update Components.Settings.Types.AbortBankDisconnect armed
                Expect.isFalse closed.ConfirmingBankDisconnect "Abbrechen schließt sie"
            }
        ]
        testList "Verbindung testen im Formular" [
            let model, _ = Components.Settings.State.init ()
            let configured =
                { model with
                    Settings =
                        Success
                            { Comdirect = Some { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = None }
                              DefaultAccountId = None
                              QuickAddAccountId = None
                              Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }; Ing = None } }
            test "mit Zugangsdaten und ohne offene TAN steht der Abschnitt" {
                Expect.isTrue (Components.Settings.Types.connectionTestVisible { configured with BankStatus = Success BankConnected }) "sichtbar"
            }
            // Der TAN-Block stand bei offener TAN zweimal da, einmal davon in der Bearbeitung.
            test "bei offener TAN fehlt er, der TAN-Block steht schon über dem Formular" {
                Expect.isFalse (Components.Settings.Types.connectionTestVisible { configured with BankStatus = Success BankChallengePending }) "laut Server"
                Expect.isFalse (Components.Settings.Types.connectionTestVisible { configured with ComdirectAuthPending = true }) "soeben gestartet"
            }
            test "ohne Zugangsdaten fehlt er" {
                Expect.isFalse (Components.Settings.Types.connectionTestVisible { model with BankStatus = Success BankConnected }) "nichts zu testen"
            }
        ]
        testList "Hinweis zur Bankverbindung" [
            test "der Stand nennt den nächsten Sync, ein Lesefehler sagt nicht lesbar, beim Laden steht nichts" {
                Expect.equal (Components.BankConnectionBadge.hintFor (Success BankDisconnected)) (Some "Nächster Abruf braucht eine TAN") "getrennt"
                Expect.equal (Components.BankConnectionBadge.hintFor (Success BankConnected)) (Some "Nächster Abruf ohne TAN") "verbunden"
                Expect.equal (Components.BankConnectionBadge.hintFor (Failure "500")) (Some "Stand der Bankverbindung nicht lesbar") "nicht lesbar"
                Expect.equal (Components.BankConnectionBadge.hintFor Loading) None "lädt"
                Expect.equal (Components.BankConnectionBadge.hintFor NotAsked) None "noch nicht gefragt"
            }
        ]
    ]

// banking-import-t4raw (ADR 0093 Punkt 9): Schalter und Intervall „Automatisch abrufen“ in der Karte Comdirect.
[<Tests>]
let autoFetchSettingsClientTests =
    let update msg model =
        let next, _, external = Components.Settings.State.update msg model
        next, external
    let loaded =
        let model, _ = Components.Settings.State.init ()
        let view : AppSettingsView =
            { Comdirect = Some { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = None }
              DefaultAccountId = None
              QuickAddAccountId = None
              Sync = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }; Ing = None }
        update (Components.Settings.Types.SettingsLoaded (Ok view)) model |> fst
    testList "Einstellungen: automatisch abrufen" [
        test "geladen stehen Schalter und Intervall wie gespeichert, das Feld ist offen" {
            Expect.isTrue loaded.AutoFetchEnabledInput "an"
            Expect.equal loaded.AutoFetchIntervalInput 120 "120 Minuten"
            Expect.isFalse (Components.Settings.Types.autoFetchIntervalLocked loaded) "offen"
        }

        test "Schalter aus sperrt das Feld, behält seinen Wert und speichert beide Felder mit den Tagen" {
            let off, _ = update (Components.Settings.Types.SetAutoFetchEnabled false) loaded
            Expect.isFalse off.AutoFetchEnabledInput "aus"
            Expect.equal off.AutoFetchIntervalInput 120 "Wert bleibt"
            Expect.equal off.SyncSave (Some Components.Settings.Types.SavingAutoFetch) "speichert"
            let saved, _ = update (Components.Settings.Types.AutoFetchSaved (Components.Settings.Types.autoFetchSettingsToSave off, Ok ())) off
            Expect.isTrue (Components.Settings.Types.autoFetchIntervalLocked saved) "gesperrt, auch nach dem Speichern"
            Expect.equal
                (Components.Settings.Types.autoFetchSettingsToSave off)
                { DaysToFetch = 14; AutoFetchEnabled = false; AutoFetchIntervalMinutes = 120 }
                "beide Felder, die Tage wie gespeichert"
        }

        test "ein anderes Intervall speichert es, nach der Antwort gilt es als gespeichert" {
            let changed, _ = update (Components.Settings.Types.SetAutoFetchInterval 480) loaded
            Expect.equal (Components.Settings.Types.autoFetchSettingsToSave changed).AutoFetchIntervalMinutes 480 "das neue Intervall"
            let saved, external = update (Components.Settings.Types.AutoFetchSaved (Components.Settings.Types.autoFetchSettingsToSave changed, Ok ())) changed
            Expect.isNone saved.SyncSave "fertig"
            match saved.Settings with
            | Success settings -> Expect.equal settings.Sync { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 480 } "übernommen"
            | other -> failtestf "geladen erwartet: %A" other
            // banking-import-vwhfm (R3): „✓ Gespeichert“ unter dem Auswahlfeld, kein Toast.
            Expect.equal
                (Components.Settings.Types.doneAt
                    (Components.Settings.Types.Field (Components.Settings.Types.AutoFetchField Components.Settings.Types.AutoFetchIntervalField))
                    saved)
                (Some "Gespeichert")
                "unter „Alle“"
            Expect.equal external Components.Settings.Types.NoOp "kein Toast"
        }

        test "eine Ablehnung des Servers steht als Feldfehler am Auswahlfeld, nicht als Toast" {
            let changed, _ = update (Components.Settings.Types.SetAutoFetchInterval 480) loaded
            let toSave = Components.Settings.Types.autoFetchSettingsToSave changed
            let sent = ConcurrentQueue<SyncSettings>()
            let rejecting (settings: SyncSettings) = async {
                sent.Enqueue settings
                return Error (SettingsError.DatabaseError ("validation", "Intervall muss zwischen 60 und 1440 Minuten liegen")) }
            let answer = Components.Settings.State.saveAutoFetchCmd rejecting toSave |> firstDispatched
            Expect.equal (List.ofSeq sent) [ toSave ] "geschickt, was gespeichert werden soll"
            let rejected, external = update answer changed
            Expect.equal
                (Components.Settings.Types.autoFetchErrorAt Components.Settings.Types.AutoFetchIntervalField rejected)
                (Some "Intervall muss zwischen 60 und 1440 Minuten liegen")
                "am Feld, ohne technischen Vorsatz"
            Expect.isNone (Components.Settings.Types.autoFetchErrorAt Components.Settings.Types.AutoFetchSwitch rejected) "nicht am Schalter"
            Expect.equal rejected.AutoFetchIntervalInput 120 "das Feld zeigt wieder den gespeicherten Wert"
            Expect.isNone rejected.SyncSave "wieder bedienbar"
            Expect.equal external Components.Settings.Types.NoOp "kein Toast"
            let retried, _ = update (Components.Settings.Types.SetAutoFetchInterval 360) rejected
            Expect.isNone retried.Feedback "der nächste Versuch räumt die Meldung"
        }

        // Review-Fund zu banking-import-t4raw: nach einer Ablehnung blieb der Schalter auf Aus, BB rief aber weiter
        // ab, und die Meldung stand am Feld „Alle“.
        test "lehnt der Server den Schalter ab, steht er wieder an und die Meldung steht am Schalter" {
            let off, _ = update (Components.Settings.Types.SetAutoFetchEnabled false) loaded
            let sent = Components.Settings.Types.autoFetchSettingsToSave off
            let rejected, _ = update (Components.Settings.Types.AutoFetchSaved (sent, Error (Components.Settings.Types.SaveFailure.Refused (SettingsError.DatabaseError ("save", "weg"))))) off
            Expect.isTrue rejected.AutoFetchEnabledInput "wieder an, wie gespeichert"
            Expect.isSome (Components.Settings.Types.autoFetchErrorAt Components.Settings.Types.AutoFetchSwitch rejected) "am Schalter"
            Expect.isNone (Components.Settings.Types.autoFetchErrorAt Components.Settings.Types.AutoFetchIntervalField rejected) "nicht am Feld"
        }

        test "die Karte Sync-Einstellungen speichert die Tage und lässt Schalter und Intervall wie gespeichert" {
            let edited, _ = update (Components.Settings.Types.UpdateSyncDaysInput 30) { loaded with AutoFetchEnabledInput = false }
            Expect.equal
                (Components.Settings.Types.syncDaysSettingsToSave edited)
                { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }
                "die Tage neu, der Rest gespeichert"
        }

        test "die Stufen reichen von 1 bis 24 Stunden, ein gespeicherter Wert dazwischen steht zusätzlich in der Liste" {
            Expect.equal
                (Components.Settings.Types.autoFetchIntervalOptions 360 |> List.map fst)
                [ 60; 120; 180; 240; 360; 480; 720; 1440 ]
                "Stufen"
            Expect.equal
                (Components.Settings.Types.autoFetchIntervalOptions 90 |> List.map fst)
                [ 60; 90; 120; 180; 240; 360; 480; 720; 1440 ]
                "90 Minuten zusätzlich"
        }

        // banking-import-kqj13: das Auswahlfeld „Transaktionszeitraum“ ersetzt den Schieberegler.
        test "Transaktionszeitraum: Stufen 7 bis 90 Tage, ein gespeicherter Wert dazwischen steht nur, bis eine Stufe gewählt ist" {
            let model, _ = Components.Settings.State.init ()
            let view : AppSettingsView =
                { Comdirect = None
                  DefaultAccountId = None
                  QuickAddAccountId = None
                  Sync = { DaysToFetch = 45; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }; Ing = None }
            let stored, _ = update (Components.Settings.Types.SettingsLoaded (Ok view)) model
            let editing, _ = update (Components.Settings.Types.StartEditing Components.Settings.Types.SyncSection) stored
            Expect.equal editing.SyncDaysInput 45 "das Feld zeigt den gespeicherten Wert"
            Expect.equal
                (Components.Settings.Types.syncDaysOptions editing.SyncDaysInput)
                [ 7, "7 Tage"; 14, "14 Tage"; 30, "30 Tage"; 45, "45 Tage"; 60, "60 Tage"; 90, "90 Tage" ]
                "45 Tage zusätzlich, an seiner Stelle"
            let chosen, _ = update (Components.Settings.Types.UpdateSyncDaysInput 30) editing
            Expect.equal
                (Components.Settings.Types.syncDaysOptions chosen.SyncDaysInput |> List.map fst)
                [ 7; 14; 30; 60; 90 ]
                "nach der Wahl einer Stufe nur noch die Stufen"
        }
    ]

// Review-Fund zu banking-import-t4raw (Doktrin Punkt 20): die Sperre beim Speichern von „Automatisch abrufen“
// und das Speichern der Karte Sync-Einstellungen über alle Reihenfolgen. Beide schreiben alle drei Werte; liefe
// das Speichern der Karte, während „Automatisch abrufen“ speichert, überschriebe es Schalter und Intervall mit dem
// alten Stand. Seit banking-import-bf3v9 teilen beide einen Laufzustand (`SyncSave`): auch während die Tage speichern,
// startet kein zweites Speichern, und die Antwort trägt die gesendeten Tage.

/// Was gerade gespeichert wird, wie die Aufzählung es kennt.
type private SyncPending =
    | AutoFetchSent of SyncSettings
    | DaysSent of SyncSettings

/// Was der Server gespeichert hat, was gerade unterwegs ist und welche Tage eingegeben sind, wie die Aufzählung es
/// kennt. Das Orakel ist eigen: es glaubt weder `SyncSave` noch `syncSaveLocked`.
type private AutoFetchWalk = { Saved: SyncSettings; Sent: SyncPending option; Days: int }

[<Tests>]
let autoFetchSaveWalkTests =
    let open' = { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 120 }
    let calls = ref 0
    // Was der Port zuletzt bekam: das Orakel vergleicht es bei jedem erwarteten Aufruf mit dem Stand, den es selbst
    // als gesendet führt.
    let lastSent : SyncSettings option ref = ref None
    let ports : Components.Settings.State.SettingsPorts =
        { TestComdirectConnection = fun () -> failtest "kein Verbindungstest"
          ConfirmComdirectTan = fun () -> failtest "keine TAN"
          SaveComdirectCredentials = fun _ -> failtest "keine Zugangsdaten"
          SaveSyncSettings = fun sent -> calls.Value <- calls.Value + 1; lastSent.Value <- Some sent; async { return Ok () }
          DisconnectBank = fun () -> failtest "kein Trennen"
          GetSettings = fun () -> failtest "kein Neulesen"
          // Gelesene Einstellungen laden die Konten der Karte „Konten“ (ynab-sync-km6rx); die Antwort bleibt aus.
          GetBudgetAccounts = fun () -> Async.FromContinuations(fun _ -> ())
          SaveIngCredentials = fun _ -> failtest "keine ING-Zugangsdaten"
          TestIngConnection = fun () -> failtest "kein ING-Test"
          SaveIngImportAccounts = fun _ -> failtest "keine ING-Konten"
          Persons = Components.Settings.Persons.livePorts
          Users = Components.Settings.Users.livePorts
          Notifications = Components.Settings.Notifications.livePorts }
    let update msg model = Components.Settings.State.updateWith ports msg model
    let start =
        let model, _ = Components.Settings.State.init ()
        let view : AppSettingsView = { Comdirect = None; DefaultAccountId = None; QuickAddAccountId = None; Sync = open'; Ing = None }
        let loaded, _, _ = update (Components.Settings.Types.SettingsLoaded (Ok view)) model
        loaded
    let rejection = Components.Settings.Types.SaveFailure.Refused (SettingsError.DatabaseError ("validation", "Intervall muss zwischen 60 und 1440 Minuten liegen"))
    /// Alle Ereignisse in diesem Zustand mit dem Stand danach. `bool` sagt, ob ein Aufruf erwartet wird.
    let events (walk: AutoFetchWalk) : (string * Components.Settings.Types.Msg * AutoFetchWalk * bool) list =
        let idle = walk.Sent.IsNone
        let sending change = if idle then { walk with Sent = Some (AutoFetchSent (change walk.Saved)) } else walk
        [ for enabled in [ true; false ] do
              $"Schalter {enabled}",
              Components.Settings.Types.SetAutoFetchEnabled enabled,
              sending (fun saved -> { saved with AutoFetchEnabled = enabled }),
              idle
          for minutes in [ 120; 480 ] do
              $"Intervall {minutes}",
              Components.Settings.Types.SetAutoFetchInterval minutes,
              sending (fun saved -> { saved with AutoFetchIntervalMinutes = minutes }),
              idle
          for days in [ 14; 30 ] do
              $"Tage {days}", Components.Settings.Types.UpdateSyncDaysInput days, { walk with Days = days }, false
          "Sync speichern",
          Components.Settings.Types.SaveSyncSettings,
          (if idle then { walk with Sent = Some (DaysSent { walk.Saved with DaysToFetch = walk.Days }) } else walk),
          idle
          match walk.Sent with
          | Some (AutoFetchSent sent) ->
              "Gespeichert", Components.Settings.Types.AutoFetchSaved (sent, Ok ()), { walk with Saved = sent; Sent = None }, false
              "Abgelehnt", Components.Settings.Types.AutoFetchSaved (sent, Error rejection), { walk with Sent = None }, false
          | Some (DaysSent sent) ->
              // Der Server speichert alle drei Werte; Schalter und Intervall waren wie gespeichert.
              "Tage gespeichert", Components.Settings.Types.SyncSettingsSaved (sent, Ok ()), { walk with Saved = sent; Sent = None }, false
              "Tage abgelehnt", Components.Settings.Types.SyncSettingsSaved (sent, Error rejection), { walk with Sent = None }, false
              "Tage ohne Antwort",
              Components.Settings.Types.SyncSettingsSaved (sent, Error (Components.Settings.Types.SaveFailure.AnswerMissing "Http error (0)")),
              { walk with Sent = None },
              false
          | None -> () ]
    let check (path: string list) (model: Components.Settings.Types.Model) (walk: AutoFetchWalk) =
        let where = String.concat " > " (List.rev path)
        Expect.equal model.SyncSave.IsSome walk.Sent.IsSome $"speichert: {where}"
        Expect.equal (Components.Settings.Types.syncSaveLocked model) walk.Sent.IsSome $"Knopf gesperrt: {where}"
        let daysSaving = match walk.Sent with Some (DaysSent _) -> true | _ -> false
        Expect.equal (Components.Settings.Types.syncDaysSaving model) daysSaving $"Spinner in „Einstellungen speichern“: {where}"
        let shown = match walk.Sent with Some (AutoFetchSent sent) -> sent | _ -> walk.Saved
        Expect.equal (model.AutoFetchEnabledInput, model.AutoFetchIntervalInput) (shown.AutoFetchEnabled, shown.AutoFetchIntervalMinutes) $"Eingabe: {where}"
        Expect.equal model.SyncDaysInput walk.Days $"Tage: {where}"
        match model.Settings with
        | Success settings -> Expect.equal settings.Sync walk.Saved $"gespeicherter Stand: {where}"
        | other -> failtestf "geladen erwartet: %A (%s)" other where
    let rec walkFrom (depth: int) (path: string list) (model: Components.Settings.Types.Model) (walk: AutoFetchWalk) : int =
        if depth = 0 then 0
        else
            events walk
            |> List.sumBy (fun (name, msg, after, callExpected) ->
                let path' = name :: path
                let before = calls.Value
                let next, _, _ = update msg model
                let where = String.concat " > " (List.rev path')
                Expect.equal (calls.Value - before) (if callExpected then 1 else 0) $"Aufruf: {where}"
                if callExpected then
                    let expected =
                        match after.Sent with
                        | Some (AutoFetchSent sent)
                        | Some (DaysSent sent) -> Some sent
                        | None -> None
                    Expect.equal lastSent.Value expected $"gesendet: {where}"
                check path' next after
                1 + walkFrom (depth - 1) path' next after)
    testList "Einstellungen: Speichern von automatisch abrufen in jeder Reihenfolge" [
        test "Schalter, Intervall, Tage, Speichern der Karte und alle Antworten halten Sperre und gespeicherten Stand" {
            let initial = { Saved = open'; Sent = None; Days = 14 }
            check [] start initial
            let steps = walkFrom 5 [] start initial
            Expect.isGreaterThan steps 10000 "die Aufzählung erreicht genug Reihenfolgen"
        }
    ]
