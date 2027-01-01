module Tests.FetchSheetTests

// Das Sheet „Abrufen“ (banking-import-d0fey, ADR 0093): der Ergebnissatz als reine Funktion, die Zustände
// durch das echte `update` mit Ports als Funktionswerten (Doktrin Punkt 1). Die Reihenfolgen von Start,
// Lesen, TAN und Abbruch zählt SyncStartOrderTests auf.

open Expecto
open Shared.Domain
open Types
open Components.Fetch.Types
open Components.Fetch.State

let private sessionWith (id: string) (status: SyncSessionStatus) (counts: FetchCounts) : SyncSession =
    { Id = SyncSessionId (System.Guid.Parse id)
      StartedAt = System.DateTime(2026, 11, 11)
      CompletedAt = None
      Status = status
      Trigger = Manual
      Counts = counts
      Banks = [ { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ] }

let private before = sessionWith "00000000-0000-4000-8000-0000000000b1" Completed emptyFetchCounts
let private booked = sessionWith "00000000-0000-4000-8000-0000000000b2" Completed { emptyFetchCounts with NewEntries = 2; WithoutCategory = 2 }
let private waitingTan = sessionWith "00000000-0000-4000-8000-0000000000b2" AwaitingTan emptyFetchCounts

/// So kommt eine abgelaufene Push-TAN beim Client an: als `ComdirectAuthFailed` mit der Meldung des Servers.
let private tanExpired =
    SyncError.ComdirectAuthFailed (Server.BankPort.comdirectErrorToString ComdirectError.TanChallengeExpired)

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

type private Calls = { mutable Reads: int; mutable Starts: int; mutable Confirms: int; mutable Cancels: int }

let private portsWith (calls: Calls) : FetchPorts =
    { GetCurrentSession = fun () -> calls.Reads <- calls.Reads + 1; never
      StartSync = fun () -> calls.Starts <- calls.Starts + 1; never
      ConfirmTan = fun _ -> calls.Confirms <- calls.Confirms + 1; never
      CancelSync = fun _ -> calls.Cancels <- calls.Cancels + 1; never }

let private newCalls () = { Reads = 0; Starts = 0; Confirms = 0; Cancels = 0 }

/// Schickt Nachrichten nacheinander durch `updateWith` und liefert Modell und letzte äußere Nachricht.
let private steps (calls: Calls) (model: Model) (messages: Msg list) : Model * ExternalMsg =
    messages
    |> List.fold (fun (m, _) msg -> let m', _, ext = updateWith (portsWith calls) msg m in m', ext) (model, NoOp)

/// „Abrufen“ ohne laufende Sitzung: Lesen, Antwort, Start.
let private startedFrom (calls: Calls) (server: SyncSession option) : Model =
    let opened, _ = steps calls init [ Opened ]
    let model, _ = steps calls opened [ SessionReadAnswered (opened.SessionReadVersion, Ok server) ]
    model

/// Ein Lauf endet mit einem Fehler (`failure`), das Sheet liest danach die Sitzung und bekommt `session`. Die äußere
/// Nachricht ist die der Fehlerantwort.
let private endedWith (calls: Calls) (session: SyncSession option) (failure: Msg) (model: Model) : Model * ExternalMsg =
    let reading, ext = steps calls model [ failure ]
    let ended, _ = steps calls reading [ SessionReadAnswered (reading.SessionReadVersion, Ok session) ]
    ended, ext

/// Die gescheiterte Sitzung `id` mit den Ergebnissen ihrer Banken.
let private failedSession (message: string) (banks: BankFetch list) : SyncSession =
    { waitingTan with Status = Failed message; Banks = banks }

[<Tests>]
let resultTests =
    testList "Abrufen: der Ergebnissatz" [

        testCase "der Kopf nennt die neuen Buchungen in Einzahl und Mehrzahl, ohne neue Nichts Neues" <| fun () ->
            Expect.equal (resultTitle [] emptyFetchCounts) "Nichts Neues" "0"
            Expect.equal (resultTitle [] { emptyFetchCounts with NewEntries = 1 }) "1 neue Buchung" "Einzahl"
            Expect.equal (resultTitle [] { emptyFetchCounts with NewEntries = 6 }) "6 neue Buchungen" "Mehrzahl"

        testCase "ohne neue Buchung steht der Satz des Prototyps da" <| fun () ->
            Expect.equal (resultSentence [] emptyFetchCounts) "Seit dem letzten Abruf gibt es keine neuen Umsätze." "nichts"
            Expect.equal
                (resultSentence [] { emptyFetchCounts with SafeDuplicatesSkipped = 4 })
                "Seit dem letzten Abruf gibt es keine neuen Umsätze."
                "sichere Duplikate allein sind nichts Neues"

        // Review-Fund zu banking-import-d0fey: ohne neue Buchung stand der feste Satz da, auch wenn Umsätze mit
        // Datum in der Zukunft noch folgen.
        testCase "ohne neue Buchung, aber mit Umsätzen in der Zukunft, nennt der Satz sie statt des festen Satzes" <| fun () ->
            Expect.equal
                (resultSentence [] { emptyFetchCounts with FutureDated = 1 })
                "1 mit Datum in der Zukunft folgt beim nächsten Abruf."
                "einer"
            Expect.equal
                (resultSentence [] { emptyFetchCounts with SafeDuplicatesSkipped = 1; FutureDated = 3 })
                "3 mit Datum in der Zukunft folgen beim nächsten Abruf."
                "mehrere"

        testCase "der Satz des Prototyps mit Regel, ohne Kategorie, sicheren Duplikaten und einem unsicheren" <| fun () ->
            Expect.equal
                (resultSentence [] { emptyFetchCounts with NewEntries = 6; ByRule = 2; WithoutCategory = 3; SafeDuplicatesSkipped = 2; Held = 1 })
                "2 per Regel kategorisiert, 3 ohne Kategorie. 2 sichere Duplikate übersprungen, 1 vielleicht doppelt, wartet auf dich."
                "Prototyp"

        for name, counts, expected in
            [ "nur per Regel", { emptyFetchCounts with NewEntries = 3; ByRule = 3 }, "3 per Regel kategorisiert."
              "nur ohne Kategorie", { emptyFetchCounts with NewEntries = 1; WithoutCategory = 1 }, "1 ohne Kategorie."
              "aus Bestellnummer", { emptyFetchCounts with NewEntries = 2; ByRule = 1; ByOrderId = 1 }, "1 per Regel kategorisiert, 1 aus Bestellnummer."
              "ein sicheres Duplikat", { emptyFetchCounts with NewEntries = 1; ByRule = 1; SafeDuplicatesSkipped = 1 }, "1 per Regel kategorisiert. 1 sicheres Duplikat übersprungen."
              "zwei unsichere", { emptyFetchCounts with NewEntries = 2; WithoutCategory = 2; Held = 2 }, "2 ohne Kategorie. 2 vielleicht doppelt, warten auf dich."
              "nur unsichere ohne sichere", { emptyFetchCounts with NewEntries = 1; WithoutCategory = 1; Held = 1 }, "1 ohne Kategorie. 1 vielleicht doppelt, wartet auf dich."
              // Review-Fund zu banking-import-d0fey: Umsätze nach dem Berliner Tag fielen still aus dem Ergebnis.
              "einer mit Datum in der Zukunft", { emptyFetchCounts with NewEntries = 1; WithoutCategory = 1; FutureDated = 1 }, "1 ohne Kategorie. 1 mit Datum in der Zukunft folgt beim nächsten Abruf."
              "zwei mit Datum in der Zukunft", { emptyFetchCounts with NewEntries = 1; ByRule = 1; FutureDated = 2 }, "1 per Regel kategorisiert. 2 mit Datum in der Zukunft folgen beim nächsten Abruf." ] do
            testCase $"Teile mit 0 entfallen ({name})" <| fun () ->
                Expect.equal (resultSentence [] counts) expected name

        // banking-import-zm271 (Bestandsreview G4, Entscheidung Roman 2026-12-12): bei gescheiterter ING behauptete der
        // Satz „Seit dem letzten Abruf gibt es keine neuen Umsätze.“ für beide Banken, obwohl die ING nicht abgerufen war.
        testCase "ING nicht abgerufen, Comdirect ohne Neues: Nichts Neues, der Satz nennt nur Comdirect" <| fun () ->
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked "Die ING hat die Anmeldung abgelehnt.") }
                  { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, None) } ]
            Expect.equal (resultTitle banks emptyFetchCounts) "Nichts Neues" "Kopf"
            Expect.equal (resultSentence banks emptyFetchCounts) "Von Comdirect gibt es keine neuen Umsätze." "nur die gelaufene Bank"
            let rejected =
                [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some "abgelehnt") }
                  { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, None) } ]
            Expect.equal (resultSentence rejected emptyFetchCounts) "Von Comdirect gibt es keine neuen Umsätze." "Ablehnung im Lauf"

        testCase "lief keine Bank (gescheitert oder übersprungen), heißt der Kopf Nichts abgerufen, ohne Satz" <| fun () ->
            for banks in
                [ [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some "abgelehnt") }
                    { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, Some "Comdirect antwortet nicht.") } ]
                  [ { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked "gesperrt") }
                    { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotConnected } ] ] do
                Expect.equal (resultTitle banks emptyFetchCounts) "Nichts abgerufen" $"Kopf: %A{banks}"
                Expect.equal (resultSentence banks emptyFetchCounts) "" $"kein Satz: %A{banks}"

        testCase "ohne Bank mit Problem bleiben Kopf und Satz wie bisher" <| fun () ->
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, None) }
                  { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotSetUp } ]
            Expect.equal (resultTitle banks emptyFetchCounts) "Nichts Neues" "Kopf"
            Expect.equal (resultSentence banks emptyFetchCounts) "Seit dem letzten Abruf gibt es keine neuen Umsätze." "Satz"

        testCase "bei gescheiterter ING geht der Satz zu Umsätzen in der Zukunft vor" <| fun () ->
            let counts = { emptyFetchCounts with FutureDated = 2 }
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some "abgelehnt") }
                  { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ]
            Expect.equal (resultTitle banks counts) "Nichts Neues" "Kopf"
            Expect.equal (resultSentence banks counts) "2 mit Datum in der Zukunft folgen beim nächsten Abruf." "Zukunft vor"

        // banking-import-nqgt0: Consors ist keine buchende Bank. Jede Kombination der drei Banken ohne neue Buchung gegen ein
        // Orakel, das nur aus den Ergebnissen rechnet: Kopf und Satz nennen Consors nie und reden nur dann von Umsätzen,
        // wenn eine buchende Bank lief.
        testCase "Kopf und Satz ohne neue Buchung über alle Ergebnisse der drei Banken: Consors zählt nie als Bank mit Umsätzen" <| fun () ->
            let ran = BankRan (emptyFetchCounts, None)
            let failed = BankRan (emptyFetchCounts, Some "Problem")
            let blocked = BankSkipped (LoginBlocked "gesperrt")
            let mutable cases = 0
            for ing in [ BankSkipped NotSetUp; ran; failed; blocked ] do
                for consors in [ BankSkipped NotSetUp; ran; failed; blocked; BankSkipped TanNeeded ] do
                    for comdirect in [ BankSkipped NotSetUp; BankSkipped NotConnected; ran; failed ] do
                        let banks =
                            [ { Bank = ImportBank.Ing; Outcome = ing }
                              { Bank = ImportBank.Consors; Outcome = consors }
                              { Bank = ImportBank.Comdirect; Outcome = comdirect } ]
                        let bookingRan = [ if ing = ran then "ING"
                                           if comdirect = ran then "Comdirect" ]
                        let bookingFailed = ing = failed || ing = blocked || comdirect = failed
                        let consorsStopped = consors = failed || consors = blocked || consors = BankSkipped TanNeeded
                        let title, sentence =
                            match bookingRan with
                            | [] ->
                                // „Nichts abgerufen“ über einem aktuellen Depotbestand widerspräche sich.
                                (if bookingFailed && consors = ran then "Keine Umsätze abgerufen"
                                 elif bookingFailed || consorsStopped then "Nichts abgerufen"
                                 else "Nichts Neues"),
                                (if consors = ran then "Der Depotbestand ist aktuell."
                                 elif bookingFailed || consorsStopped then ""
                                 else "Seit dem letzten Abruf gibt es keine neuen Umsätze.")
                            | names when bookingFailed ->
                                "Nichts Neues", "Von " + String.concat " und " names + " gibt es keine neuen Umsätze."
                            | _ -> "Nichts Neues", "Seit dem letzten Abruf gibt es keine neuen Umsätze."
                        Expect.equal (resultTitle banks emptyFetchCounts) title $"Kopf: %A{banks}"
                        Expect.equal (resultSentence banks emptyFetchCounts) sentence $"Satz: %A{banks}"
                        cases <- cases + 1
            Expect.equal cases 80 "alle Kombinationen"

        // Entscheidung Roman (2026-12-02, Review zu banking-import-t7adz): lehnt die ING ab und gelingt Comdirect, endet der Lauf
        // `Completed`, und die Ablehnung muss im Ergebnis stehen. Seit banking-import-kxjj1 als Zeile je Bank (Skizze ING).
        testCase "ein beendeter Lauf zeigt je Bank aus Banks eine Zeile, die Ablehnung der ING rot unter ihrem Namen" <| fun () ->
            let rejected = "Die ING hat die Anmeldung abgelehnt."
            let counts = { emptyFetchCounts with NewEntries = 1; ByRule = 1 }
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some rejected) }
                  { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ]
            let session = { booked with Counts = counts; Banks = banks }
            let model, _ = steps (newCalls ()) (startedFrom (newCalls ()) None) [ SyncStarted (Ok (Fetched session)) ]
            Expect.equal (sheetScreen model) (DoneScreen (counts, banks)) "Summe und Banken"
            Expect.equal
                (bankLines banks)
                [ { Name = "ING"; Status = "nicht abgerufen"; Tone = BankLineFailed; Note = Some rejected }
                  { Name = "Comdirect"; Status = "1 neu"; Tone = BankLineRan; Note = None } ]
                "ING rot mit dem Satz, Comdirect mit der Zahl"

        testCase "Bankzeilen: ING 3 neu, Comdirect im automatischen Abruf übersprungen, nicht verbunden" <| fun () ->
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankRan ({ emptyFetchCounts with NewEntries = 3 }, None) }
                  { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotConnected } ]
            Expect.equal
                (bankLines banks)
                [ { Name = "ING"; Status = "3 neu"; Tone = BankLineRan; Note = None }
                  { Name = "Comdirect"; Status = "übersprungen"; Tone = BankLineSkipped; Note = Some "nicht verbunden" } ]
                "Skizze"

        testCase "Bankzeilen: nicht eingerichtet grau, Sperre der ING rot wie eine Ablehnung, Teilerfolg mit Zahl und Satz" <| fun () ->
            let blocked = "Die ING hat das Passwort abgelehnt (Code 9942)."
            Expect.equal
                (bankLines [ { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotSetUp } ])
                [ { Name = "Comdirect"; Status = "übersprungen"; Tone = BankLineSkipped; Note = Some "nicht eingerichtet" } ]
                "nicht eingerichtet"
            Expect.equal
                (bankLines [ { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked blocked) } ])
                [ { Name = "ING"; Status = "nicht abgerufen"; Tone = BankLineFailed; Note = Some blocked } ]
                "Sperre: Roman muss handeln"
            Expect.equal
                (bankLines [ { Bank = ImportBank.Ing; Outcome = BankRan ({ emptyFetchCounts with NewEntries = 2 }, Some "Konto 2: weg") } ])
                [ { Name = "ING"; Status = "2 neu"; Tone = BankLinePartial; Note = Some "Konto 2: weg" } ]
                "ein Konto gebucht, eines nicht"

        // banking-import-nqgt0: gelb statt grau, weil Roman etwas tun muss. Die Meldung bei geschlossenem Sheet bleibt grün.
        testCase "Bankzeilen: „TAN nötig“ bei Consors steht gelb mit Satz, die Meldung bei geschlossenem Sheet nennt es nicht" <| fun () ->
            let banks = [ { Bank = ImportBank.Consors; Outcome = BankSkipped TanNeeded } ]
            let lines = bankLines banks
            Expect.equal
                lines
                [ { Name = "Consors"; Status = "TAN nötig"; Tone = BankLineTanNeeded; Note = Some "Die Consorsbank verlangt eine TAN." } ]
                "gelbe Zeile"
            Expect.equal (lines |> List.map (fun line -> resultRowTone line.Tone)) [ Client.DesignSystem.Card.ResultRowTone.Attention ] "gelb"
            Expect.isNone (bankProblemSummary banks) "keine rote Meldung"
            let message = resultMessage emptyFetchCounts (banks @ [ { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, None) } ])
            Expect.equal (message.Tone, message.Action, showsResult message) (FeedbackOk, "Abgerufen", false) "grün ohne „Ansehen“"

        // banking-import-nqgt0: Consors bucht nichts. „0 neu“ behauptete etwas über Umsätze, die BB dort nie holt.
        testCase "Bankzeilen: Consors zeigt „Bestand aktuell“ statt einer Zahl, ein Problem wie jede Bank" <| fun () ->
            let line outcome = bankLines [ { Bank = ImportBank.Consors; Outcome = outcome } ]
            Expect.equal
                (line (BankRan (emptyFetchCounts, None)))
                [ { Name = "Consors"; Status = "Bestand aktuell"; Tone = BankLineRan; Note = None } ]
                "gelaufen"
            Expect.equal
                (line (BankRan (emptyFetchCounts, Some "Die Consorsbank hat keinen Bestand geliefert.")))
                [ { Name = "Consors"; Status = "nicht abgerufen"; Tone = BankLineFailed; Note = Some "Die Consorsbank hat keinen Bestand geliefert." } ]
                "Problem"

        testCase "Bankzeilen: nur eine Bank in Banks, keine Zeile für die andere" <| fun () ->
            let lines = bankLines [ { Bank = ImportBank.Ing; Outcome = BankRan ({ emptyFetchCounts with NewEntries = 3 }, None) } ]
            Expect.equal (lines |> List.map (fun l -> l.Name)) [ "ING" ] "nur ING"
            Expect.isEmpty (bankLines []) "ohne Banken keine Zeile"

        testCase "der Untertitel nennt die eingerichteten Banken, ING zuerst, ohne eingerichtete Bank keinen" <| fun () ->
            let comdirect : ComdirectSettingsView =
                { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = Some "konto" }
            let ing : IngSettingsView =
                { HasUser = true; HasPin = true; LoginBlock = None; SidecarConfigured = true; Depots = []
                  Accounts =
                    [ { Iban = "DE00TEST"; Label = "Girokonto"; Kind = IngGiro
                        YnabAccountId = YnabAccountId (System.Guid.NewGuid()); StartDate = System.DateTime(2026, 12, 1) } ] }
            let settings =
                { Comdirect = Some comdirect; DefaultAccountId = None; QuickAddAccountId = None; Ing = Some ing; Consors = None
                  Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 } }
            Expect.equal (fetchSubtitle (Some settings)) (Some "ING und Comdirect") "beide"
            Expect.equal (fetchSubtitle (Some { settings with Comdirect = None })) (Some "ING") "nur ING"
            Expect.equal (fetchSubtitle (Some { settings with Ing = Some { ing with Accounts = [] } })) (Some "Comdirect") "ING ohne Konto"
            Expect.equal (fetchSubtitle (Some { settings with Ing = Some { ing with SidecarConfigured = false } })) (Some "Comdirect") "ohne FinTS-Dienst"
            Expect.equal
                (fetchSubtitle (Some { settings with Comdirect = Some { comdirect with AccountId = None }; Ing = None }))
                None
                "Comdirect ohne Konto-Id, keine ING"
            Expect.equal (fetchSubtitle None) None "Einstellungen nicht geladen"

        // banking-import-nqgt0: Consors im Untertitel, eingerichtet wie beim Abruf auf dem Server (`consorsIsSetUpWith`). Die ING
        // zählt dort auch mit nur einem Depot (`ingIsSetUpWith`), der Untertitel verlangte ein Importkonto.
        testCase "der Untertitel nennt Consors zwischen ING und Comdirect und die ING auch mit nur einem Depot" <| fun () ->
            let comdirect : ComdirectSettingsView =
                { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = Some "konto" }
            let depot : ChosenDepot = { DepotLabel = "Depot"; DepotKey = "4321"; DepotAccountName = "Consors-Depot" }
            let ing : IngSettingsView =
                { HasUser = true; HasPin = true; LoginBlock = None; SidecarConfigured = true; Depots = [ depot ]; Accounts = [] }
            let consors : ConsorsSettingsView =
                { HasUser = true; HasPin = true; Depot = Some depot; LoginBlock = None; TanNeeded = false; SidecarConfigured = true }
            let settings =
                { Comdirect = Some comdirect; DefaultAccountId = None; QuickAddAccountId = None; Ing = Some ing; Consors = Some consors
                  Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 } }
            let withConsors (changed: ConsorsSettingsView) = { settings with Consors = Some changed }
            for name, changed, expected in
                [ "alle drei", settings, "ING, Consors und Comdirect"
                  "nur ING und Consors", { settings with Comdirect = None }, "ING und Consors"
                  "nur Consors", { settings with Comdirect = None; Ing = None }, "Consors"
                  "Consors und Comdirect", { settings with Ing = None }, "Consors und Comdirect"
                  "TAN nötig: weiter eingerichtet", withConsors { consors with TanNeeded = true }, "ING, Consors und Comdirect"
                  // Der Kopf der Karte ING sagt dann „Gesperrt“, der Abruf von Hand fragt die ING trotzdem.
                  "ING gesperrt: weiter eingerichtet", { settings with Ing = Some { ing with LoginBlock = Some { Kind = LoginRefused; Codes = [ "9800" ]; RejectedAt = System.DateTime(2026, 12, 2) } } }, "ING, Consors und Comdirect"
                  "Consors ohne Kennung", withConsors { consors with HasUser = false }, "ING und Comdirect"
                  "Consors ohne PIN", withConsors { consors with HasPin = false }, "ING und Comdirect"
                  "Consors ohne Depot", withConsors { consors with Depot = None }, "ING und Comdirect"
                  "Consors ohne FinTS-Dienst", withConsors { consors with SidecarConfigured = false }, "ING und Comdirect"
                  "Consors fehlt in der Antwort", { settings with Consors = None }, "ING und Comdirect" ] do
                Expect.equal (fetchSubtitle (Some changed)) (Some expected) name

        // Review-Fund zu banking-import-kxjj1: der Untertitel prüfte nur zwei der neun Bedingungen. Je Zeile fehlt genau ein
        // Feld, die Bank gilt dann als nicht eingerichtet und fällt aus dem Untertitel.
        testCase "der Untertitel lässt eine Bank weg, der ein Feld der Einrichtung fehlt" <| fun () ->
            let comdirect : ComdirectSettingsView =
                { HasClientId = true; HasClientSecret = true; HasUsername = true; HasPassword = true; AccountId = Some "konto" }
            let ing : IngSettingsView =
                { HasUser = true; HasPin = true; LoginBlock = None; SidecarConfigured = true; Depots = []
                  Accounts =
                    [ { Iban = "DE00TEST"; Label = "Girokonto"; Kind = IngGiro
                        YnabAccountId = YnabAccountId (System.Guid.NewGuid()); StartDate = System.DateTime(2026, 12, 1) } ] }
            let settings =
                { Comdirect = Some comdirect; DefaultAccountId = None; QuickAddAccountId = None; Ing = Some ing; Consors = None
                  Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 } }
            let withIng (changed: IngSettingsView) = { settings with Ing = Some changed }
            let withComdirect (changed: ComdirectSettingsView) = { settings with Comdirect = Some changed }
            for name, changed, expected in
                [ "ING ohne Kennung", withIng { ing with HasUser = false }, "Comdirect"
                  "ING ohne PIN", withIng { ing with HasPin = false }, "Comdirect"
                  "ING ohne FinTS-Dienst", withIng { ing with SidecarConfigured = false }, "Comdirect"
                  "ING ohne Importkonto", withIng { ing with Accounts = [] }, "Comdirect"
                  "Comdirect ohne Client-ID", withComdirect { comdirect with HasClientId = false }, "ING"
                  "Comdirect ohne Secret", withComdirect { comdirect with HasClientSecret = false }, "ING"
                  "Comdirect ohne Benutzer", withComdirect { comdirect with HasUsername = false }, "ING"
                  "Comdirect ohne PIN", withComdirect { comdirect with HasPassword = false }, "ING"
                  "Comdirect ohne Konto-Id", withComdirect { comdirect with AccountId = None }, "ING"
                  "Comdirect mit leerer Konto-Id", withComdirect { comdirect with AccountId = Some "  " }, "ING" ] do
                Expect.equal (fetchSubtitle (Some changed)) (Some expected) name

        // Review-Fund zu banking-import-kxjj1: Rot heißt Fehler und Minus (§2). Ein Teilerfolg zeigt die Zahl normal und nur
        // den Satz darunter rot.
        testCase "der Ton der Bankzeile im Ergebnis: nicht abgerufen rot, Teilerfolg nur der Satz rot, übersprungen gedämpft" <| fun () ->
            let tone outcome = bankLines [ { Bank = ImportBank.Ing; Outcome = outcome } ] |> List.map (fun line -> resultRowTone line.Tone)
            Expect.equal (tone (BankRan ({ emptyFetchCounts with NewEntries = 3 }, None))) [ Client.DesignSystem.Card.ResultRowTone.Plain ] "gelaufen"
            Expect.equal (tone (BankRan (emptyFetchCounts, Some "abgelehnt"))) [ Client.DesignSystem.Card.ResultRowTone.Alert ] "Problem"
            Expect.equal (tone (BankSkipped (LoginBlocked "gesperrt"))) [ Client.DesignSystem.Card.ResultRowTone.Alert ] "Sperre"
            Expect.equal
                (tone (BankRan ({ emptyFetchCounts with NewEntries = 2 }, Some "Konto 2: weg")))
                [ Client.DesignSystem.Card.ResultRowTone.Partial ]
                "Teilerfolg"
            Expect.equal (tone (BankSkipped NotSetUp)) [ Client.DesignSystem.Card.ResultRowTone.Muted ] "übersprungen"

        testCase "der Erklärsatz unter der TAN nennt die Tage des Abrufs" <| fun () ->
            Expect.equal
                (tanExplanation 30)
                "Danach ruft BB die Umsätze der letzten 30 Tage ab und gleicht sie mit dem Kassenbuch ab."
                "Tage aus den Einstellungen"
    ]

