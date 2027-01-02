module Server.Validation

open System
open Shared.Domain
open Ledger.Bot.Domain

// ============================================
// Reusable Validators
// ============================================

let validateRequired (fieldName: string) (value: string) =
    if String.IsNullOrWhiteSpace(value) then
        Some $"{fieldName} ist erforderlich"
    else
        None

let validateLength (fieldName: string) (minLen: int) (maxLen: int) (value: string) =
    let len = value.Length
    if len < minLen || len > maxLen then
        Some $"{fieldName} muss zwischen {minLen} und {maxLen} Zeichen lang sein"
    else
        None

let validateRange (fieldName: string) (min: int) (max: int) (value: int) =
    if value < min || value > max then
        Some $"{fieldName} muss zwischen {min} und {max} liegen"
    else
        None

// ============================================
// Settings Validation
// ============================================

// Die Feldnamen heißen wie die Beschriftungen der Seite Einstellungen, der Text steht dort unter dem Feld.
let validateComdirectSettings (settings: ComdirectSettings) : Result<ComdirectSettings, string list> =
    let errors =
        [
            validateRequired "Client-ID" settings.ClientId
            validateRequired "Client-Secret" settings.ClientSecret
            validateRequired "Benutzername" settings.Username
            validateRequired "PIN" settings.Password
            // AccountId is optional
        ]
        |> List.choose id

    if errors.IsEmpty then Ok settings else Error errors

/// PIN für den FinTS-Dienst: 5 bis 64 Zeichen (ADR 0102 Punkt 5). Kurze Grenze der ING, die lange schützt den Rumpf des
/// Sidecars.
let fintsPinMinLength = 5
let fintsPinMaxLength = 64

let private pinErrors (pin: string) : string list =
    [ if pin.Length < fintsPinMinLength then $"{fintsPinErrorPrefix}hat mindestens {fintsPinMinLength} Zeichen."
      elif pin.Length > fintsPinMaxLength then $"{fintsPinErrorPrefix}hat höchstens {fintsPinMaxLength} Zeichen." ]

/// Benutzerkennung der ING, wie der FinTS-Dienst sie verlangt: außen ohne Leerraum. Die eine Stelle für Speichern
/// und Anfrage.
let normalizeIngUserId (userId: string) : string = (userId |> Option.ofObj |> Option.defaultValue "").Trim()

/// Eine YNAB-Konto-Id aus Text, außen getrimmt. `None`, wenn der Text keine Guid ist.
let parseYnabAccountId (text: string) : Guid option =
    match Guid.TryParse((text |> Option.ofObj |> Option.defaultValue "").Trim()) with
    | true, guid -> Some guid
    | _ -> None

/// Benutzerkennung und PIN der ING nach dem Zusammenführen mit den gespeicherten Werten. Die Kennung kommt
/// außen getrimmt zurück, so wie der FinTS-Dienst sie verlangt. Die PIN bleibt, wie sie ist.
let validateIngCredentials (credentials: IngCredentials) : Result<IngCredentials, string list> =
    let userId = normalizeIngUserId credentials.UserId
    let pin = credentials.Pin |> Option.ofObj |> Option.defaultValue ""
    let errors =
        [ if userId = "" then yield ingUserIdMissingText
          yield! pinErrors pin ]
    if errors.IsEmpty then Ok { UserId = userId; Pin = pin } else Error errors

/// Kennung bei Consors (Kontonummer mit Berechtigtennummer), wie die Bank sie verlangt: ohne Leerraum. So speichert
/// BB sie, und so benennt sie den Zugang im Anmelde-Gate.
let normalizeConsorsUserId (userId: string) : string =
    userId |> Option.ofObj |> Option.defaultValue "" |> String.filter (Char.IsWhiteSpace >> not)

let private isDigits (text: string) = text <> "" && text |> Seq.forall Char.IsAsciiDigit

/// Kennung und PIN bei Consors nach dem Zusammenführen mit den gespeicherten Werten. Die Kennung kommt ohne Leerraum
/// zurück, die PIN bleibt, wie sie ist (Längen wie bei der ING, sie sind die Grenzen des FinTS-Dienstes).
let validateConsorsCredentials (credentials: ConsorsCredentials) : Result<ConsorsCredentials, string list> =
    let userId = normalizeConsorsUserId credentials.UserId
    let pin = credentials.Pin |> Option.ofObj |> Option.defaultValue ""
    let errors =
        [ if userId = "" then yield consorsUserIdMissingText
          elif not (isDigits userId) then yield consorsUserIdInvalidText
          yield! pinErrors pin ]
    if errors.IsEmpty then Ok { UserId = userId; Pin = pin } else Error errors

/// Die TAN für Consors, wie der FinTS-Dienst sie annimmt: 4 bis 9 Ziffern, Leerraum fällt weg. Der Satz nennt die Eingabe
/// nicht.
let validateConsorsTan (tan: string) : Result<string, string> =
    let digits = tan |> Option.ofObj |> Option.defaultValue "" |> String.filter (Char.IsWhiteSpace >> not)
    if isDigits digits && digits.Length >= 4 && digits.Length <= 9 then Ok digits else Error consorsTanInvalidText

/// Höchstens zwei Importkonten der ING (Girokonto und Extra-Konto).
let ingMaxImportAccounts = 2

/// IBAN so, wie der FinTS-Dienst sie verlangt: großgeschrieben, ohne Leerraum.
let normalizeIban (iban: string) : string =
    (iban |> Option.ofObj |> Option.defaultValue "")
    |> String.filter (Char.IsWhiteSpace >> not)
    |> fun s -> s.ToUpperInvariant()

/// Die Art eines ING-Kontos aus seiner Produktbezeichnung, die eine Regel aus Shared (`Shared.Domain.ingAccountKindOf`).
let ingAccountKindOf (productName: string) : IngAccountKind = Shared.Domain.ingAccountKindOf productName

/// Prüft die Wahl der ING-Importkonten gegen die zuletzt gelieferte Kontenliste (`known`), das Importkonto
/// der Comdirect und die Konten mit Kassenbuch-Konto (`mirrored`, gespeichert als YNAB-Konto-Id, ADR 0118 Punkt 3). Alle Fehler gesammelt, je
/// Konto mit seiner Position; die IBAN steht in keiner Meldung. Ein Stichtag in der Zukunft ist erlaubt.
let validateIngImportAccounts
    (known: IngBankAccount list)
    (comdirectImportAccount: Guid option)
    (mirrored: Set<Guid>)
    (choices: IngImportAccountChoice list)
    : Result<IngImportAccount list, string list> =
    let indexed = choices |> List.mapi (fun i choice -> i + 1, choice)
    let ynabGuid (choice: IngImportAccountChoice) = parseYnabAccountId choice.YnabAccountId
    // Das Zielkonto heißt „Konto“ (ynab-sync-hvgyk, seit banking-import-h71zn der einzige Wortlaut).
    let target = "Konto"
    let countErrors =
        if List.length choices > ingMaxImportAccounts then
            [ $"Höchstens {ingMaxImportAccounts} ING-Konten, gewählt sind {List.length choices}." ]
        else []
    // Je Wahl entweder ihre Fehler oder das fertige Importkonto (infrastructure-hmg3f): die Werte, die die Prüfung
    // als vorhanden belegt, nimmt der Ok-Fall aus demselben Match statt sie danach noch einmal zu suchen.
    let checkChoice (position: int, choice: IngImportAccountChoice) : Result<IngImportAccount, string list> =
        // „Konto 1: …“: die Karte ING stellt die Meldung über den Anfang ans Konto (`ingAccountErrorPrefix`).
        let prefix = ingAccountErrorPrefix position
        let iban = normalizeIban choice.Iban
        let earlier = indexed |> List.takeWhile (fun (p, _) -> p < position)
        let knownAccount = known |> List.tryFind (fun (account: IngBankAccount) -> normalizeIban account.Iban = iban)
        let guid = ynabGuid choice
        let errors =
          [ match knownAccount with
            | None -> yield $"{prefix}das Konto steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen."
            | Some account when not account.StatementsAllowed ->
                yield $"{prefix}für dieses Konto erlaubt die ING keinen Umsatzabruf (HKCAZ)."
            | Some _ -> ()
            if earlier |> List.exists (fun (_, other) -> normalizeIban other.Iban = iban) then
                yield $"{prefix}dieses ING-Konto ist schon gewählt."
            match guid with
            | None -> yield $"{prefix}das {target} fehlt oder ist keine gültige Id."
            | Some guid ->
                if Some guid = comdirectImportAccount then
                    yield $"{prefix}das {target} ist schon das Importkonto der Comdirect."
                if earlier |> List.exists (fun (_, other) -> ynabGuid other = Some guid) then
                    yield $"{prefix}dieses {target} ist schon Ziel eines anderen ING-Kontos."
                // Konten über der Höchstzahl fragt der Server nicht beim Kassenbuch nach (`saveIngImportAccountsWith`),
                // sie sind schon mit „Höchstens …“ abgelehnt.
                if position <= ingMaxImportAccounts && not (mirrored.Contains guid) then
                    yield $"{prefix}zum Konto gibt es kein Kassenbuch-Konto."
            if choice.StartDate.IsNone then
                yield $"{prefix}der Stichtag fehlt." ]
        match errors, knownAccount, guid, choice.StartDate with
        | [], Some account, Some guid, Some startDate ->
            Ok { Iban = iban
                 Label = account.ProductName
                 Kind = ingAccountKindOf account.ProductName
                 YnabAccountId = YnabAccountId guid
                 StartDate = startDate.Date }
        // Heute erzeugt jeder fehlende Wert oben eine Meldung. Fällt eine davon einmal weg, darf die Wahl nicht still
        // aus den gespeicherten Konten verschwinden (`Error []` trüge nichts bei).
        | [], _, _, _ -> Error [ $"{prefix}die Wahl ist unvollständig." ]
        | errors, _, _, _ -> Error errors
    let results = indexed |> List.map checkChoice
    let accounts = results |> List.choose (function Ok account -> Some account | Error _ -> None)
    let accountErrors = results |> List.collect (function Ok _ -> [] | Error errors -> errors)
    match countErrors @ accountErrors with
    | [] -> Ok accounts
    | errors -> Error errors

let validateSyncSettings (settings: SyncSettings) : Result<SyncSettings, string list> =
    let errors =
        [
            if settings.DaysToFetch < 1 || settings.DaysToFetch > 90 then
                Some "Abzurufende Tage müssen zwischen 1 und 90 liegen"
            else
                None
            // ADR 0093 Punkt 9: das Auswahlfeld bietet Stufen von 1 bis 24 Stunden, der Server nimmt jeden Wert dazwischen.
            if settings.AutoFetchIntervalMinutes < 60 || settings.AutoFetchIntervalMinutes > 1440 then
                Some "Intervall muss zwischen 60 und 1440 Minuten liegen"
            else
                None
        ]
        |> List.choose id

    if errors.IsEmpty then Ok settings else Error errors

