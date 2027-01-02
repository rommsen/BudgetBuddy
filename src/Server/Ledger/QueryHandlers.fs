/// Der Lesepfad des Kassenbuchs: die Sichten, aus denen die Kassenbuch-Seite besteht.
///
/// Zwei Haelften, bewusst getrennt:
/// * `ReadModel` ist **rein** — Zustand und Ereignisse hinein, Sichten und Saetze
///   heraus. Hier steht die Sprache der Historie (ADR 0013): ein Ereignis wird zu
///   einem Satz wie "Kategorie in YNAB geändert: Lebensmittel → Restaurant", nie zu
///   einem Typnamen. Diese Haelfte ist ohne Datenbank testbar.
/// * Die Query-Funktionen darunter holen den Zustand ueber `Ledger.Persistence` und
///   reichen ihn durch `ReadModel`. Gelesen wird die Zustandstabelle, nicht das Log —
///   das Log wird nur fuer die Historie einer einzelnen Buchung angefasst (ADR 0013).
///
/// Der Kontostand wird in F# summiert (`Shared.Domain.sumMoney`), nie per
/// SQL-`SUM`: die Betraege liegen als exakter Dezimal-Text (ADR 0017).
module Ledger.QueryHandlers

open System
open System.Globalization
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Server.Users

/// Das Kern-Persistenz-Modul (Settings). Alias, weil der einfache Name `Persistence`
/// hier auf `Ledger.Persistence` zeigen wuerde.
module Core = global.Persistence

// ============================================
// Reine Abbildung: Zustand und Ereignisse -> Sichten
// ============================================

