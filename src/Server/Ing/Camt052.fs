/// CAMT-Leser (ADR 0102 Punkt 3): liest die camt.052.001.02-Dokumente, die der FinTS-Sidecar
/// unverändert von der ING durchreicht, zu einer Liste von Einträgen. Anticorruption Layer vor
/// der Schlüsselbildung (`IngImportKey`). Rein, ohne Netz und ohne Uhr.
///
/// Gelesen werden nur gebuchte Einträge (`Sts` = `BOOK`); ein anderer Status ist ein Fehler, kein
/// stilles Weglassen. Fehlende optionale Elemente werden leer (Text "" bzw. Valuta `None`).
/// Fehlermeldungen sind feste Sätze, sie zitieren weder Dokumentinhalt noch IBAN.
module Server.Ing.Camt052

open System
open System.Globalization
open System.IO
open System.Xml

/// Ein gebuchter Eintrag (`Ntry`) eines Kontoberichts.
type CamtEntry = {
    /// IBAN des Kontos, aus `Rpt/Acct/Id/IBAN`.
    AccountIban: string
    /// Buchungstag (`BookgDt`).
    BookingDate: DateOnly
    /// Valuta (`ValDt`), `None`, wenn das Element fehlt.
    ValueDate: DateOnly option
    /// Betrag in Cent, negativ bei `CdtDbtInd` = `DBIT`.
    AmountCents: int64
    /// Währung (`Amt/@Ccy`).
    Currency: string
    /// Geschäftsvorfallcode (`BkTxCd`) als `Domn/Cd/Fmly/Cd/SubFmlyCd/Prtry/Cd`, getrennt mit `/`,
    /// ein fehlender Teil bleibt leer an seinem Platz.
    BankTransactionCode: string
    /// Name der Gegenseite: bei einer Gutschrift der Zahler (`Dbtr`), bei einer Lastschrift der
    /// Empfänger (`Cdtr`).
    CounterpartyName: string
    /// IBAN der Gegenseite (`DbtrAcct` bzw. `CdtrAcct`).
    CounterpartyIban: string
    /// Verwendungszweck: alle `Ustrd` des Eintrags ohne Trenner aneinandergehängt.
    RemittanceInfo: string
}

/// Warum ein Dokument nicht gelesen werden konnte.
type CamtReadError =
    | NotReadableXml
    | NotCamt052
    | MissingAccountIban
    | EntryNotBooked
    | MissingCreditDebitIndicator
    | MissingAmount
    | MissingCurrency
    | MissingBookingDate
    | MultipleTransactionDetails

/// Der feste Satz zu einem Lesefehler. Nennt nie Dokumentinhalt oder IBAN.
let describeError (error: CamtReadError) : string =
    match error with
    | NotReadableXml -> "Der Kontoauszug der ING ist kein lesbares XML."
    | NotCamt052 -> "Der Kontoauszug der ING ist kein camt.052-Dokument."
    | MissingAccountIban -> "Ein Bericht im Kontoauszug der ING nennt keine IBAN des Kontos."
    | EntryNotBooked -> "Der Kontoauszug der ING enthält eine Buchung, die nicht gebucht ist (Status nicht BOOK)."
    | MissingCreditDebitIndicator -> "Eine Buchung im Kontoauszug der ING hat keine Richtung (CdtDbtInd)."
    | MissingAmount -> "Eine Buchung im Kontoauszug der ING hat keinen lesbaren Betrag."
    | MissingCurrency -> "Eine Buchung im Kontoauszug der ING hat keine Währung (Ccy)."
    | MissingBookingDate -> "Eine Buchung im Kontoauszug der ING hat keinen lesbaren Buchungstag."
    | MultipleTransactionDetails ->
        "Eine Buchung im Kontoauszug der ING enthält mehr als eine Transaktion (Sammelbuchung)."

// Navigation über den lokalen Namen, damit die Namespace-Version (camt.052.001.02 oder später)
// nicht an jeder Stelle mitgeschrieben werden muss. Das Wurzelelement wird einmal geprüft.

let private children (name: string) (node: XmlNode) : XmlElement list =
    [ for child in node.ChildNodes do
        match child with
        | :? XmlElement as el when el.LocalName = name -> yield el
        | _ -> () ]

