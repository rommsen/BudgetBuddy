module RetryTests

// infrastructure-y6atr: Lesende Start-Abfragen wiederholen sich bei einem Netzwerkfehler.
// Verhindert den Befund vom 2026-10-24 (Firefox, "Http error (0)" nach einem Deploy): Der
// Browser brach die Verbindung ab, obwohl der Server mit 200 geantwortet hatte, und die
// Seite blieb nach einem einzigen Abbruch dauerhaft im Fehlerzustand.
// Der Helfer ist generisch über Async; Einordnung und Pause sind Parameter, die Tests
// laufen ohne echte Wartezeit.

open System.IO
open System.Text.RegularExpressions
open Expecto
open Fable.Remoting.Client
open Client

let private networkError = exn "Http error (0)"
let private serverError = exn "Http error (500)"

let private isNetwork (ex: exn) = obj.ReferenceEquals(ex, networkError)

/// Fake-Abfrage: scheitert die ersten `failures` Male, liefert danach `value`.
let private flaky (failures: int) (value: 'a) =
    let calls = ref 0
    let run () = async {
        calls.Value <- calls.Value + 1
        if calls.Value <= failures then return raise networkError
        else return value
    }
    calls, run

/// Liefert Ergebnis und die aufgezeichneten Pausen (je Aufruf eigene Liste, die Tests laufen parallel).
let private runRetryWithPauses isRetryable run =
    let pauses = ResizeArray<int>()
    let sleep (ms: int) = async { pauses.Add ms }
    let result = Retry.withRetry isRetryable [ 10; 20 ] sleep run |> Async.RunSynchronously
    result, List.ofSeq pauses

let private runRetry isRetryable run = runRetryWithPauses isRetryable run |> fst

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private readClient (relative: string) =
    File.ReadAllText(Path.Combine(repoRoot, "src", "Client", relative))

/// Quelltext ohne Kommentare, damit ein auskommentierter Aufruf nicht als Beleg zählt.
let private withoutComments (source: string) =
    Regex.Replace(Regex.Replace(source, @"\(\*[\s\S]*?\*\)", " "), @"//[^\n]*", " ")

/// Namen aller Abfragen, die im Quelltext über `Retry.reading` laufen, auch teilweise angewendet.
let private wrappedCalls (source: string) =
    Regex.Matches(withoutComments source, @"Retry\.reading\s+\(?Api\.\w+\.(\w+)")
    |> Seq.map (fun m -> m.Groups[1].Value)
    |> List.ofSeq

[<Tests>]
let tests =
    testList "Retry (infrastructure-y6atr)" [
        test "zwei Netzwerkfehler, dritter Versuch liefert: dessen Ergebnis kommt zurück" {
            let calls, run = flaky 2 "ok"
            let result, pauses = runRetryWithPauses isNetwork run
            Expect.equal result "ok" "Ergebnis des dritten Versuchs"
            Expect.equal calls.Value 3 "drei Aufrufe"
            Expect.equal pauses [ 10; 20 ] "Pausen aus dem Parameter, nacheinander"
        }

        test "alle drei Versuche scheitern: Fehler des letzten Versuchs unverändert" {
            let calls = ref 0
            let run () = async {
                calls.Value <- calls.Value + 1
                return raise (exn $"Versuch {calls.Value}")
            }
            let thrown =
                try runRetry (fun _ -> true) run |> ignore; ""
                with e -> e.Message
            Expect.equal calls.Value 3 "höchstens zwei Wiederholungen"
            Expect.equal thrown "Versuch 3" "Meldung stammt vom letzten Versuch"
        }

        test "Fehler ohne Netzwerkeinordnung wird nicht wiederholt" {
            let calls = ref 0
            let run () = async {
                calls.Value <- calls.Value + 1
                return raise serverError
            }
            Expect.throws (fun () -> runRetryWithPauses isNetwork run |> ignore) "wirft sofort"
            Expect.equal calls.Value 1 "genau ein Aufruf"
        }

        test "fachliches Error-Ergebnis wird nicht wiederholt" {
            let calls = ref 0
            let run () = async {
                calls.Value <- calls.Value + 1
                return (Error "Budget unbekannt" : Result<int, string>)
            }
            let result = runRetry (fun _ -> true) run
            Expect.equal result (Error "Budget unbekannt") "Ergebnis unverändert"
            Expect.equal calls.Value 1 "genau ein Aufruf"
        }

        test "Ok-Ergebnis wird nicht wiederholt" {
            let calls, run = flaky 0 (Ok 5 : Result<int, string>)
            let result = runRetry (fun _ -> true) run
            Expect.equal result (Ok 5) "Ergebnis unverändert"
            Expect.equal calls.Value 1 "genau ein Aufruf"
        }

        test "Standardpausen summieren sich auf höchstens 2 Sekunden, höchstens zwei Wiederholungen" {
            Expect.isLessThanOrEqual (List.sum Retry.defaultDelaysMs) 2000 "Summe"
            Expect.equal (List.length Retry.defaultDelaysMs) 2 "zwei Pausen"
        }

        test "isNetworkError erkennt Status 0, nicht aber 500 oder fremde Ausnahmen" {
            let mk status =
                ProxyRequestException({ StatusCode = status; ResponseBody = "" }, "x", "") :> exn
            Expect.isTrue (Retry.isNetworkError (mk 0)) "Status 0"
            Expect.isFalse (Retry.isNetworkError (mk 500)) "Status 500"
            Expect.isFalse (Retry.isNetworkError (mk 404)) "Status 404"
            Expect.isFalse (Retry.isNetworkError (exn "anders")) "andere Ausnahme"
        }

        // infrastructure-r3tw7: Verhindert den Befund vom 2026-10-31 (Fehlerseite im Kassenbuch
        // nach einem Verbindungsabbruch, die Buchungsliste war nicht geschützt). Der
        // Fable.Remoting-Proxy läuft unter .NET nicht, deshalb hält der Test das Inventar je
        // Datei im Quelltext fest. Die Listen sind vollständig: fehlt `Retry.reading` an einer
        // Aufrufstelle oder kommt ein Schreibaufruf dazu, weicht die Datei ab. Das Inventar ist die
        // einzige Absicherung der Aufrufstellen, ein Browser-Wächter je Aufrufstelle besteht nicht
        // (infrastructure-h4q8v).
        test "die Inventare der lesenden Abfragen laufen über den Helfer, kein Schreibaufruf" {
            // Gegenbeweis: der Abgleich erkennt beide Schreibweisen und lässt rohe Aufrufe aus.
            Expect.equal (wrappedCalls "(Retry.reading\n  Api.ledger.a)") [ "a" ] "direkt umhüllt"
            Expect.equal (wrappedCalls "(Retry.reading (Api.ledger.b payee))") [ "b" ] "teilweise angewendet"
            Expect.equal (wrappedCalls "Cmd.OfAsync.either Api.ledger.c") [] "ungeschützt zählt nicht"
            Expect.equal (wrappedCalls "(* Retry.reading Api.ledger.d *) Api.ledger.d") [] "Blockkommentar zählt nicht"
            Expect.equal (wrappedCalls "// Retry.reading Api.ledger.e\nApi.ledger.e") [] "Zeilenkommentar zählt nicht"

            let inventory =
                [ "Components/Settings/State.fs", [ "getSettings" ]
                  // categorization-n3sxw: der Muster-Test liest nur, wie an den anderen lesenden Stellen (Entscheidung aus
                  // categorization-h2w8k).
                  // categorization-enp54: die Zeile „Greift auf diese Buchung“ liest ebenso nur.
                  // categorization-k57rh: Vorrang und Treffer liest die Seite mit den Regeln.
                  "Components/Rules/State.fs", [ "getAllRules"; "getRulePrecedences"; "getRuleHits"; "testRule"; "testRuleOnEntry" ]
                  // ledger-r8h19: beide Kategorien-Abrufe (Regeln, Kassenbuch) laufen über den Port
                  // `GetCategories`, umhüllt einmal in `livePorts`.
                  // ledger-ea70s: mit Quick Add entfielen dessen Vorlagen und Kategorien im Root.
                  "State.fs", [ "getCategories" ]
                  "Components/Ledger/State.fs",
                  [ "getLedgerAccounts"; "getLedgerAccounts"
                    "getLedgerAccountBalances"
                    // ledger-j7ke3: der Bankvergleich lädt mit den Kontoständen.
                    "getBankComparison"
                    // ledger-qj7tk: die Depot-Ansichten der Wertpapierkonten laden mit dem Bankvergleich.
                    "getDepotAccountView"
                    // ledger-rd7gb: Monatssummen und Abrufläufe der Übersicht im Panel laden mit den Kontoständen.
                    "getLedgerMonthFlow"; "getSyncHistory"
                    "getLedgerEntriesPage"; "getLedgerEntriesPage"; "getLedgerEntriesPage"
                    "getEntryHistory"; "getPayeeCategorySuggestions"
                    // ledger-fxt09: die Payees des ganzen Kassenbuchs für die Payee-Auswahl.
                    "getLedgerPayeeSuggestions"
                    // ledger-pz028: das Quick-Add-Konto kommt aus den Settings des Root, kein eigenes getSettings.
                    "getLedgerEntry"; "getLedgerEntry"
                    // ledger-pjqs6, ledger-fb961: die Sicht „Übertragsziele“ für Detail, „Neue Buchung“ und Split-Editor.
                    "getTransferTargets"
                    // ledger-at63w: Vorbelegung und Kategorie zum Payee beim Erfassen.
                    "getLedgerBookingDefaults"; "getBookingCategoryForPayee"
                    // ledger-v6s7c: Schlange, Neulesen der Karte, Vorschläge und Treffer des Durchgehens.
                    "getReviewQueue"; "getLedgerEntry"; "getPayeeCategorySuggestions"; "getLedgerEntry"
                    // ledger-g6jy5: die Schlange von „Fragen an dich“; ledger-fkbqw: neue Fragen beim Tipp auf eine Nachricht.
                    "getOpenQuestionEntries"; "getOpenQuestionEntries"
                    // ledger-hg5m5: das Urteil „passt schon“ für das Regel-Angebot.
                    "ruleVerdictFor"
                    // categorization-gkrpn: Konflikte mit der Schlange, der Vorrang von vor einer Wahl.
                    "getRuleConflicts"; "getRulePrecedences" ]
                  // ledger-xk67j: der Report „Vermögen“ liest nur.
                  "Components/Reports/WealthState.fs", [ "getWealth" ]
                  // budgeting-s0shb: der Report „Ausgabenentwicklung“ liest nur.
                  "Components/Reports/TrendState.fs", [ "getSpendingTrendReport" ]
                  // banking-import-d0fey: das Sheet „Abrufen“ liest nur die Sitzung.
                  "Components/Fetch/State.fs", [ "getCurrentSession" ]
                  "Components/Budget/State.fs",
                  [ "getBudgetFrame"; "getBudgetFrame"; "getBudgetMonth"; "previewTargets"; "getCategoryMonthEntries"; "getCategoryHistory"; "getRecentMoveCategories"; "getBudgetHistory"; "getTargetCheck"
                    // budgeting-m3x7f: das Feld Targets prüfen der Leiste liest dieselben Rohdaten.
                    "getTargetCheck" ] ]
            for file, expected in inventory do
                Expect.equal
                    (List.sort (wrappedCalls (readClient file)))
                    (List.sort expected)
                    $"{file}: genau diese, kein Schreibaufruf"
        }
    ]

// budgeting-qm5x9, ADR 0084 Punkt 8: Budget-Entscheidungen tragen eine Befehls-Id und dürfen nach Status 0
// einmal wiederholt werden. Die Pause ist injiziert, die Tests warten nicht.
let private proxyError (status: int) : exn =
    ProxyRequestException({ StatusCode = status; ResponseBody = "" }, "x", "") :> exn

/// Scheitert bei jedem Aufruf mit `error` und zählt die Aufrufe samt Argument.
let private failingWith (error: exn) =
    let seen = ResizeArray<System.Guid>()
    let call (id: System.Guid) : Async<int> = async {
        seen.Add id
        return raise error
    }
    seen, call

let private noSleep (_: int) = async { return () }

[<Tests>]
let writingTests =
    testList "Schreibende Aufrufe mit Befehls-Id" [
        test "Nach Status 0 wiederholt Retry.commandWith genau einmal" {
            let seen, call = failingWith (proxyError 0)
            Expect.throws (fun () -> Retry.commandWith noSleep System.Guid.NewGuid call |> Async.RunSynchronously |> ignore) "der zweite Fehler kommt durch"
            Expect.equal seen.Count 2 "zwei Versuche"
        }
        test "Nach einem anderen Fehler wiederholt Retry.commandWith nie" {
            for error in [ proxyError 500; exn "anders" ] do
                let seen, call = failingWith error
                Expect.throws (fun () -> Retry.commandWith noSleep System.Guid.NewGuid call |> Async.RunSynchronously |> ignore) "wirft sofort"
                Expect.equal seen.Count 1 $"ein Versuch bei {error.Message}"
        }
        test "Beide Versuche einer Absicht tragen dieselbe Id, zwei Absichten zwei Ids aus der Quelle" {
            let ids = [ System.Guid.NewGuid(); System.Guid.NewGuid() ]
            let source = System.Collections.Generic.Queue<System.Guid>(ids)
            let newId () = source.Dequeue()
            let seen, call = failingWith (proxyError 0)
            for _ in 1..2 do
                try Retry.commandWith noSleep newId call |> Async.RunSynchronously |> ignore with _ -> ()
            Expect.equal (List.ofSeq seen) [ ids[0]; ids[0]; ids[1]; ids[1] ] "je Absicht eine Id, zweimal verwendet"
        }
    ]

// infrastructure-wk8wp. Bug: Ohne Verbindung stand auf jeder Seite „Http error (0) from server occured while making request
// to …“, bei Status 500 derselbe englische Satz statt des Satzes mit Kennung aus dem Rumpf.
let private lostCall (status: int) (body: string) : exn =
    ProxyRequestException(
        { StatusCode = status; ResponseBody = body },
        $"Http error ({status}) from server occured while making request to /api/X/y",
        body)
    :> exn

let private serverSentence = "Interner Fehler im Server (Kennung 1a2b3c4d), Details stehen im Server-Log."

[<Tests>]
let failureTextTests =
    testList "Der Grund eines gescheiterten Aufrufs auf Deutsch" [
        for case, ex, expected in
            [ "ohne Verbindung", lostCall 0 "", "keine Verbindung zum Server"
              "der Satz mit Kennung aus dem Rumpf eines 500", lostCall 500 $"""{{"error":"{serverSentence}","ignored":false,"handled":true}}""", serverSentence
              "502 vom Proxy mit HTML", lostCall 502 "<html>Bad Gateway</html>", "Der Server antwortet mit Fehler 502"
              "500 ohne Rumpf", lostCall 500 "", "Der Server antwortet mit Fehler 500"
              "Rumpf ohne Satz", lostCall 500 """{"error":{"code":1}}""", "Der Server antwortet mit Fehler 500"
              "Rumpf mit leerem Satz", lostCall 500 """{"error":" "}""", "Der Server antwortet mit Fehler 500"
              "eine Liste als Rumpf", lostCall 404 "[]", "Der Server antwortet mit Fehler 404"
              "jede andere Ausnahme, etwa eine nicht lesbare Antwort", exn "Cannot convert {} to Option", "Die Antwort des Servers ließ sich nicht lesen. BB neu laden." ] do
            test case { Expect.equal (Retry.failureText ex) expected "Grund" }

        test "Allein stehend beginnt der Grund groß" {
            let start = Client.DesignSystem.ErrorDisplay.sentenceStart
            Expect.equal (start (Retry.failureText (lostCall 0 ""))) "Keine Verbindung zum Server" "Satzanfang"
            Expect.equal (start "") "" "leer"
            Expect.equal
                (Client.DesignSystem.CategoryPicker.noticeFor (Client.DesignSystem.CategoryPicker.PickerFailed (Some "keine Verbindung zum Server")) [])
                (Some (Client.DesignSystem.CategoryPicker.FailedNotice "Keine Verbindung zum Server"))
                "Hinweis statt der Kategorien"
        }

        // Je Satzbau, der selbst einen Punkt anhängt, der ganze Satz mit jedem Grund: kein doppelter Punkt.
        test "Sätze, die nach dem Grund weitergehen, haben genau einen Punkt" {
            let unreadable = Retry.failureText (exn "x")
            let offline = Retry.failureText (lostCall 0 "")
            let tails : (string * (string -> string) * (string -> string)) list =
                [ let after (head: string) (tail: string) = fun (reason: string) -> $"{head}{reason}.{tail}"
                  "Pause", Components.Budget.Pause.pauseCallLostText true, after "Ob die Pause gespeichert ist, ist unklar: " " Der Stand wird gleich neu gelesen."
                  "Pause ohne Neulesen", Components.Budget.Pause.pauseCallLostText false, after "Ob die Pause gespeichert ist, ist unklar: " ""
                  "Target", Components.Budget.TargetFormCore.targetCallLostText true, after "Ob das Target gespeichert ist, ist unklar: " " Der Stand wird gleich neu gelesen."
                  "Aufheben", Components.Budget.TargetsPause.previewLiftLostText true, after "Ob die Pause aufgehoben ist, ist unklar: " " Der Stand wird gleich neu gelesen."
                  "Ausblenden",
                  (fun reason ->
                      match Components.Budget.State.update (Components.Budget.Types.MonthStartHideLost reason) (Components.Budget.Types.init ()) with
                      | _, _, Components.Budget.Types.ShowToast (text, _) -> text
                      | _, _, other -> failtest $"Meldung erwartet, kam {other}"),
                  after "Ob das Ausblenden gespeichert ist, ist unklar: " ""
                  "Kategorien und Pins", Components.Budget.Categories.notSavedText << Components.Budget.Categories.SaveLost, after "Ob gespeichert wurde, ist unklar: " " Der Stand wird gleich neu gelesen."
                  "Vorschau", Components.Budget.TargetsPause.previewPauseFailureText << Some, after "Nicht pausiert: " ""
                  "Zuweisen",
                  (fun reason ->
                      match Components.Budget.Moves.applyAssignCallLost reason (Components.Budget.Types.init ()) with
                      | _, Components.Budget.Types.ShowLine line, _ -> line.Text
                      | other -> failtest $"Zeile erwartet, kam {other}"),
                  after "Ob zugewiesen wurde, ist unklar: " " Der Stand wird gleich neu gelesen."
                  "Verschieben",
                  (fun reason ->
                      match Components.Budget.Moves.applyMoveCallLost reason (Components.Budget.Types.init ()) with
                      | _, Components.Budget.Types.ShowLine line -> line.Text
                      | other -> failtest $"Zeile erwartet, kam {other}"),
                  after "Ob verschoben wurde, ist unklar: " " Der Stand wird gleich neu gelesen."
                  "Abruf", Components.Fetch.State.interruptedStartMessage, after "Der Abruf brach ab: " " Bitte neu abrufen."
                  "Abruf nach der Frist",
                  Components.Fetch.State.interruptedStartTimeoutMessage,
                  after "Der Abruf brach ab: " $" Der Server hat auch nach {Components.Fetch.Types.interruptedStartLimitMinutes} Minuten kein Ergebnis. Bitte neu abrufen."
                  "Stand vor dem Abruf",
                  Components.Fetch.State.sessionReadFailedMessage,
                  after "Der Stand des Abrufs ließ sich nicht lesen: " " Es wurde nichts abgerufen. Bitte neu abrufen."
                  "Stand des laufenden Abrufs",
                  Components.Fetch.State.runningSessionReadFailedMessage,
                  after "Der Stand des laufenden Abrufs ließ sich nicht lesen: " " Öffne „Abrufen“ gleich noch einmal." ]
            for name, sentence, expected in tails do
                Expect.equal (sentence offline) (expected "keine Verbindung zum Server") $"{name}, ohne Verbindung"
                Expect.equal (sentence unreadable) (expected "Die Antwort des Servers ließ sich nicht lesen. BB neu laden") $"{name}, nicht lesbar"
        }
    ]
