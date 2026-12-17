module Tests.FactsheetDeadlineTests

// factsheets-bzan0: die reine Terminregel der Steckbriefe in `Shared.Factsheets`, ohne Uhr. „Heute“ kommt als
// Parameter, die Fälle laufen am 15.12.2026, wo nichts anderes steht.

open System
open Expecto
open FsCheck
open Shared.Factsheets

let private day (y: int) (m: int) (d: int) = DateTime(y, m, d)
let private today = day 2026 12 15
let private months n = Some { Count = n; Unit = NoticeMonths }
let private weeks n = Some { Count = n; Unit = NoticeWeeks }
let private days n = Some { Count = n; Unit = NoticeDays }

let private running (until: DateTime option) (renews: int option) notice =
    runningDeadline today until renews notice

let private factsheet (state: FactsheetState) (until: DateTime option) : Factsheet =
    { Id = Guid.NewGuid()
      CategoryId = Guid.NewGuid()
      Kind = Insurance
      State = state
      Provider = Some "Beispiel Versicherung"
      CustomerNumber = None
      RunsUntil = until
      RenewsByMonths = Some 12
      NoticePeriod = months 3
      PortalUrl = None
      CancellationUrl = None
      DocumentsUrl = None
      Note = None
      PersonId = None
      CreatedAt = today
      ChangedAt = today }

