module FactsheetCardTests

// design-system-hcexn: der Termin auf der Karte eines Steckbriefs. Liegt er in den nächsten 30 Tagen, steht er in
// Gelb mit „in N Tagen“. Geprüft an den Grenzen 0, 1, 2, 30 und 31 Tage, dazu ein Termin in der Vergangenheit und keiner.

open Expecto
open Client.DesignSystem

let private due = "Kündigung bis 31.12.2026"

[<Tests>]
let tests =
    testList "Karte eines Steckbriefs: Termin" [
        test "In 16 Tagen ist bald und nennt die Tage" {
            Expect.equal (Card.factsheetDue due (Some 16)) ("Kündigung bis 31.12.2026 · in 16 Tagen", true) "bald"
        }
        test "In genau 30 Tagen ist noch bald" {
            Expect.equal (Card.factsheetDue due (Some 30)) ("Kündigung bis 31.12.2026 · in 30 Tagen", true) "30 Tage"
        }
        test "In 31 Tagen ist nicht bald und steht ohne Tage" {
            Expect.equal (Card.factsheetDue due (Some 31)) (due, false) "31 Tage"
        }
        test "In 2 Tagen ist bald und steht in der Mehrzahl" {
            Expect.equal (Card.factsheetDue due (Some 2)) ("Kündigung bis 31.12.2026 · in 2 Tagen", true) "2 Tage"
        }
        test "Morgen steht in der Einzahl" {
            Expect.equal (Card.factsheetDue due (Some 1)) ("Kündigung bis 31.12.2026 · in 1 Tag", true) "1 Tag"
        }
        test "Heute steht als heute" {
            Expect.equal (Card.factsheetDue due (Some 0)) ("Kündigung bis 31.12.2026 · heute", true) "heute"
        }
        test "Ein vergangener Termin ist nicht bald" {
            Expect.equal (Card.factsheetDue due (Some -1)) (due, false) "vergangen"
        }
        test "Ohne Tage bleibt der Termin wie er ist" {
            Expect.equal (Card.factsheetDue "kein Termin" None) ("kein Termin", false) "kein Termin"
        }
    ]

[<Tests>]
let initialTests =
    testList "Karte eines Steckbriefs: Kachel" [
        test "Die Kachel zeigt den ersten Buchstaben des Anbieters groß, ohne führende Leerzeichen" {
            Expect.equal (Card.factsheetInitial "  kinoflux") "K" "erster Buchstabe groß"
        }
    ]

[<Tests>]
let countTests =
    testList "Sammeltopf: Zahl der Steckbriefe" [
        test "Ein Steckbrief steht in der Einzahl" {
            Expect.equal (Card.factsheetCountLabel 1) "1 Steckbrief" "1"
        }
        test "Zwei Steckbriefe stehen in der Mehrzahl" {
            Expect.equal (Card.factsheetCountLabel 2) "2 Steckbriefe" "2"
        }
        test "Kein Steckbrief steht in der Mehrzahl" {
            Expect.equal (Card.factsheetCountLabel 0) "0 Steckbriefe" "0"
        }
    ]