let private child (name: string) (node: XmlNode) : XmlElement option =
    children name node |> List.tryHead

let rec private path (names: string list) (node: XmlNode) : XmlElement option =
    match names with
    | [] ->
        match node with
        | :? XmlElement as el -> Some el
        | _ -> None
    | name :: rest -> child name node |> Option.bind (path rest)

let private textAt (names: string list) (node: XmlNode) : string =
    path names node |> Option.map (fun el -> el.InnerText) |> Option.defaultValue ""

let private parseDate (text: string) : DateOnly option =
    let trimmed = text.Trim()
    // `DtTm` trägt Datum und Uhrzeit; der Tag sind die ersten zehn Zeichen.
    let datePart = if trimmed.Length > 10 then trimmed.Substring(0, 10) else trimmed
    match DateOnly.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None) with
    | true, date -> Some date
    | _ -> None

let private dateOf (element: string) (entry: XmlNode) : DateOnly option =
    match path [ element; "Dt" ] entry with
    | Some dt -> parseDate dt.InnerText
    | None ->
        path [ element; "DtTm" ] entry |> Option.bind (fun dtTm -> parseDate dtTm.InnerText)

let private statusOf (entry: XmlNode) : string =
    // camt.052.001.02 schreibt den Status direkt (`<Sts>BOOK</Sts>`), spätere Versionen als `Sts/Cd`.
    // Der Text von `Sts` ist in beiden Formen der Code; ein eigener Zweig für `Cd` ergäbe dasselbe.
    match child "Sts" entry with
    | Some sts -> sts.InnerText.Trim()
    | None -> ""

// Größter Betrag, dessen Cent noch in `int64` passen. Ein größerer Betrag ist kein lesbarer
// Betrag; ohne diese Grenze würfe `amount * 100m` bzw. `int64` eine Ausnahme aus dem reinen Leser.
let private maxAmount = decimal Int64.MaxValue / 100m

let private amountCentsOf (text: string) : int64 option =
    match Decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) with
    | true, amount when amount <= maxAmount ->
        let cents = amount * 100m
        if cents = Decimal.Truncate cents then Some(int64 cents) else None
    | _ -> None

/// Betrag in Cent (ohne Vorzeichen) und Währung aus `Amt` und `Amt/@Ccy`. Ohne lesbaren Betrag
/// `MissingAmount`, ohne Währung `MissingCurrency`. Die Währung bleibt wie im Dokument, die
/// Normalisierung macht der Schlüssel.
let private amountOf (entry: XmlNode) : Result<int64 * string, CamtReadError> =
    match child "Amt" entry |> Option.bind (fun amt -> amountCentsOf amt.InnerText |> Option.map (fun c -> c, amt)) with
    | None -> Error MissingAmount
    | Some(cents, amt) ->
        let currency = amt.GetAttribute "Ccy"
        if String.IsNullOrWhiteSpace currency then Error MissingCurrency else Ok(cents, currency)

/// Die eine Transaktion eines Eintrags (`NtryDtls/TxDtls`), `None` ohne Details. Mehr als ein
/// `NtryDtls` oder `TxDtls` ist eine Sammelbuchung; die liefert die ING laut Befund nicht, und
/// nur die erste zu lesen ergäbe einen Schlüssel aus unvollständigem Inhalt.
let private transactionDetailsOf (entry: XmlNode) : Result<XmlElement option, CamtReadError> =
    match children "NtryDtls" entry with
    | [] -> Ok None
    | [ entryDetails ] ->
        match children "TxDtls" entryDetails with
        | [] -> Ok None
        | [ details ] -> Ok(Some details)
        | _ -> Error MultipleTransactionDetails
    | _ -> Error MultipleTransactionDetails

let private bankTransactionCodeOf (entry: XmlNode) : string =
    [ textAt [ "BkTxCd"; "Domn"; "Cd" ] entry
      textAt [ "BkTxCd"; "Domn"; "Fmly"; "Cd" ] entry
      textAt [ "BkTxCd"; "Domn"; "Fmly"; "SubFmlyCd" ] entry
      textAt [ "BkTxCd"; "Prtry"; "Cd" ] entry ]
    |> String.concat "/"