/// Höchstzahl der Sitzungen, die „Historie“ auf einmal liest (`getSyncHistory`); der Client fragt 10.
let syncHistoryMaxCount = 50

/// Die Anzahl für `getSyncHistory`, begrenzt auf 1 bis `syncHistoryMaxCount`, bevor sie an `LIMIT` geht.
let syncHistoryCountOf (count: int) : int =
    max 1 (min syncHistoryMaxCount count)

// ============================================
// Rules Validation
// ============================================

let validateRuleName (name: string) : string option =
    match validateRequired "Regelname" name with
    | Some err -> Some err
    | None -> validateLength "Regelname" 1 100 name

let validatePattern (pattern: string) : string option =
    match validateRequired "Muster" pattern with
    | Some err -> Some err
    | None -> validateLength "Muster" 1 500 pattern

let validatePayeeOverride (payee: string option) : string option =
    match payee with
    | Some p when String.IsNullOrWhiteSpace(p) -> Some "Payee-Override darf nicht leer sein"
    | Some p -> validateLength "Payee-Override" 1 200 p
    | None -> None

/// Obergrenze eines Betrags in Verschieben, Zuweisen und als Bedingung einer Regel. Liegt weit über jedem echten
/// Betrag und weit unter dem, was beim Rechnen in Milliunits überliefe.
[<Literal>]
let MaxBudgetAmount = 1000000m

/// Der Betrag als Bedingung einer Regel (ADR 0128): in Euro, größer als 0 (BB vergleicht ohne Vorzeichen) und auf den Cent.
let validateRuleAmount (amount: Money option) : string option =
    match amount with
    | None -> None
    | Some money when money.Currency <> "EUR" -> Some "Der Betrag der Regel muss in Euro sein"
    | Some money when money.Amount <= 0m -> Some "Der Betrag der Regel muss größer als 0 sein"
    | Some money when money.Amount > MaxBudgetAmount -> Some "Der Betrag der Regel geht höchstens bis 1.000.000,00 €"
    | Some money when not (Shared.Budgeting.isOnTenMilliunits money) -> Some "Der Betrag der Regel hat höchstens zwei Nachkommastellen"
    | Some _ -> None

/// Je anderer Regel höchstens eine Antwort, sonst wäre offen, welche gilt.
let private validatePrecedenceAnswers (answers: PrecedenceAnswer list) : string option =
    let against = answers |> List.map (fun answer -> answer.Against)
    if List.length (List.distinct against) < against.Length then Some "Je Regel ist nur eine Antwort zum Vorrang möglich" else None

/// `setRulePrecedence`: mindestens eine andere Regel, und keine gewinnt gegen sich selbst.
let validateRulePrecedence (winner: RuleId) (losers: RuleId list) : Result<unit, string list> =
    if losers.IsEmpty then Error [ "Es fehlt die Regel, gegen die der Vorrang gilt" ]
    elif losers |> List.contains winner then Error [ "Eine Regel kann nicht gegen sich selbst gewinnen" ]
    else Ok ()

/// `undoRulePrecedence`: dieselben Prüfungen, und der frühere Stand nennt nur die Paare, um die es geht.
let validatePrecedenceUndo (undo: PrecedenceUndo) : Result<unit, string list> =
    let isOfThesePairs (previous: RulePrecedence) =
        (previous.Winner = undo.Winner && List.contains previous.Loser undo.Losers)
        || (previous.Loser = undo.Winner && List.contains previous.Winner undo.Losers)
    validateRulePrecedence undo.Winner undo.Losers
    |> Result.bind (fun () ->
        if undo.Previous |> List.forall isOfThesePairs then Ok ()
        else Error [ "Der frühere Vorrang gehört nicht zu diesen Regeln" ])

let validateNewRule (rule: NewRule) : Result<NewRule, string list> =
    let errors =
        [
            validateRuleName rule.Name
            validatePattern rule.Pattern
            validatePayeeOverride rule.PayeeOverride
            validateRuleAmount rule.Amount
            validatePrecedenceAnswers rule.Precedence
        ]
        |> List.choose id

    if errors.IsEmpty then Ok rule else Error errors

let validateRuleChange (change: RuleChange) : Result<RuleChange, string list> =
    let errors =
        [
            change.Name |> Option.bind validateRuleName
            change.Pattern |> Option.bind validatePattern

            match change.PayeeOverride with
            | PayeeOverrideChange.Set payee -> validatePayeeOverride (Some payee)
            | PayeeOverrideChange.Keep | PayeeOverrideChange.Remove -> None

            match change.Amount with
            | RuleAmountChange.Set amount -> validateRuleAmount (Some amount)
            | RuleAmountChange.Keep | RuleAmountChange.Remove -> None

            validatePrecedenceAnswers change.Precedence
        ]
        |> List.choose id

    if errors.IsEmpty then Ok change else Error errors

/// Eine gelöschte Regel, die „Rückgängig“ zurückbringt (categorization-n3sxw): dieselben Prüfungen wie beim
/// Anlegen, dazu die Kategorie (die beim Anlegen aus BBs Liste kommt).
let validateRuleRestore (restore: RuleRestore) : Result<RuleRestore, string list> =
    let errors =
        [
            validateRuleName restore.Rule.Name
            validatePattern restore.Rule.Pattern
            validatePayeeOverride restore.Rule.PayeeOverride
            validateRuleAmount restore.Rule.Amount
            (let (YnabCategoryId categoryId) = restore.Rule.CategoryId
             if categoryId = Guid.Empty then Some "Kategorie ist erforderlich" else None)
            if String.IsNullOrWhiteSpace restore.Rule.CategoryName then Some "Kategoriename ist erforderlich" else None
        ]
        |> List.choose id

    if errors.IsEmpty then Ok restore else Error errors

// ============================================
// Beträge und Buchungsdatum (Neue Buchung, Betrag ändern)
// ============================================

let AmountMissingText = "Bitte einen Betrag eingeben."
let AmountNotPositiveText = "Der Betrag muss größer als 0 sein, die Richtung steht in Ausgabe oder Einnahme."
let AmountTooManyDecimalsText = "Der Betrag hat höchstens zwei Nachkommastellen."
let AmountTooLargeText = "Der Betrag ist zu groß."
let AmountDirectionUnknownText = $"Unbekannte Richtung, erlaubt sind '{AmountDirectionOutflow}' und '{AmountDirectionInflow}'."
let DateInFutureText = "Das Datum liegt in der Zukunft."
let DateTooOldText = "Das Datum liegt mehr als fünf Jahre zurück."

/// Die Obergrenze eines Betrags bei "Neue Buchung" (`validateManualTransaction`) und "Betrag ändern". Sie hält
/// auch die Milliunits im Wertebereich von `Encode.int` an der YNAB-Grenze.
let MaxEntryAmount = 1_000_000m

// ============================================
// Transaction Validation
// ============================================

/// Prüft eine erfasste Buchung ("Neue Buchung", über `validateLedgerBooking`), bevor sie zu YNAB geht: Betrag größer
/// als 0, höchstens zwei Nachkommastellen und nicht über `MaxEntryAmount`, Datum nicht in der Zukunft und höchstens
/// fünf Jahre zurück, Payee und Memo nicht zu lang. Sammelt alle Fehler als deutsche Sätze.
/// `today` ist der Berliner Kalendertag (infrastructure-p747v): der Container läuft auf UTC.
let validateManualTransaction (today: DateTime) (request: ManualTransactionRequest) : Result<ManualTransactionRequest, string list> =
    let errors =
        [
            (if request.Amount <= 0m then Some AmountNotPositiveText else None)
            (if request.Amount > 0m && Decimal.Round(request.Amount, 2) <> request.Amount then Some AmountTooManyDecimalsText
             else None)
            (if request.Amount > MaxEntryAmount then Some AmountTooLargeText else None)
            // Payee is optional (YNAB allows payee-less transactions); only cap the length
            (if String.IsNullOrWhiteSpace request.PayeeName then None
             else validateLength "Payee" 1 200 request.PayeeName)
            (if request.Date.Date > today then Some DateInFutureText else None)
            (if request.Date.Date < today.AddYears(-5) then Some DateTooOldText else None)
            (match request.Memo with
             | Some m -> validateLength "Memo" 0 500 m
             | None -> None)
        ]
        |> List.choose id

    if errors.IsEmpty then Ok request else Error errors

// ============================================
// Budget (budgeting-k7wmd)
// ============================================

/// Ein Monat an der Grenze ist sein Erster als "JJJJ-MM-01".
let private tryParseMonthKey (key: string) : DateTime option =
    match
        DateTime.TryParseExact(
            key,
            "yyyy-MM-dd",
            Globalization.CultureInfo.InvariantCulture,
            Globalization.DateTimeStyles.None
        )
    with
    | true, date when date.Day = 1 -> Some date
    | _ -> None

let private monthKeyError (key: string) : string =
    $"Ungültiger Monat: '{key}'. Erwartet wird der Monatserste als JJJJ-MM-01."

/// Prüft den Monat an der Grenze, ein Meldungstext für alle Endpoints (ADR 0074).
let validateMonthKey (key: string) : Result<string, string> =
    match tryParseMonthKey key with
    | Some _ -> Ok key
    | None -> Error (monthKeyError key)

/// Prüft den Monat für "Targets anwenden". Strenger als das Lesen: ein vergangener Monat ist
/// lesbar, dort werden aber keine Targets angewendet. Künftige Monate außerhalb des Fensters
/// entscheidet YNAB (404).
let validateTargetsMonth (current: string) (key: string) : Result<string, string> =
    validateMonthKey key
    |> Result.bind (fun month ->
        if Shared.Budgeting.targetsAllowed (Shared.Budgeting.monthKind current month) then
            Ok month
        else
            Error "Targets anwenden geht in vergangenen Monaten nicht.")

/// Prüft den Monat für "Ausblenden" an der Leiste Monatserster (budgeting-m3x7f). Die Leiste gibt es im laufenden und
/// in kommenden Monaten (`targetsAllowed`, wie der Kopfknopf im Client), ein vergangener Monat wird abgelehnt.
let validateMonthStartMonth (current: string) (key: string) : Result<string, string> =
    validateMonthKey key
    |> Result.bind (fun month ->
        if Shared.Budgeting.targetsAllowed (Shared.Budgeting.monthKind current month) then
            Ok month
        else
            Error "Ausblenden geht in vergangenen Monaten nicht.")

/// Die Ablehnung einer leeren Befehls-Id (ADR 0084 Punkt 8). Eine Id, die keine Guid ist, scheitert schon
/// beim Deserialisieren.
[<Literal>]
let EmptyCommandIdText = "Befehls-Id ist leer."