[<Tests>]
let stateTests =
    testList "Abrufen: Zustände durch das echte update" [

        testCase "Abrufen öffnet das Sheet und liest zuerst die Sitzung, gestartet wird erst danach" <| fun () ->
            let calls = newCalls ()
            let opened, _ = steps calls init [ Opened ]
            Expect.isTrue opened.IsOpen "offen"
            Expect.equal (sheetScreen opened) RunningScreen "Rufe ab…"
            Expect.equal (calls.Reads, calls.Starts) (1, 0) "erst lesen"
            let _ = startedFrom calls (Some before)
            Expect.equal calls.Starts 1 "dann starten"

        testCase "eine wartende TAN wird gezeigt, nicht neu gestartet" <| fun () ->
            let calls = newCalls ()
            let model = startedFrom calls (Some waitingTan)
            Expect.equal (sheetScreen model) TanScreen "TAN"
            Expect.equal calls.Starts 0 "kein zweiter Start"

        testCase "Start mit TanRequired zeigt die TAN" <| fun () ->
            let calls = newCalls ()
            let model, ext = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)) ]
            Expect.equal (sheetScreen model) TanScreen "TAN"
            // banking-import-fw53m: noch kein Ergebnis, aber die offene TAN geht an den Root (Karte Comdirect).
            Expect.equal ext BankStatusMayHaveChanged "offene TAN"

        // Review zu banking-import-fw53m: nur `SyncStarted (Ok (TanRequired _))` meldete die offene TAN an den Root. Ein
        // verlorener Start oder eine verlorene TAN-Bestätigung, die beim Nachlesen auf `AwaitingTan` endet, und ein
        // gelungenes „Abbrechen“ (der Server verwirft die offene TAN) meldeten nichts, und die Karte Comdirect auf den
        // Einstellungen zeigte den alten Bankstatus.
        testCase "jeder Weg zu einer offenen TAN und ein gelungenes Abbrechen melden dem Root einen womöglich neuen Bankstatus" <| fun () ->
            let ways : (string * (Calls -> Model * ExternalMsg)) list =
                [ "Start mit TanRequired",
                  fun calls -> steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)) ]
                  "Abrufen liest eine wartende Sitzung",
                  fun calls ->
                      let opened, _ = steps calls init [ Opened ]
                      steps calls opened [ SessionReadAnswered (opened.SessionReadVersion, Ok (Some waitingTan)) ]
                  "verlorener Start, nachgelesen mit offener TAN",
                  fun calls ->
                      let lost, _ = steps calls (startedFrom calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
                      steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some waitingTan)) ]
                  "verlorene TAN-Bestätigung, nachgelesen mit offener TAN",
                  fun calls ->
                      let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan ]
                      let lost, _ = steps calls tan [ TanConfirmInterrupted "Http error (0)" ]
                      steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some waitingTan)) ]
                  "Abbrechen bei offener TAN gelingt",
                  fun calls ->
                      steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); CancelSync; SyncCancelled (Ok ()) ] ]
            let missed =
                ways
                |> List.map (fun (label, way) -> label, snd (way (newCalls ())))
                |> List.filter (fun (_, ext) -> ext <> BankStatusMayHaveChanged)
            Expect.equal missed [] "Wege ohne Meldung an den Root"

        testCase "Start mit Ergebnis zeigt die Zahlen und lässt den Root nachladen" <| fun () ->
            let calls = newCalls ()
            let model, ext = steps calls (startedFrom calls None) [ SyncStarted (Ok (Fetched booked)) ]
            Expect.equal (sheetScreen model) (DoneScreen (booked.Counts, booked.Banks)) "Ergebnis"
            Expect.equal ext (FetchFinished None) "Zu tun und Zähler laden neu, ohne Toast bei offenem Sheet"

        testCase "ein Fehler zeigt die Meldung des Servers" <| fun () ->
            let calls = newCalls ()
            let model, ext =
                startedFrom calls None
                |> endedWith calls None (SyncStarted (Error (SyncError.ImportTargetUnavailable "Kein YNAB-Konto für den Import eingetragen.")))
            Expect.equal (sheetScreen model) (ErrorScreen "Kein YNAB-Konto für den Import eingetragen.") "Meldung"
            Expect.equal ext (FetchFinished None) "die Sync-Historie hat einen Eintrag mehr"

        // banking-import-zm271 (§7.13, Entscheidung Roman 2026-12-12): scheiterte der ganze Abruf, bot das Sheet nur
        // „Schließen“. „Erneut abrufen“ geht denselben Weg wie „Abrufen“: lesen, dann starten.
        testCase "Erneut abrufen im Fehlerzustand liest die Sitzung und startet einen neuen Lauf wie Abrufen" <| fun () ->
            let calls = newCalls ()
            let failedModel, _ =
                startedFrom calls None
                |> endedWith calls None (SyncStarted (Error (SyncError.TransactionFetchFailed "Comdirect hat nicht geantwortet.")))
            // Das zweite Lesen holt nach dem Fehler die Ergebnisse je Bank (banking-import-nqgt0).
            Expect.equal (calls.Reads, calls.Starts) (2, 1) "der erste Lauf"
            let retrying, ext = steps calls failedModel [ RetryRequested ]
            Expect.equal (calls.Reads, calls.Starts) (3, 1) "erst lesen"
            Expect.equal (sheetScreen retrying) RunningScreen "Rufe ab…"
            Expect.equal ext NoOp "noch kein Ergebnis"
            let _ = steps calls retrying [ SessionReadAnswered (retrying.SessionReadVersion, Ok None) ]
            Expect.equal calls.Starts 2 "dann ein neuer Start"

        testCase "Erneut abrufen startet nicht neben einer laufenden Sitzung" <| fun () ->
            let calls = newCalls ()
            let failedModel, _ =
                startedFrom calls None |> endedWith calls None (SyncStarted (Error (SyncError.TransactionFetchFailed "weg")))
            let retrying, _ = steps calls failedModel [ RetryRequested ]
            let _ = steps calls retrying [ SessionReadAnswered (retrying.SessionReadVersion, Ok (Some waitingTan)) ]
            Expect.equal calls.Starts 1 "kein zweiter Start, die TAN wartet"

        testCase "der Fuß des Sheets: im Fehlerzustand Erneut abrufen und Schließen, sonst wie bisher" <| fun () ->
            Expect.equal
                (sheetFooter (ErrorScreen "weg"))
                (Some { Secondary = "Schließen", Closed; Primary = Some ("Erneut abrufen", RetryRequested) })
                "Fehler"
            Expect.equal (sheetFooter (DoneScreen (emptyFetchCounts, []))) (Some { Secondary = "Schließen", Closed; Primary = None }) "nichts Neues"
            Expect.equal
                (sheetFooter (DoneScreen (booked.Counts, booked.Banks)))
                (Some { Secondary = "Später", Closed; Primary = Some ("Jetzt durchgehen", ReviewRequested) })
                "neue Buchungen"
            Expect.equal (sheetFooter StillRunningScreen) (Some { Secondary = "Schließen", Closed; Primary = None }) "läuft noch"
            Expect.equal (sheetFooter RunningScreen) None "läuft"
            Expect.equal
                (sheetFooter TanScreen |> Option.map (fun f -> f.Secondary, f.Primary |> Option.map snd))
                (Some (("Abbrechen", CancelSync), Some ConfirmTan))
                "TAN"

        testCase "verlorene Antwort: die beendete neue Sitzung ist das Ergebnis" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (startedFrom calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
            Expect.equal calls.Reads 2 "nachgelesen"
            let model, ext = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some booked)) ]
            Expect.equal (sheetScreen model) (DoneScreen (booked.Counts, booked.Banks)) "Ergebnis gelesen"
            Expect.equal ext (FetchFinished None) "nachladen"

        testCase "verlorene Antwort: die alte Sitzung ist kein Ergebnis, das Sheet meldet den Abbruch" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (startedFrom calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
            let model, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some before)) ]
            Expect.equal (sheetScreen model) (ErrorScreen (interruptedStartMessage "Http error (0)")) "Abbruch"
            Expect.equal calls.Starts 1 "nie neu gestartet"

        // Früher „Nachlesen ohne Grenze“ (SyncFlow): las der Client nach verlorener Antwort ewig weiter, stand
        // „Rufe ab…“ für immer da. Die Frist läuft hier echt durch, Takt für Takt.
        testCase "verlorene Antwort: solange der Server abruft, wird weiter gelesen, nach der Frist endet es" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (startedFrom calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
            let running = Some { booked with Status = FetchingTransactions }
            let waiting, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok running) ]
            Expect.equal (sheetScreen waiting) RunningScreen "läuft noch"
            let readsBefore = calls.Reads
            let rec poll (model: Model) (rounds: int) =
                match model.Phase with
                | FetchRecovering recovery when rounds <= interruptedStartReadLimit ->
                    let read, _ = steps calls model [ InterruptedStartReadDue recovery.ReadsLeft ]
                    let answered, _ = steps calls read [ SessionReadAnswered (read.SessionReadVersion, Ok running) ]
                    poll answered (rounds + 1)
                | _ -> model, rounds
            let model, rounds = poll waiting 0
            Expect.equal (sheetScreen model) (ErrorScreen (interruptedStartTimeoutMessage "Http error (0)")) "Frist"
            Expect.equal rounds interruptedStartReadLimit "so viele Takte wie die Frist"
            // Der Satz nennt die Frist, die das Nachlesen gerade wirklich gewartet hat (Takte mal Pause).
            Expect.stringContains (interruptedStartTimeoutMessage "Http error (0)") $"auch nach {rounds * interruptedStartPollMs / 60000} Minuten" "Frist im Satz"
            Expect.equal (calls.Reads - readsBefore) interruptedStartReadLimit "je Takt ein Lesen"
            Expect.equal calls.Starts 1 "nie neu gestartet"

        testCase "der Takt beim Nachlesen läuft nach der Pause ab" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (startedFrom calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
            let _, cmd, _ = updateWith (portsWith calls) (SessionReadAnswered (lost.SessionReadVersion, Ok (Some { booked with Status = FetchingTransactions }))) lost
            CmdTiming.expectAfter interruptedStartPollMs (InterruptedStartReadDue (interruptedStartReadLimit - 1)) cmd

        testCase "Ich habe bestätigt: das Sheet zeigt Rufe ab, danach das Ergebnis" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)) ]
            let confirming, _ = steps calls tan [ ConfirmTan; ConfirmTan ]
            Expect.equal calls.Confirms 1 "eine Bestätigung, auch bei zwei Tipps"
            Expect.equal (sheetScreen confirming) RunningScreen "Rufe ab…"
            let model, ext = steps calls confirming [ TanConfirmed (Ok booked) ]
            Expect.equal (sheetScreen model) (DoneScreen (booked.Counts, booked.Banks)) "Ergebnis"
            Expect.equal ext (FetchFinished None) "nachladen"

        testCase "verlorene Antwort der TAN-Bestätigung: wartet die Sitzung noch, zeigt das Sheet die TAN wieder" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan ]
            let lost, _ = steps calls tan [ TanConfirmInterrupted "Http error (0)" ]
            let model, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some waitingTan)) ]
            Expect.equal (sheetScreen model) TanScreen "TAN wieder"
            let finished, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some booked)) ]
            Expect.equal (sheetScreen finished) (DoneScreen (booked.Counts, booked.Banks)) "oder das Ergebnis"

        // banking-import-q7vd2: der Server setzt `FetchingTransactions` vor dem Abschluss der Anmeldung. Liest das
        // Sheet nach verlorener TAN-Antwort einen laufenden Zustand, liest es bis zum Ende des Laufs weiter.
        testCase "verlorene Antwort der TAN-Bestätigung: läuft der Abruf, wird bis zum Ergebnis weitergelesen" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan ]
            let lost, _ = steps calls tan [ TanConfirmInterrupted "Http error (0)" ]
            let fetching, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some { booked with Status = FetchingTransactions })) ]
            Expect.equal (sheetScreen fetching) RunningScreen "Rufe ab… beim Abruf"
            let readsBefore = calls.Reads
            let importing =
                match fetching.Phase with
                | FetchRecovering recovery ->
                    let read, _ = steps calls fetching [ InterruptedStartReadDue recovery.ReadsLeft ]
                    let answered, _ = steps calls read [ SessionReadAnswered (read.SessionReadVersion, Ok (Some { booked with Status = FetchingTransactions })) ]
                    answered
                | other -> failtestf "Nachlesen erwartet: %A" other
            Expect.equal (calls.Reads - readsBefore) 1 "nach der Pause gelesen"
            Expect.equal (sheetScreen importing) RunningScreen "Rufe ab… beim Buchen"
            let model, ext =
                match importing.Phase with
                | FetchRecovering recovery ->
                    let read, _ = steps calls importing [ InterruptedStartReadDue recovery.ReadsLeft ]
                    steps calls read [ SessionReadAnswered (read.SessionReadVersion, Ok (Some booked)) ]
                | other -> failtestf "Nachlesen erwartet: %A" other
            Expect.equal (sheetScreen model) (DoneScreen (booked.Counts, booked.Banks)) "Ergebnis mit den Zahlen"
            Expect.equal ext (FetchFinished None) "nachladen"
            Expect.equal calls.Confirms 1 "eine Bestätigung"
            Expect.equal calls.Starts 1 "kein neuer Start"

        testCase "verlorene Antwort der TAN-Bestätigung: ohne Sitzung meldet das Sheet den Abbruch" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan ]
            let lost, _ = steps calls tan [ TanConfirmInterrupted "Http error (0)" ]
            let model, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok None) ]
            Expect.equal (sheetScreen model) (ErrorScreen (interruptedStartMessage "Http error (0)")) "Abbruch"
            Expect.equal calls.Confirms 1 "keine zweite Bestätigung"
            Expect.equal calls.Starts 1 "kein neuer Start"

        testCase "Abbrechen schließt das Sheet und bricht die Sitzung ab" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)) ]
            let model, _ = steps calls tan [ CancelSync ]
            Expect.isFalse model.IsOpen "zu"
            Expect.equal calls.Cancels 1 "cancelSync"

        testCase "Jetzt durchgehen schließt das Sheet und öffnet das Durchgehen" <| fun () ->
            let calls = newCalls ()
            let done', _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (Fetched booked)) ]
            let model, ext = steps calls done' [ ReviewRequested ]
            Expect.isFalse model.IsOpen "zu"
            Expect.equal ext OpenReview "ins Durchgehen"

        // Review-Fund zu banking-import-d0fey: scheiterte das erste Lesen beim Öffnen, stand „Die Verbindung zum
        // Server brach ab“, als sei ein Start verloren gegangen.
        testCase "scheitert das Lesen vor dem Start, sagt das Sheet, dass nichts abgerufen wurde" <| fun () ->
            let calls = newCalls ()
            let opened, _ = steps calls init [ Opened ]
            let model, _ = steps calls opened [ SessionReadAnswered (opened.SessionReadVersion, Error "Http error (0)") ]
            Expect.equal (sheetScreen model) (ErrorScreen (sessionReadFailedMessage "Http error (0)")) "eigener Satz"
            Expect.equal calls.Starts 0 "kein Start"
            Expect.equal model.Phase FetchIdle "ein neues Abrufen geht wieder"

        // Früher „Routenwechsel startet zweite Kette“ (SyncFlow): ein Lesen von außen während des Nachlesens
        // startete eine zweite Lesekette. Heute liest nur „Abrufen“ von außen.
        testCase "Abrufen während des Nachlesens liest nicht ein zweites Mal" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (startedFrom calls (Some before)) [ SyncStartInterrupted "Http error (0)"; Closed ]
            let readsBefore = calls.Reads
            let reopened, _ = steps calls lost [ Opened ]
            Expect.equal calls.Reads readsBefore "kein zweites Lesen"
            Expect.equal reopened.SessionReadVersion lost.SessionReadVersion "das laufende Lesen gilt weiter"
            Expect.equal (sheetScreen reopened) RunningScreen "Rufe ab…"

        testCase "scheitert die TAN-Bestätigung, zeigt das Sheet die Meldung und der Root lädt nach" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan ]
            let model, ext = tan |> endedWith calls None (TanConfirmed (Error tanExpired))
            Expect.equal (sheetScreen model) (ErrorScreen (syncErrorText tanExpired)) "Meldung"
            Expect.equal ext (FetchFinished None) "die Sync-Historie hat einen Eintrag mehr"
    ]