module ReadModel =

    /// Zahlen im Kassenbuch werden deutsch geschrieben (`Server.MoneyFormatting`, ohne Kulturdaten), die Währung
    /// als Code: „-1.234,50 EUR“. So lautet ein Historien-Satz auf jeder Maschine gleich.
    let private formatMoney (m: Money) =
        $"{Server.MoneyFormatting.germanAmount m.Amount} {m.Currency}"

    let private formatDate (d: DateTime) = d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)

    /// Die Herkunft hinter einem Actor (ADR 0013, Punkt 3).
    let originOf (actor: Actor) : LedgerOrigin =
        match actor with
        | YnabMirror -> MirroredFromYnab
        | ComdirectImport -> ImportedFromComdirect
        | IngImport -> ImportedFromIng
        | Rule _ -> DecidedByRule
        | UserInBb _ -> DecidedInBb
        | QuickAdd -> AddedViaQuickAdd
        | Bob -> AddedByBob
        | OrderIdMatch _ -> MatchedByOrderId
        | DepotFetch -> ValuedFromDepot

    /// Der heutige Name des Nutzers hinter einem Actor (ADR 0121). Quick Add trägt keine Id, dort hat immer Roman erfasst.
    /// `None` bei allem, was kein Nutzer entschieden hat.
    let userNameOf (names: UserNames) (actor: Actor) : string option =
        match actor with
        | UserInBb userId -> Map.tryFind userId names
        | QuickAdd -> Map.tryFind romanUserId names
        | YnabMirror
        | ComdirectImport
        | IngImport
        | Rule _
        | Bob
        | OrderIdMatch _
        | DepotFetch -> None

    /// Deutet Farbe und Name eines rohen Flags (ADR 0032): jedes gesetzte Flag, auch nur eine Farbe ohne Namen, ist
    /// *Markiert*, sonst *kein Flag*. Rein, ohne I/O.
    let flagOf (flagColor: string option) (flagName: string option) : LedgerFlag =
        if flagColor.IsSome || flagName.IsSome then Marked else NoFlag

    let private accountKindOf (kind: AccountKind) : LedgerAccountKindView =
        match kind with
        | BankAccount -> LedgerBankAccount
        | CashAccount -> LedgerCashAccount
        | SecuritiesAccount -> LedgerSecuritiesAccount

    /// Ein Konto als Sicht. Die Verknuepfung (ADR 0016) wird auf die YNAB-Id
    /// heruntergebrochen; ein BB-eigenes Konto hat schlicht keine.
    let toAccountView (account: LedgerAccount) : LedgerAccountView =
        let (LedgerAccountId id) = account.Id
        {
            Id = id
            Name = account.Name
            Kind = accountKindOf account.Kind
            YnabAccountId =
                match account.Link with
                | YnabMirrored ynabId -> Some ynabId
                | BbOwned -> None
            Closed = account.Closed
            OnBudget = account.BudgetAxis = InBudget
        }

    /// Welches Konto die Seite ohne Zutun zeigt: das gespiegelte YNAB-Standardkonto,
    /// sonst das erste. Ohne Konten gibt es nichts vorzuwaehlen.
    let defaultAccountId
        (ynabDefault: YnabAccountId option)
        (accounts: LedgerAccountView list)
        : Guid option =
        let mirrored =
            ynabDefault
            |> Option.bind (fun wanted ->
                accounts |> List.tryFind (fun a -> a.YnabAccountId = Some wanted))

        match mirrored with
        | Some account -> Some account.Id
        | None -> accounts |> List.tryHead |> Option.map (fun a -> a.Id)

    /// Die wartende Buchung als Sicht (ADR 0093 Punkt 3): Grund und Schnappschuss des Treffers.
    let possibleDuplicateViewOf (held: EntryHeldAsPossibleDuplicatePayload) : PossibleDuplicateView =
        { Reason = held.Reason
          MatchDate = held.Match.Date
          MatchAmount = held.Match.Amount
          MatchPayee = held.Match.Payee
          MatchCategoryName = held.Match.CategoryName
          MatchEntryId = held.MatchEntryId |> Option.map (fun (EntryId id) -> id) }

    /// Eine Buchung als Sicht. Die Herkunft kommt von aussen: sie steckt im Actor des
    /// ersten Ereignisses, nicht im Zustand. `categoryGroups` ist die Zuordnung
    /// Kategorie-Id -> Gruppenname (ADR 0039, ledger-h6ptn): einmal je Abfrage
    /// geladen (`Ledger.Persistence.loadCategoryGroups`), hier nur nachgeschlagen.
    /// Die Funktion bleibt rein: kein I/O, die Zuordnung kommt als Parameter herein.
    ///
    /// `categoryNames` ist die Zuordnung Kategorie-Id -> heutiger Name (ADR 0044,
    /// `Ledger.Persistence.loadCategoryNames`): Kopf und `ToCategory`-Split-Ziele werden
    /// live aufgelöst, mit Rückfall auf den gespeicherten Namen bei fehlendem oder leerem
    /// Treffer.
    ///
    /// Alte Fehlschläge der Rückschreibung und ein alter offener Ersatz bleiben im Zustand, die Sicht zeigt sie seit
    /// ledger-cmd1j nicht mehr (ADR 0119).
    let toEntryView
        (userNames: UserNames)
        (categoryNames: Map<Guid, string>)
        (categoryGroups: Map<Guid, string>)
        (origin: LedgerOrigin)
        (entry: Entry)
        : LedgerEntryView =
        let liveName categoryId (stored: string) =
            Ledger.Persistence.liveCategoryName categoryNames categoryId stored
        let (EntryId id) = entry.Id
        let (LedgerAccountId accountId) = entry.AccountId
        let categoryGroupName =
            entry.Category
            |> Option.bind (fun c -> Ledger.Persistence.categoryGroupOf categoryGroups c.CategoryId)
        let splitCategoryGroupNames =
            entry.Splits
            |> List.choose (fun s ->
                match s.Target with
                | ToCategory (categoryId, _) ->
                    Ledger.Persistence.categoryGroupOf categoryGroups categoryId
                    |> Option.filter (String.IsNullOrWhiteSpace >> not)
                    |> Option.map (fun group -> (let (YnabCategoryId id) = categoryId in id), group)
                | _ -> None)
            |> Map.ofList
        {
            Id = id
            AccountId = accountId
            Date = entry.Date
            Amount = entry.Amount
            Payee = entry.Payee
            Memo = entry.Memo
            CategoryName = entry.Category |> Option.map (fun c -> liveName c.CategoryId c.CategoryName)
            CategoryId = entry.Category |> Option.map (fun c -> let (YnabCategoryId id) = c.CategoryId in id)
            CategoryGroupName = categoryGroupName
            SplitCategoryGroupNames = splitCategoryGroupNames
            Splits =
                entry.Splits
                |> List.map (fun s ->
                    match s.Target with
                    | ToCategory (categoryId, name) ->
                        { s with Target = ToCategory (categoryId, liveName categoryId name) }
                    | _ -> s)
            Origin = origin
            // Ergänzt `withUserName`: der Nutzer steckt wie die Herkunft im ersten Ereignis.
            UserName = None
            Removal = entry.Removal |> Option.map removalShown
            Reconciled = (entry.Cleared = Reconciled)
            NeedsReview = needsReview entry
            Flag = flagOf entry.FlagColor entry.FlagName
            // Wie `openQuestionSqlClause`: an einer Buchung, die nicht zählt oder wartet, zeigt BB keine Frage.
            OpenQuestion =
                if entry.Removal.IsSome || isHeldAsPossibleDuplicate entry then None
                else entry.OpenQuestion |> Option.map (questionViewOf userNames)
            IsTransfer = entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome
            // ADR 0118: die Sicht trägt das Ziel als Kassenbuch-Konto-Id (ledger-fb961), auch ein BB-eigenes.
            TransferAccountId = entry.TransferAccountId
            // Ohne Partner: die Gegenbuchung eines Übertrags ergänzt `withAmountLock` (ledger-t4rk8). Eine Bewertung
            // ist immer gesperrt (ledger-nwd34).
            AmountLockReason = Ledger.CommandHandlers.amountLockReasonFor (origin = ValuedFromDepot) entry None
            SplitLockReason = Ledger.CommandHandlers.splitNotChangeableReason entry
            ExternalLinks = Server.RulesEngine.detectSpecialLinksFromText entry.Payee (entry.Memo |> Option.defaultValue "")
            PossibleDuplicate = entry.PossibleDuplicate |> Option.map possibleDuplicateViewOf
            CategoryFromOrderId = false
            // Ergänzt `withReplacedCounterpart` aus dem Log (ledger-xbgv2).
            ReplacedCounterpartDate = None
        }

    /// Setzt den Namen des Nutzers, der die Buchung in BB erfasst hat (infrastructure-hndrc).
    let withUserName (names: UserNames) (actor: Actor option) (view: LedgerEntryView) : LedgerEntryView =
        { view with UserName = actor |> Option.bind (userNameOf names) }

    /// Setzt „aus Bestellnummer“ (ledger-v6s7c): `orderIdCategorized` sind die Buchungen, deren
    /// jüngste Kategorisierung aus dem Order-ID-Abgleich kam (`loadOrderIdCategorizedEntries`).
    let withOrderIdCategory (orderIdCategorized: Set<Guid>) (view: LedgerEntryView) : LedgerEntryView =
        { view with CategoryFromOrderId = orderIdCategorized.Contains view.Id }

    /// Setzt den Tag der ersetzten Gegenbuchung (ledger-xbgv2), solange Rückgängig frei ist: `takeovers` aus
    /// `loadOpenCounterpartTakeovers`.
    let withReplacedCounterpart (takeovers: Map<EntryId, DateTime>) (view: LedgerEntryView) : LedgerEntryView =
        { view with ReplacedCounterpartDate = Map.tryFind (EntryId view.Id) takeovers }

    /// Setzt den Sperrgrund des Betrags mit der Gegenbuchung eines Übertrags (ledger-t4rk8).
    /// `partners` sind die Partner der Seite (`loadTransferPartners`), nach Buchungs-Id.
    let withAmountLock
        (partners: Map<EntryId, Entry>)
        (entry: Entry)
        (view: LedgerEntryView)
        : LedgerEntryView =
        let partner = entry.TransferEntryId |> Option.bind (fun id -> Map.tryFind id partners)
        { view with AmountLockReason = Ledger.CommandHandlers.amountLockReasonFor (view.Origin = ValuedFromDepot) entry partner }

    /// Die Kontenwahl (`getBudgetAccounts`, ledger-a7k4t, ADR 0111 Punkt 11): die offenen gespiegelten Konten des
    /// Kassenbuchs in der Folge von YNABs Kontenliste beim letzten Spiegel-Lauf (`positions`), Konten ohne Stelle
    /// (seit dem Bau noch nicht gespiegelt) dahinter in der Folge von `accounts` (nach Name). Mit dem Stand aus dem
    /// Kassenbuch. `OnBudget` kommt aus der Budget-Achse des Kontos (ADR 0117 Punkt 1). Ein BB-eigenes Konto hat keine
    /// YNAB-Konto-Id und fehlt. Rein.
    let private openInListOrder (accounts: LedgerAccount list) (positions: Map<LedgerAccountId, int>) : LedgerAccount list =
        accounts
        |> List.filter (fun a -> not a.Closed)
        // `List.sortBy` ist stabil: Konten ohne Stelle behalten die Namensfolge.
        |> List.sortBy (fun a ->
            match Map.tryFind a.Id positions with
            | Some position -> 0, position
            | None -> 1, 0)

    let private balanceOf (balances: Map<Guid, Money>) (LedgerAccountId id) : Money =
        balances |> Map.tryFind id |> Option.defaultValue { Amount = 0m; Currency = "EUR" }

    let budgetAccountsOf
        (accounts: LedgerAccount list)
        (positions: Map<LedgerAccountId, int>)
        (balances: Map<Guid, Money>)
        : YnabAccount list =
        openInListOrder accounts positions
        |> List.choose (fun a ->
            match a.Link with
            | YnabMirrored ynabId ->
                Some {
                    Id = ynabId
                    Name = a.Name
                    Balance = balanceOf balances a.Id
                    OnBudget = a.BudgetAxis = InBudget
                    Closed = false
                }
            | BbOwned -> None)

    /// Die Sicht „Übertragsziele“ (`getTransferTargets`, ledger-pjqs6, ADR 0118): die offenen Konten im Budget, je mit
    /// Kassenbuch-Konto-Id, Name und Stand. Erst die gespiegelten in derselben Folge wie `budgetAccountsOf`, dahinter
    /// die BB-eigenen nach Name (ledger-zhcmq). Rein.
    let transferTargetsOf
        (accounts: LedgerAccount list)
        (positions: Map<LedgerAccountId, int>)
        (balances: Map<Guid, Money>)
        : TransferTargetView list =
        let target (a: LedgerAccount) (ynabId: YnabAccountId option) : TransferTargetView =
            { AccountId = a.Id; Name = a.Name; Balance = balanceOf balances a.Id; YnabAccountId = ynabId }
        let inBudget = openInListOrder accounts positions |> List.filter (fun a -> a.BudgetAxis = InBudget)
        let mirrored =
            inBudget
            |> List.choose (fun a ->
                match a.Link with
                | YnabMirrored ynabId -> Some (target a (Some ynabId))
                | BbOwned -> None)
        let owned =
            inBudget
            |> List.filter (fun a -> a.Link = BbOwned)
            |> List.sortBy (fun a -> a.Name)
            |> List.map (fun a -> target a None)
        mirrored @ owned

    // --- Die Sprache der Historie ---

    let private payeeOr (p: string option) = p |> Option.defaultValue "ohne Payee"
    let private memoOr (m: string option) = m |> Option.defaultValue "ohne Memo"

    let private clearedLabel (c: ClearedState) =
        match c with
        | Uncleared -> "offen"
        | Cleared -> "bestätigt"
        | Reconciled -> "abgeglichen"

    let private describeObserved (p: EntryObservedInYnabPayload) =
        let head = $"Erstmals in YNAB gesehen: {payeeOr p.Payee}, {formatMoney p.Amount}"
        let category =
            match p.Category with
            | Some c -> [ $"Kategorie {c.CategoryName}" ]
            | None -> []
        let splits =
            if List.isEmpty p.Splits then [] else [ $"{List.length p.Splits} Split-Zeilen" ]
        String.Join(", ", head :: category @ splits)

    let private describeDetailsChange (p: EntryDetailsChangeObservedInYnabPayload) =
        let parts =
            [
                if p.OldDate <> p.NewDate then
                    $"Datum in YNAB geändert: {formatDate p.OldDate} → {formatDate p.NewDate}"
                if p.OldAmount <> p.NewAmount then
                    $"Betrag in YNAB geändert: {formatMoney p.OldAmount} → {formatMoney p.NewAmount}"
                if p.OldPayee <> p.NewPayee then
                    $"Payee in YNAB geändert: {payeeOr p.OldPayee} → {payeeOr p.NewPayee}"
                if p.OldMemo <> p.NewMemo then
                    $"Memo in YNAB geändert: {memoOr p.OldMemo} → {memoOr p.NewMemo}"
                if p.OldAccountId <> p.NewAccountId then
                    "Buchung in YNAB auf ein anderes Konto verschoben"
            ]
        // Ein Kopfdaten-Ereignis ohne sichtbaren Unterschied kann es nach `observe`
        // nicht geben; falls doch, bleibt der Satz allgemein statt leer.
        if List.isEmpty parts then "Kopfdaten in YNAB geändert" else String.Join("; ", parts)

    let private describeCategorizationChange (p: EntryCategorizationChangeObservedInYnabPayload) =
        let categoryPart =
            match p.OldCategory, p.NewCategory with
            | Some o, Some n when o.CategoryId <> n.CategoryId ->
                [ $"Kategorie in YNAB geändert: {o.CategoryName} → {n.CategoryName}" ]
            // Gleiche Id, anderer Name, Splits unverändert: ein vor ADR 0044 erzeugtes
            // Umbenennungs-Ereignis, ehrlich beschriftet statt als Umkategorisierung.
            | Some o, Some n
                when o.CategoryName <> n.CategoryName
                     && categorizationIdentity None p.OldSplits = categorizationIdentity None p.NewSplits ->
                [ $"Kategorie in YNAB umbenannt: {o.CategoryName} → {n.CategoryName}" ]
            | None, Some n -> [ $"Kategorie in YNAB gesetzt: {n.CategoryName}" ]
            | Some o, None -> [ $"Kategorie in YNAB entfernt: {o.CategoryName}" ]
            | _ -> []

        let splitPart =
            match p.OldSplits, p.NewSplits with
            | [], [] -> []
            | [], newSplits -> [ $"In YNAB in {List.length newSplits} Split-Zeilen aufgeteilt" ]
            | _, [] -> [ "Split in YNAB aufgehoben" ]
            | oldSplits, newSplits when
                categorizationIdentity None oldSplits <> categorizationIdentity None newSplits ->
                [ $"Splits in YNAB geändert: {List.length oldSplits} → {List.length newSplits} Zeilen" ]
            | _ -> []

        let parts = categoryPart @ splitPart
        if List.isEmpty parts then "Kategorisierung in YNAB geändert" else String.Join("; ", parts)

    /// Sätze für die Prüfvermerk-Beobachtungen (ADR 0032). Wortlaut aus dem Task
    /// festgelegt, nicht erfunden.
    let private describeApprovalChange (p: EntryApprovalChangeObservedInYnabPayload) =
        if p.NewApproved then "In YNAB genehmigt" else "Genehmigung in YNAB zurückgenommen"

    let private describeFlagChange (p: EntryFlagChangeObservedInYnabPayload) =
        if isLenaFlagName p.NewFlagName then "Flag „Lena“ in YNAB gesetzt"
        else
            match flagOf p.NewFlagColor p.NewFlagName with
            | Marked -> "Flag in YNAB gesetzt"
            | NoFlag -> "Flag in YNAB entfernt"

    /// Sätze für die Flag-Änderung aus BB, geschrieben bis ledger-p2hd0 (ADR 0056): Lena gefragt, Rückfrage zurückgenommen,
    /// sonst ein anderes Flag (Rückgängig auf *Markiert*, Flag entfernt).
    let private describeFlagChangedInBb (p: EntryFlagChangedInBbPayload) =
        if isLenaFlagName p.NewFlagName then "Lena gefragt"
        elif isLenaFlagName p.OldFlagName && flagOf p.NewFlagColor p.NewFlagName = NoFlag then "Rückfrage Lena zurückgenommen"
        else "Flag in BB geändert"

    /// Der Satz eines Ereignisses zur Rückfrage mit dem heutigen Namen des Gefragten (ledger-p2hd0), `None` bei jedem
    /// anderen. „Erledigt“ und „Zurücknehmen“ tragen nur die Id der Frage, der Gefragte steht in der offenen Frage davor
    /// (`before`). Wer gehandelt hat, steht wie überall in der Marke der Zeile.
    let private describeQuestion (names: UserNames) (before: Entry option) (event: LedgerEvent) : string option =
        let nameOf = nameOrUnknown names
        let askedBefore () =
            before
            |> Option.bind (fun e -> e.OpenQuestion)
            |> Option.map (fun q -> $" an {nameOf q.AskedUserId}")
            |> Option.defaultValue ""
        match event.Body with
        | EntryQuestionAsked p -> Some $"{nameOf p.AskedUserId} gefragt"
        | EntryQuestionWithdrawn _ -> Some $"Frage{askedBefore ()} zurückgenommen"
        | EntryQuestionResolved _ -> Some $"Frage{askedBefore ()} erledigt"
        | EntryQuestionReopened q ->
            match event.Actor with
            | UserInBb _ -> Some $"Frage an {nameOf q.AskedUserId} wieder offen"
            // Der Abruf hat die Gegenbuchung ersetzt und ihre Frage mitgenommen (ledger-w2gaw).
            | _ -> Some $"Frage an {nameOf q.AskedUserId} von der Gegenbuchung übernommen"
        | _ -> None

    /// Sätze für die Memo-Änderung aus BB (ADR 0062): gesetzt, geändert, entfernt.
    let private describeMemoChangedInBb (p: EntryMemoChangedInBbPayload) =
        match p.OldMemo, p.NewMemo with
        | None, Some n -> $"Memo gesetzt: {n}"
        | Some o, Some n -> $"Memo geändert: {o} → {n}"
        | Some o, None -> $"Memo entfernt: {o}"
        | None, None -> "Memo in BB geändert"

    /// Der Satz nennt den neuen Betrag und den alten (ADR 0092): die Historie hat keine
    /// eigene Betragsspalte.
    let private describeAmountChangedInBb (p: EntryAmountChangedInBbPayload) =
        $"Betrag geändert auf {formatMoney p.NewAmount}, vorher {formatMoney p.OldAmount}"

    let private describeImportedFromComdirect (p: EntryImportedFromComdirectPayload) =
        let basis = $"Comdirect-Import angelegt: {payeeOr p.Payee}, {formatMoney p.Amount}"
        // Rückfrage Lena schon beim Import (ynab-sync-d9e51): die Herkunft steht im Satz.
        if isLenaFlagName p.FlagName then basis + ", Lena gefragt beim Import" else basis

    /// Keine Rückfrage Lena beim ING-Import, der Satz hat darum keinen Flag-Zusatz.
    let private describeImportedFromIng (p: EntryImportedFromIngPayload) =
        $"ING-Import angelegt: {payeeOr p.Payee}, {formatMoney p.Amount}"

    let private describeCategorizedByRule (p: EntryCategorizedByRulePayload) =
        let target =
            match p.Category with
            | Some c -> $"Kategorie {c.CategoryName}"
            | None when not (List.isEmpty p.Splits) -> $"{List.length p.Splits} Split-Zeilen"
            | None -> "ohne Kategorie"
        $"""Regel „{p.RuleName}“ hat kategorisiert: {target}"""

    /// Die Split-Zeilen als Satzteil: Ziel und Betrag je Zeile ("Möbel 23,40 €, Haushalt
    /// 58,50 €", Tafel 4.7). Ein Übertrag nennt das Konto, eine Zeile ohne Ziel "ohne Ziel".
    let splitLinesText (splits: TransactionSplit list) : string =
        splits
        |> List.map (fun split ->
            let target =
                match split.Target with
                | ToCategory (_, name) -> name
                | ToTransfer (_, accountName) -> $"Übertrag {accountName}"
                | Uncategorized -> "ohne Ziel"
            $"{target} {formatMoney split.Amount}")
        |> String.concat ", "

    let private describeRecategorized (p: EntryRecategorizedPayload) =
        let categoryPart =
            match p.OldCategory, p.NewCategory with
            | Some o, Some n when o.CategoryName <> n.CategoryName || o.CategoryId <> n.CategoryId ->
                [ $"Kategorie geändert: {o.CategoryName} → {n.CategoryName}" ]
            | None, Some n -> [ $"Kategorie gesetzt: {n.CategoryName}" ]
            | Some o, None -> [ $"Kategorie entfernt: {o.CategoryName}" ]
            | _ -> []

        let splitPart =
            match p.OldSplits, p.NewSplits with
            | [], [] -> []
            | [], newSplits -> [ $"Aufgeteilt in {splitLinesText newSplits}" ]
            | _, [] -> [ "Split aufgehoben" ]
            | oldSplits, newSplits when oldSplits <> newSplits ->
                [ $"Aufteilung geändert: {splitLinesText oldSplits} → {splitLinesText newSplits}" ]
            | _ -> []

        let parts = categoryPart @ splitPart
        if List.isEmpty parts then
            "In BB umkategorisiert"
        else
            $"""In BB umkategorisiert: {String.Join("; ", parts)}"""

    let private describeCashExpenseAdded (p: CashExpenseAddedPayload) =
        let category =
            match p.Category with
            | Some c -> $", Kategorie {c.CategoryName}"
            | None -> ""
        $"Quick Add erfasst: {payeeOr p.Payee}, {formatMoney p.Amount}{category}"

    /// Der Satz folgt aus Alt und Neu, nicht aus der Absicht der Geste (ADR 0050, Punkt 3).
    let private describeReviewMarkChanged (p: EntryReviewMarkChangedInBbPayload) =
        match p.OldApproved, p.NewApproved with
        | false, true -> "In BB als geprüft markiert"
        | true, false -> "In BB: Prüfvermerk entfernt"
        | _ -> $"In BB: Status geändert: {clearedLabel p.OldCleared} → {clearedLabel p.NewCleared}"

    let private describeLinkedToYnab (p: EntryLinkedToYnabPayload) =
        $"Mit YNAB verknüpft: {p.YnabTransactionId}"

    /// Die Payload traegt bewusst keinen Kontonamen der Gegenbuchung (nur ihre eigene
    /// Buchungs-Id und die YNAB-Transaction-Id, ueber die aufgeloest wurde, ledger-t7v2q
    /// Katalog-Eintrag): ein Nachschlagen des Namens wuerde `describe` unrein machen
    /// (I/O in einer reinen Funktion). Der Satz bleibt deshalb ohne Kontonamen.
    let private describeTransferCounterpart (_: EntryTransferCounterpartObservedInYnabPayload) =
        "Als Übertrag mit einer anderen Buchung verbunden"

    /// Der Betrag der Split-Zeile steht im Satz, weil zwei Übertrags-Zeilen derselben
    /// Buchung sich sonst in der Historie nicht unterscheiden lassen (ADR 0046).
    let private describeSplitTransferCounterpart
        (p: EntrySplitTransferCounterpartObservedInYnabPayload)
        =
        $"Split-Zeile über {formatMoney p.SplitAmount} als Übertrag mit einer anderen Buchung verbunden"

    /// Auf der aufgenommenen Buchung (ledger-nkwqb, ADR 0015 Nachtrag 2026-11-13).
    let private describeMergedIntoOther (p: EntryMergedIntoOtherObservedInYnabPayload) =
        match p.SurvivorPayee with
        | Some payee -> $"In YNAB mit {payee} vom {formatDate p.SurvivorDate} zusammengelegt"
        | None -> $"In YNAB mit der Buchung vom {formatDate p.SurvivorDate} zusammengelegt"

    /// Auf der bleibenden Buchung: die Comdirect-Reference, sonst Payee, Datum und Betrag.
    let private describeMergedFromOther (p: EntryMergedFromOtherObservedInYnabPayload) =
        match p.AbsorbedComdirectReference, p.AbsorbedPayee with
        | Some reference, _ -> $"Import {reference} in YNAB hierher zusammengelegt"
        | None, Some payee ->
            $"Buchung {payee} vom {formatDate p.AbsorbedDate} über {formatMoney p.AbsorbedAmount} in YNAB hierher zusammengelegt"
        | None, None ->
            $"Buchung vom {formatDate p.AbsorbedDate} über {formatMoney p.AbsorbedAmount} in YNAB hierher zusammengelegt"

    /// Eine Zahl aus dem Depotbestand (Stück, Kurs) deutsch, ohne Rundung und ohne Nullen am Ende: `2.50m` wird „2,5“.
    let private formatQuantity (value: decimal) =
        value.ToString("0.############", CultureInfo.InvariantCulture).Replace('.', ',')

    let private formatValuationTime (time: ValuationTime) =
        match time with
        | ValuedAtTime at -> at.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)
        | ValuedOnDay day -> day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)

    /// Je gezählter Position Name, ISIN, Stück, Kurs und Kurszeitpunkt; ohne Kurs der Positionswert.
    let private describeValuationPosition (p: ValuationPosition) =
        let price =
            match p.Price with
            | Some { Kind = UnitPrice; Amount = amount; Currency = currency } -> $"Kurs {formatQuantity amount} {currency}"
            | Some { Kind = PercentPrice; Amount = amount } -> $"Kurs {formatQuantity amount} %%"
            | None -> $"Wert {formatMoney p.Value}"
        let time =
            match p.PriceTime with
            | Some t -> $" vom {formatValuationTime t}"
            | None -> ""
        $"{p.Name} ({p.Isin}): {formatQuantity p.Quantity} Stück, {price}{time}"

    /// Die Bewertungsbuchung (ledger-nwd34): der Kopfsatz mit Marktwert und Kontostand davor, bei einem Ausgleich nur der
    /// Kursänderung mit dem Grund, darunter je Papier eine Zeile (`\n`, ledger-nhaa2). Ein älterer Client
    /// zeigt den Umbruch als Leerzeichen.
    let private describeValuationRecorded (p: ValuationRecordedPayload) =
        let positions = p.Positions |> List.map describeValuationPosition
        let reason =
            match p.Balancing with
            | Full -> ""
            | PriceEffectOnly -> "; nur Kursänderung, Kauf oder Verkauf nicht zugeordnet"
        let head = $"Bewertung angelegt: Marktwert {formatMoney p.MarketValue}, Kontostand davor {formatMoney p.BalanceBefore}{reason}"
        String.Join("\n", head :: positions)

    /// Ein Ereignis als Satz in der Sprache des Kassenbuchs (ADR 0013). Die Payloads
    /// tragen die alten und neuen **Namen**, deshalb braucht dieser Satz kein
    /// Nachschlagen.
    let describe (body: LedgerEventBody) : string =
        match body with
        | EntryObservedInYnab p -> describeObserved p
        | EntryDetailsChangeObservedInYnab p -> describeDetailsChange p
        | EntryCategorizationChangeObservedInYnab p -> describeCategorizationChange p
        | EntryClearedStateChangeObservedInYnab p ->
            $"Status in YNAB geändert: {clearedLabel p.OldCleared} → {clearedLabel p.NewCleared}"
        | EntryApprovalChangeObservedInYnab p -> describeApprovalChange p
        | EntryFlagChangeObservedInYnab p -> describeFlagChange p
        | EntryTransferCounterpartObservedInYnab p -> describeTransferCounterpart p
        | EntrySplitTransferCounterpartObservedInYnab p -> describeSplitTransferCounterpart p
        | EntryMergedIntoOtherObservedInYnab p -> describeMergedIntoOther p
        | EntryMergedFromOtherObservedInYnab p -> describeMergedFromOther p
        | EntryDeletionObservedInYnab -> "In YNAB gelöscht"
        | EntryImportedFromComdirect p -> describeImportedFromComdirect p
        | EntryImportedFromIng p -> describeImportedFromIng p
        | EntryCategorizedByRule p -> describeCategorizedByRule p
        | EntryRecategorized p -> describeRecategorized p
        | CashExpenseAdded p -> describeCashExpenseAdded p
        | EntryLinkedToYnab p -> describeLinkedToYnab p
        | EntryReviewMarkChangedInBb p -> describeReviewMarkChanged p
        | EntryReviewMarkWriteBackFailed p -> $"Prüfvermerk nicht in YNAB: {p.Reason}"
        | EntryReviewMarkWrittenBackToYnab -> "Prüfvermerk in YNAB angekommen"
        | EntryCategorizationWriteBackFailed p -> $"Kategorie nicht in YNAB: {p.Reason}"
        | EntryCategorizationWrittenBackToYnab -> "Kategorie in YNAB angekommen"
        // Den Namen des Gefragten kennt nur `historyLinesOf` (`describeQuestion`).
        | EntryQuestionAsked _ -> "Frage gestellt"
        | EntryQuestionWithdrawn _ -> "Frage zurückgenommen"
        | EntryQuestionResolved _ -> "Frage erledigt"
        | EntryQuestionReopened _ -> "Frage wieder offen"
        | EntryFlagChangedInBb p -> describeFlagChangedInBb p
        | EntryFlagWriteBackFailed p -> $"Flag nicht in YNAB: {p.Reason}"
        | EntryFlagWrittenBackToYnab -> "Flag in YNAB angekommen"
        | EntryMemoChangedInBb p -> describeMemoChangedInBb p
        | EntryMemoWriteBackFailed p -> $"Memo nicht in YNAB: {p.Reason}"
        | EntryMemoWrittenBackToYnab -> "Memo in YNAB angekommen"
        | EntryAmountChangedInBb p -> describeAmountChangedInBb p
        | EntryAmountWriteBackFailed p -> $"Betrag nicht in YNAB: {p.Reason}"
        | EntryAmountWrittenBackToYnab -> "Betrag in YNAB angekommen"
        | EntryPayeeChangedInBb p ->
            match p.NewPayee with
            | Some newPayee -> $"Payee geändert auf {newPayee}, vorher {payeeOr p.OldPayee}"
            | None -> $"Payee entfernt, vorher {payeeOr p.OldPayee}"
        | EntryPayeeWriteBackFailed p -> $"Payee nicht in YNAB: {p.Reason}"
        | EntryPayeeWrittenBackToYnab -> "Payee in YNAB angekommen"
        | EntryReplacedInYnab _ -> "In YNAB neu angelegt (Split-Buchung ersetzt)"
        | EntryPushToYnabFailed p -> $"Push nach YNAB gescheitert: {p.Reason}"
        | EntryTransferTargetSetInBb p ->
            match p.OldTransferAccountId with
            | None -> $"In BB zum Übertrag gemacht: Übertrag → {p.NewTransferAccountName}"
            | Some _ -> $"Übertrags-Ziel in BB geändert: Übertrag → {p.NewTransferAccountName}"
        | EntryTransferTargetClearedInBb p ->
            match p.NewCategory with
            | Some c -> $"Übertrag in BB aufgehoben: Kategorie {c.CategoryName}"
            | None -> "Übertrag in BB aufgehoben: ohne Kategorie"
        | EntryDiscardedInBb p ->
            match p.YnabTransactionId with
            | Some _ -> "In BB verworfen (Rückgängig), in YNAB gelöscht"
            // Ohne YNAB-Ziel verworfen (ledger-t8k2h): YNAB erfuhr nichts davon.
            | None -> "In BB verworfen (Rückgängig)"
        | EntryDeletedInBb _ -> "In BB gelöscht"
        | EntryRestoredInBb _ -> "In BB wiederhergestellt"
        | EntryReplacementSentToYnab _ -> "Ersatz an YNAB gesendet"
        | EntryRestoreSentToYnab _ -> "Wiederherstellen an YNAB gesendet"
        | EntryReplacementRejectedByYnab _ -> "Ersatz von YNAB abgelehnt"
        | EntryHeldAsPossibleDuplicate p -> $"Vielleicht doppelt, zurückgehalten: {p.Reason}"
        | EntryConfirmedAsNewInBb -> "Als neu übernommen"
        | EntryDiscardedAsDuplicateInBb _ -> "Als doppelt verworfen"
        | EntryDiscardRevokedInBb -> "Verwerfen zurückgenommen"
        | TransferCounterpartAddedInBb p -> $"In BB als Gegenbuchung angelegt: Übertrag mit {p.PartnerAccountName}"
        | TransferCounterpartRemovedInBb p ->
            match p.Reason with
            | PartnerDeleted -> "In BB weggenommen: die andere Seite des Übertrags ist gelöscht"
            | PartnerDiscarded -> "In BB weggenommen: die andere Seite des Übertrags ist verworfen"
            | TransferCleared -> "In BB weggenommen: der Übertrag ist an der anderen Seite aufgehoben"
            | ReplacedByImport -> "Weggenommen: durch den Import der Bank ersetzt"
        | TransferCounterpartRestoredInBb _ -> "In BB zurückgeholt: die andere Seite des Übertrags ist wiederhergestellt"
        | TransferCounterpartMovedInBb p -> $"In BB verschoben nach {p.NewAccountName}: Ziel an der anderen Seite gewechselt"
        | EntryTookOverTransferCounterpartOnImport p ->
            $"Beim Abruf als andere Seite des Übertrags mit {p.PartnerAccountName} übernommen"
        | TransferCounterpartReplacedOnImport _ -> "Beim Abruf: die andere Seite des Übertrags ist jetzt der Import der Bank"
        | CounterpartTakeoverRevokedInBb _ -> "In BB zurückgenommen: der Import der Bank ersetzt die Gegenbuchung nicht mehr"
        | TransferCounterpartUnlinkedInBb p -> $"In BB gelöst: der Übertrag mit {p.PartnerAccountName} ist aufgehoben"
        | TransferCounterpartLinkedInBb p -> $"In BB verbunden: andere Seite eines Übertrags mit {p.PartnerAccountName}"
        | ValuationRecorded p -> describeValuationRecorded p

    /// Der Betrag, den ein Ereignis der Buchung gibt (ledger-zfj78, rechte Spalte der Historie nach §7.11): beim
    /// Anlegen der Betrag, bei einer Betragsänderung in BB oder in YNAB der neue. Ereignisse ohne eigenen Betrag der
    /// Buchung (Kategorie, Flag, Prüfvermerk, Löschen, eine Split-Zeile, eine aufgenommene andere Buchung) haben keinen.
    let historyAmountOf (body: LedgerEventBody) : Money option =
        match body with
        | EntryObservedInYnab p -> Some p.Amount
        | EntryImportedFromComdirect p -> Some p.Amount
        | EntryImportedFromIng p -> Some p.Amount
        | CashExpenseAdded p -> Some p.Amount
        | TransferCounterpartAddedInBb p -> Some p.Amount
        | ValuationRecorded p -> Some p.Amount
        | EntryAmountChangedInBb p -> Some p.NewAmount
        | EntryDetailsChangeObservedInYnab p when p.OldAmount <> p.NewAmount -> Some p.NewAmount
        | _ -> None

    /// Ein gespeichertes Ereignis als Historien-Zeile, mit dem heutigen Namen aus `names`. `removes`: das Ereignis hat die
    /// Buchung weggenommen.
    let toHistoryLine (names: UserNames) (removes: bool) (recorded: RecordedLedgerEvent) : LedgerHistoryLine = {
        Sequence = recorded.Sequence
        OccurredAt = recorded.Event.OccurredAt
        Origin = originOf recorded.Event.Actor
        UserName = userNameOf names recorded.Event.Actor
        Description = describe recorded.Event.Body
        Amount = historyAmountOf recorded.Event.Body
        Removes = removes
    }

    /// Die Historie einer Buchung aus ihren Ereignissen, nach laufender Nummer. Faltet sie mit `apply` und markiert
    /// jedes Ereignis, nach dem die Buchung nicht mehr zählt und vorher noch zählte (`Removes`, ledger-k2p9w). Die
    /// Markierung hängt am Zustand, nicht am Satz, damit jede Ursache ihren Zeitpunkt findet. Sätze zur Rückfrage nennen
    /// den Gefragten. Rein.
    /// Seit ledger-k2p9w hängt die Historie damit an derselben Zusage wie der Zustand: das Log lässt sich mit `apply`
    /// falten. Ein Log, das sich nicht falten lässt, bricht hier mit dem `invalidOp` aus `apply` ab, wie beim Laden.
    let historyLinesOf (names: UserNames) (recorded: RecordedLedgerEvent list) : LedgerHistoryLine list =
        recorded
        |> List.sortBy (fun r -> r.Sequence)
        |> List.mapFold
            (fun (state: Entry option) r ->
                let next = apply state r.Event
                let wasCounting = state |> Option.forall (fun e -> e.Removal.IsNone)
                let line = toHistoryLine names (wasCounting && next.Removal.IsSome) r
                { line with Description = describeQuestion names state r.Event |> Option.defaultValue line.Description }, Some next)
            None
        |> fst

