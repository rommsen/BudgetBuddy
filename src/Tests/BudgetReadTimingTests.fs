module Tests.BudgetReadTimingTests

// budgeting-j0n8b: Ladezeit des Budgets je Schritt im Server-Log. Rein: `ReadTimer` und die Zeile mit Fake-Ticks. Über
// `Api.budgetApiWith`: je Feld `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` genau eine Zeile. Die Anzahlen
// der Kette prüft der Handler-Test in `BudgetWithoutYnabTests` auf eigener Datenbank.
//
// Stellen, die den Live-Anschluss prüfen (Test-Doktrin Punkt 3): `getBudgetMonth`, `getTargetCheck` und
// `getBudgetFrame` in `budgetApiWith` per Verhalten in `apiTests`; die gemessene Kette dieser Anfrage
// (`timedBbChainSource` mit `liveLedgerInputPort`) prüft der Strukturwächter in `StructureGuardTests`.

open System
open Expecto
open Shared.Domain
open Server.Budgeting.ReadTiming
open Tests.ReadTimingFixture

let private run x = Async.RunSynchronously x

/// Ticks, die je Aufruf um `step` steigen.
let private steppingTicks (step: int64) : unit -> int64 =
    let now = ref 0L
    fun () ->
        now.Value <- now.Value + step
        now.Value

let private done' = async { return () }