// Review-Fund zu banking-import-d0fey: schloss Roman das Sheet während „Rufe ab…“, gingen Push-TAN, Fehler und
// Ergebnis unbemerkt vorbei. TAN und Fehler holen das Sheet wieder nach vorn, ein Ergebnis kommt als Toast.
[<Tests>]
let closedSheetTests =
    testList "Abrufen: geschlossenes Sheet während des Abrufs" [

        let closedWhileStarting (calls: Calls) (server: SyncSession option) =
            let model, _ = steps calls (startedFrom calls server) [ Closed ]
            Expect.isFalse model.IsOpen "zu"
            model

        testCase "die Push-TAN öffnet das Sheet wieder" <| fun () ->
            let calls = newCalls ()
            let model, _ = steps calls (closedWhileStarting calls None) [ SyncStarted (Ok (TanRequired waitingTan)) ]
            Expect.isTrue model.IsOpen "wieder offen"
            Expect.equal (sheetScreen model) TanScreen "TAN"

        testCase "ein Fehler beim Start öffnet das Sheet wieder" <| fun () ->
            let calls = newCalls ()
            let model, _ = closedWhileStarting calls None |> endedWith calls None (SyncStarted (Error tanExpired))
            Expect.isTrue model.IsOpen "wieder offen"
            Expect.equal (sheetScreen model) (ErrorScreen (syncErrorText tanExpired)) "Meldung"

        testCase "ein Fehler der TAN-Bestätigung öffnet das Sheet wieder" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan; Closed ]
            let model, _ = tan |> endedWith calls None (TanConfirmed (Error tanExpired))
            Expect.isTrue model.IsOpen "wieder offen"

        testCase "eine fehlgeschlagene Sitzung öffnet das Sheet wieder" <| fun () ->
            let calls = newCalls ()
            let failedSession = { booked with Status = Failed "Kein YNAB-Konto für den Import eingetragen." }
            let model, ext = steps calls (closedWhileStarting calls None) [ SyncStarted (Ok (Fetched failedSession)) ]
            Expect.isTrue model.IsOpen "wieder offen"
            Expect.equal ext (FetchFinished None) "nachladen, ohne Toast"

        testCase "die verlorene Antwort ohne Ergebnis öffnet das Sheet wieder" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (closedWhileStarting calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
            let model, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some before)) ]
            Expect.isTrue model.IsOpen "wieder offen"
            Expect.equal (sheetScreen model) (ErrorScreen (interruptedStartMessage "Http error (0)")) "Abbruch"

        testCase "eine wartende TAN beim Nachlesen öffnet das Sheet wieder" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (closedWhileStarting calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
            let model, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some waitingTan)) ]
            Expect.isTrue model.IsOpen "wieder offen"
            Expect.equal (sheetScreen model) TanScreen "TAN"

        testCase "eine schon wartende TAN beim Lesen vor dem Start öffnet das Sheet wieder" <| fun () ->
            let calls = newCalls ()
            let opened, _ = steps calls init [ Opened; Closed ]
            let model, _ = steps calls opened [ SessionReadAnswered (opened.SessionReadVersion, Ok (Some waitingTan)) ]
            Expect.isTrue model.IsOpen "wieder offen"
            Expect.equal (sheetScreen model) TanScreen "TAN"
            Expect.equal calls.Starts 0 "kein Start"

        // banking-import-ns4re (R3): das Ergebnis bei geschlossenem Sheet ist eine Meldung für den Meldungsplatz,
        // am Handy in der Leiste, am PC als Toast. Aktion „Abgerufen“ (das ✓ setzt die Leiste), darunter der Titel.
        testCase "ein Ergebnis bei geschlossenem Sheet kommt als Meldung, das Sheet bleibt zu" <| fun () ->
            let calls = newCalls ()
            let model, ext = steps calls (closedWhileStarting calls None) [ SyncStarted (Ok (Fetched booked)) ]
            Expect.isFalse model.IsOpen "bleibt zu"
            Expect.equal ext (FetchFinished (Some { Tone = FeedbackOk; Action = "Abgerufen"; Detail = "2 neue Buchungen" })) "Meldung mit dem Ergebnis"

        testCase "ein Ergebnis nach der TAN bei geschlossenem Sheet kommt als Meldung" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan; Closed ]
            let model, ext = steps calls tan [ TanConfirmed (Ok { booked with Counts = emptyFetchCounts }) ]
            Expect.isFalse model.IsOpen "bleibt zu"
            Expect.equal ext (FetchFinished (Some { Tone = FeedbackOk; Action = "Abgerufen"; Detail = "Nichts Neues" })) "Meldung"

        testCase "resultMessage: Aktion „Abgerufen“, darunter der Titel, ohne neue Buchung kurz mit den späteren" <| fun () ->
            let comdirectOnly counts = [ { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ]
            let line counts =
                let m = resultMessage counts (comdirectOnly counts)
                m.Action, m.Detail
            Expect.equal (line { emptyFetchCounts with NewEntries = 6; ByRule = 6 }) ("Abgerufen", "6 neue Buchungen") "neu"
            Expect.equal (line { emptyFetchCounts with NewEntries = 1 }) ("Abgerufen", "1 neue Buchung") "Einzahl"
            Expect.equal (line emptyFetchCounts) ("Abgerufen", "Nichts Neues") "nichts"
            Expect.equal (line { emptyFetchCounts with FutureDated = 2 }) ("Abgerufen", "Nichts Neues, 2 folgen später") "nur Zukunft"
            Expect.equal (line { emptyFetchCounts with FutureDated = 1 }) ("Abgerufen", "Nichts Neues, 1 folgt später") "nur Zukunft, Einzahl"
            Expect.equal
                (line { emptyFetchCounts with NewEntries = 3; ByRule = 3; FutureDated = 1 })
                ("Abgerufen", "3 neue Buchungen")
                "mit neuen Buchungen bleibt die Zeile kurz"
            let skipped = resultMessage emptyFetchCounts [ { Bank = ImportBank.Ing; Outcome = BankSkipped NotSetUp } ]
            Expect.equal (skipped.Tone, showsResult skipped) (FeedbackOk, false) "eine übersprungene Bank ist kein Problem"

        // Skizze `SheetProblem`: bei geschlossenem Sheet kurz „ING nicht abgerufen“ rot, nie der lange Satz, und „Ansehen“.
        testCase "resultMessage: eine Bank mit Problem steht kurz und rot oben, darunter die Zahl, mit Ansehen" <| fun () ->
            let counts = { emptyFetchCounts with NewEntries = 2; ByRule = 2 }
            let longSentence = "Die ING hat das Passwort abgelehnt (Code 9942). Trag das Passwort neu ein."
            let rejected =
                resultMessage counts
                    [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some longSentence) }
                      { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ]
            Expect.equal rejected { Tone = FeedbackError; Action = "ING nicht abgerufen"; Detail = "2 neue Buchungen" } "Ablehnung"
            Expect.isTrue (showsResult rejected) "mit Ansehen"
            let blocked = resultMessage emptyFetchCounts [ { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked longSentence) } ]
            Expect.equal (blocked.Action, blocked.Detail, showsResult blocked) ("ING nicht abgerufen", "Nichts Neues", true) "Sperre"
            let partial =
                resultMessage counts [ { Bank = ImportBank.Ing; Outcome = BankRan (counts, Some longSentence) } ]
            Expect.equal partial.Action "ING teilweise abgerufen" "ein Konto gebucht, eines nicht"

        testCase "die Meldung bei geschlossenem Sheet trägt die Banken der Sitzung" <| fun () ->
            let calls = newCalls ()
            let problem =
                { booked with
                    Banks =
                        [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some "abgelehnt") }
                          { Bank = ImportBank.Comdirect; Outcome = BankRan (booked.Counts, None) } ] }
            let _, ext = steps calls (closedWhileStarting calls None) [ SyncStarted (Ok (Fetched problem)) ]
            match ext with
            | FetchFinished (Some message) -> Expect.equal (message.Action, showsResult message) ("ING nicht abgerufen", true) "Problem der ING"
            | other -> failtest $"%A{other}"

        testCase "Ansehen öffnet das Sheet mit dem Ergebnis, ohne zu lesen oder zu starten" <| fun () ->
            let calls = newCalls ()
            let closed, _ = steps calls (closedWhileStarting calls None) [ SyncStarted (Ok (Fetched booked)) ]
            let before = calls.Reads, calls.Starts
            let model, ext = steps calls closed [ ResultShown ]
            Expect.isTrue model.IsOpen "offen"
            Expect.equal (sheetScreen model) (DoneScreen (booked.Counts, booked.Banks)) "das Ergebnis"
            Expect.equal ext NoOp "nichts nach außen"
            Expect.equal (calls.Reads, calls.Starts) before "kein Lesen, kein Start"

        // Das Sheet ist beim Abbrechen schon zu: ein gescheitertes Abbrechen ist eine rote Meldung ohne „Erneut“
        // (die Sitzung ist im Modell verworfen, ein neuer Abruf liest sie wieder, ADR 0071).
        testCase "ein gescheitertes Abbrechen kommt als Fehlermeldung „Nicht abgebrochen“ mit dem Grund" <| fun () ->
            let calls = newCalls ()
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); CancelSync ]
            let err = SyncError.DatabaseError ("cancel_sync", "gesperrt")
            let model, ext = steps calls tan [ SyncCancelled (Error err) ]
            Expect.isFalse model.IsOpen "bleibt zu"
            Expect.equal ext (ShowFeedback (FeedbackError, "Nicht abgebrochen", Some (syncErrorText err))) "Fehler in der Leiste"

    ]