let private commandIdErrors (commandId: Guid option) : string list =
    match commandId with
    | Some id when id = Guid.Empty -> [ EmptyCommandIdText ]
    | _ -> []

/// Prüft das Übernehmen von "Targets anwenden": den Monat wie `validateTargetsMonth` und die Befehls-Id der
/// gezeigten Vorschau, alle Fehler zugleich.
let validateTargetsApply (current: string) (key: string) (shown: Shared.Budgeting.TargetPreview) : Result<string, string list> =
    let month = validateTargetsMonth current key
    let errors =
        [ match month with
          | Error message -> message
          | Ok _ -> ()
          yield! commandIdErrors shown.CommandId ]
    match month with
    | Ok firstDay when errors.IsEmpty -> Ok firstDay
    | _ -> Error errors

/// Der Monat als Monatserster; eine Anfrage ohne Kategorie ist keine (budgeting-m1bce). Alle Fehler
/// zugleich, wie an der übrigen API-Grenze.
let validateCategoryMonthQuery (query: Shared.Domain.CategoryMonthQuery) : Result<DateTime, string list> =
    let month = tryParseMonthKey query.Month
    let errors =
        [ if query.CategoryId = Guid.Empty then
              "Die Kategorie fehlt."
          if month.IsNone then
              monthKeyError query.Month ]
    match month with
    | Some firstDay when errors.IsEmpty -> Ok firstDay
    | _ -> Error errors

/// Prüft die Anfrage der Monatssummen (ledger-rd7gb): der Monat als Monatserster, ein angegebenes Konto muss im
/// Kassenbuch stehen (`knownAccounts`). Alle Fehler zugleich.
let validateLedgerMonthFlowQuery
    (knownAccounts: Set<Guid>)
    (query: Shared.Domain.LedgerMonthFlowQuery)
    : Result<Shared.Domain.LedgerAccountId option * DateTime, string list> =
    let month = tryParseMonthKey query.Month
    let errors =
        [ if month.IsNone then
              monthKeyError query.Month
          match query.AccountId with
          | Some id when not (knownAccounts.Contains id) -> $"Unbekanntes Konto: {id}."
          | _ -> () ]
    match month with
    | Some firstDay when errors.IsEmpty -> Ok (query.AccountId |> Option.map Shared.Domain.LedgerAccountId, firstDay)
    | _ -> Error errors

/// Prüft den Zeitraum eines Reports: beide Monate als Monatserste, der erste nicht nach dem letzten, höchstens `maxMonths`
/// Monate. `lastMonthRefusal` nennt den Grund, aus dem der letzte Monat zu spät ist. Alle Fehler zugleich.
let private validateReportMonths
    (maxMonths: int)
    (lastMonthRefusal: DateTime -> string option)
    (firstMonth: string)
    (lastMonth: string)
    : Result<DateTime * DateTime, string list> =
    let first = tryParseMonthKey firstMonth
    let last = tryParseMonthKey lastMonth
    let errors =
        [ if first.IsNone then
              monthKeyError firstMonth
          if last.IsNone then
              monthKeyError lastMonth
          match first, last with
          | Some f, Some l when f > l -> $"Der erste Monat {firstMonth} liegt nach dem letzten {lastMonth}."
          | Some f, Some l when Server.Budgeting.Domain.monthCount f l > maxMonths ->
              $"Der Zeitraum umfasst {Server.Budgeting.Domain.monthCount f l} Monate, höchstens {maxMonths} sind möglich."
          | _ -> ()
          match last |> Option.bind lastMonthRefusal with
          | Some reason -> $"Der letzte Monat {lastMonth} {reason}"
          | None -> () ]
    match first, last with
    | Some f, Some l when errors.IsEmpty -> Ok (f, l)
    | _ -> Error errors

/// Prüft den Zeitraum des Reports „Einnahmen und Ausgaben“ (budgeting-t5ke3, `validateReportMonths`). Künftige Monate
/// gehen: der Report zeigt auch vordatierte Buchungen.
let validateIncomeExpenseQuery (query: Shared.Budgeting.IncomeExpenseQuery) : Result<DateTime * DateTime, string list> =
    validateReportMonths Server.Budgeting.Domain.MaxReportMonths (fun _ -> None) query.FirstMonth query.LastMonth

/// Prüft den Zeitraum der Lesesicht Vermögen (ledger-xk67j, `validateReportMonths`): zusätzlich nicht in der Zukunft,
/// gemessen am Berliner Kalendertag `today`.
let validateWealthQuery (today: DateOnly) (query: Shared.Domain.WealthQuery) : Result<DateTime * DateTime, string list> =
    let current = DateTime(today.Year, today.Month, 1)
    let refusal (last: DateTime) = if last > current then Some "liegt in der Zukunft." else None
    validateReportMonths Server.Budgeting.Domain.MaxReportMonths refusal query.FirstMonth query.LastMonth

/// Prüft den Zeitraum des Reports „Ausgabenentwicklung“ (budgeting-cjv3s, `validateReportMonths`): höchstens
/// `MaxSpendingTrendMonths` Monate, nur volle, gemessen am Berliner Kalendertag `today`. Der Vergleichszeitraum muss im
/// Kalender liegen (nur bei Jahreszahlen wie 0001 nicht der Fall).
let validateSpendingTrendQuery (today: DateOnly) (query: Shared.Budgeting.SpendingTrendQuery) : Result<DateTime * DateTime, string list> =
    let current = DateTime(today.Year, today.Month, 1)
    let refusal (last: DateTime) = if last >= current then Some "ist noch nicht vorbei." else None
    validateReportMonths Server.Budgeting.Domain.MaxSpendingTrendMonths refusal query.FirstMonth query.LastMonth
    |> Result.bind (fun (first, last) ->
        if first.Year > Server.Budgeting.Domain.comparisonYears first last then
            Ok (first, last)
        else
            Error [ $"Vor {query.FirstMonth} gibt es keinen Zeitraum zum Vergleichen." ])

/// Prüft Monat und Auftrag an der Grenze, bevor YNAB gelesen oder etwas festgehalten wird. Alle
/// Fehler werden gesammelt. Der Betrag wird beidseitig begrenzt: `planMove` rechnet mit ihm, bevor
/// es ihn prüft, ein großer negativer Betrag liefe dort über. Raster und Kategorien prüft `planMove`.
let validateMoveRequest (monthKey: string) (request: Shared.Budgeting.MoveRequest) : Result<unit, string list> =
    let errors =
        [ match validateMonthKey monthKey with
          | Error message -> message
          | Ok _ -> ()
          if request.Amount.Currency <> "EUR" then
              $"Verschoben wird nur in EUR, nicht in '{request.Amount.Currency}'."
          if request.Amount.Amount <= 0m then
              "Der Betrag muss größer als 0 sein."
          elif request.Amount.Amount > MaxBudgetAmount then
              "Der Betrag ist zu groß, höchstens 1.000.000,00 € gehen."
          yield! commandIdErrors request.CommandId ]

    if errors.IsEmpty then Ok () else Error errors

/// Prüft den Auftrag Zuweisen vor allem anderen (ADR 0078). Sammelt alle Fehler.
let validateAssignRequest (monthKey: string) (request: Shared.Budgeting.AssignRequest) : Result<unit, string list> =
    let errors =
        [ match validateMonthKey monthKey with
          | Error message -> message
          | Ok _ -> ()
          if request.CategoryId = System.Guid.Empty then
              "Die Kategorie fehlt."
          if request.Assigned.Currency <> "EUR" then
              $"Zugewiesen wird nur in EUR, nicht in '{request.Assigned.Currency}'."
          if abs request.Assigned.Amount > MaxBudgetAmount then
              "Der Betrag ist zu groß, höchstens 1.000.000,00 € gehen."
          yield! commandIdErrors request.CommandId ]

    if errors.IsEmpty then Ok () else Error errors

/// Prüft den Auftrag Ausgleichen (budgeting-q8m4z, ADR 0104) vor allem anderen: Monat, mindestens eine Zeile,
/// keine Kategorie doppelt, jeder Betrag in EUR, über 0, auf den Cent und nicht über der Obergrenze, keine leere
/// Befehls-Id. Alle Fehler zugleich. Ob die Kategorien im Monat stehen, prüft `planAssignMany`.
let validateAssignManyRequest (monthKey: string) (request: Shared.Budgeting.AssignManyRequest) : Result<unit, string list> =
    let ids = request.Lines |> List.map (fun l -> l.CategoryId)
    let amounts = request.Lines |> List.map (fun l -> l.Amount)
    let errors =
        [ match validateMonthKey monthKey with
          | Error message -> message
          | Ok _ -> ()
          if List.isEmpty request.Lines then
              "Es fehlt mindestens eine Kategorie."
          if ids |> List.exists (fun id -> id = System.Guid.Empty) then
              "Die Kategorie fehlt."
          if (List.distinct ids).Length <> ids.Length then
              "Eine Kategorie steht mehrfach im Auftrag."
          match amounts |> List.tryFind (fun a -> a.Currency <> "EUR") with
          | Some a -> $"Ausgleichen geht nur in EUR, nicht in '{a.Currency}'."
          | None -> ()
          // Je Art eine Meldung, jede Art für sich: mehrere Zeilen können verschiedene Fehler tragen.
          if amounts |> List.exists (fun a -> a.Amount <= 0m) then
              "Der Betrag muss größer als 0 sein."
          if amounts |> List.exists (fun a -> a.Amount > MaxBudgetAmount) then
              "Der Betrag ist zu groß, höchstens 1.000.000,00 € gehen."
          if amounts |> List.exists (fun a -> not (Shared.Budgeting.isOnTenMilliunits a)) then
              "Der Betrag muss auf den Cent genau sein."
          yield! commandIdErrors request.CommandId ]

    if errors.IsEmpty then Ok () else Error errors

/// Prüft den Auftrag Target pausieren oder aufheben (budgeting-t6p8z) vor allem anderen, auch ohne
/// Einrichtung: ungültiger oder vergangener Monat (`current` ist der laufende) und leere Kategorie, alle
/// Fehler zugleich. Ob die Kategorie sichtbar ist und ein Target hat, prüft der Ablauf.
let validateTargetPauseRequest
    (current: string)
    (monthKey: string)
    (request: Shared.Budgeting.TargetPauseRequest)
    : Result<unit, string list> =
    let errors =
        [ match validateMonthKey monthKey with
          | Error message -> message
          | Ok month ->
              if not (Shared.Budgeting.targetsAllowed (Shared.Budgeting.monthKind current month)) then
                  Shared.Budgeting.PausePastMonthText
          if request.CategoryId = System.Guid.Empty then
              "Die Kategorie fehlt."
          yield! commandIdErrors request.CommandId ]

    if errors.IsEmpty then Ok () else Error errors

