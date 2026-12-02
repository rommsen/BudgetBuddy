/// Importschlüssel ING (ADR 0102 Punkt 4): Die ING liefert keine Referenz je Buchung, deshalb
/// bildet BB den Schlüssel aus dem Inhalt eines CAMT-Eintrags. Rein.
///
/// ACHTUNG: Kanonische Zeile, Normalisierung, Nummerierung und Hash sind festgeschrieben (Version
/// `v1` in der Zeile). Jede Änderung ergibt neue Schlüssel und bringt schon gebuchte Umsätze
/// doppelt nach YNAB. Eine Änderung geht nur mit neuer Version in der Zeile und eigenem ADR. Der
/// Regressionstest in `src/Tests/IngCamt052Tests.fs` hält feste Werte fest.
module Server.Ing.IngImportKey

open System
open System.Globalization
open System.Security.Cryptography
open System.Text
open Shared.Domain
open Server.Ing.Camt052

/// Version der kanonischen Zeile.
[<Literal>]
let LineVersion = "v1"

/// Präfix jedes ING-Schlüssels (ADR 0071 Punkt 5: jede Quelle ihr eigenes Präfix).
[<Literal>]
let KeyPrefix = "ING:"

/// Zahl der Hex-Zeichen aus SHA-256 im Schlüssel; mit `ING:` zusammen 32 Zeichen.
[<Literal>]
let HashLength = 28

// Kanonische Komposition (NFC) für lateinische Buchstaben mit einem diakritischen Zeichen
// (U+00C0 bis U+017F), je Zeichen ein Paar aus Grundbuchstabe und zusammengesetztem Zeichen.
// Eigene Tabelle statt `String.Normalize`: Server-Container (aspnet-alpine) und Testlauf
// (`InvariantGlobalization`) laufen ohne ICU, dort lässt `Normalize` Nicht-ASCII-Text
// unverändert. Mit ICU (lokal auf dem Mac) normalisierte es dagegen, der Schlüssel hinge dann
// davon ab, wo der Server läuft. Die Tabelle ist Teil von `v1` und wird nicht erweitert.
// Erzeugt aus der Unicode-Zerlegung (NFD) von U+00C0 bis U+017F, ADR zu banking-import-pg8ba.
let private compositionTable : (char * string) list =
    [ '\u0300', "AÀEÈIÌOÒUÙaàeèiìoòuù"
      '\u0301', "AÁEÉIÍOÓUÚYÝaáeéiíoóuúyýCĆcćLĹlĺNŃnńRŔrŕSŚsśZŹzź"
      '\u0302', "AÂEÊIÎOÔUÛaâeêiîoôuûCĈcĉGĜgĝHĤhĥJĴjĵSŜsŝWŴwŵYŶyŷ"
      '\u0303', "AÃNÑOÕaãnñoõIĨiĩUŨuũ"
      '\u0304', "AĀaāEĒeēIĪiīOŌoōUŪuū"
      '\u0306', "AĂaăEĔeĕGĞgğIĬiĭOŎoŏUŬuŭ"
      '\u0307', "CĊcċEĖeėGĠgġIİZŻzż"
      '\u0308', "AÄEËIÏOÖUÜaäeëiïoöuüyÿYŸ"
      '\u030A', "AÅaåUŮuů"
      '\u030B', "OŐoőUŰuű"
      '\u030C', "CČcčDĎdďEĚeěLĽlľNŇnňRŘrřSŠsšTŤtťZŽzž"
      '\u0327', "CÇcçGĢgģKĶkķLĻlļNŅnņRŖrŗSŞsşTŢtţ"
      '\u0328', "AĄaąEĘeęIĮiįUŲuų" ]

// `internal` nur, damit der Test die Größe der Tabelle `v1` festhalten kann.
let internal compositions : Map<char * char, char> =
    compositionTable
    |> List.collect (fun (mark, pairs) ->
        [ for i in 0..2 .. pairs.Length - 2 -> (pairs.[i], mark), pairs.[i + 1] ])
    |> Map.ofList

/// Setzt Grundbuchstabe und folgendes diakritisches Zeichen zusammen (Tabelle oben).
let private compose (text: string) : string =
    let result = StringBuilder(text.Length)
    for c in text do
        if result.Length > 0 then
            match Map.tryFind (result.[result.Length - 1], c) compositions with
            | Some composed -> result.[result.Length - 1] <- composed
            | None -> result.Append c |> ignore
        else
            result.Append c |> ignore
    result.ToString()

