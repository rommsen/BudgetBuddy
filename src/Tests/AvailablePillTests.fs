module AvailablePillTests

// design-system-y63wj: der Ton der Pille Verfügbar kommt aus dem Vorzeichen des Betrags. Geprüft an den Grenzen,
// ein Cent über, genau und ein Cent unter 0.

open Expecto
open Client.DesignSystem

[<Tests>]
let tests =
    testList "Pille Verfügbar: Ton" [
        test "Ein Cent über 0 ist Geld da" {
            Expect.equal (Money.availableTone 0.01m) Money.HasMoney "0,01 € ist Geld da"
        }
        test "Genau 0 ist der gedämpfte Ton" {
            Expect.equal (Money.availableTone 0m) Money.Zero "0 € ist gedämpft"
        }
        test "Ein Cent unter 0 ist Minus" {
            Expect.equal (Money.availableTone -0.01m) Money.Minus "-0,01 € ist Minus"
        }
    ]
