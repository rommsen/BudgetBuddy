/// Reine Payee-Auflösung ohne HTTP-Abhängigkeit, gemeinsam genutzt von
/// `Server.ImportPreparation` (bereitet den Import vor, bis banking-import-h71zn der YNAB-Request) und
/// `Ledger.Domain` (baut das Kassenbuch-Ereignis, das genau dieser Vorbereitung
/// entsprechen muss, ledger-jkb0f). Vorher fiel `YnabClient.buildTransactionRequest`
/// bei fehlendem Bank-Payee auf den festen Text "Unknown" zurück, das Kassenbuch-
/// Ereignis dagegen auf `None`: der nächste Spiegel-Lauf sah "Unknown" gegen `None`
/// und erzeugte ein falsches "in YNAB geändert"-Ereignis (Verifier-Fund, Iteration 1).
/// Eine zweite, unabhängige Kopie dieser Regel wäre genau die Fehlerklasse, die dieser
/// Task behebt (zwei Kopien laufen auseinander).
module Server.PayeeFormatting

/// Der Payee-Name eines importierten Umsatzes: ein aktiver Override hat Vorrang, sonst der
/// rohe Bank-Payee, sonst der feste Text "Unknown" (aus der YNAB-Zeit, unverändert). Liefert
/// niemals `None`.
let resolvePayeeName (payeeOverride: string option) (bankPayee: string option) : string =
    payeeOverride
    |> Option.orElse bankPayee
    |> Option.defaultValue "Unknown"
