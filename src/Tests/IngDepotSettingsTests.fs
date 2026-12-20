module Tests.IngDepotSettingsTests

// Depot in der Karte ING wählen (banking-import-h6qw5, ADR 0117 Punkt 2): Verbindungstest mit Depots, „Konten
// speichern“ mit Depots und die Sicht der Einstellungen. Settings in einem Wörterbuch, der FinTS-Dienst als gefälschter
// Handler, das Kassenbuch echt gegen die geteilte In-Memory-DB (Depot einrichten, Depots und Konten lesen). Alle
// Depotnummern, IBANs und Namen sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open System.Net
open System.Net.Http
open Expecto
open Thoth.Json.Net
open Shared.Domain
open Ledger.Domain
open Server.Ing.FintsSidecarClient
open Server.Ing.IngSettings

let private run (a: Async<'T>) = Async.RunSynchronously a

let private giroIban = "DE02120300000000202051"

/// Eine erfundene Depotnummer mit diesen letzten vier Ziffern, je Aufruf eine andere (die In-Memory-DB ist geteilt,
/// `ledger_depots` hat `UNIQUE (bank, depot_number)`).
let private depotNumber (tail: string) = $"9{Random.Shared.Next(100000, 999999)}{tail}"

/// Die IBAN eines erfundenen Depots: sie enthält die Depotnummer, wie bei der ING.
let private depotIban (number: string) = "DE00" + number.PadLeft(18, '0')

/// Antwort von `/v1/accounts` mit dem Girokonto und den Depots (`number`, `product`).
let private accountsBody (depots: (string * string) list) =
    let depotJson (number: string, product: string) =
        $"""{{"iban":"{depotIban number}","accountNumber":"{number}","productName":"{product}","operations":["HKWPD","HKSAL"]}}"""
    let depotPart = depots |> List.map (fun d -> "," + depotJson d) |> String.concat ""
    $"""{{"dialog":[{{"code":"0020","text":"ok","stage":"init"}}],"order":[],"accounts":[{{"iban":"{giroIban}","accountNumber":"0000202051","productName":"Girokonto","operations":["HKCAZ","HKSAL"]}}{depotPart}]}}"""

type private FakeSidecar(body: string) =
    inherit HttpMessageHandler()
    override _.SendAsync(_, _) =
        Threading.Tasks.Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK, Content = new StringContent(body)))

/// Settings im Wörterbuch, der Dienst mit `body`, das Kassenbuch echt. `SetUps`: jeder Aufruf von „Depot einrichten“.
/// `FailingSetUp`: der n-te Aufruf von „Depot einrichten“ (ab 1) scheitert, ohne etwas einzurichten.
type private DepotProbe(body: string) =
    let values = Collections.Concurrent.ConcurrentDictionary<string, string>()
    do
        values[userSettingKey] <- "ing-kennung-erfunden"
        values[pinSettingKey] <- "ing-pin-erfunden-1"
    member val SetUps = ResizeArray<Ledger.Depot.DepotSetUpRequest>()
    member val FailingSetUp : int option = None with get, set
    member val LogLines = Collections.Concurrent.ConcurrentQueue<string>()
    member _.Values = values
    member _.Get(key: string) = async { return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
    member this.Ports : IngSettingsPorts = {
        GetSetting = this.Get
        SetSetting = fun key value _ -> async { values[key] <- value }
        SetPlainSettings = fun pairs -> async { for key, value in pairs do values[key] <- value }
        DeleteSetting = fun key -> async { values.TryRemove key |> ignore }
        Sidecar = Some { Http = new HttpClient(new FakeSidecar(body)); BaseUrl = Uri "http://sidecar.test/" }
        HasEncryptionKey = true
        MirroredYnabAccounts = fun _ -> async.Return Set.empty
        LoadDepots = Ledger.Persistence.loadDepots
        LoadLedgerAccounts = Ledger.Persistence.loadAccounts
        SetUpDepot = fun request ->
            this.SetUps.Add request
            if this.FailingSetUp = Some this.SetUps.Count then async.Return (Error [ "Kassenbuch gesperrt." ])
            else Ledger.CommandHandlers.setUpDepot request
        Log = this.LogLines.Enqueue
        Now = fun () -> DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc)
        LoginGate = IngLoginGate()
    }
    /// Die Ids unter `ing_depots`, `None` ohne den Schlüssel.
    member _.ChosenIds : Guid list option =
        match values.TryGetValue depotsSettingKey with
        | true, text -> Some (Decode.fromString (Decode.list Decode.guid) text |> Result.defaultValue [])
        | _ -> None

