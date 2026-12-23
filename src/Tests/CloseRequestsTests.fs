module CloseRequestsTests

// design-system-b4k7r: Androids Zurücktaste schloss kein Sheet, sie verließ die Seite. Der Test zählt alle Folgen aus
// Öffnen, Schließen, Druck und Wechsel der Breite auf und vergleicht mit einem Orakel, das Styleguide §7.1 nachschreibt
// (Doktrin Punkt 20). Dass der Browser den Watcher auslöst, prüft `scripts/zuruecktaste.test.mjs`.

open Expecto
open Client.DesignSystem.CloseRequests

type Step =
    | Opens of LayerKind
    /// ×, Speichern oder Seitenwechsel: die Ebene geht ohne die Zurücktaste zu.
    | ClosesOtherwise of LayerKind
    | Back
    | BecomesWide
    | BecomesNarrow
    /// Laufendes Speichern: `OnClose` tut nichts, bis es endet.
    | SavingToggled

/// Der Browser: ein Druck trifft den lebenden Watcher und verbraucht ihn, ohne Watcher geht er in den Verlauf.
type FakeBrowser() =
    let mutable live: (int * (unit -> unit)) list = []
    let mutable next = 0
    member val Most = 0 with get, set
    member val HistorySteps = 0 with get, set
    member _.Live = live.Length
    member this.Watch(onRequest: unit -> unit) =
        next <- next + 1
        let id = next
        live <- (id, onRequest) :: live
        this.Most <- max this.Most live.Length
        Some(fun () -> live <- live |> List.filter (fun (other, _) -> other <> id))
    member this.Press() =
        match live with
        | (id, onRequest) :: _ ->
            live <- live |> List.filter (fun (other, _) -> other <> id)
            onRequest ()
        | [] -> this.HistorySteps <- this.HistorySteps + 1

let kinds = [ Sheet; Dialog; DialogAboveSheet; Question ]
let idOf = function Sheet -> 0 | Dialog -> 1 | DialogAboveSheet -> 2 | Question -> 3

/// Was offen ist (zuletzt geöffnet vorn) und wie oft es im Verlauf zurückging, von Hand nachgeschrieben.
type Expected = { Open: LayerKind list; History: int; Wide: bool; Saving: bool }

let expect (e: Expected) (step: Step) : Expected =
    match step with
    | Opens kind -> { e with Open = kind :: e.Open }
    | ClosesOtherwise kind -> { e with Open = e.Open |> List.filter ((<>) kind) }
    | BecomesWide -> { e with Wide = true }
    | BecomesNarrow -> { e with Wide = false }
    | SavingToggled -> { e with Saving = not e.Saving }
    | Back when e.Wide || e.Open.IsEmpty -> { e with History = e.History + 1 }
    | Back when e.Saving -> e
    | Back ->
        let top = if List.contains DialogAboveSheet e.Open then DialogAboveSheet else e.Open.Head
        { e with Open = e.Open |> List.filter ((<>) top) }

/// Nur Schritte, die in dieser Lage vorkommen: jede Art ist höchstens einmal offen.
let stepsIn (e: Expected) : Step list =
    [ for kind in kinds do
          if List.contains kind e.Open then ClosesOtherwise kind else Opens kind
      Back
      SavingToggled
      if e.Wide then BecomesNarrow else BecomesWide ]

let start = { Open = []; History = 0; Wide = false; Saving = false }

let rec ways (length: int) (e: Expected) : Step list list =
    if length = 0 then [ [] ]
    else [ for step in stepsIn e do for rest in ways (length - 1) (expect e step) -> step :: rest ]

let private check (way: Step list) =
    let browser = FakeBrowser()
    let mutable wide = false
    let mutable saving = false
    let mutable ids: Map<LayerKind, int> = Map.empty
    let mutable nextId = 0
    let registry = Registry((fun () -> not wide), browser.Watch)
    let act step =
        match step with
        | Opens kind ->
            nextId <- nextId + 1
            let id = nextId
            ids <- ids.Add(kind, id)
            registry.Open { Id = id; Kind = kind; Close = fun () -> if not saving then registry.Remove id }
        | ClosesOtherwise kind -> registry.Remove ids[kind]
        | Back -> browser.Press()
        | BecomesWide -> wide <- true; registry.Sync()
        | BecomesNarrow -> wide <- false; registry.Sync()
        | SavingToggled -> saving <- not saving
    let mutable expected = start
    for step in way do
        act step
        expected <- expect expected step
        let watchers = if expected.Wide || expected.Open.IsEmpty then 0 else 1
        let actual = registry.Layers |> List.map (fun l -> l.Kind), browser.HistorySteps, browser.Live
        if actual <> (expected.Open, expected.History, watchers) then
            failtest $"%A{way}: nach %A{step} ist %A{actual}, erwartet %A{(expected.Open, expected.History, watchers)}"
    Expect.isLessThanOrEqual browser.Most 1 $"%A{way}: nie zwei Watcher zugleich"

[<Tests>]
let tests =
    testList "Zurücktaste schließt die oberste Ebene" [
        testCase "In jeder Folge aus Öffnen, Schließen, Druck, Speichern und Breite schließt ein Druck genau die oberste Ebene, ohne Ebene geht er in den Verlauf" <| fun () ->
            let all = ways 5 start
            Expect.isGreaterThan all.Length 10000 "die Aufzählung läuft"
            all |> List.iter check

        testCase "Öffnet das Schließen eine Rückfrage, trifft der nächste Druck sie und nicht das Sheet" <| fun () ->
            let browser = FakeBrowser()
            let registry = Registry((fun () -> true), browser.Watch)
            let calls = ResizeArray<string>()
            registry.Open
                { Id = 1; Kind = Sheet
                  Close = fun () ->
                      calls.Add "Sheet"
                      registry.Open { Id = 2; Kind = Question; Close = fun () -> calls.Add "Rückfrage"; registry.Remove 2 } }
            browser.Press()
            browser.Press()
            browser.Press()
            Expect.sequenceEqual calls [ "Sheet"; "Rückfrage"; "Sheet" ] "je Druck eine Ebene"
            Expect.equal browser.Most 1 "nie zwei Watcher zugleich"

        testCase "Ohne CloseWatcher im Browser bleiben die Ebenen, und kein Druck kommt an" <| fun () ->
            let registry = Registry((fun () -> true), fun _ -> None)
            registry.Open { Id = 1; Kind = Sheet; Close = fun () -> failtest "schließt nicht" }
            registry.Sync()
            registry.Remove 1
            Expect.isEmpty registry.Layers "zu"

        testCase "Esc gehört dem zuletzt geöffneten Dialog, ein Sheet oder eine Rückfrage darüber ändert das nicht" <| fun () ->
            let layer id kind = { Id = id; Kind = kind; Close = ignore }
            for a in kinds do
                for b in kinds do
                    let isDialog kind = (kind = Dialog || kind = DialogAboveSheet)
                    for layers in [ [ layer 1 a; layer 2 b ]; [ layer 2 b; layer 1 a ] ] do
                        Expect.equal (isTopmostDialog 2 layers) (isDialog b) $"oben %A{b} über %A{a}"
                        Expect.equal (isTopmostDialog 1 layers) (isDialog a && not (isDialog b)) $"unten %A{a} unter %A{b}"
            Expect.isFalse (isTopmostDialog 1 []) "nicht mehr offen"
    ]