[<Tests>]
let deadlineTests =
    testList "Terminregel der Steckbriefe" [
        testCase "Stichtag in der Zukunft: kündbar bis Ende minus Frist" <| fun () ->
            Expect.equal (running (Some (day 2027 6 30)) (Some 12) (months 3)) (CancelBy (day 2027 6 30, day 2027 3 30)) "Juni 2027"

        testCase "Stichtag heute zählt noch als kündbar" <| fun () ->
            Expect.equal (running (Some (day 2027 3 15)) (Some 12) (months 3)) (CancelBy (day 2027 3 15, today)) "heute"

        testCase "Stichtag gestern mit Verlängerung rollt in die nächste Periode" <| fun () ->
            Expect.equal (running (Some (day 2027 3 14)) (Some 12) (months 3)) (CancelBy (day 2028 3 14, day 2027 12 14)) "nächstes Jahr"

        testCase "mehrere verpasste Perioden springen auf die erste mit Stichtag heute oder später" <| fun () ->
            Expect.equal (running (Some (day 2020 1 31)) (Some 12) (months 1)) (CancelBy (day 2027 1 31, day 2026 12 31)) "sieben Perioden weiter"

        testCase "ohne Verlängerung endet der Vertrag von selbst, ohne Kündigungstermin" <| fun () ->
            Expect.equal (running (Some (day 2027 5 1)) None (months 3)) (EndsOn (day 2027 5 1)) "endet am"
            Expect.equal (running (Some today) None None) (EndsOn today) "heute endet er noch"

        testCase "ohne Verlängerung und mit Datum vor heute ist der Vertrag abgelaufen" <| fun () ->
            Expect.equal (running (Some (day 2026 12 14)) None (months 3)) (ExpiredOn (day 2026 12 14)) "abgelaufen am"

        testCase "ohne „läuft bis“ mit Frist ist der Vertrag jederzeit kündbar zu heute plus Frist" <| fun () ->
            Expect.equal (running None None (weeks 2)) (CancelAnytime (day 2026 12 29)) "zwei Wochen"
            Expect.equal (running None (Some 12) (months 1)) (CancelAnytime (day 2027 1 15)) "ein Monat, Verlängerung egal"

        testCase "ohne „läuft bis“ und ohne Frist gibt es keinen Termin" <| fun () ->
            Expect.equal (running None None None) NoDeadline "nichts"
            Expect.equal (running None (Some 12) None) NoDeadline "nur Verlängerung"

        testCase "ohne Frist ist der Stichtag das Ende der Periode selbst" <| fun () ->
            Expect.equal (running (Some today) (Some 1) None) (CancelBy (today, today)) "Ende heute"
            Expect.equal (running (Some (day 2026 12 14)) (Some 1) None) (CancelBy (day 2027 1 14, day 2027 1 14)) "nächster Monat"

        testCase "am Monatsende wandert der Tag nicht: 31.01. plus n Monate vom gespeicherten Datum aus" <| fun () ->
            let until = Some (day 2026 1 31)
            let at t = runningDeadline t until (Some 1) None
            Expect.equal (at (day 2026 2 10)) (CancelBy (day 2026 2 28, day 2026 2 28)) "Februar"
            Expect.equal (at (day 2026 3 5)) (CancelBy (day 2026 3 31, day 2026 3 31)) "März wieder am 31."
            Expect.equal (at (day 2026 4 5)) (CancelBy (day 2026 4 30, day 2026 4 30)) "April am 30."
            Expect.equal (at (day 2026 5 1)) (CancelBy (day 2026 5 31, day 2026 5 31)) "Mai wieder am 31."

        testCase "Schaltjahr: der 29.02. wird in Nicht-Schaltjahren zum 28.02. und kommt im Schaltjahr zurück" <| fun () ->
            let until = Some (day 2028 2 29)
            let at t = runningDeadline t until (Some 12) None
            Expect.equal (at (day 2028 3 1)) (CancelBy (day 2029 2 28, day 2029 2 28)) "2029"
            Expect.equal (at (day 2031 3 1)) (CancelBy (day 2032 2 29, day 2032 2 29)) "2032 wieder am 29."

        testCase "die Frist zählt in Tagen, Wochen und Monaten vom Ende der Periode zurück" <| fun () ->
            let until = Some (day 2027 1 31)
            Expect.equal (running until (Some 12) (days 30)) (CancelBy (day 2027 1 31, day 2027 1 1)) "30 Tage"
            Expect.equal (running until (Some 12) (weeks 6)) (CancelBy (day 2027 1 31, day 2026 12 20)) "6 Wochen"
            Expect.equal (running until (Some 12) (months 1)) (CancelBy (day 2027 1 31, day 2026 12 31)) "1 Monat"
            Expect.equal (running until (Some 12) (months 2)) (CancelBy (day 2028 1 31, day 2027 11 30)) "2 Monate verpasst"

        testCase "gekündigt endet am „läuft bis“, beendet hat keinen Termin, das Datum bleibt" <| fun () ->
            let cancelled = factsheet Cancelled (Some (day 2027 3 14))
            Expect.equal (deadlineOf today cancelled) (EndsOn (day 2027 3 14)) "gekündigt"
            Expect.equal cancelled.RunsUntil (Some (day 2027 3 14)) "gespeichertes Datum unverändert"
            Expect.equal (deadlineOf today (factsheet Cancelled (Some (day 2026 12 1)))) (ExpiredOn (day 2026 12 1)) "gekündigt und vorbei"
            Expect.equal (deadlineOf today (factsheet Cancelled None)) NoDeadline "gekündigt ohne Datum"
            Expect.equal (deadlineOf today (factsheet Ended (Some (day 2027 3 14)))) NoDeadline "beendet"
            Expect.equal (deadlineOf today (factsheet Running (Some (day 2027 3 14)))) (CancelBy (day 2028 3 14, day 2027 12 14)) "läuft"

        // Der benannte Invariant der Regel: Sie wählt die erste Periode, deren Stichtag nicht verpasst ist.
        testPropertyWithConfig
            { FsCheckConfig.defaultConfig with maxTest = 2000 }
            "für jedes Datum und jede gültige Verlängerung liegt der Stichtag heute oder später und der der Periode davor vor heute" <|
            Prop.forAll
                (Arb.fromGen (
                    gen {
                        let! todayOffset = Gen.choose (0, 365 * 60)
                        let! untilOffset = Gen.choose (-365 * 40, 365 * 40)
                        let! renews = Gen.choose (1, 120)
                        let! notice =
                            Gen.oneof [
                                Gen.constant None
                                Gen.choose (1, 730) |> Gen.map (fun n -> Some { Count = n; Unit = NoticeDays })
                                Gen.choose (1, 104) |> Gen.map (fun n -> Some { Count = n; Unit = NoticeWeeks })
                                Gen.choose (1, 24) |> Gen.map (fun n -> Some { Count = n; Unit = NoticeMonths })
                            ]
                        let t = day 2000 1 1 |> fun d -> d.AddDays(float todayOffset)
                        return t, t.AddDays(float untilOffset), renews, notice
                    }))
                (fun (t, until, renews, notice) ->
                    match runningDeadline t (Some until) (Some renews) notice with
                    | CancelBy (ending, lastDay) ->
                        let n =
                            Seq.initInfinite id
                            |> Seq.find (fun i -> periodEnd until renews i >= ending)
                        let previousMissed =
                            n = 0 || lastCancellationDay (periodEnd until renews (n - 1)) notice < t
                        periodEnd until renews n = ending
                        && lastDay = lastCancellationDay ending notice
                        && lastDay >= t
                        && previousMissed
                    | _ -> false)
    ]