let private pureTests =
    testList "Ladezeit-Zeile (rein)" [
        // Gegenprobe: in `ReadTimer.add` die Summe durch Überschreiben ersetzt (`store[key] <- value`), dann steht
        // `monate_ms=5` und `kette_monate=1`, der Fall ist rot.
        testCase "Zwei Aufrufe desselben Schritts summieren sich, ein nicht gelaufener Schritt steht mit 0, Rest ist Gesamt ohne oberste Ebene" <| fun () ->
            // Je Aufruf 5 ms: Start, Anker (2 Aufrufe), Monate zweimal (je 2), Ende. Gesamt 35, Anker 5, Monate 10, Rest 20.
            let timer = ReadTimer(steppingTicks 5L, 1000L)
            let lines = Collections.Generic.List<string>()
            let work () =
                async {
                    do! timer.Time "anker" (fun () -> done')
                    do! timer.Time "monate" (fun () -> done')
                    timer.Count "kette_monate" 2
                    do! timer.Time "monate" (fun () -> done')
                    timer.Count "kette_monate" 1
                    return Ok ()
                }
            timedRead lines.Add timer "getBudgetMonth" (ChainRead "2031-11-01") false work |> run |> ignore
            Expect.equal
                (List.ofSeq lines)
                [ "Budget-Ladezeit: anfrage=getBudgetMonth monat=2031-11-01 ynab=nein ergebnis=ok gesamt_ms=35 anker_ms=5 summen_ms=0 ereignisse_bis_anker_ms=0 monate_ms=10 ereignisse_monate_ms=0 kb_kategorien_ms=0 kb_erste_buchung_ms=0 kb_aktivitaet_ms=0 kb_nicht_in_ynab_ms=0 kb_unkategorisiert_ms=0 kb_salden_ms=0 rest_ms=20 kette_monate=3 kategorien=0 ereignisse_bis_anker=0 ereignisse_monate=0 buchungen_nicht_in_ynab=0" ]
                "die Zeile"

        // Gegenprobe: in `ReadTimer.Time` die Dauer nach `return!` addiert statt im `finally`, dann fehlt `anker`.
        testCase "Wirft ein Schritt, zählt seine Dauer bis dahin und die Ausnahme geht weiter" <| fun () ->
            let timer = ReadTimer(steppingTicks 5L, 1000L)
            let threw =
                try
                    timer.Time "anker" (fun () -> async { return (failwith "Absturz" : unit) }) |> run
                    false
                with _ -> true
            Expect.isTrue threw "die Ausnahme geht weiter"
            Expect.equal timer.Millis (Map.ofList [ "anker", 5L ]) "die Dauer bis zur Ausnahme"

        // Gegenprobe: `max 0L` in `lineOf` entfernt, dann steht `rest_ms=-10`.
        testCase "Der Rest ist nie negativ" <| fun () ->
            let line = lineOf "getTargetCheck" (ChainRead "2031-11-01") true ReadOk 10L (Map.ofList [ "summen", 20L ]) Map.empty
            Expect.stringContains line " rest_ms=0 " "Rest 0"

        // Gegenprobe: in `timedRead` das Ergebnis immer als `ok` gewertet, dann sind `fehler` und `ausnahme` rot.
        testCase "Ein Fehler steht als fehler, eine Ausnahme als ausnahme und geht weiter, der Rahmen nur mit Gesamtzeit" <| fun () ->
            let lines = Collections.Generic.List<string>()
            timedRead lines.Add (ReadTimer(steppingTicks 1L, 1000L)) "getBudgetFrame" TotalOnly true (fun () -> async { return Error "kaputt" })
            |> run
            |> ignore
            let threw =
                try
                    timedRead lines.Add (ReadTimer(steppingTicks 1L, 1000L)) "getBudgetFrame" TotalOnly false (fun () ->
                        async { return (failwith "Absturz" : Result<unit, string>) })
                    |> run
                    |> ignore
                    false
                with _ -> true
            Expect.isTrue threw "die Ausnahme geht weiter"
            Expect.equal
                (List.ofSeq lines)
                [ "Budget-Ladezeit: anfrage=getBudgetFrame ynab=ja ergebnis=fehler gesamt_ms=1"
                  "Budget-Ladezeit: anfrage=getBudgetFrame ynab=nein ergebnis=ausnahme gesamt_ms=1" ]
                "zwei Zeilen"
    ]

/// Was `work` ins Server-Log schreibt.
let private stderrOf (work: unit -> unit) : string =
    let original = Console.Error
    use writer = new IO.StringWriter()
    Console.SetError writer
    try
        work ()
        writer.ToString()
    finally
        Console.SetError original

let private timingLines (log: string) : string list =
    log.Split('\n') |> Array.map (fun l -> l.Trim()) |> Array.filter (fun l -> l.StartsWith LinePrefix) |> List.ofArray

let private apiTests =
    // Geteilt: die In-Memory-DB der Anwendung (Rahmen, Monat, Targets prüfen lesen dort) und das Server-Log über
    // `Console.SetError`.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ladezeit über budgetApiWith" [
        // Nur Präsenz und Form, keine Anzahlen: die geteilte Datenbank hat fremde Anker und Buchungen. Gegenprobe je
        // Feld: die Messung im Feld entfernt (Handler direkt aufgerufen), dann fehlt seine Zeile.
        testCase "Monat, Targets prüfen und Rahmen schreiben je Anfrage genau eine Zeile, ein ungültiger Monat steht als ungültig" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            Ledger.Persistence.initializeLedgerSchema ()
            let setting (_: string) = async { return None }
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            let now = DateTime(2031, 11, 20, 9, 0, 0, DateTimeKind.Utc)
            let api = Server.Api.budgetApiWith setting noPort noPort (fun () -> now) TimeZoneInfo.Utc
            let call (work: unit -> unit) =
                let lines = stderrOf work |> timingLines
                Expect.hasLength lines 1 $"genau eine Zeile: {lines}"
                let pairs = pairsOf (List.head lines)
                for pair in pairs do
                    Expect.isTrue (pairShape.IsMatch pair) $"Form von {pair}"
                pairs
            let month = call (fun () -> api.getBudgetMonth "2031-11-01" |> run |> ignore)
            Expect.containsAll month [ "anfrage=getBudgetMonth"; "monat=2031-11-01"; "ynab=nein" ] "getBudgetMonth"
            let check = call (fun () -> api.getTargetCheck () |> run |> ignore)
            Expect.containsAll check [ "anfrage=getTargetCheck"; "monat=2031-11-01"; "ynab=nein" ] "getTargetCheck"
            let frame = call (fun () -> api.getBudgetFrame () |> run |> ignore)
            Expect.containsAll frame [ "anfrage=getBudgetFrame"; "ynab=nein" ] "getBudgetFrame"
            let invalid = call (fun () -> api.getBudgetMonth "2031-13-77 Miete" |> run |> ignore)
            Expect.containsAll invalid [ "anfrage=getBudgetMonth"; "monat=ungültig"; "ergebnis=fehler" ] "ungültiger Monat"

        // `ynab=ja` aus dem YNAB-Ziel der Anfrage: Token und Budget in den Fake-Einstellungen, der Port wirft vor jedem
        // Netzaufruf. Die Einstellungen sind eine lokale Funktion, es bleibt nichts zurückzusetzen. Gegenprobe: in
        // `budgetApiWith` `target.IsSome` durch `false` ersetzt, dann steht `ynab=nein`.
        testCase "Mit YNAB-Ziel steht ynab=ja, ein werfender Port als ausnahme" <| fun () ->
            let setting key =
                async {
                    return
                        if key = Server.YnabTarget.TokenSettingKey then Some "t"
                        elif key = Server.YnabTarget.BudgetSettingKey then Some "b"
                        else None
                }
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "kein YNAB im Test"
            let api = Server.Api.budgetApiWith setting noPort noPort (fun () -> DateTime(2031, 11, 20, 9, 0, 0, DateTimeKind.Utc)) TimeZoneInfo.Utc
            let threw = ref false
            let lines =
                stderrOf (fun () ->
                    try api.getBudgetFrame () |> run |> ignore with _ -> threw.Value <- true)
                |> timingLines
            Expect.isTrue threw.Value "die Ausnahme geht weiter"
            Expect.hasLength lines 1 $"genau eine Zeile: {lines}"
            Expect.containsAll (pairsOf (List.head lines)) [ "anfrage=getBudgetFrame"; "ynab=ja"; "ergebnis=ausnahme" ] "Ziel und Ausnahme"
    ]

[<Tests>]
let tests = testList "Ladezeit des Budgets im Server-Log" [ pureTests; apiTests ]