let private depotsOnly (choices: IngDepotChoice list) : IngImportSelection = { ImportAccounts = []; ImportDepots = choices }

let private choice key name : IngDepotChoice = { ChoiceKey = key; ChoiceName = name }

let private depotFor (number: string) =
    Ledger.Persistence.loadDepots () |> run |> List.filter (fun d -> d.DepotNumber = number)

let private accountOf (depot: Ledger.Depot.Depot) =
    Ledger.Persistence.loadAccounts () |> run |> List.find (fun a -> a.Id = depot.CatchAllAccountId)

let private connected (probe: DepotProbe) : IngConnectionTest =
    match testIngConnectionWith probe.Ports |> run with
    | Ok answer -> answer
    | other -> failtest $"Verbindung erwartet: %A{other}"

/// Die Antwort, wie Fable.Remoting sie an den Client schreibt.
let private asJson (value: obj) =
    Newtonsoft.Json.JsonConvert.SerializeObject(value, Fable.Remoting.Json.FableJsonConverter())

/// Ein Fall gegen die geteilte In-Memory-DB: legt vorher die Schemata an.
let private dbTestCase name body =
    testCase name (fun () ->
        Ledger.Persistence.initializeLedgerSchema ()
        global.Persistence.initializeDatabase ()
        body ())

let private setUpInLedger (number: string) (name: string) : Ledger.Depot.Depot =
    match Ledger.CommandHandlers.setUpDepot { Bank = Ledger.Depot.IngBank; DepotNumber = number; Name = name } |> run with
    | Ok depot -> depot
    | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"