/// Ist der Text ein echtes Datum "YYYY-MM-DD"?
let private isIsoDate (text: string) : bool =
    match DateTime.TryParseExact(text, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None) with
    | true, _ -> true
    | _ -> false

/// Prüft den Auftrag Target ändern oder entfernen (budgeting-k8wq3, ADR 0080) vor allem anderen, auch ohne
/// Einrichtung, und sammelt alle Fehler: ungültiger, vergangener oder künftiger Monat (`current` ist der
/// laufende; beim Anlegen mit eigenem Satz, `targetMonthRefusalText`), leere Kategorie, und am Wunsch
/// Betrag negativ, nicht auf den Cent, über der Obergrenze, nicht in EUR, ein Datum, das nicht "YYYY-MM-DD" ist,
/// und ein Wochentag außerhalb von 0 bis 6. Beim Anlegen (`Shown = None`) zusätzlich ein fehlender Rhythmus und
/// 0 € (budgeting-g2ty9, X8); `targetAfter` prüft Rhythmus und Wochentag als zweite Sicherung. Dazu ein Wunsch,
/// der nach `targetAfter` wöchentlich ohne Wochentag wäre, und eine leere Befehls-Id (budgeting-eh8xe).
let validateTargetChange
    (current: string)
    (monthKey: string)
    (request: Shared.Budgeting.TargetChangeRequest)
    : Result<unit, string list> =
    let errors =
        [ match validateMonthKey monthKey with
          | Error message -> message
          | Ok month ->
              if not (Shared.Budgeting.targetEditAllowed (Shared.Budgeting.monthKind current month)) then
                  Shared.Budgeting.targetMonthRefusalText request
          if request.CategoryId = Guid.Empty then
              "Die Kategorie fehlt."
          match request.Wanted with
          | None -> ()
          | Some draft ->
              let goal = draft.NewGoal
              if goal.Currency <> Shared.Budgeting.TargetCurrency then
                  $"Ein Target gilt nur in EUR, nicht in '{goal.Currency}'."
              if goal.Amount < 0m then
                  "Der Betrag des Targets darf nicht negativ sein."
              elif goal.Amount > MaxBudgetAmount then
                  "Der Betrag ist zu groß, höchstens 1.000.000,00 € gehen."
              elif not (Shared.Budgeting.isOnTenMilliunits goal) then
                  "Der Betrag des Targets geht nur auf den Cent genau."
              match draft.NewDate with
              | Some date when not (isIsoDate date) ->
                  $"Ungültiges Datum: '{date}'. Erwartet wird JJJJ-MM-TT."
              | _ -> ()
              match draft.NewDay with
              | Some day when day < 0 || day > 6 -> Shared.Budgeting.TargetWeekdayText
              | _ -> ()
              if request.Shown.IsNone then
                  if draft.NewRhythm = Shared.Budgeting.KeepRhythm then
                      Shared.Budgeting.TargetRhythmMissingText
                  if goal.Amount = 0m then
                      Shared.Budgeting.TargetCreateZeroText
              // Ist das Target nach dem Wunsch wöchentlich ohne Tag, fehlt der Wochentag. Ohne `NewDay` bleibt
              // der Tag eines schon wöchentlichen Targets (`targetAfter`), dann ist der Wunsch gültig. „Zurücklegen“
              // oder „Auffüllen bis“ geht nur bei einem Target, das nach dem Wunsch NEED ist (budgeting-m4r3z).
              match Shared.Budgeting.targetAfter request.Shown draft with
              | Ok after when after.Day.IsNone && (match after.Rhythm with Shared.Budgeting.Weeks _ -> true | _ -> false) ->
                  Shared.Budgeting.TargetWeekdayMissingText
              | Error m when m = Shared.Budgeting.TargetSetAsideKindText -> m
              | _ -> ()
          yield! commandIdErrors request.CommandId ]

    if errors.IsEmpty then Ok () else Error errors

// ============================================
// Bot-Schnittstelle (ledger-b0b7q, ADR 0066)
// ============================================
// Nur die Eingabeprüfung der Anfrage. Die Fachregeln (Datumsfenster, Tagesgrenze, Berliner
// Kalendertag, Kategorie-Auflösung) stehen rein in `Ledger.Bot.Domain` (ledger-ct981).

/// Ein Fehler zu einem Feld der Anfrage (Antwort 400 mit Feldnamen).
type BotFieldError = { BotField: string; BotProblem: string }

/// Felder, die auf ein anderes Konto zielen würden. Wer eins mitschickt, bekommt 400.
let private botForbiddenAccountFields = [ "account"; "account_id"; "accountId"; "account_name" ]

/// Größter Rumpf der Vorschau in Bytes (ledger-b7k2q). Die längste gültige Anfrage (Payee 200,
/// Kategorie 200, Memo 500 Zeichen, jedes Zeichen als `\uXXXX` maskiert) braucht rund 5,5 KB.
/// Fest im Code, nicht konfigurierbar (ADR 0097, wie die Grenzen aus ADR 0068).
let botMaxBodyBytes = 8192

/// Der Feldfehler zu einem Rumpf über `botMaxBodyBytes`.
let botBodyTooLarge = { BotField = "body"; BotProblem = $"Der Rumpf darf höchstens {botMaxBodyBytes} Bytes haben" }

/// Prüft den JSON-Rumpf der Vorschau. Sammelt alle Feldfehler, statt beim ersten aufzuhören.
/// `checkDate` ist die Fachregel für ein lesbares Datum (in der App
/// `Ledger.Bot.Domain.checkBotBookingDate` mit dem Berliner Kalendertag); ihr Fehler wird zum
/// Feldfehler `date`, gesammelt mit den übrigen.
let parseBotPreviewRequest (checkDate: DateTime -> Result<unit, string>) (json: string) : Result<BotPreviewInput, BotFieldError list> =
    let fail field message = { BotField = field; BotProblem = message }
    let parsed =
        try
            let doc = System.Text.Json.JsonDocument.Parse(json)
            if doc.RootElement.ValueKind = System.Text.Json.JsonValueKind.Object then Ok doc
            else Error [ fail "body" "Der Rumpf muss ein JSON-Objekt sein" ]
        with _ ->
            Error [ fail "body" "Der Rumpf ist kein gültiges JSON" ]

    match parsed with
    | Error errors -> Error errors
    | Ok doc ->
        use _doc = doc
        let root = doc.RootElement
        let prop name =
            match root.TryGetProperty(name: string) with
            | true, v when v.ValueKind <> System.Text.Json.JsonValueKind.Null -> Some v
            | _ -> None

        let requiredString name =
            match prop name with
            | None -> Error (fail name "Pflichtfeld fehlt")
            | Some v when v.ValueKind <> System.Text.Json.JsonValueKind.String ->
                Error (fail name "Muss ein Text sein")
            | Some v ->
                let text = v.GetString().Trim()
                if text = "" then Error (fail name "Darf nicht leer sein") else Ok text

        let amount =
            match prop "amount" with
            | None -> Error (fail "amount" "Pflichtfeld fehlt")
            | Some v when v.ValueKind <> System.Text.Json.JsonValueKind.Number ->
                Error (fail "amount" "Muss eine Zahl in Euro sein")
            | Some v ->
                match v.TryGetDecimal() with
                | true, d when Math.Round(d, 2) = d -> Ok d
                | true, _ -> Error (fail "amount" "Höchstens zwei Nachkommastellen")
                | _ -> Error (fail "amount" "Muss eine Zahl in Euro sein")

        let direction =
            match requiredString "direction" with
            | Error e -> Error e
            | Ok "outflow" -> Ok BotOutflow
            | Ok "inflow" -> Ok BotInflow
            | Ok _ -> Error (fail "direction" "Erlaubt sind 'outflow' und 'inflow'")

        let payee =
            match requiredString "payee" with
            | Ok p when p.Length > 200 -> Error (fail "payee" "Höchstens 200 Zeichen")
            | other -> other

        let date =
            match requiredString "date" with
            | Error e -> Error e
            | Ok text ->
                match DateTime.TryParseExact(text, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None) with
                | true, d ->
                    match checkDate d with
                    | Error problem -> Error (fail "date" problem)
                    | Ok () -> Ok (DateTime.SpecifyKind(d.Date, DateTimeKind.Utc))
                | _ -> Error (fail "date" "Erwartet wird JJJJ-MM-TT")

        let memo =
            match prop "memo" with
            | None -> Ok None
            | Some v when v.ValueKind <> System.Text.Json.JsonValueKind.String -> Error (fail "memo" "Muss ein Text sein")
            | Some v ->
                let text = v.GetString().Trim()
                if text.Length > 500 then Error (fail "memo" "Höchstens 500 Zeichen")
                elif text = "" then Ok None
                else Ok (Some text)

        let accountErrors =
            botForbiddenAccountFields
            |> List.choose (fun name ->
                if prop name |> Option.isSome then
                    Some (fail name "Das Konto ist fest (Quick-Add-Konto), die Anfrage darf keins nennen")
                else None)

        let errorOf r = match r with Error e -> Some e | Ok _ -> None
        let category =
            match requiredString "category" with
            | Ok c when c.Length > 200 -> Error (fail "category" "Höchstens 200 Zeichen")
            | other -> other
        let errors =
            [ amount |> errorOf; direction |> errorOf; payee |> errorOf
              category |> errorOf; date |> errorOf; memo |> errorOf ]
            |> List.choose id
            |> fun own -> own @ accountErrors

        match amount, direction, payee, category, date, memo with
        | Ok a, Ok dir, Ok p, Ok c, Ok d, Ok m when errors.IsEmpty ->
            Ok { AmountEur = a; Direction = dir; Payee = p; Category = c; Date = d; Memo = m }
        | _ -> Error errors

/// Prüft den Betrag gegen die Obergrenze (Euro). Betrag 0 oder negativ ist unzulässig, die
/// Richtung kommt allein aus `direction`. Die Grenze selbst ist erlaubt.
let checkBotAmount (maxAmountEur: decimal) (amountEur: decimal) : Result<unit, string> =
    if amountEur <= 0m then Error "Der Betrag muss größer als 0 sein, die Richtung steht in 'direction'"
    elif amountEur > maxAmountEur then
        Error $"Der Betrag {amountEur.ToString(Globalization.CultureInfo.InvariantCulture)} EUR liegt über der Obergrenze von {maxAmountEur.ToString(Globalization.CultureInfo.InvariantCulture)} EUR"
    else Ok ()

/// Prüft die Anfrage von `setEntryTransfer` (ledger-qvjvs): Buchung und Zielkonto brauchen eine
/// Id. Alle Fehler gesammelt.
let validateTransferRequest (entryId: Guid) (Shared.Domain.LedgerAccountId target: Shared.Domain.LedgerAccountId) : Result<unit, string list> =
    let errors =
        [
            if entryId = Guid.Empty then "Die Buchung fehlt."
            if target = Guid.Empty then "Das Zielkonto fehlt."
        ]
    if List.isEmpty errors then Ok () else Error errors