// banking-import-bf3v9 (Bestandsreview G1): las „Abrufen“ eine laufende Sitzung (zweites Gerät, Neuladen), setzte das
// Sheet die Phase auf `FetchIdle` ohne weiterzulesen, und „Rufe ab…“ stand für immer da. Heute liest es im Takt des
// Nachlesens nach verlorener Antwort weiter, bis die Sitzung endet, und startet nie selbst (ADR 0071).
[<Tests>]
let runningSessionTests =
    let running = Some { booked with Status = FetchingTransactions }
    /// „Abrufen“ und die Lesantwort mit einer laufenden Sitzung.
    let openedOnRunning (calls: Calls) =
        let opened, _ = steps calls init [ Opened ]
        let model, _ = steps calls opened [ SessionReadAnswered (opened.SessionReadVersion, Ok running) ]
        model
    /// Ein Takt des Nachlesens: Pause um, Lesen, Antwort.
    let tick (calls: Calls) (answer: SyncSession option) (model: Model) =
        match model.Phase with
        | FetchRecovering recovery ->
            let read, _ = steps calls model [ InterruptedStartReadDue recovery.ReadsLeft ]
            steps calls read [ SessionReadAnswered (read.SessionReadVersion, Ok answer) ]
        | other -> failtestf "Nachlesen erwartet: %A" other
    testList "Abrufen: eine laufende Sitzung beim Öffnen" [

        // kaputt: GIVEN eine laufende Sitzung auf dem Server WHEN „Abrufen“ THEN liest das Sheet nach und zeigt das Ergebnis.
        testCase "das Sheet liest nach, bis die Sitzung endet, und zeigt dann das Ergebnis" <| fun () ->
            let calls = newCalls ()
            let following = openedOnRunning calls
            Expect.equal (sheetScreen following) RunningScreen "Rufe ab…"
            let readsBefore = calls.Reads
            let stillRunning, _ = tick calls (Some { booked with Status = FetchingTransactions }) following
            Expect.equal (sheetScreen stillRunning) RunningScreen "weiter Rufe ab…"
            let model, ext = tick calls (Some booked) stillRunning
            Expect.equal (sheetScreen model) (DoneScreen (booked.Counts, booked.Banks)) "Ergebnis"
            Expect.equal ext (FetchFinished None) "Zu tun und Zähler laden neu"
            Expect.equal (calls.Reads - readsBefore) 2 "je Takt ein Lesen"
            Expect.equal calls.Starts 0 "nie gestartet"

        testCase "der erste Takt läuft nach derselben Pause wie das Nachlesen nach verlorener Antwort" <| fun () ->
            let calls = newCalls ()
            let opened, _ = steps calls init [ Opened ]
            let _, cmd, _ = updateWith (portsWith calls) (SessionReadAnswered (opened.SessionReadVersion, Ok running)) opened
            CmdTiming.expectAfter interruptedStartPollMs (InterruptedStartReadDue (interruptedStartReadLimit - 1)) cmd

        for name, answer, expected in
            [ "die TAN", Some waitingTan, TanScreen
              "den Fehler", Some { booked with Status = Failed "Die Bank antwortet nicht." }, ErrorScreen "Die Bank antwortet nicht." ] do
            testCase $"wartet die laufende Sitzung beim Nachlesen auf die TAN oder scheitert sie, zeigt das Sheet {name} wie bei einem eigenen Start" <| fun () ->
                let calls = newCalls ()
                let model, _ = tick calls answer (openedOnRunning calls)
                Expect.equal (sheetScreen model) expected name
                Expect.isTrue model.IsOpen "offen"
                Expect.equal calls.Starts 0 "nie gestartet"

        testCase "verschwindet die Sitzung beim Nachlesen, sagt das Sheet, dass der Abruf nicht mehr offen ist" <| fun () ->
            let calls = newCalls ()
            let model, _ = tick calls None (openedOnRunning calls)
            Expect.equal (sheetScreen model) (ErrorScreen sessionGoneMessage) "nicht mehr offen"
            Expect.isTrue model.IsOpen "offen, der Satz ist sichtbar"
            Expect.equal calls.Starts 0 "nie gestartet"

        // kaputt: GIVEN das Sheet folgt einer laufenden Sitzung und ist zu WHEN die Sitzung auf dem anderen Gerät
        // abgebrochen wird THEN springt das Sheet nicht auf; der Satz steht beim nächsten Öffnen (Roman, 2026-12-03).
        testCase "verschwindet die Sitzung bei geschlossenem Sheet, bleibt es zu und zeigt den Satz beim nächsten Öffnen" <| fun () ->
            let calls = newCalls ()
            let closed, _ = steps calls (openedOnRunning calls) [ Closed ]
            let gone, _ = tick calls None closed
            Expect.isFalse gone.IsOpen "springt nicht auf"
            let readsBefore = calls.Reads
            let reopened, _ = steps calls gone [ Opened ]
            Expect.isTrue reopened.IsOpen "offen"
            Expect.equal (sheetScreen reopened) (ErrorScreen sessionGoneMessage) "der Satz steht beim Öffnen"
            Expect.equal calls.Reads readsBefore "kein neues Lesen, der Satz bleibt stehen"
            Expect.equal calls.Starts 0 "nie gestartet"
            // Danach ist das Sheet wieder frei: Schließen und neu „Abrufen“ liest die Sitzung.
            let again, _ = steps calls reopened [ Closed; Opened ]
            Expect.equal calls.Reads (readsBefore + 1) "liest neu"
            Expect.equal (sheetScreen again) RunningScreen "Rufe ab…"

        // Review zu banking-import-gjm4f: „Ansehen“ an einer älteren Ergebnis-Meldung (`ResultShown`) öffnete das Sheet
        // mit dem Satz zur verschwundenen Sitzung, ließ aber die Phase `FetchGoneUnseen` stehen. Nach dem Schließen
        // zeigte „Abrufen“ den Satz ein zweites Mal, ohne zu lesen.
        // kaputt: GIVEN der Satz wartet bei geschlossenem Sheet WHEN „Ansehen“, Schließen, „Abrufen“ THEN liest das Sheet.
        testCase "zeigt Ansehen den wartenden Satz, liest das nächste Abrufen die Sitzung neu" <| fun () ->
            let calls = newCalls ()
            let closed, _ = steps calls (openedOnRunning calls) [ Closed ]
            let gone, _ = tick calls None closed
            let readsBefore = calls.Reads
            let shown, _ = steps calls gone [ ResultShown ]
            Expect.isTrue shown.IsOpen "offen"
            Expect.equal (sheetScreen shown) (ErrorScreen sessionGoneMessage) "der Satz steht da"
            Expect.equal calls.Reads readsBefore "Ansehen liest nicht"
            let again, _ = steps calls shown [ Closed; Opened ]
            Expect.equal calls.Reads (readsBefore + 1) "Abrufen liest neu"
            Expect.equal (sheetScreen again) RunningScreen "Rufe ab…"

        testCase "endet das Nachlesen ohne Ende der Sitzung, steht blau, dass der Abruf noch läuft, kein Fehler" <| fun () ->
            let calls = newCalls ()
            let rec poll (model: Model) (rounds: int) =
                match model.Phase with
                | FetchRecovering _ when rounds <= interruptedStartReadLimit -> poll (fst (tick calls running model)) (rounds + 1)
                | _ -> model, rounds
            let model, rounds = poll (openedOnRunning calls) 0
            Expect.equal (sheetScreen model) StillRunningScreen "läuft noch"
            Expect.equal rounds interruptedStartReadLimit "so viele Takte wie die Frist"
            // Der blaue Satz nennt die Frist, die das Nachlesen gerade wirklich gewartet hat (Takte mal Pause).
            Expect.equal
                stillRunningText
                $"Er dauert länger als {rounds * interruptedStartPollMs / 60000} Minuten. Öffne „Abrufen“ später wieder, dann steht hier das Ergebnis."
                "Frist im Satz"
            Expect.equal calls.Starts 0 "nie gestartet"
            // Ein neues „Abrufen“ liest wieder.
            let readsBefore = calls.Reads
            let reopened, _ = steps calls { model with IsOpen = false } [ Opened ]
            Expect.equal calls.Reads (readsBefore + 1) "liest neu"
            Expect.equal (sheetScreen reopened) RunningScreen "Rufe ab…"

        testCase "scheitert das Nachlesen, sagt das Sheet, dass der Stand des laufenden Abrufs fehlt" <| fun () ->
            let calls = newCalls ()
            let following = openedOnRunning calls
            let model =
                match following.Phase with
                | FetchRecovering recovery ->
                    let read, _ = steps calls following [ InterruptedStartReadDue recovery.ReadsLeft ]
                    fst (steps calls read [ SessionReadAnswered (read.SessionReadVersion, Error "Http error (0)") ])
                | other -> failtestf "Nachlesen erwartet: %A" other
            Expect.equal (sheetScreen model) (ErrorScreen (runningSessionReadFailedMessage "Http error (0)")) "eigener Satz"
            Expect.equal calls.Starts 0 "nie gestartet"
    ]

