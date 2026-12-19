/// MT535-Leser (ADR 0117 Punkt 4 und 7, Muster CAMT nach ADR 0102 Punkt 3): liest den Depotbestand, den der
/// FinTS-Sidecar je HIWPD-Segment unverändert von der ING durchreicht (`/v1/holdings`), zu einem `DepotHoldings`.
/// Anticorruption Layer vor dem Kassenbuch. Rein, ohne Netz, ohne Uhr und ohne Log.
///
/// Gelesen werden je Teil die Blöcke `GENL`, `FIN` und `ADDINFO`. Felder in Unterblöcken eines `FIN` (etwa `SUBBAL`
/// mit `:93C:`) gehören zum Unterbestand und bleiben ungelesen. Fehlen ISIN oder Stückzahl einer Position, ist das
/// ganze Dokument unlesbar; ein fehlendes optionales Feld wird `None`. Fehlermeldungen sind feste Sätze, sie zitieren
/// weder Dokumentinhalt noch ISIN, Depotnummer oder Betrag.
module Server.Ing.Mt535

open System
open System.Globalization
open System.Text
open Shared.Domain
open System.Text.RegularExpressions

/// Kurs einer Position.
type PositionPrice =
    /// `:90B::MRKT//ACTU/<Währung><Betrag>`: Kurs je Stück als Betrag.
    | PriceAmount of Money
    /// `:90A::MRKT//PRCT/<Prozent>`: Kurs in Prozent vom Nennwert (Anleihen).
    | PricePercent of decimal

/// Kurszeitpunkt einer Position.
type PriceTime =
    /// `:98C::PRIC//JJJJMMTThhmmss`: Tag und Uhrzeit, Ortszeit der Bank.
    | PricedAt of DateTime
    /// `:98A::PRIC//JJJJMMTT`: nur der Tag.
    | PricedOn of DateOnly

/// Eine Position (`FIN`-Block) des Depotbestands.
type DepotPosition = {
    /// ISIN aus `:35B:ISIN …`, Format und Prüfziffer geprüft.
    Isin: string
    /// WKN aus der Zeile `/<Land>/<WKN>` in `:35B:`, `None`, wenn die Zeile fehlt.
    Wkn: string option
    /// Name aus den übrigen Zeilen von `:35B:`, mit Leerzeichen verbunden. Latin-1 gelesen.
    Name: string
    /// Stückzahl aus `:93B::AGGR//UNIT/…`, auch Bruchstücke.
    Quantity: decimal
    /// Kurs aus `:90B::MRKT` oder `:90A::MRKT`.
    Price: PositionPrice option
    /// Handelsplatz aus `:94B::PRIC//…/<Platz>`, etwa ein MIC.
    MarketPlace: string option
    /// Kurszeitpunkt aus `:98C::PRIC`, ersatzweise `:98A::PRIC`.
    PriceTime: PriceTime option
    /// Positionswert aus `:19A::HOLD`.
    Value: Money option
    /// Einstandskurs je Stück aus der zweiten Zeile von `:70E::HOLD` (Kennziffer, Kurs, `+`, Währung). `None`, wenn
    /// das Feld fehlt oder die Zeile diese Form nicht hat.
    CostPrice: Money option
}

/// Der Depotbestand eines Abrufs, über alle Teile.
type DepotHoldings = {
    /// Stichtag aus `:98C::STAT` (ersatzweise `:98A::STAT`) im ersten Teil, der ihn trägt.
    StatementTime: PriceTime option
    /// Die Positionen in der Reihenfolge der Teile.
    Positions: DepotPosition list
    /// Gesamtwert aus `:19A::HOLP` im Block `ADDINFO`.
    Total: Money option
}

/// Warum ein Depotbestand nicht gelesen werden konnte.
type Mt535ReadError =
    | NotMt535
    | UnclosedBlock
    | MissingIsin
    | InvalidIsin
    | MissingQuantity
    | UnreadableValue of tag: string

/// Der feste Satz zu einem Lesefehler. Nennt nie Dokumentinhalt; `UnreadableValue` nennt nur das Feldkennzeichen.
let describeError (error: Mt535ReadError) : string =
    match error with
    | NotMt535 -> "Der Depotbestand der ING ist kein MT535-Dokument."
    | UnclosedBlock -> "Der Depotbestand der ING ist unvollständig (ein Block ist nicht geschlossen)."
    | MissingIsin -> "Eine Position im Depotbestand der ING nennt keine ISIN."
    | InvalidIsin -> "Eine Position im Depotbestand der ING hat keine gültige ISIN."
    | MissingQuantity -> "Eine Position im Depotbestand der ING nennt keine Stückzahl."
    | UnreadableValue tag -> $"Der Depotbestand der ING hat einen unlesbaren Wert im Feld {tag}."