// ============================================
// Payee ändern (ledger-fxt09)
// ============================================

let payeeEntryMissingText = "Die Buchung fehlt."

/// Prüft die Anfrage von `setEntryPayee` an der API-Grenze: die Buchung braucht eine Id, der Payee
/// folgt `Shared.Domain.normalizePayeeTarget` (leer, über 200 Zeichen; `None` heißt "Payee
/// entfernen" und ist gültig, ledger-pkrwd). Alle Fehler gesammelt; `Ok` trägt den getrimmten
/// Payee oder `None`.
let validatePayeeChange (entryId: Guid) (payee: string option) : Result<string option, string list> =
    let normalized = normalizePayeeTarget payee
    let errors =
        [
            if entryId = Guid.Empty then payeeEntryMissingText
            match normalized with
            | Error reason -> reason
            | Ok _ -> ()
        ]
    match errors, normalized with
    | [], Ok trimmed -> Ok trimmed
    | [], Error reason -> Error [ reason ]
    | errors, _ -> Error errors

// ============================================
// Betrag ändern im Detail (ledger-m7mye, ADR 0092)
// ============================================

/// Prüft den neuen Betrag aus dem Sheet "Betrag" an der API-Grenze: ein Betrag ist da, größer als
/// 0, höchstens zwei Nachkommastellen und nicht über der Obergrenze; die Richtung ist Ausgabe oder
/// Einnahme. Sammelt alle Fehler. Ergebnis ist der Betrag mit Vorzeichen (Ausgabe negativ). Rein.
let validateAmountChange (request: AmountChangeRequest) : Result<decimal, string list> =
    let errors =
        [
            match request.Amount with
            | None -> AmountMissingText
            | Some amount when amount <= 0m -> AmountNotPositiveText
            | Some amount ->
                if Decimal.Round(amount, 2) <> amount then AmountTooManyDecimalsText
                if amount > MaxEntryAmount then AmountTooLargeText
            if request.Direction <> AmountDirectionOutflow && request.Direction <> AmountDirectionInflow then
                AmountDirectionUnknownText
        ]
    match errors, request.Amount with
    | [], Some amount -> Ok (if request.Direction = AmountDirectionOutflow then -amount else amount)
    | [], None -> Error [ AmountMissingText ]
    | errors, _ -> Error errors

// ============================================
// Buchung im Kassenbuch erfassen (ledger-at63w)
// ============================================

let bookingIdEmptyText = "Die Id der Buchung ist leer."
let bookingAccountMissingText = "Bitte ein Konto wählen."
let bookingTargetMissingText = "Das Ziel der Buchung fehlt."
let bookingAccountUnknownText = "Das Konto gibt es im Kassenbuch nicht."
let bookingAccountClosedText = "Das Konto ist geschlossen."
let bookingImportAccountText =
    "Auf dem Import-Konto erfasst BB noch nicht, diese Buchungen kommen mit dem Comdirect-Import."

/// Die Felder einer erfassten Buchung in der Form von `ManualTransactionRequest`, damit `validateLedgerBooking` die
/// Regeln von `validateManualTransaction` mitnutzt; die Kategorie nur bei einer Kategorie als Ziel. Rein.
let ledgerBookingManualRequest (request: LedgerBookingRequest) : ManualTransactionRequest = {
    Amount = request.Amount
    IsOutflow = request.IsOutflow
    PayeeName = request.PayeeName
    CategoryId =
        match request.Target with
        | Some (BookOnCategory categoryId) -> Some categoryId
        | _ -> None
    Date = request.Date
    Memo = request.Memo
}

/// Prüft die Form einer erfassten Buchung an der API-Grenze: eine genannte Id ist nicht leer, ein Konto ist gewählt,
/// ein Ziel trägt eine Id, und Betrag, Payee, Datum und Memo folgen `validateManualTransaction`. Sammelt alle Fehler. Konto und Ziel gegen den Bestand prüft
/// `resolveLedgerBookingAccounts`.
let validateLedgerBooking (today: DateTime) (request: LedgerBookingRequest) : Result<LedgerBookingRequest, string list> =
    let ownErrors =
        [
            if request.EntryId = Some Guid.Empty then bookingIdEmptyText
            if request.AccountId = Guid.Empty then bookingAccountMissingText
            match request.Target with
            | Some (BookOnCategory (YnabCategoryId id)) when id = Guid.Empty -> bookingTargetMissingText
            | Some (BookAsTransfer (Shared.Domain.LedgerAccountId id)) when id = Guid.Empty -> bookingTargetMissingText
            | _ -> ()
        ]
    let quickAddErrors =
        match validateManualTransaction today (ledgerBookingManualRequest request) with
        | Ok _ -> []
        | Error errors -> errors
    match ownErrors @ quickAddErrors with
    | [] -> Ok request
    | errors -> Error errors

/// Das Konto einer erfassten Buchung nach der Prüfung gegen den Bestand: gespiegelt oder BB-eigen (ledger-fb961).
type LedgerBookingAccount = {
    LedgerAccountId: Shared.Domain.LedgerAccountId
    Name: string
}

// Die Regeln für das Ziel eines Übertrags (ledger-qvjvs, ledger-at63w): gelten beim Setzen (`setEntryTransfer`), beim
// Erfassen (`resolveLedgerBookingAccounts`) und für die Übertragszeile einer Aufteilung (`planSplitCounterparts`).
let transferOwnAccountText = "Ein Übertrag auf das eigene Konto geht nicht."
let transferTargetNotBudgetText = "Das Zielkonto ist kein offenes Budget-Konto."
/// Kein Übertrag über die Grenze des Budgets (Roman 2026-12-20, dauerhaft nach ADR 0117 Nachtrag 2026-12-20): Geld
/// flösse sonst als Einnahme in „Zu verteilen“ oder als „ohne Kategorie“ hinaus. Ein Kauf ins Vermögen ist eine Ausgabe
/// mit Kategorie, ein Verkauf eine Einnahme.
let transferAccountNotBudgetText = "Ein Konto außerhalb des Budgets kann an keinem Übertrag teilnehmen."

/// Eine Kategorie auf einem Konto außerhalb des Budgets (ledger-hhgab, ADR 0117): dort gibt es keine. Gilt beim Setzen
/// (`setEntryCategory`), beim Aufteilen und beim Erfassen. Der Stapel überspringt mit `SkipOutsideBudget`.
let categoryAccountNotBudgetText = "Ein Konto außerhalb des Budgets hat keine Kategorien."

/// Steht das Konto außerhalb des Budgets? Ein unbekanntes Konto zählt wie eines im Budget (`outsideBudgetAccountIds`).
/// Rein.
let accountOutsideBudget (accounts: Ledger.Domain.LedgerAccount list) (accountId: Shared.Domain.LedgerAccountId) : bool =
    Ledger.Domain.outsideBudgetAccountIds accounts |> Set.contains accountId

/// Das Ziel eines Übertrags oder einer Split-Übertragszeile (ledger-n2c7d, ledger-pjqs6, seit ledger-fb961 für beide
/// über die Kassenbuch-Konto-Id, ADR 0118): gegen BBs eigene Kontenliste (`Ledger.Persistence.loadAccounts`), ohne
/// Übertrags-Payee. Nicht das eigene Konto (`own`), sonst ein bekanntes, offenes Konto im Budget
/// (`BudgetAxis = InBudget`), gespiegelt oder BB-eigen; dieselbe Auswahl wie die Sicht „Übertragsziele“
/// (Roman 2026-12-20). Unbekannt, geschlossen und außerhalb des Budgets melden denselben Satz. Steht das eigene Konto
/// außerhalb des Budgets, geht kein Übertrag (`transferAccountNotBudgetText`, kein Übertrag über die Grenze); ein
/// unbekanntes eigenes Konto meldet der Aufrufer. Rein.
let checkTransferTargetInLedger
    (accounts: Ledger.Domain.LedgerAccount list)
    (own: Shared.Domain.LedgerAccountId)
    (target: Shared.Domain.LedgerAccountId)
    : Result<Ledger.Domain.LedgerAccount, string> =
    if own = target then
        Error transferOwnAccountText
    elif accountOutsideBudget accounts own then
        Error transferAccountNotBudgetText
    else
        match accounts |> List.tryFind (fun a -> a.Id = target) with
        | Some account when not account.Closed && account.BudgetAxis = Ledger.Domain.InBudget -> Ok account
        | _ -> Error transferTargetNotBudgetText

/// Prüft Konto und Übertrags-Ziel einer erfassten Buchung gegen die Kassenbuch-Konten (ledger-a7k4t): das Konto ist
/// bekannt, offen und nicht das Import-Konto, gespiegelt oder BB-eigen (seit ledger-fb961, auch außerhalb des Budgets,
/// dort aber ohne Übertrag und ohne Kategorie, ledger-hhgab); ein Ziel-Konto prüft `checkTransferTargetInLedger`. Sammelt den Fehler am Konto und den am Ziel. Rein.
let resolveLedgerBookingAccounts
    (ledgerAccounts: Ledger.Domain.LedgerAccount list)
    (importAccount: YnabAccountId option)
    (request: LedgerBookingRequest)
    : Result<LedgerBookingAccount * Ledger.Domain.LedgerAccount option, string list> =
    let ownId = Shared.Domain.LedgerAccountId request.AccountId
    let account =
        match ledgerAccounts |> List.tryFind (fun a -> a.Id = ownId) with
        | None -> Error bookingAccountUnknownText
        | Some account when account.Closed -> Error bookingAccountClosedText
        | Some account ->
            match account.Link with
            | Ledger.Domain.YnabMirrored ynabId when Some ynabId = importAccount -> Error bookingImportAccountText
            | _ -> Ok { LedgerAccountId = account.Id; Name = account.Name }
    let target =
        match request.Target with
        | Some (BookAsTransfer target) -> checkTransferTargetInLedger ledgerAccounts ownId target |> Result.map Some
        | Some (BookOnCategory _) when accountOutsideBudget ledgerAccounts ownId -> Error categoryAccountNotBudgetText
        | _ -> Ok None
    match account, target with
    | Ok account, Ok target -> Ok (account, target)
    | account, target ->
        Error [
            match account with
            | Error reason -> reason
            | Ok _ -> ()
            match target with
            | Error reason -> reason
            | Ok _ -> ()
        ]

// ============================================
// Kategorien verwalten (budgeting-pscgb, ADR 0088 Punkt 1)
// ============================================

/// Was nach dem Prüfen einer Kategorie geschrieben wird (mit YNAB-Ziel auch nach YNAB, budgeting-w6s2a).
type CategoryWrite =
    /// Neu in die Gruppe (`POST` mit YNAB-Ziel).
    | CreateCategoryIn of groupId: Guid * name: string
    /// Nur die geänderten Felder (`PATCH` mit YNAB-Ziel).
    | PatchCategory of categoryId: Guid * name: string option * groupId: Guid option
    /// Nichts geändert: kein Aufruf, nichts geschrieben.
    | CategoryUnchanged of categoryId: Guid

