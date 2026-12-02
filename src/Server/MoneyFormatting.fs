/// Beträge deutsch geschrieben (Tausenderpunkt, Dezimalkomma), gemeinsam genutzt von der Historie im Kassenbuch
/// (`Ledger.QueryHandlers.ReadModel`) und dem Grund „Bei der ING geändert?“ (`Server.Ing.IngImport`). Das Format ist
/// selbst gebaut, ohne Kulturdaten: der Server läuft im Alpine-Container ohne ICU, dort gibt es "de-DE" nicht und
/// `CultureInfo.GetCultureInfo "de-DE"` wirft (Historie lieferte HTTP 500, 2026-10-20). Die Währung hängt jeder
/// Aufrufer selbst an.
module Server.MoneyFormatting

open System.Globalization

let private germanNumbers =
    let n = NumberFormatInfo.InvariantInfo.Clone() :?> NumberFormatInfo
    n.NumberDecimalSeparator <- ","
    n.NumberGroupSeparator <- "."
    NumberFormatInfo.ReadOnly n

/// Der Betrag mit zwei Nachkommastellen und Tausenderpunkt, ohne Währung: `-1234.5m` wird „-1.234,50“.
let germanAmount (amount: decimal) : string = amount.ToString("N2", germanNumbers)