// ============================================
// Felder und Blöcke
// ============================================

/// Ein Feld: Kennzeichen (`35B`, `90B`), Qualifier (`MRKT`, leer ohne `::`) und die Zeilen des Inhalts. Bei
/// `:35B:ISIN …` ist der Qualifier leer und die erste Zeile `ISIN …`; sonst steht in der ersten Zeile, was nach
/// `//` folgt.
type private Field = { Tag: string; Qualifier: string; Lines: string list }

let private tagPattern = Regex(@"^:(\d\d[A-Z]?):(.*)$", RegexOptions.Compiled)

/// Zerlegt den Text in Felder. Eine Zeile ohne Kennzeichen setzt das vorige Feld fort; `-` beendet die Nachricht.
let private fieldsOf (text: string) : Field list =
    let lines = text.Replace("\r\n", "\n").Split('\n')
    let fields = ResizeArray<string * string * ResizeArray<string>>()
    for line in lines do
        let m = tagPattern.Match line
        if m.Success then
            let tag = m.Groups[1].Value
            let rest = m.Groups[2].Value
            let qualifier, first =
                if rest.StartsWith ":" then
                    match rest.IndexOf("//", StringComparison.Ordinal) with
                    | -1 -> rest.Substring 1, ""
                    | i -> rest.Substring(1, i - 1), rest.Substring(i + 2)
                else "", rest
            fields.Add((tag, qualifier, ResizeArray [ first ]))
        elif fields.Count > 0 && line <> "-" && line <> "" then
            let (_, _, content) = fields[fields.Count - 1]
            content.Add line
    [ for (tag, qualifier, content) in fields -> { Tag = tag; Qualifier = qualifier; Lines = List.ofSeq content } ]

/// Ein Block der obersten Ebene (`GENL`, `FIN`, `ADDINFO`) mit seinen eigenen Feldern, ohne die Felder seiner
/// Unterblöcke.
type private Block = { Name: string; Fields: Field list }

let private blockName (field: Field) = field.Lines |> List.tryHead |> Option.defaultValue "" |> fun s -> s.Trim()

/// Teilt die Felder in Blöcke der obersten Ebene. Ein nicht geschlossener oder falsch geschlossener Block heißt, der
/// Teil ist abgeschnitten.
let private blocksOf (fields: Field list) : Result<Block list, Mt535ReadError> =
    let rec walk (fields: Field list) (stack: string list) (current: Field list) (blocks: Block list) =
        match fields with
        | [] -> if stack.IsEmpty then Ok(List.rev blocks) else Error UnclosedBlock
        | field :: rest ->
            match field.Tag, stack with
            | "16R", _ -> walk rest (blockName field :: stack) (if stack.IsEmpty then [] else current) blocks
            | "16S", [ top ] when top = blockName field ->
                walk rest [] [] ({ Name = top; Fields = List.rev current } :: blocks)
            | "16S", top :: (_ :: _ as outer) when top = blockName field -> walk rest outer current blocks
            | "16S", _ -> Error UnclosedBlock
            | _, [ _ ] -> walk rest stack (field :: current) blocks
            | _ -> walk rest stack current blocks
    walk fields [] [] []

let private find (tag: string) (qualifier: string) (fields: Field list) : Field option =
    fields |> List.tryFind (fun f -> f.Tag = tag && f.Qualifier = qualifier)

let private label (tag: string) (qualifier: string) = $":{tag}::{qualifier}"

// ============================================
// Werte
// ============================================

let private numberPattern = Regex(@"^(N?)(\d+)(,(\d*))?$", RegexOptions.Compiled)

/// Zahl im SWIFT-Format: Komma als Dezimaltrenner, auch ohne Nachkommastellen (`1,`), ohne Tausendertrenner.
let private numberOf (text: string) : decimal option =
    let m = numberPattern.Match(text.Trim())
    if not m.Success then None
    else
        let digits = m.Groups[2].Value + "." + (if m.Groups[4].Value = "" then "0" else m.Groups[4].Value)
        match Decimal.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) with
        | true, value -> Some(if m.Groups[1].Value = "N" then -value else value)
        | _ -> None