/// Was nach dem Prüfen einer Gruppe geschrieben wird.
type CategoryGroupWrite =
    | CreateGroup of name: string
    | RenameGroup of groupId: Guid * name: string
    | GroupUnchanged of groupId: Guid

/// Was die Prüfung der Schreibwege aus BBs Kategorienliste braucht (budgeting-w6s2a, ADR 0111 Punkt 7).
type CategoryCheckView = {
    /// Die Gruppen der Seite Kategorien mit BBs Zustand: nur sie und ihre Kategorien sind änderbar und Ziel.
    Groups: Shared.Budgeting.ManagedCategoryGroup list
    /// Je Gruppe die Namen aller nicht gelöschten Kategorien (Id, Name), auch in YNAB ausgeblendete und in BB
    /// deaktivierte: sie sperren einen Namen.
    TakenInGroup: Map<Guid, (Guid * string) list>
    /// Alle nicht gelöschten Gruppen (Id, Name), auch ausgeblendete und interne: sie sperren einen Gruppennamen.
    TakenGroups: (Guid * string) list
}

let CategoryNameMissingText = "Bitte einen Namen eingeben."
let CategoryNameTooLongText = $"Der Name einer Kategorie hat höchstens {Shared.Budgeting.CategoryNameMaxLength} Zeichen."
let GroupNameTooLongText = $"Der Name einer Gruppe hat höchstens {Shared.Budgeting.CategoryGroupNameMaxLength} Zeichen."
let UnknownGroupText = "Die Gruppe gibt es nicht mehr. Seite neu laden."
let UnknownCategoryText = "Die Kategorie gibt es nicht mehr. Seite neu laden."
/// Fehlen Kategorie und Gruppe zugleich, ein Satz statt zwei: sonst stünde „Seite neu laden.“ doppelt in der Meldung.
let UnknownCategoryAndGroupText = "Die Kategorie und die Gruppe gibt es nicht mehr. Seite neu laden."

let private sameName (a: string) (b: string) =
    String.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase)

/// Der Name einer Kategorie ohne Liste: nicht leer, höchstens 50 Zeichen. Ok trägt ihn ohne Leerraum am Rand.
let validateCategoryName (name: string) : Result<string, string list> =
    if String.IsNullOrWhiteSpace name then Error [ CategoryNameMissingText ]
    elif name.Trim().Length > Shared.Budgeting.CategoryNameMaxLength then Error [ CategoryNameTooLongText ]
    else Ok (name.Trim())

/// Der Name einer Gruppe ohne Liste: nicht leer, höchstens 50 Zeichen.
let validateCategoryGroupName (name: string) : Result<string, string list> =
    if String.IsNullOrWhiteSpace name then Error [ CategoryNameMissingText ]
    elif name.Trim().Length > Shared.Budgeting.CategoryGroupNameMaxLength then Error [ GroupNameTooLongText ]
    else Ok (name.Trim())

/// Die Meldung, wenn eine Kategorie in eine in BB deaktivierte Gruppe soll (budgeting-nyx75).
let categoryGroupDeactivatedText (groupName: string) : string = $"Gruppe {groupName} ist in BB deaktiviert."

/// Kategorie anlegen oder bearbeiten gegen BBs Kategorienliste (budgeting-w6s2a). Sammelt alle Gründe: Name leer oder
/// zu lang, unbekannte oder nicht änderbare Kategorie, unbekannte Gruppe oder keine Gruppe der Seite, Name schon in der
/// Gruppe (jede nicht gelöschte Kategorie zählt, ohne Unterschied der Schreibweise), Anlegen in oder Verschieben in eine
/// in BB deaktivierte Gruppe (budgeting-nyx75). Ok trägt, was geschrieben wird.
let validateCategorySave (view: CategoryCheckView) (save: Shared.Budgeting.CategorySave) : Result<CategoryWrite, string list> =
    let name = save.Name.Trim()
    let target = view.Groups |> List.tryFind (fun g -> g.Id = save.GroupId)
    let current =
        save.CategoryId
        |> Option.map (fun id ->
            view.Groups
            |> List.tryPick (fun g -> g.Categories |> List.tryFind (fun c -> c.Id = id) |> Option.map (fun c -> g, c)))
    let unknownCategory =
        match current with
        | Some None -> true
        | _ -> false
    let errors =
        [ match validateCategoryName save.Name with
          | Error own -> yield! own
          | Ok _ -> ()
          if unknownCategory && target.IsSome then UnknownCategoryText
          match target with
          | None when unknownCategory -> UnknownCategoryAndGroupText
          | None -> UnknownGroupText
          | Some group ->
              let taken =
                  view.TakenInGroup
                  |> Map.tryFind group.Id
                  |> Option.defaultValue []
                  |> List.exists (fun (id, existing) ->
                      Some id <> save.CategoryId && not (String.IsNullOrWhiteSpace name) && sameName existing name)
              if taken then $"In der Gruppe {group.Name} gibt es schon eine Kategorie {name}."
              // budgeting-nyx75: in eine in BB deaktivierte Gruppe legt BB nichts an und verschiebt nichts dorthin.
              // Eine Kategorie, die schon darin steht, bleibt unberührt.
              let alreadyThere =
                  match current with
                  | Some (Some (g, _)) -> g.Id = group.Id
                  | _ -> false
              if not group.Active && not alreadyThere then categoryGroupDeactivatedText group.Name ]
    match errors, current with
    | [], None -> Ok (CreateCategoryIn (save.GroupId, name))
    | [], Some (Some (group, category)) ->
        let newName = if category.Name = name then None else Some name
        let newGroup = if group.Id = save.GroupId then None else Some save.GroupId
        if newName.IsNone && newGroup.IsNone then Ok (CategoryUnchanged category.Id)
        else Ok (PatchCategory (category.Id, newName, newGroup))
    | _ -> Error errors

/// Gruppe anlegen oder umbenennen gegen BBs Kategorienliste (budgeting-w6s2a): Name nicht leer und höchstens 50
/// Zeichen, keine zweite nicht gelöschte Gruppe mit dem Namen (ohne Unterschied der Schreibweise), beim Umbenennen eine
/// Gruppe der Seite.
let validateCategoryGroupSave (view: CategoryCheckView) (save: Shared.Budgeting.CategoryGroupSave) : Result<CategoryGroupWrite, string list> =
    let name = save.Name.Trim()
    let current = save.GroupId |> Option.map (fun id -> view.Groups |> List.tryFind (fun g -> g.Id = id))
    let errors =
        [ match validateCategoryGroupName save.Name with
          | Error own -> yield! own
          | Ok _ -> ()
          match current with
          | Some None -> UnknownGroupText
          | _ -> ()
          if not (String.IsNullOrWhiteSpace name)
             && view.TakenGroups |> List.exists (fun (id, existing) -> Some id <> save.GroupId && sameName existing name) then
              $"Eine Gruppe {name} gibt es schon." ]
    match errors, current with
    | [], None -> Ok (CreateGroup name)
    | [], Some (Some group) -> if group.Name = name then Ok (GroupUnchanged group.Id) else Ok (RenameGroup (group.Id, name))
    | _ -> Error errors

/// Die Meldung, wenn Aktivieren oder Deaktivieren keine Gruppe nennt (budgeting-nyx75).
[<Literal>]
let GroupActiveGroupMissingText = "Keine Gruppe angegeben."

/// Gruppe aktivieren oder deaktivieren an der Grenze (budgeting-nyx75): die Gruppe muss genannt sein.
let validateCategoryGroupActiveSave (save: Shared.Budgeting.CategoryGroupActiveSave) : Result<unit, string list> =
    if save.GroupId = Guid.Empty then Error [ GroupActiveGroupMissingText ] else Ok ()

/// Die Meldung, wenn Aktivieren oder Deaktivieren keine Kategorie nennt (budgeting-wyhhr).
[<Literal>]
let CategoryMissingText = "Keine Kategorie angegeben."

/// Kategorie aktivieren oder deaktivieren an der Grenze (budgeting-wyhhr): die Kategorie muss genannt sein, sonst
/// entstünde eine Zeile für die leere Id.
let validateCategoryActiveSave (save: Shared.Budgeting.CategoryActiveSave) : Result<unit, string list> =
    if save.CategoryId = Guid.Empty then Error [ CategoryMissingText ] else Ok ()

/// Die Meldung, wenn die Reihenfolge keine Gruppe nennt.
[<Literal>]
let OrderGroupMissingText = "Die Reihenfolge nennt keine Gruppe."

/// Die Meldung, wenn eine Kategorie in der Reihenfolge fehlt oder doppelt steht.
[<Literal>]
let OrderCategoryInvalidText = "Die Reihenfolge nennt eine Kategorie doppelt oder ohne Id."

/// BBs Reihenfolge einer Gruppe (budgeting-sn2sn): eine Gruppe, jede Kategorie höchstens einmal und keine leere Id.
/// Alle Gründe gesammelt.
let validateCategoryOrderSave (save: Shared.Budgeting.CategoryOrderSave) : Result<unit, string list> =
    let errors =
        [ if save.GroupId = Guid.Empty then
              OrderGroupMissingText
          if save.CategoryIds |> List.contains Guid.Empty
             || List.length (List.distinct save.CategoryIds) <> List.length save.CategoryIds then
              OrderCategoryInvalidText ]
    if errors.IsEmpty then Ok () else Error errors

/// Die Meldung, wenn eine angepinnte Kategorie doppelt oder ohne Id genannt ist (budgeting-w9yt4).
[<Literal>]
let PinnedCategoryDuplicateText = "Die angepinnten Kategorien nennen eine Kategorie doppelt oder ohne Id."

/// Die Meldung, wenn eine angepinnte Kategorie unbekannt ist, mit der Id.
let pinnedCategoryUnknownText (categoryId: Guid) : string =
    $"Die Kategorie {categoryId} ist unbekannt und kann nicht angepinnt werden."

/// Die angepinnten Kategorien der Übersicht (budgeting-w9yt4): jede höchstens einmal, keine leere Id, und jede ist
/// bekannt (`known`: der Kategorie-Spiegel und die schon gespeicherten Pins, damit eine inzwischen gelöschte nicht
/// das ganze Speichern sperrt). Alle Gründe gesammelt, je unbekannte Id ein Satz.
let validatePinnedCategories (known: Set<Guid>) (categoryIds: Guid list) : Result<unit, string list> =
    let errors =
        [ if categoryIds |> List.contains Guid.Empty
             || List.length (List.distinct categoryIds) <> List.length categoryIds then
              PinnedCategoryDuplicateText
          for categoryId in List.distinct categoryIds do
              if categoryId <> Guid.Empty && not (Set.contains categoryId known) then
                  pinnedCategoryUnknownText categoryId ]
    if errors.IsEmpty then Ok () else Error errors