// ============================================
// Sichten (mit I/O)
// ============================================

/// Der Settings-Schlüssel des Import-Kontos (YNAB-Konto-Id als Guid), des Zielkontos des Comdirect-Abrufs. Die
/// eine Definition: Abfragen, Settings und das Ziel des Abrufs (`Server.Api.liveImportPorts`) lesen ihn hier.
let importAccountSettingKey = "ynab_default_account_id"

/// Die Konten des Kassenbuchs samt Vorauswahl. Vorausgewaehlt ist das Konto, das dem
/// YNAB-Standardkonto entspricht (`importAccountSettingKey`), sonst das erste.
let getLedgerAccounts () : Async<LedgerAccountsView> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! defaultAccountSetting = Core.Settings.getSetting importAccountSettingKey

        let ynabDefault =
            defaultAccountSetting
            |> Option.bind (fun text ->
                match Guid.TryParse text with
                | true, id -> Some (YnabAccountId id)
                | false, _ -> None)

        let views = accounts |> List.map ReadModel.toAccountView

        return {
            Accounts = views
            DefaultAccountId = ReadModel.defaultAccountId ynabDefault views
        }
    }

/// Die Gegenbuchungen der Überträge einer Seite (ledger-t4rk8), mit einer Abfrage
/// (`loadEntries`) statt einer je Zeile. Für den Sperrgrund des Betrags (`ReadModel.withAmountLock`).
let loadTransferPartners (entries: Entry list) : Async<Map<EntryId, Entry>> =
    entries |> List.choose (fun e -> e.TransferEntryId) |> Ledger.Persistence.loadEntries

