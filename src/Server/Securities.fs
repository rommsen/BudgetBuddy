/// Wertpapier-Kennungen, unabhängig von Bank und Format: gemeinsam genutzt vom MT535-Leser (`Server.Ing.Mt535`) und
/// der Prüfung an der Grenze (`Server.Validation`). Rein.
module Server.Securities

open System
open System.Text.RegularExpressions

/// ISIN: zwei Buchstaben Land, neun Zeichen, eine Prüfziffer nach Luhn über die Ziffernfolge (Buchstabe A = 10).
let isValidIsin (isin: string) : bool =
    if not (Regex.IsMatch(isin, @"^[A-Z]{2}[A-Z0-9]{9}[0-9]$")) then false
    else
        let digits =
            isin
            |> Seq.collect (fun c -> if Char.IsDigit c then string c else string (int c - int 'A' + 10))
            |> Seq.map (fun c -> int c - int '0')
            |> Array.ofSeq
        let sum =
            digits
            |> Array.rev
            |> Array.mapi (fun i d ->
                if i % 2 = 1 then
                    let doubled = d * 2
                    if doubled > 9 then doubled - 9 else doubled
                else d)
            |> Array.sum
        sum % 10 = 0