// banking-import-nqgt0: ein Lauf ohne Erfolg antwortet mit einem Satz, ohne die Banken (`finishRun`). Bei „TAN nötig“ stand
// deshalb die Fehlerkarte mit „Erneut abrufen“ da, das nichts bewirkt, bis Roman eine TAN eingibt. Das Sheet liest nach dem
// Fehler die Sitzung: braucht Consors eine TAN, stehen die Zeilen je Bank da, sonst weiter die Fehlerkarte.
[<Tests>]
let withoutSuccessTests =
    let consorsTan = { Bank = ImportBank.Consors; Outcome = BankSkipped TanNeeded }
    let ing outcome = { Bank = ImportBank.Ing; Outcome = outcome }
    let comdirect outcome = { Bank = ImportBank.Comdirect; Outcome = outcome }
    let onlyConsors = [ ing (BankSkipped NotSetUp); consorsTan; comdirect (BankSkipped NotSetUp) ]
    let failure message = SyncStarted (Error (SyncError.TransactionFetchFailed message))
    testList "Abrufen: ein Lauf ohne Erfolg mit „TAN nötig“" [

        testCase "statt der Fehlerkarte stehen die Zeilen je Bank mit „Nichts abgerufen“ und nur „Schließen“ im Fuß" <| fun () ->
            for label, banks, message in
                [ "nur Consors", onlyConsors, "Die Consorsbank verlangt eine TAN."
                  "Comdirect scheitert daneben",
                  [ ing (BankSkipped NotSetUp); consorsTan; comdirect (BankRan (emptyFetchCounts, Some "Comdirect hat nicht geantwortet.")) ],
                  "Comdirect hat nicht geantwortet." ] do
                let calls = newCalls ()
                let session = failedSession message banks
                let reading, ext = steps calls (startedFrom calls (Some before)) [ failure message ]
                Expect.equal calls.Reads 2 $"{label}: die Sitzung wird gelesen"
                Expect.equal (sheetScreen reading) RunningScreen $"{label}: bis dahin keine Fehlerkarte"
                Expect.equal ext (FetchFinished None) $"{label}: der Lauf ist zu Ende, die Seiten laden nach"
                let model, after = steps calls reading [ SessionReadAnswered (reading.SessionReadVersion, Ok (Some session)) ]
                Expect.equal (sheetScreen model) (DoneScreen (emptyFetchCounts, banks)) $"{label}: Zeilen je Bank"
                Expect.equal (resultTitle banks emptyFetchCounts, resultSentence banks emptyFetchCounts) ("Nichts abgerufen", "") $"{label}: Kopf"
                Expect.equal (sheetFooter (sheetScreen model)) (Some { Secondary = "Schließen", Closed; Primary = None }) $"{label}: kein „Erneut abrufen“"
                Expect.equal after NoOp $"{label}: nicht zweimal nachladen"
                Expect.equal calls.Starts 1 $"{label}: kein zweiter Start"

        testCase "nach der Push-TAN der Comdirect ebenso, und ein geschlossenes Sheet kommt nach vorn" <| fun () ->
            let calls = newCalls ()
            let banks = [ ing (BankSkipped NotSetUp); consorsTan; comdirect (BankRan (emptyFetchCounts, Some "abgelehnt")) ]
            let tan, _ = steps calls (startedFrom calls None) [ SyncStarted (Ok (TanRequired waitingTan)); ConfirmTan; Closed ]
            let model, _ = tan |> endedWith calls (Some (failedSession "abgelehnt" banks)) (TanConfirmed (Error tanExpired))
            Expect.isTrue model.IsOpen "wieder offen"
            Expect.equal (sheetScreen model) (DoneScreen (emptyFetchCounts, banks)) "Zeilen je Bank"

        testCase "nach verlorener Antwort zeigt die nachgelesene Sitzung dieselben Zeilen" <| fun () ->
            let calls = newCalls ()
            let lost, _ = steps calls (startedFrom calls (Some before)) [ SyncStartInterrupted "Http error (0)" ]
            let session = failedSession "Die Consorsbank verlangt eine TAN." onlyConsors
            let model, _ = steps calls lost [ SessionReadAnswered (lost.SessionReadVersion, Ok (Some session)) ]
            Expect.equal (sheetScreen model) (DoneScreen (emptyFetchCounts, onlyConsors)) "Zeilen je Bank"

        testCase "die Fehlerkarte bleibt ohne „TAN nötig“, bei einer alten Sitzung, einem Abbruch mitten im Lauf und nach einem Lesefehler" <| fun () ->
            let withTan = failedSession "Satz" onlyConsors
            for label, before, answer in
                [ "ohne TAN nötig", None, Ok (Some (failedSession "Satz" [ ing (BankSkipped NotSetUp); comdirect (BankRan (emptyFetchCounts, Some "Satz")) ]))
                  // Der Fehler kam vor der neuen Sitzung: auf dem Server liegt noch die von davor.
                  "alte Sitzung", Some withTan, Ok (Some withTan)
                  // Ein interner Fehler beendete den Lauf vor Comdirect: die Zeilen verschwiegen ihn.
                  "ohne Ergebnis der Comdirect", None, Ok (Some (failedSession "Satz" [ ing (BankSkipped NotSetUp); consorsTan ]))
                  "keine Sitzung", None, Ok None
                  "Lesefehler", None, Error "keine Verbindung zum Server" ] do
                let calls = newCalls ()
                let reading, _ = steps calls (startedFrom calls before) [ failure "Satz" ]
                let model, _ = steps calls reading [ SessionReadAnswered (reading.SessionReadVersion, answer) ]
                Expect.equal (sheetScreen model) (ErrorScreen "Satz") label
                Expect.isTrue model.IsOpen $"{label}: offen"

        testCase "„Abrufen“ während des Lesens startet und liest nichts" <| fun () ->
            let calls = newCalls ()
            let reading, _ = steps calls (startedFrom calls None) [ failure "Satz"; Closed ]
            let counted = calls.Reads, calls.Starts
            let reopened, _ = steps calls reading [ Opened ]
            Expect.equal (calls.Reads, calls.Starts) counted "nichts Neues"
            Expect.equal (sheetScreen reopened) RunningScreen "Rufe ab…"

        // Nachgelesen wird, was am Ende eines Laufs mit allen Banken stehen kann (`finishRun` auf dem Server).
        testCase "welcher Fehler die Sitzung nachliest und welcher sofort dasteht" <| fun () ->
            for error, rereads in
                [ SyncError.TransactionFetchFailed "Satz", true
                  SyncError.ComdirectAuthFailed "HTTP 401", true
                  SyncError.ImportTargetUnavailable "Satz", true
                  SyncError.LedgerBookingFailed (2, "Satz"), true
                  SyncError.SessionNotFound (System.Guid.NewGuid()), false
                  SyncError.RunAborted ("start_sync", "Satz"), false
                  SyncError.InvalidSessionState ("a", "b"), false
                  SyncError.DatabaseError ("start_sync", "Satz"), false ] do
                let calls = newCalls ()
                let model, _ = steps calls (startedFrom calls None) [ SyncStarted (Error error) ]
                Expect.equal calls.Reads (if rereads then 2 else 1) $"%A{error}: gelesen"
                Expect.equal (sheetScreen model) (if rereads then RunningScreen else ErrorScreen (syncErrorText error)) $"%A{error}: im Sheet"

        testCase "„TAN eingeben“ schließt das Sheet und führt zur Karte Consors" <| fun () ->
            let calls = newCalls ()
            let model, _ = startedFrom calls None |> endedWith calls (Some (failedSession "Satz" onlyConsors)) (failure "Satz")
            let after, ext = steps calls model [ TanEntryRequested ]
            Expect.isFalse after.IsOpen "zu"
            Expect.equal ext OpenConsorsCard "zur Karte"
    ]