/// Geladene Buchungen als Sichten, in ihrer Reihenfolge. Jeder Leser baut seine Sichten hier. Ohne Buchung liest er nichts:
/// die Herkunft kommt sonst für das ganze Buch, und die Übersicht fragt bei jedem Betreten.
let private entryViewsOf (entries: Entry list) : Async<LedgerEntryView list> =
    async {
      if entries.IsEmpty then
        return []
      else
        let! origins = Ledger.Persistence.loadEntryOrigins ()
        let! categoryGroups = Ledger.Persistence.loadCategoryGroups ()
        let! categoryNames = Ledger.Persistence.loadCategoryNames ()
        let! orderIdCategorized = Ledger.Persistence.loadOrderIdCategorizedEntries (entries |> List.map (fun e -> e.Id))
        let! partners = loadTransferPartners entries
        let! takeovers = Ledger.Persistence.loadOpenCounterpartTakeovers ()
        let! userNames = Server.UserStore.loadUserNames ()
        return
            entries
            |> List.map (fun entry ->
                let (EntryId entryGuid) = entry.Id
                let actor = origins |> Map.tryFind entryGuid
                let origin = actor |> Option.map ReadModel.originOf |> Option.defaultValue MirroredFromYnab
                ReadModel.toEntryView userNames categoryNames categoryGroups origin entry
                |> ReadModel.withUserName userNames actor
                |> ReadModel.withOrderIdCategory orderIdCategorized
                |> ReadModel.withAmountLock partners entry
                |> ReadModel.withReplacedCounterpart takeovers)
    }

/// Genannte Buchungen als Sichten, in ihrer Reihenfolge; unbekannte fehlen.
let getLedgerEntriesByIds (entryIds: EntryId list) : Async<LedgerEntryView list> =
    async {
        let! loaded = Ledger.Persistence.loadEntries entryIds
        return! entryIds |> List.choose (fun id -> Map.tryFind id loaded) |> entryViewsOf
    }

/// Eine einzelne Buchung als Sicht (ledger-pafkp): der Client lädt damit eine Buchung neu (nach einer
/// Änderung, beim Sprung aus dem Budget, für die Karte im Durchgehen). `None` für eine unbekannte Buchung.
let getLedgerEntry (entryGuid: Guid) : Async<LedgerEntryView option> =
    async {
        let! views = getLedgerEntriesByIds [ EntryId entryGuid ]
        return List.tryHead views
    }

/// Die anderen Seiten einer Buchung: die eines ganzen Übertrags und die Gegenbuchungen der Übertragszeilen.
let otherSidesOf (entryId: EntryId) : Async<EntryId list> =
    async {
        let! entry = Ledger.Persistence.loadEntry entryId
        return
            entry
            |> Option.map (fun e -> Option.toList e.TransferEntryId @ (e.SplitTransferCounterparts |> Map.toList |> List.map snd))
            |> Option.defaultValue []
    }

/// Die Warteschlange des Durchgehens (ledger-v6s7c): alle zu prüfenden, nicht gelöschten Buchungen
/// über alle Konten, jede Herkunft, in der Folge von `reviewQueueOrder`.
let getReviewQueue () : Async<LedgerEntryView list> =
    async {
        let! entries = Ledger.Persistence.loadNeedsReviewEntries ()
        let! views = entryViewsOf entries
        return reviewQueueOrder views
    }

/// Die Buchungen mit offener Frage über alle Konten (ledger-g6jy5), die älteste Frage zuerst, bei Gleichstand nach
/// EntryId. Gelöschte und wartende fehlen.
let getOpenQuestionEntries () : Async<LedgerEntryView list> =
    async {
        let! entries = Ledger.Persistence.loadOpenQuestionEntries ()
        let! views = entryViewsOf entries
        return
            views
            |> List.choose (fun view -> view.OpenQuestion |> Option.map (fun question -> question.AskedAt, view))
            |> List.sortBy (fun (askedAt, view) -> askedAt, view.Id.ToString())
            |> List.map snd
    }

/// Die Zeilen des Kategorie-Details aus den Buchungen: der Anteil dieser Kategorie je Buchung, in der
/// Reihenfolge der Eingabe. Eine Buchung auf einem unbekannten Konto bleibt drin, ohne Kontonamen.
let categoryMonthEntries
    (categoryId: YnabCategoryId)
    (accountNames: Map<Guid, string>)
    (entries: Entry list)
    : CategoryMonthEntry list =
    entries
    |> List.choose (fun entry ->
        categoryShare categoryId entry
        |> Option.map (fun share ->
            let amount, isSplitShare =
                match share with
                | WholeEntry amount -> amount, false
                | SplitShare amount -> amount, true
            let (EntryId entryId) = entry.Id
            let (LedgerAccountId accountId) = entry.AccountId
            { EntryId = entryId
              AccountId = accountId
              AccountName = accountNames |> Map.tryFind accountId
              Date = entry.Date
              Payee = entry.Payee
              Amount = amount
              IsSplitShare = isSplitShare }))

/// Die Buchungen ohne die auf einem Konto aus `outsideBudget` (Budget-Achse, ADR 0117 Punkt 1, die Menge aus
/// `Ledger.Domain.outsideBudgetAccountIds`). Grundlage von `budgetCategoryEntries` für alle Lesewege der Aktivität je
/// Kategorie (`getCategoryMonthEntries`, `getCategoryMonthlyActivity`, `getMonthlyActivityByCategory`). Rein.
let inBudgetEntries (outsideBudget: Set<LedgerAccountId>) (entries: Entry list) : Entry list =
    entries |> List.filter (fun e -> not (Set.contains e.AccountId outsideBudget))

/// Die Budget-Grenze für `entries` (budgeting-wbvzn, ADR 0117 Punkt 8) aus den Konten des Kassenbuchs. Die Gegenbuchungen
/// lädt sie nur, wenn es ein Konto außerhalb gibt, und nur für Überträge ohne Übertragsziel (eine Abfrage). Ohne Konto außerhalb ist sie `BudgetBoundary.empty` ohne weitere Abfrage.
let loadBudgetBoundary (accounts: LedgerAccount list) (entries: Entry list) : Async<BudgetBoundary> =
    async {
        if Set.isEmpty (outsideBudgetAccountIds accounts) then
            return BudgetBoundary.empty
        else
            let withoutPartners = BudgetBoundary.ofAccounts accounts Map.empty
            let unresolved = entries |> List.filter (fun e -> e.TransferEntryId.IsSome && e.TransferAccountId.IsNone)
            match unresolved with
            | [] -> return withoutPartners
            | _ ->
                let! partners = loadTransferPartners unresolved
                return BudgetBoundary.ofAccounts accounts (partners |> Map.map (fun _ partner -> partner.AccountId))
    }