let private moneyPattern = Regex(@"^(N?)([A-Z]{3})(\d+(,\d*)?)$", RegexOptions.Compiled)

/// `<Währung><Betrag>`, etwa `EUR101,23`; ein führendes `N` vor der Währung macht den Betrag negativ.
let private moneyOf (text: string) : Money option =
    let m = moneyPattern.Match(text.Trim())
    if not m.Success then None
    else
        numberOf m.Groups[3].Value
        |> Option.map (fun amount ->
            { Amount = (if m.Groups[1].Value = "N" then -amount else amount); Currency = m.Groups[2].Value })

let private timeOf (text: string) : DateTime option =
    match DateTime.TryParseExact(text.Trim(), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None) with
    | true, value -> Some value
    | _ -> None

let private dayOf (text: string) : DateOnly option =
    match DateOnly.TryParseExact(text.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None) with
    | true, value -> Some value
    | _ -> None

let private firstLine (field: Field) = field.Lines |> List.tryHead |> Option.defaultValue ""

/// Liest ein optionales Feld: fehlt es, `None`; steht es da und ist unlesbar, ein Fehler mit seinem Kennzeichen.
let private optional (tag: string) (qualifier: string) (read: Field -> 'T option) (fields: Field list) =
    match find tag qualifier fields with
    | None -> Ok None
    | Some field ->
        match read field with
        | Some value -> Ok(Some value)
        | None -> Error(UnreadableValue(label tag qualifier))

/// Der Teil nach dem letzten `/` der ersten Zeile, etwa `ACTU/EUR101,23` zu `EUR101,23`.
let private afterLastSlash (field: Field) =
    let line = firstLine field
    line.Substring(line.LastIndexOf '/' + 1)

/// Kurszeitpunkt oder Stichtag: `:98C:` mit Uhrzeit vor `:98A:` mit Tag.
let private timeField (qualifier: string) (fields: Field list) : Result<PriceTime option, Mt535ReadError> =
    match optional "98C" qualifier (firstLine >> timeOf) fields with
    | Ok(Some time) -> Ok(Some(PricedAt time))
    | Error e -> Error e
    | Ok None -> optional "98A" qualifier (firstLine >> dayOf) fields |> Result.map (Option.map PricedOn)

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

let private costPricePattern = Regex(@"^\d(\d+(,\d*)?)\+([A-Z]{3})", RegexOptions.Compiled)

/// Einstandskurs aus `:70E::HOLD`: die zweite Zeile ist `<Kennziffer><Kurs>+<Währung>`, etwa `2100,5+EUR` für eine
/// Kennziffer 2 und einen Kurs von 100,5. Eine andere Form ist kein Fehler, der Einstand bleibt dann leer.
let private costPriceOf (field: Field) : Money option =
    match field.Lines with
    | _ :: second :: _ ->
        let m = costPricePattern.Match(second.Trim())
        if not m.Success then None
        else numberOf m.Groups[1].Value |> Option.map (fun amount -> { Amount = amount; Currency = m.Groups[3].Value })
    | _ -> None

let private positionOf (block: Block) : Result<DepotPosition, Mt535ReadError> =
    let fields = block.Fields
    let instrument = fields |> List.tryFind (fun f -> f.Tag = "35B")
    let isinLine = instrument |> Option.map firstLine |> Option.defaultValue ""
    if not (isinLine.StartsWith "ISIN ") then Error MissingIsin
    else
        let isin = isinLine.Substring(5).Trim()
        if not (isValidIsin isin) then Error InvalidIsin
        else
            let rest = instrument |> Option.map (fun f -> List.tail f.Lines) |> Option.defaultValue []
            let wkn, nameLines =
                match rest with
                | line :: names when line.StartsWith "/" ->
                    let wkn = line.Substring(line.LastIndexOf '/' + 1).Trim()
                    (if wkn = "" then None else Some wkn), names
                | names -> None, names
            let name = nameLines |> List.map (fun l -> l.Trim()) |> List.filter ((<>) "") |> String.concat " "
            match find "93B" "AGGR" fields with
            | None -> Error MissingQuantity
            | Some quantityField ->
                let quantityText = firstLine quantityField
                match
                    (if quantityText.StartsWith "UNIT/" then numberOf (quantityText.Substring 5) else None)
                with
                | None -> Error MissingQuantity
                | Some quantity ->
                    let price =
                        match optional "90B" "MRKT" (afterLastSlash >> moneyOf) fields with
                        | Ok None ->
                            optional "90A" "MRKT" (afterLastSlash >> numberOf) fields
                            |> Result.map (Option.map PricePercent)
                        | other -> other |> Result.map (Option.map PriceAmount)
                    let marketPlace =
                        find "94B" "PRIC" fields
                        |> Option.map afterLastSlash
                        |> Option.filter (fun s -> s.Trim() <> "")
                    match price, timeField "PRIC" fields, optional "19A" "HOLD" (firstLine >> moneyOf) fields with
                    | Error e, _, _
                    | _, Error e, _
                    | _, _, Error e -> Error e
                    | Ok price, Ok priceTime, Ok value ->
                        Ok {
                            Isin = isin
                            Wkn = wkn
                            Name = name
                            Quantity = quantity
                            Price = price
                            MarketPlace = marketPlace
                            PriceTime = priceTime
                            Value = value
                            CostPrice = find "70E" "HOLD" fields |> Option.bind costPriceOf
                        }

let private collect (results: Result<'T, 'E> list) : Result<'T list, 'E> =
    let folder acc next =
        match acc, next with
        | Error e, _ -> Error e
        | Ok _, Error e -> Error e
        | Ok items, Ok item -> Ok(item :: items)
    results |> List.fold folder (Ok []) |> Result.map List.rev

/// Liest die Blöcke eines Teils. Ein Teil ohne `GENL` ist kein MT535.
let private blocksOfPart (text: string) : Result<Block list, Mt535ReadError> =
    match blocksOf (fieldsOf text) with
    | Error e -> Error e
    | Ok blocks when blocks |> List.exists (fun b -> b.Name = "GENL") -> Ok blocks
    | Ok _ -> Error NotMt535

/// Liest die Teile eines Abrufs (je HIWPD-Segment einer, über Aufsetzpunkte) als Latin-1 und fügt die Positionen in
/// Reihenfolge zusammen. Ein Fehler in einem Teil ist ein Fehler des ganzen Abrufs. Ohne Teile ist der Bestand leer.
let readParts (parts: byte[] list) : Result<DepotHoldings, Mt535ReadError> =
    let latin1 = Encoding.Latin1
    match parts |> List.map (latin1.GetString >> blocksOfPart) |> collect with
    | Error e -> Error e
    | Ok partBlocks ->
        let blocks = List.concat partBlocks
        let ofName name = blocks |> List.filter (fun b -> b.Name = name)
        let statement =
            ofName "GENL"
            |> List.map (fun b -> timeField "STAT" b.Fields)
            |> collect
            |> Result.map (List.choose id)
        let total =
            ofName "ADDINFO"
            |> List.map (fun b -> optional "19A" "HOLP" (firstLine >> moneyOf) b.Fields)
            |> collect
            |> Result.map (List.choose id)
        match statement, ofName "FIN" |> List.map positionOf |> collect, total with
        | Error e, _, _
        | _, Error e, _
        | _, _, Error e -> Error e
        | Ok statement, Ok positions, Ok total ->
            Ok { StatementTime = List.tryHead statement; Positions = positions; Total = List.tryHead total }

/// Weicht die Summe der Positionswerte vom Gesamtwert ab? Gezählt werden die Positionswerte in der Währung des
/// Gesamtwerts. Ohne Gesamtwert gibt es nichts zu vergleichen.
let totalMismatch (holdings: DepotHoldings) : bool =
    match holdings.Total with
    | None -> false
    | Some total ->
        let sum =
            holdings.Positions
            |> List.choose (fun p -> p.Value)
            |> List.filter (fun v -> v.Currency = total.Currency)
            |> List.sumBy (fun v -> v.Amount)
        sum <> total.Amount

/// Die Logzeile, wenn die Summe der Positionswerte vom Gesamtwert abweicht. Ein fester Satz ohne Werte, ISINs oder
/// Depotnummer; der Bestand gilt trotzdem.
let consistencyLogLine (holdings: DepotHoldings) : string option =
    if totalMismatch holdings then
        Some "ING: Depotbestand gelesen, die Summe der Positionswerte weicht vom Gesamtwert ab."
    else None