// ============================================
// Erwartete Einnahmen (budgeting-sctz7, ADR 0127)
// ============================================

[<Literal>]
let ExpectedIncomeIdMissingText = "Die Einnahme nennt keine Id."

/// Die Meldung, wenn ein anderes Gerät die Einnahme inzwischen entfernt hat.
[<Literal>]
let ExpectedIncomeUnknownText = "Die Einnahme ist nicht mehr hinterlegt."

let expectedIncomeCurrencyText (currency: string) : string =
    $"Eine erwartete Einnahme gilt nur in EUR, nicht in '{currency}'."

/// Prüft das Anlegen oder Ändern einer erwarteten Einnahme gegen die hinterlegten (`stored`) und sammelt alle Gründe. Ok
/// trägt die Einnahme mit getrimmtem Namen und Payee. Eine hinterlegte behält ihren Payee, auch wenn eine „neue“ mit
/// ihrer Id kommt: dann ging die Antwort auf das erste Speichern verloren.
let validateExpectedIncome
    (stored: Shared.Budgeting.ExpectedIncome list)
    (save: Shared.Budgeting.ExpectedIncomeSave)
    : Result<Shared.Budgeting.ExpectedIncome, string list> =
    let id = Shared.Budgeting.expectedIncomeIdOf save.Target
    let name = (save.Name |> Option.ofObj |> Option.defaultValue "").Trim()
    let payee, payeeErrors =
        match stored |> List.tryFind (fun income -> income.Id = id), save.Target with
        | Some known, _ -> known.Payee, []
        | None, Shared.Budgeting.StoredExpectedIncome _ -> "", [ ExpectedIncomeUnknownText ]
        | None, Shared.Budgeting.NewExpectedIncome (_, raw) ->
            let key = payeeKey (Option.ofObj raw)
            (raw |> Option.ofObj |> Option.defaultValue "").Trim(),
            [ if key.IsNone then
                  Shared.Budgeting.ExpectedIncomePayeeMissingText
              elif stored |> List.exists (fun income -> payeeKey (Some income.Payee) = key) then
                  Shared.Budgeting.ExpectedIncomePayeeTakenText ]
    let errors =
        [ if id = Guid.Empty then
              ExpectedIncomeIdMissingText
          if name = "" then
              Shared.Budgeting.ExpectedIncomeNameMissingText
          if save.Amount.Currency <> "EUR" then
              expectedIncomeCurrencyText save.Amount.Currency
          if save.Amount.Amount <= 0m then
              Shared.Budgeting.ExpectedIncomeAmountText
          elif save.Amount.Amount > MaxBudgetAmount then
              Shared.Budgeting.ExpectedIncomeAmountTooLargeText
          elif not (Shared.Budgeting.isOnTenMilliunits save.Amount) then
              Shared.Budgeting.ExpectedIncomeAmountCentText
          if save.LatestDay < 1 || save.LatestDay > 31 then
              Shared.Budgeting.ExpectedIncomeDayText
          yield! payeeErrors ]
    if errors.IsEmpty then
        Ok { Id = id; Name = name; Amount = save.Amount; LatestDay = save.LatestDay; Payee = payee }
    else
        Error errors

// ============================================
// Steckbriefe (factsheets-bzan0, ADR 0116)
// ============================================

open Shared.Factsheets

// Grenzen und Sätze der Steckbriefe stehen in `Shared.Factsheets`, damit die Seite jeden Satz seinem Feld zuordnet
// (factsheets-rxszj).

let PersonNameMaxLength = 80

let PersonNameLengthText = $"Der Name einer Person hat 1 bis {PersonNameMaxLength} Zeichen."
let PersonNameTakenText = "Diesen Namen hat schon eine andere Person."

/// Ein leerer oder nur aus Leerzeichen bestehender Text gilt als nicht gesetzt, sonst ohne Rand.
let private trimmedText (text: string option) : string option =
    text
    |> Option.bind (fun t -> if String.IsNullOrWhiteSpace t then None else Some (t.Trim()))

/// Texte ohne Rand, leere als nicht gesetzt, „läuft bis“ ohne Uhrzeit.
let normalizeFactsheetSave (save: FactsheetSave) : FactsheetSave =
    { save with
        Provider = trimmedText save.Provider
        CustomerNumber = trimmedText save.CustomerNumber
        RunsUntil = save.RunsUntil |> Option.map (fun d -> d.Date)
        PortalUrl = trimmedText save.PortalUrl
        CancellationUrl = trimmedText save.CancellationUrl
        DocumentsUrl = trimmedText save.DocumentsUrl
        Note = trimmedText save.Note }

/// Nur absolute `http`- und `https`-Adressen mit Host. `javascript:`, `data:` und alles andere fallen durch, damit nie
/// ein solcher Link in die Oberfläche kommt.
let isWebUrl (text: string) : bool =
    match Uri.TryCreate(text, UriKind.Absolute) with
    | true, uri ->
        (uri.Scheme = Uri.UriSchemeHttp || uri.Scheme = Uri.UriSchemeHttps)
        && not (String.IsNullOrEmpty uri.Host)
    | _ -> false

let private urlErrors (invalidText: string) (tooLongText: string) (url: string option) : string list =
    match url with
    | None -> []
    | Some u when u.Length > FactsheetUrlMaxLength -> [ tooLongText ]
    | Some u when not (isWebUrl u) -> [ invalidText ]
    | Some _ -> []

let private noticeErrors (notice: NoticePeriod option) : string list =
    match notice with
    | None -> []
    | Some period when period.Count <= 0 -> [ FactsheetNoticeNotPositiveText ]
    | Some period ->
        let max =
            match period.Unit with
            | NoticeDays -> 730
            | NoticeWeeks -> 104
            | NoticeMonths -> 24
        if period.Count > max then [ FactsheetNoticeTooLongText ] else []

/// Darf an die Kategorie ein Steckbrief (oder „Keiner nötig“)? `anchorCategories` sind die, an die er darf, sonst
/// meldet eine aus BBs Liste (`listedCategories`) „bekommt keinen Steckbrief“ und eine unbekannte „gibt es nicht“.
let private categoryAnchorErrors (listedCategories: Set<Guid>) (anchorCategories: Set<Guid>) (categoryId: Guid) : string list =
    if anchorCategories.Contains categoryId then []
    elif listedCategories.Contains categoryId then [ FactsheetCategoryNotAnchorableText ]
    else [ FactsheetCategoryUnknownText ]

/// Prüft einen Steckbrief an der API-Grenze und sammelt alle Fehler. `listedCategories` sind alle Kategorien aus BBs
/// Kategorienliste, `anchorCategories` die davon, an die ein Steckbrief darf, `knownPersons` die Personen des Kontexts.
/// Ok trägt den normalisierten Steckbrief (`normalizeFactsheetSave`).
let validateFactsheet
    (listedCategories: Set<Guid>)
    (anchorCategories: Set<Guid>)
    (knownPersons: Set<Guid>)
    (raw: FactsheetSave)
    : Result<FactsheetSave, string list> =
    let save = normalizeFactsheetSave raw
    let tooLong (max: int) (text: string) (value: string option) =
        match value with
        | Some v when v.Length > max -> [ text ]
        | _ -> []
    let errors =
        [ if saveTargetId save.Target = Guid.Empty then FactsheetIdEmptyText
          yield! categoryAnchorErrors listedCategories anchorCategories save.CategoryId
          match save.PersonId with
          | Some person when not (knownPersons.Contains person) -> FactsheetPersonUnknownText
          | _ -> ()
          if isContractLike save.Kind && save.Provider.IsNone then FactsheetProviderRequiredText
          yield! tooLong FactsheetProviderMaxLength FactsheetProviderTooLongText save.Provider
          yield! tooLong FactsheetCustomerNumberMaxLength FactsheetCustomerNumberTooLongText save.CustomerNumber
          match save.RunsUntil with
          | Some date when date.Year < 1900 || date.Year > 2999 -> FactsheetRunsUntilOutOfRangeText
          | _ -> ()
          match save.RenewsByMonths with
          | Some months when months < 1 || months > RenewsByMonthsMax -> FactsheetRenewsByMonthsText
          | _ -> ()
          yield! noticeErrors save.NoticePeriod
          yield! urlErrors FactsheetPortalUrlInvalidText FactsheetPortalUrlTooLongText save.PortalUrl
          yield! urlErrors FactsheetCancellationUrlInvalidText FactsheetCancellationUrlTooLongText save.CancellationUrl
          yield! urlErrors FactsheetDocumentsUrlInvalidText FactsheetDocumentsUrlTooLongText save.DocumentsUrl
          yield! tooLong FactsheetNoteMaxLength FactsheetNoteTooLongText save.Note ]
    if errors.IsEmpty then Ok save else Error errors

/// Prüft das Markieren als „Keiner nötig“ (factsheets-aa7y2): `listedCategories` sind alle Kategorien in BBs
/// Kategorienliste, `anchorCategories` die, an die ein Steckbrief dürfte. Ok trägt die Kategorie-Id.
let validateNoFactsheetNeeded (listedCategories: Set<Guid>) (anchorCategories: Set<Guid>) (categoryId: Guid) : Result<Guid, string list> =
    match categoryAnchorErrors listedCategories anchorCategories categoryId with
    | [] -> Ok categoryId
    | errors -> Error errors

/// Prüft den Namen einer Person: ohne Rand 1 bis 80 Zeichen, eindeutig ohne Rücksicht auf Groß- und Kleinschreibung.
/// `otherNames` sind die Namen der übrigen Personen. Ok trägt den Namen ohne Rand.
let validatePersonName (otherNames: string list) (raw: string) : Result<string, string list> =
    let name = (raw |> Option.ofObj |> Option.defaultValue "").Trim()
    let folded = name.ToLowerInvariant()
    let errors =
        [ if name.Length < 1 || name.Length > PersonNameMaxLength then PersonNameLengthText
          if name.Length > 0 && otherNames |> List.exists (fun other -> other.Trim().ToLowerInvariant() = folded) then
              PersonNameTakenText ]
    if errors.IsEmpty then Ok name else Error errors

// ============================================
// Nutzer (infrastructure-hndrc)
// ============================================

let UserNameMaxLength = 30

let UserNameMissingText = "Der Name fehlt."
let UserNameTooLongText = $"Der Name hat höchstens {UserNameMaxLength} Zeichen."
let UserNameTakenText = "Diesen Namen hat schon ein anderer Nutzer."