/// Die Buchungen, die in die Aktivität der Kategorien zählen können (budgeting-wbvzn): ohne die auf einem Konto
/// außerhalb des Budgets (`inBudgetEntries` über `boundary.Outside`) und ohne die Überträge von außerhalb ins Budget, die
/// nach „Zu verteilen“ zählen statt in ihrer Kategorie (`boundaryCrossing`, ADR 0117 Punkt 8). Rein.
let budgetCategoryEntries (boundary: BudgetBoundary) (entries: Entry list) : Entry list =
    inBudgetEntries boundary.Outside entries |> List.filter (fun e -> boundaryCrossing boundary e <> EntersBudget)

/// `budgetCategoryEntries` mit den Konten aus dem Kassenbuch und der Grenze aus `loadBudgetBoundary`.
let private loadBudgetCategoryEntries (loaded: Entry list) : Async<LedgerAccount list * Entry list> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! boundary = loadBudgetBoundary accounts loaded
        return accounts, budgetCategoryEntries boundary loaded
    }

/// Die Buchungen einer Kategorie in dem Monat, der am Tag `firstDay` beginnt (budgeting-m1bce). Buchungen auf einem
/// Konto außerhalb des Budgets und Überträge von außerhalb ins Budget fehlen (`budgetCategoryEntries`).
let getCategoryMonthEntries (categoryId: YnabCategoryId) (firstDay: DateTime) : Async<CategoryMonthEntry list> =
    async {
        // Nicht `AddMonths(1)`: für den Dezember 9999 gibt es keinen Folgemonat.
        let lastDay = DateTime(firstDay.Year, firstDay.Month, DateTime.DaysInMonth(firstDay.Year, firstDay.Month))
        let! loaded = Ledger.Persistence.loadCategoryEntries categoryId firstDay lastDay
        let! accounts, entries = loadBudgetCategoryEntries loaded
        let accountNames =
            accounts
            |> List.map (fun a ->
                let (LedgerAccountId id) = a.Id
                id, a.Name)
            |> Map.ofList
        return categoryMonthEntries categoryId accountNames entries
    }

/// Baut das `Ledger.Persistence.EntryFilter` aus den Such-Feldern einer
/// `LedgerEntryPageQuery` (ledger-vgfw3, ADR 0036) — die gemeinsame Grundlage fuer
/// `getLedgerEntriesPage` und `getLedgerPayeeSuggestions`, damit beide nie
/// auseinanderlaufen koennen.
let private toEntryFilter (query: LedgerEntryPageQuery) : Ledger.Persistence.EntryFilter =
    Ledger.Persistence.entryFilterOfPageQuery query

/// Eine Seite der Buchungsliste (ledger-b1xwe): ein Konto (`query.AccountId`) oder,
/// wenn `None`, die Konten aus `query.Scope`: alle oder nur die im Budget (ledger-k4d2r). `NeedsReviewCount` folgt
/// dem Umfang nicht, alle übrigen Zahlen schon. Die Summe deckt den gesamten
/// Treffer ab, nicht die geladene Seite (ADR 0017, AC1) — dafuer laedt diese Funktion
/// zusaetzlich zur Seite alle Betraege des Treffers und summiert in F#.
///
/// `query.IncludeDeleted` (ledger-p3n8k): standardmäßig `false`, dann bleiben in
/// YNAB gelöschte Buchungen aus Seite, Trefferzahl und Summe außen vor, sodass die
/// sichtbare Liste sich zum Kontostand summiert. `DeletedCount` wird unabhängig
/// davon immer geliefert (AC2), damit die Seite "N gelöschte Buchungen
/// ausgeblendet" auch zeigen kann, während sie ausgeblendet sind.
///
/// `query.OnlyNeedsReview` (ADR 0032): standardmäßig `false`, dann bleiben nur zu
/// prüfende Buchungen (`approved = false` oder `cleared = Uncleared`) im Treffer.
/// `NeedsReviewCount` wird unabhängig davon immer geliefert, für den Chip
/// "Zu prüfen (n)": dasselbe Muster wie `DeletedCount`.
///
/// Die Such-Filter (Kategorie/Zeitraum/Betrag und die freie Suche, ledger-vgfw3, ADR
/// 0036, ledger-d9z3n) wirken zusätzlich auf Seite, Trefferzahl, Summe UND `DeletedCount` — sonst
/// zeigt die Summenzeile eine Summe, die nicht zur Trefferzahl gehört. Bewusst NICHT
/// auf `NeedsReviewCount`: der Chip "Zu prüfen (n)" ist ein fester Zähler über das
/// Konto, keine Trefferzahl der laufenden Suche.
///
/// `query.Sort` (ADR 0051) bestimmt nur die Reihenfolge der Seite (`loadEntriesPage`). Die
/// Sortierung ist kein Filter und geht in keinen Zählweg ein: Trefferzahl, Summe,
/// `DeletedCount` und `NeedsReviewCount` sind für jede Sortierung gleich.
let getLedgerEntriesPage (query: LedgerEntryPageQuery) : Async<LedgerEntryPage> =
    async {
        let accountId = query.AccountId |> Option.map LedgerAccountId
        let pageSize = max 1 query.PageSize
        let pageIndex = max 0 query.Page
        // Lokal entfernte Zeilen verschieben den Versatz nach vorn (ledger-be1yh).
        let offset = max 0 (pageIndex * pageSize - max 0 query.LocallyRemoved)
        let filter = toEntryFilter query

        let! pageEntries = Ledger.Persistence.loadEntriesPage accountId offset pageSize filter (LedgerSort.orDefault query.Sort)
        let! totalCount = Ledger.Persistence.countEntries accountId filter
        let! totalAmounts = Ledger.Persistence.loadAmountsForQuery accountId filter
        let! deletedCount = Ledger.Persistence.countDeletedEntries accountId filter
        let! needsReviewCount = Ledger.Persistence.countNeedsReviewEntries accountId
        let! questionCounts = Ledger.Persistence.countOpenQuestions filter.Scope accountId
        let! withoutCategoryCount = Ledger.Persistence.countWithoutCategoryEntries accountId
        let! views = entryViewsOf pageEntries

        return {
            Entries = views
            TotalCount = totalCount
            TotalAmount = sumMoney "EUR" totalAmounts
            DeletedCount = deletedCount
            NeedsReviewCount = needsReviewCount
            QuestionCounts = questionCounts
            WithoutCategoryCount = withoutCategoryCount
        }
    }

/// Die Payees eines Filters samt ihrer Anzahl **innerhalb dieses Filters**
/// (ledger-vgfw3 AC, ADR 0036): Grundlage der Payee-Auswahl im Detail.
let getLedgerPayeeSuggestions (query: LedgerPayeeSuggestionQuery) : Async<LedgerPayeeSuggestion list> =
    async {
        let accountId = query.AccountId |> Option.map LedgerAccountId
        let filter : Ledger.Persistence.EntryFilter = {
            Scope = LedgerAccountScope.orDefault query.Scope
            IncludeDeleted = query.IncludeDeleted
            OnlyNeedsReview = query.OnlyNeedsReview
            QuestionFor = query.QuestionFor
            WithoutCategory = query.WithoutCategory
            CategoryIds = query.CategoryIds
            DateFrom = query.DateFrom
            DateTo = query.DateTo
            Search = query.Search
            AmountMin = query.AmountMin
            AmountMax = query.AmountMax
            // Null von einem alten Client ohne das Feld gilt als beide Richtungen.
            AmountDirection = AmountDirection.orDefault query.AmountDirection
        }
        let! suggestions = Ledger.Persistence.loadPayeeSuggestions accountId filter
        return suggestions |> List.map (fun (payee, count) -> { Payee = payee; Count = count })
    }

/// Die Vorschläge zum Payee für den Kategorie-Picker (ledger-sfab0): höchstens drei
/// Kategorien, die der Payee bisher hatte, häufigste zuerst, ohne die aktuelle. Ein leerer
/// Payee ergibt keine Vorschläge.
let getPayeeCategorySuggestions (payee: string) (current: YnabCategoryId option) : Async<YnabCategoryId list> =
    async {
        if String.IsNullOrWhiteSpace payee then
            return []
        else
            let exclude = current |> Option.map (fun (YnabCategoryId id) -> id)
            let! ids = Ledger.Persistence.loadPayeeCategorySuggestions (payee.Trim()) exclude 3
            return ids |> List.map YnabCategoryId
    }

/// Der Stand je Konto über alle gespeicherten Buchungen, in EUR.
let private loadBalancesByAccount () : Async<Map<Guid, Money>> =
    async {
        let! raw = Ledger.Persistence.loadAmountsForBalances ()
        return
            raw
            |> List.map (fun (accountId, amount, deleted) ->
                { AccountId = accountId; Amount = amount; Removed = deleted })
            |> ledgerBalancesByAccount "EUR"
    }

/// Die Kontostaende aller Konten in einem Durchlauf (ledger-b1xwe AC2): unabhaengig
/// davon, welche Seite der Buchungsliste gerade geladen ist, weil sie ueber alle
/// gespeicherten Buchungen gebildet werden, nicht ueber den geladenen Ausschnitt.
let getLedgerAccountBalances () : Async<LedgerAccountBalanceView list> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! balances = loadBalancesByAccount ()

        return
            accounts
            |> List.map (fun account ->
                let (LedgerAccountId id) = account.Id
                {
                    AccountId = id
                    Balance = balances |> Map.tryFind id |> Option.defaultValue { Amount = 0m; Currency = "EUR" }
                })
    }

/// Der **Bankvergleich** (ledger-bvw57, ADR 0114 Punkt 3): je Kassenbuch-Konto mit Bankstand der von der Bank
/// bestätigte Saldo, „noch nicht bei der Bank“, der Bankstand mit Zeitpunkt und die Differenz. Konten ohne Bankstand
/// fehlen. Drei Abfragen, unabhängig von der Kontenzahl (kein N+1); gerechnet in `Ledger.Domain.bankComparisons`.
let getBankComparison () : Async<BankComparisonView list> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! bankBalances = Ledger.Persistence.loadBankBalances ()
        let! inputs = Ledger.Persistence.loadBankComparisonInputs ()
        return bankComparisons "EUR" (accounts |> List.map (fun a -> a.Id)) bankBalances inputs
    }

let depotAccountUnknownText = "Das Konto ist nicht bekannt."
let accountWithoutDepotText = "Das Konto gehört zu keinem Depot."

/// Die Lesesicht der **Depot-Ansicht** eines Wertpapierkontos (ledger-be7st, angezeigt erst mit ledger-qj7tk): der
/// jüngste Depotbestand des Depots (`loadLatestDepotSnapshot`), gefiltert nach der heutigen Zuordnung auf die ISINs des
/// Kontos, Bewertungen, Überträge und Stand aus der Kontohistorie und bei einem nicht zugeordneten Kauf oder Verkauf
/// der Befund (`Ledger.Depot.unassignedTradeGap`, hier einmal gerechnet) mit dem Kauf-Kandidaten
/// (`Ledger.Depot.purchaseCandidate`): mit Basis-Bewertung über die Buchungen ab ihrem Tag, ohne Basis über alle.
/// Gerechnet in `Ledger.Depot.depotAccountView`. `zone` ist Europe/Berlin.
let getDepotAccountView (zone: TimeZoneInfo) (accountId: Guid) : Async<Result<DepotAccountView, string>> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        match accounts |> List.tryFind (fun a -> a.Id = LedgerAccountId accountId) with
        | None -> return Error depotAccountUnknownText
        | Some account ->
            let! depotId = Ledger.Persistence.loadDepotIdOfAccount account.Id
            let! state =
                match depotId with
                | Some id -> Ledger.Persistence.loadDepotState id
                | None -> async.Return None
            match state with
            | None -> return Error accountWithoutDepotText
            | Some state ->
                let! snapshot = Ledger.Persistence.loadLatestDepotSnapshot state.Depot.Id
                let latest = snapshot |> Option.map (fun s -> s.Observation)
                let! entries, events = Ledger.Persistence.loadAccountHistory account.Id
                let valuations, transfers = Ledger.Depot.accountHistory entries events
                let positions = latest |> Option.map (fun o -> o.Positions) |> Option.defaultValue []
                let counted = Ledger.Depot.countedPositions state account.Id positions
                let gap = Ledger.Depot.unassignedTradeGap account valuations transfers counted
                let! candidate =
                    match gap with
                    | Some ({ UnitValue = Some unitValue } as gap) ->
                        async {
                            // Mit Basis zählen nur Buchungen ab ihrem Tag (`purchaseCandidate` filtert genauso, am Tag
                            // der Basis einschließlich). `loadEntriesBetween` lässt gelöschte Buchungen schon weg.
                            let! candidates =
                                match gap.Baseline with
                                | Some baseline ->
                                    Ledger.Persistence.loadEntriesBetween EveryAccount None baseline.Payload.Date.Date DateTime.MaxValue.Date
                                | None -> Ledger.Persistence.loadAllEntries ()
                            let budgetAccounts =
                                accounts |> List.filter (fun a -> a.BudgetAxis = InBudget) |> List.map (fun a -> a.Id) |> Set.ofList
                            return
                                Ledger.Depot.purchaseCandidate
                                    account.Id budgetAccounts gap.Baseline (gap.QuantityDifference * unitValue) candidates
                        }
                    | _ -> async.Return None
                return
                    Ok (
                        Ledger.Depot.depotAccountView
                            zone
                            { State = state
                              Account = account
                              Latest = latest
                              Valuations = valuations
                              Transfers = transfers
                              Balance = Ledger.Depot.accountBalance entries
                              Gap = gap |> Option.map (fun g -> g, candidate) }
                    )
    }

