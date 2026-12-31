module Tests.BuddyFlightTests

// design-system-bf7ry: wann Buddy fliegt. Reine Entscheidungen (`DeployFlight.decide`, `BuddyFlight.allowed`,
// `BuddyFlight.holdStarts`) und ihr Anschluss in `State.update`. Laden, Zeichnen und Merken laufen nur im Browser
// (`scripts/buddy-flug.test.mjs`).

open Expecto
open DeployFlight
open Client.DesignSystem

let private newDeploy : Check =
    { ServerVersion = Some "2026-12-22T12:00:00Z"; Remembered = Some "2026-12-21T08:00:00Z"; NewWorkerPending = false }

let private quiet = Pwa.initialState

[<Tests>]
let decideTests =
    testList "DeployFlight.decide" [
        testCase "eine andere Version als die gemerkte lässt Buddy fliegen und wird danach gemerkt" <| fun () ->
            Expect.equal (decide newDeploy quiet) (FlyThenRemember "2026-12-22T12:00:00Z") "Flug"
        testCase "dieselbe Version wie die gemerkte: kein Flug" <| fun () ->
            Expect.equal (decide { newDeploy with Remembered = newDeploy.ServerVersion } quiet) Stay "Neustart ohne Deploy"
        testCase "erster Besuch: sofort merken, ohne Flug" <| fun () ->
            Expect.equal (decide { newDeploy with Remembered = None } quiet) (RememberNow "2026-12-22T12:00:00Z") "merken"
        testCase "ohne Version vom Server weder Flug noch Merken" <| fun () ->
            Expect.equal (decide { newDeploy with ServerVersion = None } quiet) Stay "gemerkte Version bleibt"
            Expect.equal (decide unknown quiet) Stay "Fehler beim Lesen"
        testCase "wartet ein neuer Service Worker oder läuft das Neuladen, startet nichts und die Version bleibt ungemerkt" <| fun () ->
            Expect.equal (decide { newDeploy with NewWorkerPending = true } quiet) Stay "Worker wartet laut Browser"
            Expect.equal (decide newDeploy { quiet with UpdateWaiting = true }) Stay "Worker hat sich gemeldet"
            Expect.equal (decide newDeploy { quiet with Reloading = true }) Stay "Neuladen läuft"
    ]

[<Tests>]
let readTests =
    testList "DeployFlight.readOrUnknown" [
        testCase "ein Fehler beim Lesen zählt als unbekannt, also weder Flug noch Meldung" <| fun () ->
            let failing () : Async<Check> = async { return failwith "Server nicht erreichbar" }
            Expect.equal (readOrUnknown failing |> Async.RunSynchronously) unknown "Fehler"
        testCase "ohne Fehler kommt das Gelesene unverändert an" <| fun () ->
            Expect.equal (readOrUnknown (fun () -> async { return newDeploy }) |> Async.RunSynchronously) newDeploy "gelesen"
    ]

[<Tests>]
let triggerTests =
    testList "BuddyFlight" [
        testCase "Buddy fliegt nur, wenn ein Kopf zu sehen ist, ohne reduzierte Bewegung und nie zweimal zugleich" <| fun () ->
            Expect.isTrue (BuddyFlight.allowed true false false) "Kopf in Leiste, Rail oder Seitenleiste, nichts läuft"
            Expect.isFalse (BuddyFlight.allowed false false false) "kein Kopf, etwa beim Durchgehen am Handy"
            Expect.isFalse (BuddyFlight.allowed true true false) "reduzierte Bewegung"
            Expect.isFalse (BuddyFlight.allowed true false true) "ein Flug läuft"
        testCase "die Maus löst das Halten beim Ruhen aus, ein Finger beim Aufsetzen, beide nur, wenn Buddy fliegen darf" <| fun () ->
            Expect.isTrue (BuddyFlight.holdStarts "mouse" BuddyFlight.Rests true) "Maus ruht"
            Expect.isFalse (BuddyFlight.holdStarts "mouse" BuddyFlight.Presses true) "ein Mausklick hält nicht"
            Expect.isTrue (BuddyFlight.holdStarts "touch" BuddyFlight.Presses true) "Finger setzt auf"
            Expect.isFalse (BuddyFlight.holdStarts "touch" BuddyFlight.Rests true) "ein Finger ruht nicht darüber"
            Expect.isTrue (BuddyFlight.holdStarts "pen" BuddyFlight.Presses true) "Stift wie Finger"
            Expect.isFalse (BuddyFlight.holdStarts "mouse" BuddyFlight.Rests false) "Flug nicht erlaubt, Maus"
            Expect.isFalse (BuddyFlight.holdStarts "touch" BuddyFlight.Presses false) "Flug nicht erlaubt, Finger"
        testCase "mehr als 10 px Wegziehen bricht das Halten ab, in jede Richtung" <| fun () ->
            Expect.isFalse (BuddyFlight.pulledAway (100.0, 800.0) (110.0, 800.0)) "genau 10 px"
            Expect.isTrue (BuddyFlight.pulledAway (100.0, 800.0) (100.0, 789.0)) "11 px nach oben"
            Expect.isTrue (BuddyFlight.pulledAway (100.0, 800.0) (92.0, 808.0)) "schräg, je 8 px"
        testCase "nur das Loslassen nach dem Start eines Flugs führt nicht zur Übersicht" <| fun () ->
            Expect.isTrue (BuddyFlight.clickNavigates false 1.0) "ein Tipp"
            Expect.isFalse (BuddyFlight.clickNavigates true 1.0) "Loslassen nach dem Start"
            Expect.isTrue (BuddyFlight.clickNavigates true 0.0) "eine Taste nach dem Start"
    ]

[<Tests>]
let updateTests =
    testList "State.update (Flug nach einem Deploy)" [
        testCase "ein wartender Worker im Modell hält den Flug auf" <| fun () ->
            let model = RootModelFixture.rootModel Types.Overview
            Expect.equal (State.update (State.DeployFlightChecked newDeploy) model |> snd |> List.length) 1 "Flug"
            let waiting = { model with Pwa = { model.Pwa with UpdateWaiting = true } }
            Expect.isEmpty (State.update (State.DeployFlightChecked newDeploy) waiting |> snd) "erst neu laden"
    ]