/// Normalisiert einen Text der kanonischen Zeile: NFC (Tabelle oben), jeder Lauf aus Leerraum
/// (`Char.IsWhiteSpace`, auch Tab, Zeilenumbruch, geschütztes Leerzeichen) wird ein Leerzeichen,
/// außen getrimmt.
let normalizeText (text: string) : string =
    let composed = compose text
    let result = StringBuilder(composed.Length)
    let mutable pendingSpace = false
    for c in composed do
        if Char.IsWhiteSpace c then
            pendingSpace <- result.Length > 0
        else
            if pendingSpace then result.Append ' ' |> ignore
            pendingSpace <- false
            result.Append c |> ignore
    result.ToString()

// Trenner der Felder ist `|`. Damit zwei verschiedene Feldfolgen nie dieselbe Zeile ergeben,
// werden `\` und `|` in Texten maskiert.
let private field (text: string) : string =
    (normalizeText text).Replace("\\", "\\\\").Replace("|", "\\|")

let private date (value: DateOnly) : string =
    value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

/// Die kanonische Zeile `v1` eines Eintrags, ohne laufende Nummer: Version, IBAN des Kontos,
/// Buchungstag, Valuta, Betrag in Cent mit Vorzeichen, Währung, Geschäftsvorfallcode, Name und
/// IBAN der Gegenseite, Verwendungszweck, getrennt mit `|`. Ein fehlendes Element ist leer.
let canonicalLine (entry: CamtEntry) : string =
    [ LineVersion
      field entry.AccountIban
      date entry.BookingDate
      entry.ValueDate |> Option.map date |> Option.defaultValue ""
      entry.AmountCents.ToString(CultureInfo.InvariantCulture)
      field entry.Currency
      field entry.BankTransactionCode
      field entry.CounterpartyName
      field entry.CounterpartyIban
      field entry.RemittanceInfo ]
    |> String.concat "|"

/// Der Schlüssel zu einer nummerierten Zeile: `ING:` plus die ersten 28 Hex-Zeichen (klein) von
/// SHA-256 über die Zeile in UTF-8.
let keyOfNumberedLine (numberedLine: string) : string =
    let hash = SHA256.HashData(Encoding.UTF8.GetBytes numberedLine)
    KeyPrefix + Convert.ToHexString(hash).ToLowerInvariant().Substring(0, HashLength)

/// Ein Eintrag mit kanonischer Zeile, laufender Nummer und Schlüssel.
type KeyedEntry = {
    Entry: CamtEntry
    /// Kanonische Zeile ohne Nummer.
    Line: string
    /// Laufende Nummer je gleicher Zeile innerhalb des Abrufs, ab 1.
    Number: int
    /// `ING:` plus 28 Hex-Zeichen, zusammen 32 Zeichen.
    Key: string
}

/// Nummeriert die Einträge eines Abrufs (alle Teile schon zusammengefügt) je gleicher kanonischer
/// Zeile 1, 2, 3 in Reihenfolge und bildet daraus die Schlüssel. Die Nummer hängt mit `|` an der
/// Zeile. Weil gleiche Zeilen austauschbar sind, hängt die Menge der Schlüssel allein von ihrer
/// Zahl ab, nicht von der Reihenfolge. Die IBAN steht in der Zeile, deshalb zählt jedes Konto für
/// sich.
let keyEntries (entries: CamtEntry list) : KeyedEntry list =
    entries
    |> List.mapFold
        (fun (seen: Map<string, int>) entry ->
            let line = canonicalLine entry
            let number = (Map.tryFind line seen |> Option.defaultValue 0) + 1
            let keyed = {
                Entry = entry
                Line = line
                Number = number
                Key = keyOfNumberedLine $"{line}|{number}"
            }
            keyed, Map.add line number seen)
        Map.empty
    |> fst

/// Übersetzung zu `BankTransaction`: `Id` ist der Schlüssel, `Reference` leer (die ING liefert
/// keine), Payee aus dem Namen der Gegenseite (leer heißt `None`), Memo aus dem Verwendungszweck,
/// beide normalisiert. `RawData` bleibt leer, damit keine Kontodaten ins Log gelangen.
let toBankTransaction (keyed: KeyedEntry) : BankTransaction =
    let entry = keyed.Entry
    let payee = normalizeText entry.CounterpartyName
    {
        Id = TransactionId keyed.Key
        BookingDate = entry.BookingDate.ToDateTime(TimeOnly.MinValue)
        Amount = { Amount = decimal entry.AmountCents / 100m; Currency = normalizeText entry.Currency }
        Payee = if payee = "" then None else Some payee
        Memo = normalizeText entry.RemittanceInfo
        Reference = ""
        RawData = ""
    }

/// Die Buchungen eines Abrufs eines Kontos: Schlüssel bilden und übersetzen.
let bankTransactionsOf (entries: CamtEntry list) : BankTransaction list =
    entries |> keyEntries |> List.map toBankTransaction