/// Die Lese-Quellen der Lesesicht **Vermögen** (ledger-xk67j). Angeschlossen in `liveWealthPort`.
type WealthPort = {
    LoadAccounts: unit -> Async<LedgerAccount list>
    LoadBookingsUntil: DateTime -> Async<DatedAmount list>
    LoadDepots: unit -> Async<Ledger.Depot.Depot list>
    LoadDepotState: Ledger.Depot.DepotId -> Async<Ledger.Depot.DepotState option>
    LoadDepotSnapshots: Ledger.Depot.DepotId -> Async<Ledger.Persistence.StoredDepotSnapshot list>
}

let liveWealthPort : WealthPort =
    { LoadAccounts = Ledger.Persistence.loadAccounts
      LoadBookingsUntil = Ledger.Persistence.loadDatedAmountsUntil
      LoadDepots = Ledger.Persistence.loadDepots
      LoadDepotState = Ledger.Persistence.loadDepotState
      LoadDepotSnapshots = Ledger.Persistence.loadDepotSnapshots }

/// Die Lesesicht **Vermögen** von Monat `first` bis Monat `last` (Monatserste), gerechnet in `Ledger.Wealth.wealthView`.
/// Konten, Buchungen bis `today` und Depots mit je einer Abfrage, dazu je Depot Zuordnung und alle Bestände: die Zahl der
/// Abfragen hängt nur an der Zahl der Depots. `today` ist der Berliner Kalendertag.
let getWealthWith (port: WealthPort) (today: DateOnly) (first: DateTime) (last: DateTime) : Async<WealthView> =
    async {
        let today = today.ToDateTime TimeOnly.MinValue
        let! accounts = port.LoadAccounts ()
        let! bookings = port.LoadBookingsUntil today
        let! depots = port.LoadDepots ()
        let! histories =
            depots
            |> List.map (fun depot ->
                async {
                    let! state = port.LoadDepotState depot.Id
                    let! snapshots = port.LoadDepotSnapshots depot.Id
                    return
                        state
                        |> Option.map (fun state ->
                            ({ State = state
                               Holdings =
                                 snapshots
                                 |> List.map (fun s ->
                                     ({ Day = s.Day
                                        StatementTime = s.Observation.StatementTime
                                        Positions = s.Observation.Positions } : Ledger.Wealth.HoldingsOfDay)) }
                             : Ledger.Wealth.DepotHistory))
                })
            |> Async.Sequential
        return
            Ledger.Wealth.wealthView today first last
                { Accounts = accounts; Bookings = bookings; Depots = histories |> Array.toList |> List.choose id }
    }

/// Die Kontenwahl der Einstellungen, Karte „Konten“ und ING-Kontenauswahl (ledger-a7k4t, ADR 0111 Punkt 11): die
/// offenen gespiegelten Konten aus `ledger_accounts` in der Folge von YNABs Kontenliste (`ynab_position`, ohne Stelle
/// dahinter nach Name), mit dem Stand aus dem Kassenbuch, ohne YNAB-Aufruf.
/// Immer `Ok`; der Vertrag in `Shared.Api` behält das `Result`, damit Client und Fixtures unverändert bleiben.
let getBudgetAccounts () : Async<Result<YnabAccount list, string>> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! balances = loadBalancesByAccount ()
        let! positions = Ledger.Persistence.loadYnabPositions ()
        return Ok (ReadModel.budgetAccountsOf accounts positions balances)
    }

/// Die Sicht „Übertragsziele“ für Detail-Picker, „Neue Buchung“ und Split-Editor (ledger-pjqs6, ledger-fb961, ADR 0118): aus `ledger_accounts` wie
/// `getBudgetAccounts`, nur die Konten im Budget, mit der Kassenbuch-Konto-Id, die BB-eigenen hinter den gespiegelten
/// (ledger-zhcmq).
let getTransferTargets () : Async<TransferTargetView list> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! balances = loadBalancesByAccount ()
        let! positions = Ledger.Persistence.loadYnabPositions ()
        return ReadModel.transferTargetsOf accounts positions balances
    }

/// Die Historie einer Buchung, aelteste Zeile zuerst. Das ist die eine Stelle, an der
/// die Seite das Ereignis-Log liest.
let getEntryHistory (entryId: Guid) : Async<LedgerHistoryLine list> =
    async {
        let! events = Ledger.Persistence.loadEventsForEntry (EntryId entryId)
        let! names = Server.UserStore.loadUserNames ()
        return ReadModel.historyLinesOf names events
    }

/// Die angefragten Monate als Monatserste, entdoppelt und aufsteigend.
let private monthFirsts (days: DateTime list) : DateTime list =
    days |> List.map (fun d -> DateTime(d.Year, d.Month, 1)) |> List.distinct |> List.sort

let private lastDayOfMonth (first: DateTime) : DateTime =
    DateTime(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month))

/// Die **Monatssummen** eines Kontos oder (`None`) der Konten aus `scope` im Monat von `month` (ledger-rd7gb): eine Abfrage
/// für die Buchungen vom Ersten bis zum letzten Tag, gerechnet in `Ledger.Domain.monthFlow`. Konto und Monat prüft
/// der Aufrufer (`Validation.validateLedgerMonthFlowQuery`).
let private monthFlowOf (scope: LedgerAccountScope) (accountId: LedgerAccountId option) (month: DateTime) : Async<LedgerMonthFlow> =
    async {
        let first = DateTime(month.Year, month.Month, 1)
        let! entries = Ledger.Persistence.loadEntriesBetween scope accountId first (lastDayOfMonth first)
        return monthFlow "EUR" entries
    }

/// Der Endpoint `getLedgerMonthFlow`: Monat und Konto an der Grenze prüfen (`Server.Validation.validateLedgerMonthFlowQuery`,
/// alle Fehler zugleich), dann lesen. Die Konten liest er nur, wenn die Anfrage eines nennt; ohne Konto braucht er nur die
/// Buchungen des Monats.
let getLedgerMonthFlow (query: LedgerMonthFlowQuery) : Async<Result<LedgerMonthFlow, string>> =
    async {
        let! known =
            match query.AccountId with
            | Some _ ->
                async {
                    let! accounts = Ledger.Persistence.loadAccounts ()
                    return accounts |> List.map (fun a -> let (LedgerAccountId id) = a.Id in id) |> Set.ofList
                }
            | None -> async { return Set.empty }
        match Server.Validation.validateLedgerMonthFlowQuery known query with
        | Error errors -> return Error (String.concat " " errors)
        | Ok (accountId, month) ->
            let! flow = monthFlowOf (LedgerAccountScope.orDefault query.Scope) accountId month
            return Ok flow
    }

/// Der Anteil einer Buchung an der Kategorie (ganze Buchung oder Split-Anteil, Übertrags-Zeilen zählen nicht) mit
/// dem Monatsersten der Buchung. `None` ohne Anteil.
let private monthlyShare (categoryId: YnabCategoryId) (entry: Entry) : (DateTime * Money) option =
    categoryShare categoryId entry
    |> Option.map (fun share ->
        let amount =
            match share with
            | WholeEntry amount
            | SplitShare amount -> amount
        DateTime(entry.Date.Year, entry.Date.Month, 1), amount)

/// Die Summe der Anteile je Monatserstem, aufsteigend. Die Währung eines Monats kommt aus seinem ersten Anteil.
let private sumByMonth (shares: (DateTime * Money) list) : (DateTime * Money) list =
    shares
    |> List.groupBy fst
    |> List.map (fun (month, shares) ->
        let amounts = shares |> List.map snd
        month, { (List.head amounts) with Amount = amounts |> List.sumBy (fun a -> a.Amount) })
    |> List.sortBy fst

/// Die Netto-Aktivität einer Kategorie je Monat aus den Buchungen (budgeting-dyn8g): Summe der
/// Anteile wie im Kategorie-Detail, Erstattungen mindern. Nur Monate mit einem Anteil stehen drin,
/// Schlüssel ist der Monatserste.
let monthlyActivity (categoryId: YnabCategoryId) (entries: Entry list) : (DateTime * Money) list =
    entries |> List.choose (monthlyShare categoryId) |> sumByMonth

/// Die Kategorien, an denen eine Buchung einen Anteil haben kann, jede einmal: bei einem Split die seiner Zeilen, sonst
/// die der Buchung. Wie groß der Anteil ist, sagt allein `categoryShare`.
let private shareCategoryIds (entry: Entry) : Guid list =
    match entry.Splits with
    | [] -> entry.Category |> Option.map (fun c -> let (YnabCategoryId id) = c.CategoryId in id) |> Option.toList
    | _ -> splitCategoryIds entry

/// Die Anteile je Kategorie und Buchung (budgeting-cjv3s, Report „Ausgabenentwicklung“), in einem Durchgang über die
/// Buchungen: je Buchung nur ihre eigenen Kategorien, unabhängig von der Zahl der angefragten, je Kategorie ein Anteil wie in `monthlyActivity`, mehrere Split-Zeilen derselben Kategorie sind
/// einer. Eine Kategorie ohne Anteil fehlt in der Map. Rein.
let entrySharesByCategory (categoryIds: Guid list) (entries: Entry list) : Map<Guid, CategoryEntryShare list> =
    let requested = Set.ofList categoryIds
    entries
    |> List.collect (fun entry ->
        shareCategoryIds entry
        |> List.filter (fun id -> Set.contains id requested)
        |> List.choose (fun id ->
            monthlyShare (YnabCategoryId id) entry
            |> Option.map (fun (_, amount) ->
                let share: CategoryEntryShare = { EntryId = entry.Id; Day = entry.Date; Payee = entry.Payee; Amount = amount }
                id, share)))
    |> List.groupBy fst
    |> List.map (fun (id, shares) -> id, shares |> List.map snd)
    |> Map.ofList

/// `monthlyActivity` für mehrere Kategorien in einem Durchgang über die Buchungen (ledger-agmkp): die Anteile aus
/// `entrySharesByCategory`, je Monat summiert. Eine Kategorie ohne Anteil fehlt in der Map.
let monthlyActivityByCategory (categoryIds: Guid list) (entries: Entry list) : Map<Guid, (DateTime * Money) list> =
    entrySharesByCategory categoryIds entries
    |> Map.map (fun _ shares ->
        shares |> List.map (fun share -> DateTime(share.Day.Year, share.Day.Month, 1), share.Amount) |> sumByMonth)

/// Die Netto-Aktivität einer Kategorie in den Monaten ab `firstDays` (aufsteigend), in einer Abfrage
/// vom ersten bis zum letzten Tag des letzten Monats. Gelöschte Buchungen fehlen schon beim Laden, Buchungen auf einem
/// Konto außerhalb des Budgets und Überträge von außerhalb ins Budget fehlen über `budgetCategoryEntries`.
let getCategoryMonthlyActivity (categoryId: YnabCategoryId) (firstDays: DateTime list) : Async<(DateTime * Money) list> =
    async {
        match firstDays with
        | [] -> return []
        | _ ->
            let first = List.min firstDays
            let last = List.max firstDays
            let lastDay = DateTime(last.Year, last.Month, DateTime.DaysInMonth(last.Year, last.Month))
            let! loaded = Ledger.Persistence.loadCategoryEntries categoryId first lastDay
            let! _, entries = loadBudgetCategoryEntries loaded
            return monthlyActivity categoryId entries
    }