/// Prüft den Namen eines Nutzers: ohne Rand 1 bis 30 Zeichen, eindeutig ohne Rücksicht auf Groß- und Kleinschreibung.
/// `otherNames` sind die Namen der übrigen Nutzer. Ok trägt den Namen ohne Rand.
let validateUserName (otherNames: string list) (raw: string) : Result<string, string list> =
    let name = (raw |> Option.ofObj |> Option.defaultValue "").Trim()
    let folded = name.ToLowerInvariant()
    let errors =
        [ if name = "" then UserNameMissingText
          if name.Length > UserNameMaxLength then UserNameTooLongText
          if otherNames |> List.exists (fun other -> other.Trim().ToLowerInvariant() = folded) then UserNameTakenText ]
    if errors.IsEmpty then Ok name else Error errors

// ============================================
// Depot einrichten und Papier einordnen (ADR 0117 Punkt 2, ledger-zjh7n)
// ============================================

let depotNumberMissingText = "Keine Depotnummer angegeben."
let depotNameMissingText = "Kein Name für das Depot angegeben."
let isinInvalidText = "Keine gültige ISIN angegeben."
let securityAccountNameMissingText = "Kein Name für das neue Konto angegeben."

let private blank (text: string) = String.IsNullOrWhiteSpace text

/// Prüft „Depot einrichten“ an der Grenze: Depotnummer und Name sind nicht leer. Sammelt beide Fehler. Rein.
let validateDepotSetUp (request: Ledger.Depot.DepotSetUpRequest) : Result<Ledger.Depot.DepotSetUpRequest, string list> =
    let errors = [
        if blank request.DepotNumber then depotNumberMissingText
        if blank request.Name then depotNameMissingText
    ]
    if errors.IsEmpty then Ok request else Error errors

/// Prüft „Papier einordnen“ an der Grenze: die ISIN hat die Form einer ISIN (mit Prüfziffer), „Neues Konto“ hat einen
/// Namen. Sammelt beide Fehler. Ok trägt die ISIN ohne Rand und in Großbuchstaben. Rein.
let validateSecurityClassification
    (request: Ledger.Depot.SecurityClassificationRequest)
    : Result<Ledger.Depot.SecurityClassificationRequest, string list> =
    let isin = (request.Isin |> Option.ofObj |> Option.defaultValue "").Trim().ToUpperInvariant()
    let errors = [
        if not (Server.Securities.isValidIsin isin) then isinInvalidText
        match request.Choice with
        | Ledger.Depot.OpenBudgetAccount name when blank name -> securityAccountNameMissingText
        | _ -> ()
    ]
    if errors.IsEmpty then Ok { request with Isin = isin } else Error errors

// ============================================
// Depots einer Bank per FinTS wählen (banking-import-h6qw5, ADR 0117 Punkt 2, ADR 0126 Punkt 7)
// ============================================

/// Ein Depot aus der zuletzt gelieferten Kontenliste einer Bank: Depotnummer und Produktname. Nur im Server.
type ListedDepot = {
    ListedNumber: string
    ListedProduct: string
}

/// Was das Speichern mit einem gewählten Depot tut: ein Depot, das es im Kassenbuch schon gibt, übernehmen, oder
/// es neu einrichten (`Ledger.CommandHandlers.setUpDepot`).
type DepotDecision =
    | AdoptDepot of Ledger.Depot.Depot
    | SetUpNewDepot of Ledger.Depot.DepotSetUpRequest

/// Die Länge des Schlüssels eines Depots (letzte vier Ziffern der Depotnummer).
let depotKeyLength = 4

/// Der Schlüssel eines Depots: die letzten vier Ziffern der Depotnummer (ohne Leerzeichen). Die Karte der Bank zeigt ihn als
/// „…1234“ und schickt ihn beim Speichern zurück.
let depotKeyOf (depotNumber: string) : string =
    let number = Ledger.Depot.normalizeDepotNumber (depotNumber |> Option.ofObj |> Option.defaultValue "")
    if number.Length > depotKeyLength then number.Substring(number.Length - depotKeyLength) else number

/// Ein Depot ist nur mit einer Nummer wählbar, die länger ist als ihr Schlüssel: sonst wäre der Schlüssel, der zum
/// Client geht, die volle Depotnummer (banking-import-h6qw5).
let depotNumberSelectable (depotNumber: string) : bool =
    (Ledger.Depot.normalizeDepotNumber depotNumber).Length > depotKeyLength

/// Prüft die Wahl der Depots einer Bank gegen ihre zuletzt gelieferte Kontenliste (`listed`), die Depots und Konten des
/// Kassenbuchs. Alle Fehler gesammelt, je Depot mit „Depot …1234: “ (`depotErrorPrefix`); die Depotnummer steht in
/// keiner Meldung. Ein Depot, das unter dieser Bank und Depotnummer im Kassenbuch schon steht, wird übernommen und braucht keinen Namen;
/// sonst gelten Name nicht leer und nicht unter allen Konten vergeben (`Ledger.Depot.nameTaken`), auch nicht von einem
/// anderen neuen Depot derselben Wahl. Rein.
let validateDepotChoices
    (bank: Ledger.Depot.DepotBank)
    (listed: ListedDepot list)
    (depots: Ledger.Depot.Depot list)
    (accounts: Ledger.Domain.LedgerAccount list)
    (choices: DepotChoice list)
    : Result<DepotDecision list, string list> =
    let keyOf (choice: DepotChoice) = (choice.ChoiceKey |> Option.ofObj |> Option.defaultValue "").Trim()
    let nameOf (choice: DepotChoice) = (choice.ChoiceName |> Option.ofObj |> Option.defaultValue "").Trim()
    let countErrors =
        if List.length choices > ingMaxDepots then [ $"Höchstens {ingMaxDepots} Depots, gewählt sind {List.length choices}." ]
        else []
    let bankName =
        match bank with
        | Ledger.Depot.IngBank -> importBankInSentence ImportBank.Ing
        | Ledger.Depot.ConsorsBank -> importBankInSentence ImportBank.Consors
    let matching (key: string) = listed |> List.filter (fun d -> key <> "" && depotKeyOf d.ListedNumber = key)
    let existingFor (number: string) = Ledger.Depot.tryFindDepot bank number depots
    let indexed = choices |> List.indexed
    let checkChoice (position: int, choice: DepotChoice) : Result<DepotDecision, string list> =
        let key = keyOf choice
        let prefix = depotErrorPrefix key
        let earlier = indexed |> List.takeWhile (fun (p, _) -> p < position) |> List.map snd
        let duplicate = earlier |> List.exists (fun other -> keyOf other = key)
        match matching key with
        | [] -> Error [ $"{prefix}das Depot steht nicht in der Kontenliste der {bankName}. Erst „Verbindung testen“, dann wählen." ]
        | _ :: _ :: _ -> Error [ $"{prefix}mehr als ein Depot der {bankName} endet auf diese Ziffern, BB kann es nicht zuordnen." ]
        | [ depot ] ->
            match existingFor depot.ListedNumber with
            | _ when duplicate -> Error [ $"{prefix}dieses Depot ist schon gewählt." ]
            | Some existing -> Ok (AdoptDepot existing)
            | None ->
                let name = nameOf choice
                // Ein früheres neues Depot derselben Wahl bekommt seinen Namen zuerst.
                let earlierNewNames =
                    earlier
                    |> List.filter (fun other ->
                        match matching (keyOf other) with
                        | [ d ] -> (existingFor d.ListedNumber).IsNone
                        | _ -> false)
                    |> List.map nameOf
                let errors = [
                    if name = "" then $"{prefix}{depotNameMissingText}"
                    elif Ledger.Depot.nameTaken accounts name
                         || earlierNewNames |> List.exists (fun other -> String.Equals(other, name, StringComparison.OrdinalIgnoreCase)) then
                        $"{prefix}{Ledger.Depot.accountNameTakenText}"
                ]
                if errors.IsEmpty then
                    Ok (SetUpNewDepot { Bank = bank; DepotNumber = depot.ListedNumber; Name = name })
                else Error errors
    let results = indexed |> List.map checkChoice
    let errors = countErrors @ (results |> List.collect (function Error e -> e | Ok _ -> []))
    if errors.IsEmpty then Ok (results |> List.choose (function Ok d -> Some d | Error _ -> None))
    else Error errors

// ============================================
// Abo eines Geräts für Nachrichten (ledger-fkbqw)
// ============================================

/// Die Bytes eines base64url-Texts ohne Auffüllung, `None`, wenn er keiner ist.
let private base64UrlBytes (text: string) : byte[] option =
    try Some (Buffers.Text.Base64Url.DecodeFromChars ((text |> Option.ofObj |> Option.defaultValue "").AsSpan ()))
    with _ -> None

/// Wie viele Bytes ein base64url-Text trägt.
let base64UrlLength (text: string) : int option = base64UrlBytes text |> Option.map Array.length

/// Ist das ein öffentlicher Schlüssel auf P-256, unkomprimiert, wie ihn ein Browser liefert?
let private isP256PublicKey (text: string) : bool =
    match base64UrlBytes text with
    | Some bytes when bytes.Length = 65 && bytes[0] = 4uy ->
        try
            let point = Security.Cryptography.ECPoint (X = bytes[1..32], Y = bytes[33..64])
            let parameters = Security.Cryptography.ECParameters (Curve = Security.Cryptography.ECCurve.NamedCurves.nistP256, Q = point)
            use _ = Security.Cryptography.ECDiffieHellman.Create parameters
            true
        with _ -> false
    | _ -> false

/// Die Push-Dienste, an die BB sendet: Chrome (Android und PC) und Firefox.
let pushServiceHosts = set [ "fcm.googleapis.com"; "updates.push.services.mozilla.com" ]

let EndpointNotHttpsText = "Die Adresse des Push-Dienstes ist keine https-Adresse."
let EndpointUnknownHostText = "Den Push-Dienst dieses Browsers kennt BudgetBuddy nicht. Es geht mit Chrome und Firefox."
let SubscriptionKeysInvalidText = "Die Schlüssel des Abos sind unvollständig oder beschädigt."

/// Das Abo eines Geräts. Der Server schickt Anfragen an diese Adresse, deshalb nur https an bekannte Dienste. Kein Satz nennt
/// Adresse oder Schlüssel.
let validateDeviceSubscription (device: Shared.Api.DeviceSubscription) : Result<Shared.Api.DeviceSubscription, string list> =
    let endpointError =
        match Uri.TryCreate (device.Endpoint, UriKind.Absolute) with
        | true, uri when uri.Scheme = Uri.UriSchemeHttps ->
            if pushServiceHosts.Contains uri.Host && uri.IsDefaultPort && uri.UserInfo = "" then None
            else Some EndpointUnknownHostText
        | _ -> Some EndpointNotHttpsText
    let keysError =
        if isP256PublicKey device.P256dh && base64UrlLength device.Auth = Some 16 then None
        else Some SubscriptionKeysInvalidText
    match List.choose id [ endpointError; keysError ] with
    | [] -> Ok device
    | errors -> Error errors
