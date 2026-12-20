/// Reine Memo-Formatierung ohne HTTP-Abhängigkeit, gemeinsam genutzt von
/// `Server.ImportPreparation` (bereitet den Import vor) und `Ledger.Domain` (baut das
/// Kassenbuch-Ereignis). Bis ynab-sync-h9s8f nutzte sie auch der YNAB-Client für den
/// gesendeten Request (ledger-jkb0f); eine zweite, unabhängige Kürzung wäre die
/// Fehlerklasse, die ledger-jkb0f behob (zwei Kopien laufen auseinander).
module Server.MemoFormatting

/// YNAB memo character limit (testing with 300, may need adjustment)
let memoLimit = 300

/// Compresses multiple consecutive whitespace characters into a single space
let compressWhitespace (text: string) =
    System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim()

/// Simple truncation for split memos (no reference needed - parent has it)
let truncateSplitMemo (memo: string) =
    let compressed = compressWhitespace memo
    if compressed.Length > memoLimit then
        compressed.Substring(0, memoLimit - 3) + "..."
    else
        compressed

/// Kürzt ein Memo auf die YNAB-Grenze (`memoLimit`), Leerraum zusammengezogen. Derselbe Weg wie bei einem Split; der
/// neutrale Name gilt für Memos ohne Split, etwa das Memo einer ING-Buchung (`IngImport.ingScheme`).
let truncateMemo (memo: string) : string = truncateSplitMemo memo