let private readEntry (accountIban: string) (entry: XmlElement) : Result<CamtEntry, CamtReadError> =
    if statusOf entry <> "BOOK" then
        Error EntryNotBooked
    else
        let sign =
            match (textAt [ "CdtDbtInd" ] entry).Trim() with
            | "CRDT" -> Some 1L
            | "DBIT" -> Some -1L
            | _ -> None
        match sign with
        | None -> Error MissingCreditDebitIndicator
        | Some sign ->
            match amountOf entry with
            | Error e -> Error e
            | Ok(cents, currency) ->
                match dateOf "BookgDt" entry with
                | None -> Error MissingBookingDate
                | Some bookingDate ->
                    match transactionDetailsOf entry with
                    | Error e -> Error e
                    | Ok details ->
                        let party, partyAccount = if sign > 0L then "Dbtr", "DbtrAcct" else "Cdtr", "CdtrAcct"
                        let detailText names =
                            details |> Option.map (textAt names) |> Option.defaultValue ""
                        let remittance =
                            details
                            |> Option.bind (child "RmtInf")
                            |> Option.map (children "Ustrd" >> List.map (fun u -> u.InnerText) >> String.concat "")
                            |> Option.defaultValue ""
                        Ok {
                            AccountIban = accountIban
                            BookingDate = bookingDate
                            ValueDate = dateOf "ValDt" entry
                            AmountCents = sign * cents
                            Currency = currency
                            BankTransactionCode = bankTransactionCodeOf entry
                            CounterpartyName = detailText [ "RltdPties"; party; "Nm" ]
                            CounterpartyIban = detailText [ "RltdPties"; partyAccount; "Id"; "IBAN" ]
                            RemittanceInfo = remittance
                        }

let private collect (results: Result<'T, 'E> list) : Result<'T list, 'E> =
    let folder acc next =
        match acc, next with
        | Error e, _ -> Error e
        | Ok _, Error e -> Error e
        | Ok items, Ok item -> Ok(item :: items)
    results |> List.fold folder (Ok []) |> Result.map List.rev

let private readReport (report: XmlElement) : Result<CamtEntry list, CamtReadError> =
    let iban = (textAt [ "Acct"; "Id"; "IBAN" ] report).Trim()
    if iban = "" then
        Error MissingAccountIban
    else
        children "Ntry" report |> List.map (readEntry iban) |> collect

let private readXml (document: XmlDocument) : Result<CamtEntry list, CamtReadError> =
    let root = document.DocumentElement
    if isNull root
       || root.LocalName <> "Document"
       || not (root.NamespaceURI.StartsWith("urn:iso:std:iso:20022:tech:xsd:camt.052", StringComparison.Ordinal)) then
        Error NotCamt052
    else
        match child "BkToCstmrAcctRpt" root with
        | None -> Error NotCamt052
        | Some statement ->
            children "Rpt" statement |> List.map readReport |> collect |> Result.map List.concat

let private load (fill: XmlDocument -> XmlReaderSettings -> unit) : Result<CamtEntry list, CamtReadError> =
    // Keine DTD, kein Nachladen fremder Ressourcen: das Dokument kommt von außen.
    let settings = XmlReaderSettings(DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null)
    let document = XmlDocument(XmlResolver = null)
    try
        fill document settings
        readXml document
    with :? XmlException ->
        Error NotReadableXml

/// Liest ein Dokument aus Bytes (so liefert es der Sidecar nach Base64). Die Kodierung kommt aus
/// der XML-Deklaration.
let readBytes (bytes: byte[]) : Result<CamtEntry list, CamtReadError> =
    load (fun document settings ->
        use stream = new MemoryStream(bytes)
        use reader = XmlReader.Create(stream, settings)
        document.Load reader)

/// Liest ein Dokument aus einem String.
let readString (xml: string) : Result<CamtEntry list, CamtReadError> =
    load (fun document settings ->
        use text = new StringReader(xml)
        use reader = XmlReader.Create(text, settings)
        document.Load reader)

/// Liest die Teile eines Abrufs (Blättern über Aufsetzpunkte) und fügt ihre Einträge in
/// Reihenfolge zusammen. Ein Fehler in einem Teil ist ein Fehler des ganzen Abrufs.
let readParts (parts: byte[] list) : Result<CamtEntry list, CamtReadError> =
    parts |> List.map readBytes |> collect |> Result.map List.concat