/// Die Netto-Aktivität mehrerer Kategorien in den Monaten ab `firstDays` (aufsteigend), in einer Abfrage für
/// alle (budgeting-p2zr6, Targets prüfen). Je Kategorie wie `monthlyActivity`, also mit Split-Anteil und ohne
/// Überträge, gerechnet in einem Durchgang (`monthlyActivityByCategory`). Eine Kategorie ohne Buchung fehlt in der Map.
/// Buchungen auf einem Konto außerhalb des Budgets (Budget-Achse, ADR 0117 Punkt 1) und Überträge von außerhalb ins
/// Budget (Punkt 8, sie zählen nach Zu verteilen) zählen nicht (`budgetCategoryEntries`); ein Konto ohne Zeile in
/// `ledger_accounts` zählt wie eines im Budget.
let getMonthlyActivityByCategory (categoryIds: Guid list) (firstDays: DateTime list) : Async<Map<Guid, (DateTime * Money) list>> =
    async {
        match firstDays, categoryIds with
        | [], _
        | _, [] -> return Map.empty
        | _ ->
            let first = List.min firstDays
            let last = List.max firstDays
            let lastDay = DateTime(last.Year, last.Month, DateTime.DaysInMonth(last.Year, last.Month))
            let! loaded = Ledger.Persistence.loadCategoriesEntries categoryIds first lastDay
            let! _, entries = loadBudgetCategoryEntries loaded
            return monthlyActivityByCategory categoryIds entries
    }

/// Die Anteile einer Kategorie je Payee und Monat (budgeting-t5ke3, Einnahmen im Report „Einnahmen und Ausgaben“): je
/// Buchung ihr Anteil wie in `monthlyActivity` (ganze Buchung oder Split-Anteil, Übertrags-Zeilen zählen nicht), mit
/// dem Payee der Buchung und dem Monatsersten. Ohne Summieren; das übernimmt der Report.
let payeeShares (categoryId: YnabCategoryId) (entries: Entry list) : (string option * DateTime * Money) list =
    entries
    |> List.choose (fun entry ->
        monthlyShare categoryId entry |> Option.map (fun (month, amount) -> entry.Payee, month, amount))

/// `payeeShares` der Kategorie in den Monaten ab `firstDays`, in einer Abfrage vom ersten bis zum letzten Tag des
/// letzten Monats. Gelöschte Buchungen fehlen schon beim Laden. Wie in der Aktivität fehlen Buchungen auf einem Konto
/// außerhalb des Budgets und Überträge von außerhalb ins Budget (`budgetCategoryEntries`, budgeting-wbvzn): ein Zugang
/// von außerhalb ist keine Einnahme. Aufrufer ist der Report „Einnahmen und Ausgaben“ (`liveIncomeExpensePort`).
let getPayeeSharesByMonth (categoryId: Guid) (firstDays: DateTime list) : Async<(string option * DateTime * Money) list> =
    async {
        match monthFirsts firstDays with
        | [] -> return []
        | months ->
            let! loaded = Ledger.Persistence.loadCategoriesEntries [ categoryId ] (List.head months) (lastDayOfMonth (List.last months))
            let! _, entries = loadBudgetCategoryEntries loaded
            return payeeShares (YnabCategoryId categoryId) entries
    }

/// `entrySharesByCategory` für alle Buchungen vom Monat `first` bis zum Monat `last`, beide einschließlich, in einer
/// Abfrage für alle Kategorien. Buchungen und Budget-Grenze wie in `getMonthlyActivityByCategory`.
let getEntrySharesByCategory (categoryIds: Guid list) (first: DateTime) (last: DateTime) : Async<Map<Guid, CategoryEntryShare list>> =
    async {
        let! loaded = Ledger.Persistence.loadCategoriesEntries categoryIds first (lastDayOfMonth last)
        let! _, entries = loadBudgetCategoryEntries loaded
        return entrySharesByCategory categoryIds entries
    }

/// Je Kategorie der Tag ihrer ersten Buchung im Kassenbuch, auch vor dem Fenster der Monatssummen, in einer
/// Abfrage für alle (budgeting-k7r2w, Targets prüfen). Eine Kategorie ohne Buchung fehlt in der Map.
let getFirstBookingDayByCategory (categoryIds: Guid list) : Async<Map<Guid, DateTime>> =
    Ledger.Persistence.loadFirstEntryDaysByCategory categoryIds

// ============================================
// Unkategorisiertes je Monat und Salden je Monatsende (ledger-w3n8d, ADR 0107)
// ============================================

/// Je angefragtem Monat die Netto-Summe der unkategorisierten Anteile im Budget (`budgetUncategorizedShare`): ohne
/// Buchungen auf Konten außerhalb, mit den Überträgen aus dem Budget hinaus ohne Kategorie (budgeting-wbvzn, ADR 0117
/// Punkt 8). Ein Monat ohne Unkategorisiertes steht mit 0 drin. Schlüssel ist der Monatserste, aufsteigend.
let monthlyUncategorized (boundary: BudgetBoundary) (firstDays: DateTime list) (entries: Entry list) : (DateTime * Money) list =
    let shares =
        entries
        |> List.choose (fun entry ->
            budgetUncategorizedShare boundary entry
            |> Option.map (fun share -> DateTime(entry.Date.Year, entry.Date.Month, 1), share))
    monthFirsts firstDays
    |> List.map (fun month ->
        month, shares |> List.filter (fun (m, _) -> m = month) |> List.map snd |> sumMoney "EUR")

/// Je angefragtem Monat die Summe der unkategorisierten Buchungen und Split-Zeilen im Budget, ohne in YNAB gelöschte
/// Buchungen, aus einem Aufruf von `load` (erster Tag des ersten, letzter Tag des letzten Monats), der die Buchungen samt
/// Budget-Grenze liefert. Es zählt die heutige Kategorie: eine später kategorisierte Buchung fehlt auch in ihrem alten
/// Monat.
let getUncategorizedByMonthWith
    (load: DateTime -> DateTime -> Async<BudgetBoundary * Entry list>)
    (firstDays: DateTime list)
    : Async<(DateTime * Money) list> =
    async {
        match monthFirsts firstDays with
        | [] -> return []
        | months ->
            let! boundary, entries = load (List.head months) (lastDayOfMonth (List.last months))
            return monthlyUncategorized boundary months entries
    }

/// Die Kandidaten des Unkategorisierten zwischen zwei Kalendertagen samt Budget-Grenze aus dem Kassenbuch
/// (budgeting-wbvzn): erst die Konten, dann `Ledger.Persistence.loadUncategorizedCandidates` (Überträge ohne Kategorie
/// nur, wenn es ein Konto außerhalb gibt, sonst zählen sie nie) und `loadBudgetBoundary`.
let private loadUncategorizedWithBoundary (first: DateTime) (last: DateTime) : Async<BudgetBoundary * Entry list> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let withTransfers = not (Set.isEmpty (outsideBudgetAccountIds accounts))
        let! entries = Ledger.Persistence.loadUncategorizedCandidates withTransfers first last
        let! boundary = loadBudgetBoundary accounts entries
        return boundary, entries
    }

/// `getUncategorizedByMonthWith` gegen das Kassenbuch. Gelesen für die Bezugssummen eines Ankers, die Kette ab dem Anker
/// (budgeting-f9m2x, budgeting-j5v7a, `Api.liveLedgerInputPort`) und die Reports (`liveIncomeExpensePort`,
/// `liveSpendingTrendPort`).
let getUncategorizedByMonth (firstDays: DateTime list) : Async<(DateTime * Money) list> =
    getUncategorizedByMonthWith loadUncategorizedWithBoundary firstDays

/// Je angefragtem Monat die Zahl der Buchungen mit einem unkategorisierten Anteil im Budget
/// (`budgetUncategorizedShare`), eine Buchung mit mehreren Split-Zeilen ohne Kategorie zählt einmal (budgeting-hv4t8).
/// Ein Monat ohne steht mit 0 drin. Schlüssel ist der Monatserste, aufsteigend.
let monthlyUncategorizedCount (boundary: BudgetBoundary) (firstDays: DateTime list) (entries: Entry list) : (DateTime * int) list =
    let months =
        entries
        |> List.choose (fun entry ->
            budgetUncategorizedShare boundary entry |> Option.map (fun _ -> DateTime(entry.Date.Year, entry.Date.Month, 1)))
    monthFirsts firstDays
    |> List.map (fun month -> month, months |> List.filter (fun m -> m = month) |> List.length)

/// Wie `getUncategorizedByMonthWith`, aber die Zahl der Buchungen (`monthlyUncategorizedCount`).
let getUncategorizedCountByMonthWith
    (load: DateTime -> DateTime -> Async<BudgetBoundary * Entry list>)
    (firstDays: DateTime list)
    : Async<(DateTime * int) list> =
    async {
        match monthFirsts firstDays with
        | [] -> return []
        | months ->
            let! boundary, entries = load (List.head months) (lastDayOfMonth (List.last months))
            return monthlyUncategorizedCount boundary months entries
    }

/// `getUncategorizedCountByMonthWith` gegen das Kassenbuch. Aufrufer ist die Überziehung im Kopf der Budget-Seite
/// (budgeting-hv4t8, `Api.liveLedgerInputPort`).
let getUncategorizedCountByMonth (firstDays: DateTime list) : Async<(DateTime * int) list> =
    getUncategorizedCountByMonthWith loadUncategorizedWithBoundary firstDays

/// Je angefragtem Monat die Summe der Überträge von außerhalb ins Budget (`inflowFromOutsideShare`, budgeting-wbvzn,
/// ADR 0117 Punkt 8): sie zählen nach „Zu verteilen“ wie ein Zufluss auf „Inflow: Ready to Assign“. Ein Monat ohne
/// steht mit 0 drin. Schlüssel ist der Monatserste, aufsteigend. Rein.
let monthlyInflowFromOutside (boundary: BudgetBoundary) (firstDays: DateTime list) (entries: Entry list) : (DateTime * Money) list =
    let shares =
        entries
        |> List.choose (fun entry ->
            inflowFromOutsideShare boundary entry
            |> Option.map (fun share -> DateTime(entry.Date.Year, entry.Date.Month, 1), share))
    monthFirsts firstDays
    |> List.map (fun month ->
        month, shares |> List.filter (fun (m, _) -> m = month) |> List.map snd |> sumMoney "EUR")

/// `monthlyInflowFromOutside` gegen das Kassenbuch: die Überträge der Monate (`Ledger.Persistence.loadTransfersBetween`,
/// eine Abfrage vom ersten bis zum letzten Tag), die Konten und `loadBudgetBoundary`. Ohne Konto außerhalb ist jeder Monat
/// 0, ohne die Überträge zu laden. Aufrufer sind die Bezugssummen eines Ankers und die Kette ab dem Anker
/// (`Api.liveLedgerInputPort`).
let getInflowFromOutsideByMonth (firstDays: DateTime list) : Async<(DateTime * Money) list> =
    async {
        match monthFirsts firstDays with
        | [] -> return []
        | months ->
            let! accounts = Ledger.Persistence.loadAccounts ()
            if Set.isEmpty (outsideBudgetAccountIds accounts) then
                return monthlyInflowFromOutside BudgetBoundary.empty months []
            else
                let! entries = Ledger.Persistence.loadTransfersBetween (List.head months) (lastDayOfMonth (List.last months))
                let! boundary = loadBudgetBoundary accounts entries
                return monthlyInflowFromOutside boundary months entries
    }

/// Je angefragtem Monat die Summe der übergebenen Buchungen bis einschließlich seines letzten Tags, also die Summe
/// der Salden der Konten zum Monatsende. Schlüssel ist der Monatserste, aufsteigend.
let balancesAtMonthEnds (firstDays: DateTime list) (amounts: (DateTime * Money) list) : (DateTime * Money) list =
    monthFirsts firstDays
    |> List.map (fun month ->
        let lastDay = lastDayOfMonth month
        let counted = amounts |> List.filter (fun (day, _) -> day.Date <= lastDay) |> List.map snd
        month, sumMoney "EUR" counted)