[<Tests>]
let depotSettingsTests =
    // Geteilt: die In-Memory-DB (Kassenbuch, Depots); Depotnummern und Namen je Fall eindeutig.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING: Depot in der Karte wählen" [

        dbTestCase "Verbindungstest: Depots getrennt von den Konten, mit letzten vier Ziffern und Namen eines vorhandenen Kontos" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let known, fresh = depotNumber "1234", depotNumber "5678"
            let existing = setUpInLedger known $"{prefix} Depot"
            let probe = DepotProbe(accountsBody [ known, "Direkt-Depot"; fresh, "Direkt-Depot" ])
            let answer = connected probe
            Expect.equal (answer.BankAccounts |> List.map (fun a -> a.Iban)) [ giroIban ] "Depots stehen nicht in der Kontenliste"
            Expect.equal
                answer.OfferedDepots
                [ { Key = "1234"; Product = "Direkt-Depot"; LedgerAccountName = Some (accountOf existing).Name }
                  { Key = "5678"; Product = "Direkt-Depot"; LedgerAccountName = None } ]
                "Depots ohne Nummer"

        dbTestCase "Speichern: ein neues Depot ruft „Depot einrichten“ mit dem Namen aus dem Feld, Auffangkonto außerhalb des Budgets" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let number = depotNumber "1234"
            let probe = DepotProbe(accountsBody [ number, "Direkt-Depot" ])
            connected probe |> ignore
            Expect.equal (saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" $"  {prefix} Depot " ]) |> run) (Ok ()) "gespeichert"
            Expect.equal (probe.SetUps |> Seq.map (fun r -> r.DepotNumber, r.Name) |> List.ofSeq) [ number, $"{prefix} Depot" ] "Depot einrichten mit Name aus dem Feld"
            let depot = Expect.wantSome (depotFor number |> List.tryExactlyOne) "Depot im Kassenbuch"
            let account = accountOf depot
            Expect.equal account.Name $"{prefix} Depot" "Kontoname"
            Expect.equal account.BudgetAxis OutsideBudget "außerhalb des Budgets"
            Expect.equal account.Kind SecuritiesAccount "Wertpapierkonto"
            let (Ledger.Depot.DepotId id) = depot.Id
            Expect.equal probe.ChosenIds (Some [ id ]) "ing_depots trägt die Id"

        dbTestCase "Speichern: ein Depot, das es im Kassenbuch schon gibt, wird übernommen, kein zweites" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let number = depotNumber "1234"
            let existing = setUpInLedger number $"{prefix} Depot"
            let probe = DepotProbe(accountsBody [ number, "Direkt-Depot" ])
            connected probe |> ignore
            Expect.equal (saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" "" ]) |> run) (Ok ()) "gespeichert ohne Namen"
            Expect.isEmpty probe.SetUps "kein „Depot einrichten“"
            Expect.equal (depotFor number |> List.map (fun d -> d.Id)) [ existing.Id ] "genau ein Depot"
            let (Ledger.Depot.DepotId id) = existing.Id
            Expect.equal probe.ChosenIds (Some [ id ]) "das vorhandene gewählt"

        dbTestCase "Abwählen nimmt das Depot nur aus ing_depots, ein neues Häkchen übernimmt dasselbe Depot" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let number = depotNumber "1234"
            let probe = DepotProbe(accountsBody [ number, "Direkt-Depot" ])
            connected probe |> ignore
            saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" $"{prefix} Depot" ]) |> run |> ignore
            let depot = depotFor number |> List.exactlyOne
            Expect.equal (saveIngImportAccountsWith probe.Ports None (depotsOnly []) |> run) (Ok ()) "abgewählt"
            Expect.equal probe.ChosenIds (Some []) "nicht mehr gewählt"
            Expect.equal (depotFor number) [ depot ] "Depot bleibt"
            Expect.equal (accountOf depot).Name $"{prefix} Depot" "Konto bleibt"
            Expect.equal (saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" $"{prefix} anderer Name" ]) |> run) (Ok ()) "wieder gewählt"
            let (Ledger.Depot.DepotId id) = depot.Id
            Expect.equal probe.ChosenIds (Some [ id ]) "dasselbe Depot"
            Expect.equal probe.SetUps.Count 1 "nur einmal eingerichtet"

        // Je Regel ein Fall, dazu alle zugleich. Nach jeder Ablehnung ist nichts geschrieben.
        yield!
            [ "Schlüssel unbekannt", [ "1234" ], (fun _ -> [ choice "0000" "Depot" ]),
              [ "Depot …0000: das Depot steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen." ]
              "Schlüssel mehrdeutig", [ "4321"; "4321" ], (fun _ -> [ choice "4321" "Depot" ]),
              [ "Depot …4321: mehr als ein Depot der ING endet auf diese Ziffern, BB kann es nicht zuordnen." ]
              "mehr als drei Depots", [ "1111"; "2222"; "3333"; "4444" ],
              (fun prefix -> [ for key in [ "1111"; "2222"; "3333"; "4444" ] -> choice key $"{prefix} {key}" ]),
              [ "Höchstens 3 Depots, gewählt sind 4." ]
              "Schlüssel doppelt gewählt", [ "1234" ], (fun prefix -> [ choice "1234" $"{prefix} eins"; choice "1234" $"{prefix} zwei" ]),
              [ "Depot …1234: dieses Depot ist schon gewählt." ]
              "Name leer", [ "1234" ], (fun _ -> [ choice "1234" "  " ]),
              [ "Depot …1234: Kein Name für das Depot angegeben." ]
              "Name vergeben", [ "1234" ], (fun prefix -> [ choice "1234" $"{prefix} vergeben" ]),
              [ "Depot …1234: Ein Konto mit diesem Namen gibt es schon." ]
              "Name doppelt in derselben Wahl", [ "1234"; "5678" ], (fun prefix -> [ choice "1234" $"{prefix} neu"; choice "5678" $"{prefix} NEU" ]),
              [ "Depot …5678: Ein Konto mit diesem Namen gibt es schon." ]
              "alle zugleich", [ "1234"; "4321"; "4321"; "5678" ],
              (fun prefix -> [ choice "0000" "x"; choice "4321" "x"; choice "1234" ""; choice "5678" $"{prefix} vergeben" ]),
              [ "Höchstens 3 Depots, gewählt sind 4."
                "Depot …0000: das Depot steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen."
                "Depot …4321: mehr als ein Depot der ING endet auf diese Ziffern, BB kann es nicht zuordnen."
                "Depot …1234: Kein Name für das Depot angegeben."
                "Depot …5678: Ein Konto mit diesem Namen gibt es schon." ] ]
            |> List.map (fun (name, tails, choices, expected) ->
                dbTestCase $"Abgelehnt: {name}, weder Kassenbuch noch Settings geschrieben" <| fun () ->
                    let prefix = $"h6qw5-{Guid.NewGuid()}"
                    // „vergeben“: ein Konto mit diesem Namen gibt es im Kassenbuch (das Auffangkonto eines anderen Depots).
                    setUpInLedger (depotNumber "9999") $"{prefix} vergeben" |> ignore
                    let numbers = tails |> List.map depotNumber
                    let probe = DepotProbe(accountsBody (numbers |> List.map (fun n -> n, "Direkt-Depot")))
                    connected probe |> ignore
                    // Ohne Importkonto: die Ablehnung der Depots allein verhindert jedes Schreiben.
                    match saveIngImportAccountsWith probe.Ports None (depotsOnly (choices prefix)) |> run with
                    | Error (IngSettingsInvalid errors) -> Expect.equal errors expected "Meldungen"
                    | other -> failtest $"Ablehnung erwartet: %A{other}"
                    Expect.isEmpty probe.SetUps "kein „Depot einrichten“"
                    Expect.isEmpty (numbers |> List.collect depotFor) "kein Depot im Kassenbuch"
                    Expect.isNone probe.ChosenIds "ing_depots nicht geschrieben"
                    Expect.isFalse (probe.Values.ContainsKey importAccountsSettingKey) "Importkonten nicht geschrieben")

        dbTestCase "Speichern: genau drei Depots werden angenommen" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let tails = [ "1111"; "2222"; "3333" ]
            let numbers = tails |> List.map depotNumber
            let probe = DepotProbe(accountsBody (numbers |> List.map (fun n -> n, "Direkt-Depot")))
            connected probe |> ignore
            let choices = tails |> List.map (fun key -> choice key $"{prefix} {key}")
            Expect.equal (saveIngImportAccountsWith probe.Ports None (depotsOnly choices) |> run) (Ok ()) "gespeichert"
            Expect.equal probe.SetUps.Count 3 "drei eingerichtet"
            Expect.equal (probe.ChosenIds |> Option.map List.length) (Some 3) "drei gewählt"

        dbTestCase "Speichern scheitert mitten im Einrichten: nichts geschrieben, das nächste Speichern übernimmt das schon eingerichtete Depot" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let first, second = depotNumber "5678", depotNumber "1234"
            let probe = DepotProbe(accountsBody [ first, "Direkt-Depot"; second, "Direkt-Depot" ])
            connected probe |> ignore
            let choices = [ choice "5678" $"{prefix} fünf"; choice "1234" $"{prefix} eins" ]
            probe.FailingSetUp <- Some 2
            match saveIngImportAccountsWith probe.Ports None (depotsOnly choices) |> run with
            | Error (IngSettingsInvalid errors) -> Expect.equal errors [ "Depot …1234: Kassenbuch gesperrt." ] "Meldung am Depot"
            | other -> failtest $"Ablehnung erwartet: %A{other}"
            Expect.isNone probe.ChosenIds "ing_depots nicht geschrieben"
            Expect.isFalse (probe.Values.ContainsKey importAccountsSettingKey) "Importkonten nicht geschrieben"
            let setUpFirst = depotFor first |> List.exactlyOne
            probe.FailingSetUp <- None
            Expect.equal (saveIngImportAccountsWith probe.Ports None (depotsOnly choices) |> run) (Ok ()) "zweites Speichern"
            Expect.equal
                (probe.SetUps |> Seq.map (fun r -> r.DepotNumber) |> List.ofSeq)
                [ first; second; second ]
                "das erste Depot nur einmal eingerichtet"
            let (Ledger.Depot.DepotId firstId) = setUpFirst.Id
            let (Ledger.Depot.DepotId secondId) = (depotFor second |> List.exactlyOne).Id
            Expect.equal probe.ChosenIds (Some [ firstId; secondId ]) "beide gewählt, das erste übernommen"

        dbTestCase "Verbindungstest und Sicht zeigen den Namen des Kontos im Kassenbuch, nicht den des Depots" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let number = depotNumber "1234"
            let depot = setUpInLedger number $"{prefix} Depot"
            Ledger.Persistence.saveAccount { accountOf depot with Name = $"{prefix} Konto" } |> run
            let probe = DepotProbe(accountsBody [ number, "Direkt-Depot" ])
            let answer = connected probe
            Expect.equal (answer.OfferedDepots |> List.map (fun d -> d.LedgerAccountName)) [ Some $"{prefix} Konto" ] "Verbindungstest"
            Expect.equal (saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" "" ]) |> run) (Ok ()) "gewählt"
            let ing = Expect.wantSome (Server.Api.readSettingsForClient probe.Get |> run).Ing "ING-Sicht"
            Expect.equal (ing.Depots |> List.map (fun d -> d.DepotAccountName)) [ $"{prefix} Konto" ] "getSettings"

        dbTestCase "Importkonten und Depots landen in einem Aufruf in der Datenbank (setPlainSettings)" <| fun () ->
            let first, second = $"h6qw5-a-{Guid.NewGuid()}", $"h6qw5-b-{Guid.NewGuid()}"
            global.Persistence.Settings.setPlainSettings [ first, "[1]"; second, "[2]" ] |> run
            Expect.equal (global.Persistence.Settings.getSetting first |> run) (Some "[1]") "erster Wert"
            Expect.equal (global.Persistence.Settings.getSetting second |> run) (Some "[2]") "zweiter Wert"

        // Security: bei einer Nummer mit höchstens vier Ziffern wäre der Schlüssel die volle Depotnummer.
        dbTestCase "Ein Depot mit einer Nummer nicht länger als der Schlüssel wird nicht angeboten und ist nicht wählbar" <| fun () ->
            let probe = DepotProbe(accountsBody [ "1234", "Direkt-Depot"; " 56 78 ", "Direkt-Depot" ])
            let tested = testIngConnectionWith probe.Ports |> run
            let answer = Expect.wantOk tested "verbunden"
            Expect.isEmpty answer.OfferedDepots "kein Depot angeboten"
            Expect.equal (answer.BankAccounts |> List.map (fun a -> a.Iban)) [ giroIban ] "auch nicht als Konto"
            Expect.isFalse ((asJson tested).Contains "1234") "die kurze Nummer geht nicht als Schlüssel zum Client"
            match saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" "Depot" ]) |> run with
            | Error (IngSettingsInvalid errors) ->
                Expect.equal errors [ "Depot …1234: das Depot steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen." ] "nicht wählbar"
            | other -> failtest $"Ablehnung erwartet: %A{other}"
            Expect.isEmpty probe.SetUps "kein „Depot einrichten“"

        dbTestCase "Die volle Depotnummer und die IBAN eines Depots erreichen den Client nicht" <| fun () ->
            let prefix = $"h6qw5-{Guid.NewGuid()}"
            let number = depotNumber "1234"
            let iban = depotIban number
            let probe = DepotProbe(accountsBody [ number, "Direkt-Depot" ])
            let tested = testIngConnectionWith probe.Ports |> run
            Expect.isOk tested "verbunden"
            let refused = saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" "" ]) |> run
            Expect.isError refused "Name leer abgelehnt"
            let saved = saveIngImportAccountsWith probe.Ports None (depotsOnly [ choice "1234" $"{prefix} Depot" ]) |> run
            Expect.equal saved (Ok ()) "gespeichert"
            let settings = Server.Api.readSettingsForClient probe.Get |> run
            let ing = Expect.wantSome settings.Ing "ING-Sicht"
            Expect.equal ing.Depots [ { DepotLabel = "Direkt-Depot"; DepotKey = "1234"; DepotAccountName = $"{prefix} Depot" } ] "gewähltes Depot"
            for label, answer in [ "testIngConnection", asJson tested; "Speichern abgelehnt", asJson refused; "Speichern", asJson saved; "getSettings", asJson settings ] do
                Expect.isFalse (answer.Contains number) $"{label}: keine Depotnummer"
                Expect.isFalse (answer.Contains iban) $"{label}: keine IBAN des Depots"
            Expect.stringContains (asJson tested) "1234" "die letzten vier Ziffern stehen da"
            // Gegenprobe: dieselbe Prüfung (`asJson`) findet die Nummer in einem Server-Typ.
            let serverListed = Expect.wantSome (decodeKnownAccounts probe.Values[knownAccountsSettingKey]) "Kontenliste lesbar"
            Expect.stringContains (asJson serverListed) number "die Kontenliste im Server trägt sie"
    ]

[<Tests>]
let knownAccountsFormatTests =
    testList "ING: gespeicherte Kontenliste und Sicht der Depots" [
        // Gespeichert vor banking-import-h6qw5.
        testCase "Eine Kontenliste ohne accountNumber und depot bleibt lesbar, ohne Depots" <| fun () ->
            let old = """[{"iban":"DE02120300000000202051","productName":"Girokonto","statementsAllowed":true},{"iban":"DE00000000000000000999","productName":"Depot","statementsAllowed":false}]"""
            let listed = Expect.wantSome (decodeKnownAccounts old) "lesbar"
            Expect.equal (listed |> List.map (fun l -> l.Account.Iban, l.Kind))
                [ "DE02120300000000202051", BankAccount None; "DE00000000000000000999", BankAccount None ] "ohne Nummer, kein Depot"
            Expect.isEmpty (listedDepotsOf listed) "keine Depots"

        testCase "Wählbar ist nur ein Depot mit einer Nummer länger als der Schlüssel" <| fun () ->
            Expect.equal (ingListedKindOf true (Some "51234")) (Depot "51234") "fünf Ziffern"
            Expect.equal (ingListedKindOf true (Some "1234")) (UnselectableDepot (Some "1234")) "vier Ziffern"
            Expect.equal (ingListedKindOf true (Some " 12 34 ")) (UnselectableDepot (Some " 12 34 ")) "vier Ziffern mit Leerzeichen"
            Expect.equal (ingListedKindOf true None) (UnselectableDepot None) "ohne Nummer"
            Expect.equal (ingListedKindOf true (Some " ")) (UnselectableDepot None) "leer wie fehlend"
            Expect.equal (ingListedKindOf false (Some "1234")) (BankAccount (Some "1234")) "ohne HKWPD ein Konto"

        testCase "Eine leere accountNumber in der gespeicherten Kontenliste gilt wie eine fehlende" <| fun () ->
            let stored = """[{"iban":"DE00000000000000000777","productName":"Depot","statementsAllowed":false,"accountNumber":"","depot":true}]"""
            let listed = Expect.wantSome (decodeKnownAccounts stored) "lesbar"
            Expect.equal (listed |> List.map (fun l -> l.Kind)) [ UnselectableDepot None ] "ohne Nummer, nicht wählbar"

        testCase "Die neue Form trägt Depotnummer und Depot-Kennzeichen hin und zurück" <| fun () ->
            let listed : IngListedAccount list =
                [ { Account = { Iban = "DE00000000009999001234"; ProductName = "Direkt-Depot"; StatementsAllowed = false }
                    Kind = Depot "9999001234" }
                  { Account = { Iban = "DE02120300000000202051"; ProductName = "Girokonto"; StatementsAllowed = true }
                    Kind = BankAccount (Some "0000202051") }
                  { Account = { Iban = "DE00000000000000000777"; ProductName = "Depot"; StatementsAllowed = false }
                    Kind = UnselectableDepot None } ]
            Expect.equal (decodeKnownAccounts (encodeKnownAccounts listed)) (Some listed) "gleich"

        testCase "Ein gewähltes Depot, das die Kontenliste nicht mehr nennt, heißt „Depot“; eine unbekannte Id fällt weg" <| fun () ->
            let catchAll = LedgerAccountId (Guid.NewGuid())
            let depot : Ledger.Depot.Depot =
                { Id = Ledger.Depot.DepotId (Guid.NewGuid()); Bank = Ledger.Depot.IngBank; DepotNumber = "9999001234"; Name = "Altname"; CatchAllAccountId = catchAll }
            let account : LedgerAccount =
                { Id = catchAll; Name = "Mein Depot"; Kind = SecuritiesAccount; BudgetAxis = OutsideBudget; Link = BbOwned; Closed = false }
            Expect.equal
                (chosenDepotsOf [ depot.Id; Ledger.Depot.DepotId (Guid.NewGuid()) ] [] [ depot ] [ account ])
                [ { DepotLabel = "Depot"; DepotKey = "1234"; DepotAccountName = "Mein Depot" } ]
                "Label, Ziffern, Kontoname"
    ]