/// Die Summe der Salden aller Konten im Budget je Monatsende aus einem Aufruf von `load` (bis zum letzten Tag des
/// letzten Monats). Buchungen auf einem Konto außerhalb des Budgets (Budget-Achse, ADR 0117 Punkt 1) zählen nicht,
/// ein Konto ohne Zeile in `ledger_accounts` zählt wie eines im Budget (`Ledger.Domain.outsideBudgetAccountIds`, ledger-k4v9p).
let getAccountBalancesAtMonthEndsWith
    (load: DateTime -> Async<(LedgerAccountId * DateTime * Money) list>)
    (loadAccounts: unit -> Async<LedgerAccount list>)
    (firstDays: DateTime list)
    : Async<(DateTime * Money) list> =
    async {
        match monthFirsts firstDays with
        | [] -> return []
        | months ->
            let! loaded = load (lastDayOfMonth (List.last months))
            let! accounts = loadAccounts ()
            let outsideBudget = outsideBudgetAccountIds accounts
            let amounts =
                loaded
                |> List.filter (fun (accountId, _, _) -> not (Set.contains accountId outsideBudget))
                |> List.map (fun (_, day, amount) -> day, amount)
            return balancesAtMonthEnds months amounts
    }

/// `getAccountBalancesAtMonthEndsWith` gegen das Kassenbuch. Ohne Aufrufer in der Produktion, seit budgeting-tehy1 die
/// Kontrollsumme des Ketten-Rücktests (budgeting-f9m2x) mit dem Vergleich gegen YNAB entfallen ist.
let getAccountBalancesAtMonthEnds (firstDays: DateTime list) : Async<(DateTime * Money) list> =
    let load lastDay =
        async {
            let! loaded = Ledger.Persistence.loadDatedAmountsUntil lastDay
            return loaded |> List.map (fun b -> b.AccountId, b.Day, b.Amount)
        }
    getAccountBalancesAtMonthEndsWith load Ledger.Persistence.loadAccounts firstDays

// ============================================
// Quick-Add-Konto und Kategorie einer Barbuchung (ledger-bk3q8)
// ============================================

/// Das Konto, auf das Bob bucht und das "Neue Buchung" vorbelegt: das Kassenbuch-Konto zum
/// eingerichteten YNAB-Quick-Add-Konto (ADR 0004).
type QuickAddAccount = {
    LedgerAccountId: LedgerAccountId
    YnabAccountId: YnabAccountId
    AccountName: string
    /// Außerhalb des Budgets bucht "Neue Buchung" ohne Ziel und Bob gar nicht (ledger-hhgab).
    BudgetAxis: BudgetAxis
    /// Auf ein geschlossenes Konto bucht Bob nicht (ledger-h5d5q).
    Closed: bool
}

/// Der Settings-Schlüssel des Quick-Add-Kontos (YNAB-Konto-Id als Guid).
let quickAddAccountSettingKey = "ynab_quickadd_account_id"

let quickAddAccountMissingText = "Kein Quick-Add-Konto eingerichtet. Wähle es in den Einstellungen aus."
let quickAddAccountInvalidText = "Das Quick-Add-Konto ist ungültig eingerichtet. Wähle es in den Einstellungen neu aus."
let quickAddAccountUnknownText =
    "Das Quick-Add-Konto gibt es im Kassenbuch nicht. Wähle es in den Einstellungen neu aus."

/// Löst das Quick-Add-Konto auf (Bobs Vorschau, Vorbelegung von "Neue Buchung", ledger-bk3q8): Setting lesen,
/// als Guid lesen, das Kassenbuch-Konto suchen. Jeder Fehlschlag hat einen festen deutschen Satz. Ohne Konto gibt es
/// kein Ersatzkonto (ADR 0016). `setting` liest die Einstellung.
let resolveQuickAddAccountWith (setting: string -> Async<string option>) : Async<Result<QuickAddAccount, string>> =
    async {
        let! accountOpt = setting quickAddAccountSettingKey
        match accountOpt |> Option.map (fun (text: string) -> Guid.TryParse text) with
        | None -> return Error quickAddAccountMissingText
        | Some (false, _) -> return Error quickAddAccountInvalidText
        | Some (true, guid) ->
            let ynabAccountId = YnabAccountId guid
            match! Ledger.Persistence.findAccountByYnabAccountId ynabAccountId with
            | None -> return Error quickAddAccountUnknownText
            | Some account ->
                return
                    Ok { LedgerAccountId = account.Id
                         YnabAccountId = ynabAccountId
                         AccountName = account.Name
                         BudgetAxis = account.BudgetAxis
                         Closed = account.Closed }
    }

/// `resolveQuickAddAccountWith` mit den echten Einstellungen.
let resolveQuickAddAccount () : Async<Result<QuickAddAccount, string>> =
    resolveQuickAddAccountWith Core.Settings.getSetting

// ============================================
// Buchung erfassen: Vorbelegung (ledger-at63w)
// ============================================

/// Wie viele erfasste Buchungen die Vorbelegung liest, um das zuletzt genutzte Konto zu finden.
let capturedLookback = 50

/// Wie viele Buchungen je Konto die Vorbelegung liest, um fünf verschiedene Kombinationen zu finden
/// (ledger-sre0f).
let recentLookbackPerAccount = 50

/// Die Kombination einer Buchung für einen Zuletzt-Chip: Konto, Payee, Ziel, Betrag ohne Vorzeichen
/// mit Richtung und Memo (leer wird `None`). Bei einem Übertrag zählt der Payee vor dem Übertrag.
/// Gelöschte und aufgeteilte Buchungen liefern keine. Das Ziel eines Übertrags trägt der Chip als Kassenbuch-Konto-Id
/// (ledger-fb961, ADR 0118), auch ein BB-eigenes. Rein.
let bookingTemplateOf (entry: Entry) : LedgerBookingTemplate option =
    if entry.Removal.IsSome || not (List.isEmpty entry.Splits) then
        None
    else
        let target, payee =
            match entry.Category, entry.TransferAccountId with
            | Some c, _ -> Some (BookOnCategory c.CategoryId), entry.Payee
            | None, Some account -> Some (BookAsTransfer account), entry.PayeeBeforeTransfer
            | None, None -> None, entry.Payee
        let (LedgerAccountId accountId) = entry.AccountId
        payee
        |> Option.map (fun p ->
            { AccountId = accountId
              Payee = p
              Target = target
              Amount = abs entry.Amount.Amount
              IsOutflow = entry.Amount.Amount < 0m
              Memo = entry.Memo |> Option.filter (String.IsNullOrWhiteSpace >> not) })

/// Die Vorbelegung: das Konto der jüngsten nicht gelöschten erfassten Buchung (`capturedNewestFirst`),
/// die Zuletzt-Chips aus den letzten Buchungen je Konto (`recentPerAccount`, je Konto neueste zuerst,
/// `recentBookingTemplates`), dazu heute, das Import-Konto und das Quick-Add-Konto. Rein.
let bookingDefaultsOf
    (today: DateTime)
    (importAccountId: Guid option)
    (quickAddAccountId: Guid option)
    (capturedNewestFirst: Entry list)
    (recentPerAccount: Entry list)
    : LedgerBookingDefaults =
    { Today = today.Date
      ImportAccountId = importAccountId
      QuickAddAccountId = quickAddAccountId
      LastUsedAccountId =
        capturedNewestFirst
        |> List.tryFind (fun e -> e.Removal.IsNone)
        |> Option.map (fun e -> let (LedgerAccountId id) = e.AccountId in id)
      Recent = recentPerAccount |> List.choose bookingTemplateOf |> recentBookingTemplates }

/// Das YNAB-Konto des Imports aus den Settings, `None` ohne Einstellung oder bei einem Wert,
/// der keine Guid ist. Die eine Stelle, die `importAccountSettingKey` liest.
let importYnabAccountWith (setting: string -> Async<string option>) : Async<YnabAccountId option> =
    async {
        let! text = setting importAccountSettingKey
        return
            match text |> Option.map (fun (t: string) -> Guid.TryParse t) with
            | Some (true, guid) -> Some (YnabAccountId guid)
            | _ -> None
    }

/// Das Kassenbuch-Konto zum Import-Konto aus den Settings, `None` ohne Einstellung oder Spiegel.
let importLedgerAccountWith (setting: string -> Async<string option>) : Async<LedgerAccount option> =
    async {
        match! importYnabAccountWith setting with
        | Some account -> return! Ledger.Persistence.findAccountByYnabAccountId account
        | None -> return None
    }

/// Die Vorbelegung des Formulars "Neue Buchung". Heute ist der Kalendertag von `utcNow` in
/// `berlinZone`, nicht der Tag des Servers (der Container läuft auf UTC).
let getLedgerBookingDefaultsWith
    (setting: string -> Async<string option>)
    (berlinZone: TimeZoneInfo)
    (utcNow: DateTime)
    : Async<LedgerBookingDefaults> =
    async {
        let today = Ledger.Bot.Domain.berlinDayOf berlinZone utcNow
        let! importAccount = importLedgerAccountWith setting
        let! ids = Ledger.Persistence.loadCapturedEntryIds capturedLookback
        let! entries = Ledger.Persistence.loadEntries ids
        let captured = ids |> List.choose (fun id -> Map.tryFind id entries)
        let importId = importAccount |> Option.map (fun a -> let (LedgerAccountId id) = a.Id in id)
        let! recent =
            Ledger.Persistence.loadRecentEntriesPerAccount (importAccount |> Option.map (fun a -> a.Id)) recentLookbackPerAccount
        // Ohne Einstellung, mit ungültiger Einstellung oder ohne Spiegel kein Quick-Add-Konto: jeder
        // Fehlschlag wird bewusst still zu `None`, das Formular nimmt dann das zuletzt genutzte.
        let! quickAdd = resolveQuickAddAccountWith setting
        let quickAddId =
            match quickAdd with
            | Ok account -> let (LedgerAccountId id) = account.LedgerAccountId in Some id
            | Error _ -> None
        return bookingDefaultsOf today importId quickAddId captured recent
    }

/// Die Kategorie, die die Regeln für diesen Payee geben (Memo leer). Beim Erfassen steht noch kein Betrag fest: es zählen
/// nur Regeln ohne Betrag, ein Konflikt gibt keine Kategorie (ADR 0128). Ungültige Regeln liefern keine. Rein.
let ruleCategoryForPayee (ruleSet: Server.RulesEngine.RuleSet) (payee: string) : YnabCategoryId option =
    match Server.RulesEngine.compileRuleSet ruleSet with
    | Error _ -> None
    | Ok rules ->
        match Server.RulesEngine.classify rules (Server.RulesEngine.entryProbe payee "" Server.RulesEngine.noAmount) with
        | Server.RulesEngine.DecidedBy rule -> Some rule.CategoryId
        | Server.RulesEngine.NoRuleMatches
        | Server.RulesEngine.Conflict _ -> None

/// Die vorbelegte Kategorie zum Payee beim Erfassen: die Kategorie, die dieser Payee zuletzt
/// hatte, sonst die passende Regel, sonst keine. Leerer Payee: keine.
let getBookingCategoryForPayeeWith
    (lastCategory: string -> Async<Guid option>)
    (rules: unit -> Async<Server.RulesEngine.RuleSet>)
    (payee: string)
    : Async<YnabCategoryId option> =
    async {
        if String.IsNullOrWhiteSpace payee then
            return None
        else
            match! lastCategory (payee.Trim()) with
            | Some id -> return Some (YnabCategoryId id)
            | None ->
                let! all = rules ()
                return ruleCategoryForPayee all (payee.Trim())
    }

/// BBs Kategorienliste kennt die Id nicht (ledger-t8k2h).
let categoryUnknownText = "Die Kategorie gibt es nicht mehr."

/// Der Name zu einer Kategorie-Id für "Neue Buchung" (ledger-bk3q8): aus BBs Kategorienliste (`ledger_categories`,
/// ADR 0044); eine unbekannte Id ist `categoryUnknownText`. Seit ledger-cmd1j ohne Rückfall auf YNAB
/// (ADR 0119).
let resolveCategoryRefWith
    (mirroredNames: unit -> Async<Map<Guid, string>>)
    (categoryId: YnabCategoryId)
    : Async<Result<CategoryRef, string>> =
    async {
        let (YnabCategoryId id) = categoryId
        let! names = mirroredNames ()
        match names |> Map.tryFind id with
        | Some name -> return Ok { CategoryId = categoryId; CategoryName = name }
        | None -> return Error categoryUnknownText
    }
