/// Der Spiegel-Lauf: das Kommando `MirrorYnabBudget` (ADR 0013, ADR 0014).
///
/// Hier laeuft die unreine Seite: abrufen, Buchung suchen, Konto aufloesen, schreiben.
/// Der Vergleich selbst ist rein und liegt in `Ledger.Domain.observe`; geschrieben wird
/// ausschliesslich ueber `Ledger.Persistence.appendAndApply`, den einen Schreibpfad
/// (ADR 0013, Punkt 5).
module Ledger.CommandHandlers

open System
open Shared.Domain
open Server.YnabObservations
open Ledger.Events
open Ledger.Domain

/// Das Kern-Persistenz-Modul (Settings, Verbindungen). Alias, weil der einfache Name
/// `Persistence` hier auf `Ledger.Persistence` zeigen wuerde.
module Core = global.Persistence

/// Alias statt `open`: `Server.YnabClient` führt viele Namen (Payees, Kategorien,
/// Budgets, ...), ein voller `open` würde unbeabsichtigt Namen dieser Datei
/// verschatten. Gebraucht für die vorbereitete Buchung und das Push-Ergebnis
/// (Teil 1/Teil 2, ADR 0021).
module Ynab = Server.YnabClient

/// Die Ablehnung einer Buchung, die nicht mehr zählt, mit dem Wort ihres Grunds (`removedRefusal`); liest den Schalter.
let private refuseRemoved (removal: EntryRemoval) : Async<Result<'T, string>> =
    async {
        let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
        return Error (removedRefusal withoutYnab removal)
    }

// ============================================
// Abrufe (injiziert)
// ============================================

/// Die Abrufe, die ein Lauf braucht. Injiziert statt fest verdrahtet, damit der Lauf
/// ohne Netz und ohne YNAB-Token testbar ist.
type MirrorFetchers = {
    /// Konten des Budgets. Der Parameter ist das zuletzt gesehene `server_knowledge`;
    /// der Lauf uebergibt hier bewusst `None` (siehe `runMirror`).
    FetchAccounts: int64 option -> Async<YnabResult<YnabAccountObservationBatch>>
    /// Buchungen des Budgets, ab dem uebergebenen `server_knowledge`. `None` ist die
    /// Erstbefuellung (Vollabruf).
    FetchTransactions: int64 option -> Async<YnabResult<YnabObservationBatch>>
    /// Kategorie-Stammdaten des Budgets, immer voll (kein `server_knowledge`-Parameter:
    /// `getCategories` kennt keinen, ADR 0039 Punkt 3). Bestes Bemühen: weder ein
    /// `Error` noch eine Ausnahme aus diesem Abruf darf den Lauf scheitern lassen
    /// (ADR 0039 Punkt 4). Liefert die flache Liste für `ledger_categories` und die Gruppen für BBs
    /// Kategorienliste aus einem Aufruf (budgeting-c4t7k).
    FetchCategories: unit -> Async<YnabResult<Server.YnabClient.MirroredCategories>>
    /// Rückruf in zwei Schritten für BBs Kategorienliste: vor `FetchCategories` mit dem Zeitpunkt des Laufs gerufen, damit
    /// der Abnehmer seinen Stand von vor dem Abruf festhält; der zurückgegebene Schritt bekommt nach einem erfolgreichen
    /// Abruf, nachdem `ledger_categories` geschrieben ist, YNABs Gruppen mit allen Kategorien. Der Spiegel kennt den
    /// Abnehmer nicht; `liveMirrorFetchers` schließt BBs Kategorienliste an (budgeting-c4t7k, ADR 0111, zweistufig seit
    /// dem Review zu budgeting-h5n8x). Ein Wurf hier lässt den Lauf nicht scheitern.
    PrepareCategoryMirror: DateTime -> Async<Server.YnabClient.YnabListedGroup list -> Async<unit>>
    /// Der Schattenvergleich der Konten (ADR 0111 Punkt 4 und 11, ledger-a7k4t) nach einem erfolgreichen Konten-Abruf,
    /// bevor der Spiegel `ledger_accounts` nachzieht: Zeitpunkt des Laufs und YNABs Kontenliste. Live
    /// `compareAccountsInShadow liveAccountShadowPort`; injiziert, damit ein Test einen Wurf einsetzen kann. Ein Wurf
    /// hier lässt den Lauf nicht scheitern.
    CompareAccounts: DateTime -> YnabAccountObservation list -> Async<unit>
}

/// Standard-Fetchers für Testfixturen: jedes Feld liefert eine leere, erfolgreiche
/// Antwort. Ein Test überschreibt nur das Feld, das er tatsächlich braucht, statt
/// den ganzen Record auszuschreiben (Notes zu ledger-p3wnq).
let emptyMirrorFetchers: MirrorFetchers = {
    FetchAccounts = fun _ -> async { return Ok { Accounts = []; ServerKnowledge = 0L } }
    FetchTransactions = fun _ -> async { return Ok { Observations = []; ServerKnowledge = 0L } }
    FetchCategories = fun () -> async { return Ok { Categories = []; Groups = [] } }
    PrepareCategoryMirror = fun _ -> async { return fun _ -> async { return () } }
    CompareAccounts = fun _ _ -> async { return () }
}

// ============================================
// Gedaechtnis des Spiegels (Settings)
// ============================================

/// Der Settings-Schluessel des zuletzt gesehenen `server_knowledge` je Budget (ADR 0014).
let serverKnowledgeKey (YnabBudgetId budgetId: YnabBudgetId) =
    $"ledger_mirror_server_knowledge_{budgetId}"

[<Literal>]
let lastMirrorRunKey = "ledger_mirror_last_run"

/// Der Settings-Schlüssel der zuletzt vollständig gelesenen Vollabruf-Generation je Budget
/// (ADR 0014, Nachtrag 2026-11-13, ledger-nkwqb).
let fullReadGenerationKey (YnabBudgetId budgetId: YnabBudgetId) =
    $"ledger_mirror_full_read_generation_{budgetId}"

/// Die Vollabruf-Generation des Codes (ADR 0014, Nachtrag 2026-11-13). Weicht der gespeicherte
/// Wert ab oder fehlt er, holt der nächste Lauf alle Buchungen ohne `last_knowledge_of_server`.
/// Generation 1 holt die Abgleiche in YNAB (`matched_transaction_id`) nach, die vor ledger-nkwqb
/// unbemerkt blieben. Vor jeder Erhöhung läuft ein Probelauf gegen eine Kopie der Produktion.
[<Literal>]
let currentFullReadGeneration = 1

let loadServerKnowledge (budgetId: YnabBudgetId) : Async<int64 option> =
    async {
        let! stored = Core.Settings.getSetting (serverKnowledgeKey budgetId)
        return
            stored
            |> Option.bind (fun text ->
                match Int64.TryParse(text, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture) with
                | true, value -> Some value
                | false, _ -> None)
    }

let private saveServerKnowledge (budgetId: YnabBudgetId) (knowledge: int64) : Async<unit> =
    Core.Settings.setSetting
        (serverKnowledgeKey budgetId)
        (knowledge.ToString(Globalization.CultureInfo.InvariantCulture))
        false

/// Gilt die gespeicherte Vollabruf-Generation des Budgets als aktuell?
let private isFullReadGenerationCurrent (budgetId: YnabBudgetId) : Async<bool> =
    async {
        let! stored = Core.Settings.getSetting (fullReadGenerationKey budgetId)
        return stored = Some (currentFullReadGeneration.ToString(Globalization.CultureInfo.InvariantCulture))
    }

let private saveFullReadGeneration (budgetId: YnabBudgetId) : Async<unit> =
    Core.Settings.setSetting
        (fullReadGenerationKey budgetId)
        (currentFullReadGeneration.ToString(Globalization.CultureInfo.InvariantCulture))
        false

// Lauf-Status als JSON-Text in den Settings. Handgeschriebene Codecs wie im
// Ereignis-Log: die gespeicherte Form soll sich nicht hinter einem Auto-Codec
// unbemerkt aendern.
module private RunStatusCodec =
    open Thoth.Json.Net

    let encode (status: MirrorRunStatus) =
        Encode.object [
            "ranAt", Codec.encodeDate status.RanAt
            match status.Outcome with
            | MirrorRunSucceeded summary ->
                "outcome", Encode.string "succeeded"
                "newEntries", Encode.int summary.NewEntries
                "changedEntries", Encode.int summary.ChangedEntries
                "deletedEntries", Encode.int summary.DeletedEntries
                "serverKnowledge", Encode.int64 summary.ServerKnowledge
            | MirrorRunFailed message ->
                "outcome", Encode.string "failed"
                "message", Encode.string message
        ]

    let decoder : Decoder<MirrorRunStatus> =
        Decode.object (fun get ->
            let ranAt = get.Required.Field "ranAt" Codec.decodeDate
            let outcome =
                match get.Required.Field "outcome" Decode.string with
                | "succeeded" ->
                    MirrorRunSucceeded {
                        NewEntries = get.Required.Field "newEntries" Decode.int
                        ChangedEntries = get.Required.Field "changedEntries" Decode.int
                        DeletedEntries = get.Required.Field "deletedEntries" Decode.int
                        ServerKnowledge = get.Required.Field "serverKnowledge" Decode.int64
                    }
                | _ -> MirrorRunFailed (get.Required.Field "message" Decode.string)
            { RanAt = ranAt; Outcome = outcome })

/// Der zuletzt gelaufene Spiegel-Lauf. `None`, solange nie einer lief.
let loadLastMirrorRun () : Async<MirrorRunStatus option> =
    async {
        let! stored = Core.Settings.getSetting lastMirrorRunKey
        return
            stored
            |> Option.bind (fun text ->
                match Thoth.Json.Net.Decode.fromString RunStatusCodec.decoder text with
                | Ok status -> Some status
                | Error _ -> None)
    }

let private saveLastMirrorRun (status: MirrorRunStatus) : Async<unit> =
    Core.Settings.setSetting
        lastMirrorRunKey
        (Thoth.Json.Net.Encode.toString 0 (RunStatusCodec.encode status))
        false

// ============================================
// Der Lauf
// ============================================

/// Legt die gespiegelten Konten an oder zieht Name, Status, YNABs `transfer_payee_id` und die Stelle in YNABs
/// Kontenliste nach (ADR 0111 Punkt 11, Reihenfolge der Kontenwahl; ein Konto außerhalb der Liste verliert seine Stelle) und
/// liefert die Auflösung YNAB-Konto -> Kassenbuch-Konto. Ein in YNAB geloeschtes Konto gilt als geschlossen; das
/// Kassenbuch loescht auch hier nichts.
let private syncAccounts
    (accounts: YnabAccountObservation list)
    : Async<Map<YnabAccountId, LedgerAccountId>> =
    async {
        let mutable resolution = Map.empty

        for position, observed in List.indexed accounts do
            let! existing = Ledger.Persistence.findAccountByYnabAccountId observed.AccountId

            let account =
                match existing with
                | Some account ->
                    { account with Name = observed.Name; Closed = observed.Closed || observed.Deleted }
                | None ->
                    {
                        Id = newLedgerAccountId ()
                        Name = observed.Name
                        // v1 spiegelt ausschliesslich Bankkonten (ADR 0016); Bar und
                        // Wertpapierkonto entstehen nicht aus dem Spiegel.
                        Kind = BankAccount
                        BudgetAxis = InBudget
                        Link = YnabMirrored observed.AccountId
                        Closed = observed.Closed || observed.Deleted
                    }

            do! Ledger.Persistence.saveMirroredAccount account observed.TransferPayeeId (Some position)
            resolution <- Map.add observed.AccountId account.Id resolution

        // `accounts` ist YNABs volle Kontenliste: ein Konto, das dort fehlt, verliert seine alte Stelle.
        do! Ledger.Persistence.clearYnabPositionsExcept (resolution |> Map.values |> List.ofSeq)
        return resolution
    }

/// Was der Schattenvergleich der Konten braucht, als Port, damit Tests einen Fake einsetzen.
type AccountShadowPort = {
    Load: unit -> Async<LedgerAccount list>
    Record: DateTime -> AccountComparison list -> Async<unit>
    Log: string -> unit
}

/// Der Live-Port: `ledger_accounts` und `ledger_account_comparisons` auf der Standard-Verbindung, Log ins Server-Log
/// (stderr, wie der Vergleich der Kategorienliste und der Dubletten nach ADR 0110).
let liveAccountShadowPort: AccountShadowPort = {
    Load = Ledger.Persistence.loadAccounts
    Record = Ledger.Persistence.recordAccountComparisons
    Log = fun line -> eprintfn "%s" line
}

/// Der Schattenvergleich der Konten im Spiegel-Lauf (ADR 0111 Punkt 4, ledger-a7k4t): `ledger_accounts` gegen YNABs
/// Kontenliste (`compareAccounts`), festhalten, eine Log-Zeile. Ohne Anzeige. Wirft etwas, nennt das Log nur den
/// Typnamen; der Wurf erreicht den Spiegel-Lauf nicht.
let compareAccountsInShadow (port: AccountShadowPort) (now: DateTime) (ynab: YnabAccountObservation list) : Async<unit> =
    async {
        try
            let! own = port.Load ()
            let rows = compareAccounts own ynab
            do! port.Record now rows
            port.Log (accountComparisonLogLine rows)
        with ex ->
            port.Log $"Konten: Schattenvergleich übersprungen ({ex.GetType().Name})"
    }

/// Spiegelt die Kategorie-Stammdaten, bestes Bemühen (ADR 0039, Punkt 4): weder ein
/// `Error` des Abrufs noch eine Ausnahme darf den Lauf scheitern lassen, der seine
/// eigentliche Arbeit (Buchungen) an dieser Stelle bereits erledigt hat. Schlägt der
/// Abruf fehl, behält `ledger_categories` ihren letzten Stand. Vor dem Abruf hält `PrepareCategoryMirror` BBs
/// Kategorienliste fest, nach einem erfolgreichen Abruf bekommt der zurückgegebene Schritt YNABs Gruppen
/// (budgeting-c4t7k); ohne erfolgreichen Abruf wird er nicht aufgerufen.
let private refreshCategories (now: DateTime) (fetchers: MirrorFetchers) : Async<unit> =
    async {
        try
            let! mirrorList = fetchers.PrepareCategoryMirror now
            match! fetchers.FetchCategories () with
            | Ok fetched ->
                do! Ledger.Persistence.upsertCategories fetched.Categories
                do! mirrorList fetched.Groups
            | Error e ->
                printfn "Kategorie-Spiegel übersprungen (bestes Bemühen, ADR 0039 Punkt 4): %s" (ynabErrorText e)
        with ex ->
            printfn "Kategorie-Spiegel übersprungen (bestes Bemühen, ADR 0039 Punkt 4): %s" ex.Message
    }

/// Wie der Spiegel die Buchung zu einer Beobachtung gefunden hat (ADR 0015, Match-Reihenfolge).
type private EntryMatch =
    /// Über die YNAB-Id: die Verknüpfung besteht schon.
    | MatchedByYnabId of EntryId
    /// Über die ImportId: der Lauf hängt `EntryLinkedToYnab` an (ADR 0021 Nachtrag, ledger-r6wn3).
    | MatchedByImportId of EntryId
    /// Über die offene Erfassung (ledger-ay81j, ADR 0015 Nachtrag 2026-11-13): eine in BB erfasste,
    /// noch offene Buchung mit gleichem Konto, Tag, Betrag und Payee. Der Lauf hängt
    /// `EntryLinkedToYnab` an.
    | MatchedByOpenCapture of EntryId
    /// Über die Gegenbuchung aus BB (ledger-g6x1m, vierte Stufe): die Beobachtung ist YNABs Gegenbuchung eines Übertrags,
    /// dessen andere Seite BB kennt, und BB hat dazu schon eine Gegenbuchung angelegt, die auf YNABs wartet. Der Lauf
    /// hängt `EntryLinkedToYnab` an.
    | MatchedByBbCounterpart of EntryId
    /// Kein Treffer: eine neue Buchung mit frischer Id.
    | NewEntry of EntryId

/// Was der Spiegel-Lauf über die Buchungen seines Batches weiß (ledger-r8h19, kein N+1): die
/// Verknüpfungen, die eine Beobachtung finden kann (YNAB-Id, Übertrags-Gegenbuchungen,
/// ImportId, abgelöste Id), und die Buchungen dazu, einmal vor der Schleife geladen. Jedes
/// Anhängen im Lauf geht über `MirrorBatchState.append`: es schreibt wie bisher und trägt
/// dieselben Verknüpfungen (`linksFrom`) und denselben Zustand (`apply`) nach, die das
/// Anhängen in die Tabellen schreibt. So sieht ein späterer Schritt, was ein früherer im
/// selben Lauf angelegt hat (neue Buchung, Übertrags-Gegenbuchung, Verknüpfung über die
/// ImportId), wie vorher über die Einzelabfragen.
type private MirrorBatchState = {
    mutable Links: Map<LinkSystem * string, EntryId>
    mutable Entries: Map<EntryId, Entry>
    /// Alle Verknüpfungen der Buchungen, auf die eine `matched_transaction_id` des Batches zeigt
    /// (ledger-nkwqb), einmal gebündelt geladen. Keine Verknüpfung wandert bei einer
    /// Zusammenlegung, deshalb bleibt die Map im Lauf unverändert.
    MatchedEntryLinks: Map<EntryId, EntryLink list>
    /// Die Verknüpfungen offener Erfassungen (ledger-ay81j, `planOpenCaptureLinks`), einmal vor der
    /// Schleife geplant: YNAB-Id der Beobachtung auf die Buchung.
    OpenCaptureLinks: Map<string, EntryId>
    /// Die `import_id` je YNAB-Id der Beobachtungen des Batches (ledger-g6x1m): die vierte Stufe findet über sie die
    /// andere Seite, die der Lauf erst über die ImportId verknüpft, auch wenn sie im Batch später kommt.
    BatchImportIds: Map<string, string>
    /// YNAB-Konto auf Kassenbuch-Konto, aus dem Konten-Abruf des Laufs.
    Resolution: Map<YnabAccountId, LedgerAccountId>
    /// Die Gegenbuchungen aus BB, die die vierte Stufe in diesem Lauf verknüpft hat. Nur für die Log-Zeile bei zwei
    /// Kandidaten („schon verknüpft“); ob die Stufe greift, entscheidet der Zustand der Gegenbuchung, nicht diese Menge.
    mutable CounterpartsLinkedInRun: Set<EntryId>
}

module private MirrorBatchState =
    let load
        (log: string -> unit)
        (observations: YnabObservation list)
        (resolution: Map<YnabAccountId, LedgerAccountId>)
        : Async<MirrorBatchState> =
        async {
            let ynabIds = [
                for obs in observations do
                    obs.YnabTransactionId
                    match obs.TransferYnabTransactionId with
                    | Some counterpart -> counterpart
                    | None -> ()
                    for split in obs.SplitTransfers do
                        match split.TransferYnabTransactionId with
                        | Some counterpart -> counterpart
                        | None -> ()
                    match obs.MatchedYnabTransactionId with
                    | Some matched -> matched
                    | None -> ()
            ]
            let importIds = observations |> List.choose (fun obs -> obs.ImportId)
            let deletedIds = observations |> List.filter (fun obs -> obs.Deleted) |> List.map (fun obs -> obs.YnabTransactionId)
            let! byYnab = Ledger.Persistence.findEntriesByLinks YnabSystem ynabIds
            let! byImportId = Ledger.Persistence.findEntriesByLinks ImportIdSystem importIds
            let! bySuperseded = Ledger.Persistence.findEntriesByLinks YnabSupersededSystem deletedIds
            let links =
                [ for system, found in [ YnabSystem, byYnab; ImportIdSystem, byImportId; YnabSupersededSystem, bySuperseded ] do
                      for KeyValue (value, entryId) in found -> (system, value), entryId ]
                |> Map.ofList
            let! entries = Ledger.Persistence.loadEntries (links |> Map.toList |> List.map snd)
            let matchedEntryIds =
                observations
                |> List.choose (fun obs -> obs.MatchedYnabTransactionId)
                |> List.choose (fun matched -> Map.tryFind matched byYnab)
            let! matchedEntryLinks = Ledger.Persistence.linksForEntries matchedEntryIds
            // Dritte Match-Stufe (ledger-ay81j): die offenen Erfassungen aus einer festen Abfrage, die
            // abgelösten Ids der zulässigen Beobachtungen gebündelt, die Paare rein geplant. Eine
            // Erfassung, die eine Beobachtung des Laufs über ihre ImportId findet, nimmt an der dritten
            // Stufe nicht teil: sonst verknüpfte eine frühere Beobachtung ohne `import_id` sie zuerst,
            // und die ImportId hängte danach eine zweite YNAB-Id an.
            let claimedByImportId = byImportId |> Map.toList |> List.map snd |> Set.ofList
            let! openCaptures =
                async {
                    let! loaded = Ledger.Persistence.loadOpenCaptures ()
                    return loaded |> List.filter (fun e -> not (claimedByImportId.Contains e.Id))
                }
            let! openCapturePlan =
                async {
                    if List.isEmpty openCaptures then
                        return OpenCaptureLinkPlan.empty
                    else
                        let byYnabIds = byYnab |> Map.toList |> List.map fst |> Set.ofList
                        let unknownIds =
                            observations
                            |> List.filter (isOpenCaptureLinkCandidate byYnabIds)
                            |> List.map (fun obs -> obs.YnabTransactionId)
                        let! superseded = Ledger.Persistence.findEntriesByLinks YnabSupersededSystem unknownIds
                        let known = Set.union byYnabIds (superseded |> Map.toList |> List.map fst |> Set.ofList)
                        return planOpenCaptureLinks observations resolution known openCaptures
                }
            for ynabId in openCapturePlan.ObservationsWithManyCaptures do
                log $"Offene Erfassung nicht verknüpft: mehrere Buchungen in BB passen zu YNAB-Buchung {ynabId}"
            for entryId in openCapturePlan.CapturesWithManyObservations do
                log $"Offene Erfassung nicht verknüpft: mehrere YNAB-Buchungen passen zu Buchung {entryId}"
            let openCaptureEntries = openCaptures |> List.map (fun e -> e.Id, e) |> Map.ofList
            let entries =
                openCapturePlan.Links
                |> Map.fold
                    (fun acc _ entryId ->
                        match Map.tryFind entryId openCaptureEntries with
                        | Some e when not (Map.containsKey entryId acc) -> Map.add entryId e acc
                        | _ -> acc)
                    entries
            // Vierte Stufe (ledger-g6x1m): die anderen Seiten der geladenen Buchungen, gebündelt. Eine Gegenbuchung aus
            // BB, die auf YNABs wartet, hat keine Verknüpfung, über die der Batch sie fände.
            let partnerIds =
                entries
                |> Map.toList
                |> List.choose (fun (_, e) -> e.TransferEntryId)
                |> List.filter (fun id -> not (Map.containsKey id entries))
                |> List.distinct
            let! partners =
                if List.isEmpty partnerIds then async.Return Map.empty else Ledger.Persistence.loadEntries partnerIds
            let entries = partners |> Map.fold (fun acc id e -> Map.add id e acc) entries
            return {
                Links = links
                Entries = entries
                MatchedEntryLinks = matchedEntryLinks
                OpenCaptureLinks = openCapturePlan.Links
                BatchImportIds =
                    observations
                    |> List.choose (fun obs -> obs.ImportId |> Option.map (fun importId -> obs.YnabTransactionId, importId))
                    |> Map.ofList
                Resolution = resolution
                CounterpartsLinkedInRun = Set.empty
            }
        }

    let find (state: MirrorBatchState) (system: LinkSystem) (value: string) : EntryId option =
        Map.tryFind (system, value) state.Links

    let entry (state: MirrorBatchState) (entryId: EntryId) : Entry option =
        Map.tryFind entryId state.Entries

    let append (state: MirrorBatchState) (events: LedgerEvent list) : Async<unit> =
        async {
            do! Ledger.Persistence.appendAndApply events
            for event in events do
                for link in linksFrom event do
                    state.Links <- Map.add (link.System, link.Value) link.EntryId state.Links
                state.Entries <- Map.add event.EntryId (apply (Map.tryFind event.EntryId state.Entries) event) state.Entries
        }

/// Die Kandidatin einer Zusammenlegung (ledger-nkwqb): die Buchung, auf die die Matched-Id über
/// die `ynab`-Verknüpfung zeigt, mit ihren Verknüpfungen. Zu den vorab geladenen kommen die, die
/// der Lauf selbst gestiftet hat.
let private mergeCandidate (state: MirrorBatchState) (matchedId: string) : MergeCandidate option =
    MirrorBatchState.find state YnabSystem matchedId
    |> Option.bind (fun absorbedId ->
        MirrorBatchState.entry state absorbedId
        |> Option.map (fun absorbed ->
            let loaded = Map.tryFind absorbedId state.MatchedEntryLinks |> Option.defaultValue []
            let fromRun = [
                for KeyValue ((system, value), entryId) in state.Links do
                    if entryId = absorbedId then { EntryId = entryId; System = system; Value = value }
            ]
            { Entry = absorbed; Links = List.distinct (loaded @ fromRun) }))

/// Ist die Buchung der Beobachtung in YNAB zusammengelegt (`MergedIntoEntryId`) oder wird sie es
/// in diesem Batch (ledger-nkwqb)? Dann entfällt ihr `observe`.
let private isHiddenByMerge (state: MirrorBatchState) (absorbedYnabIds: Set<string>) (obs: YnabObservation) : bool =
    match MirrorBatchState.find state YnabSystem obs.YnabTransactionId with
    | None -> false
    | Some entryId ->
        absorbedYnabIds.Contains obs.YnabTransactionId
        || (MirrorBatchState.entry state entryId |> Option.exists (fun e -> e.MergedIntoEntryId.IsSome))

/// Die Buchung in BB zur YNAB-Id `ynabId`: schon verknüpft, sonst die für diesen Lauf vor der Schleife geplante
/// (offene Erfassung oder ImportId einer Beobachtung des Batches), auch wenn ihre Beobachtung im Batch später kommt
/// (ledger-g6x1m).
let private sideOfYnabId (state: MirrorBatchState) (ynabId: string) : EntryId option =
    MirrorBatchState.find state YnabSystem ynabId
    |> Option.orElse (Map.tryFind ynabId state.OpenCaptureLinks)
    |> Option.orElse (Map.tryFind ynabId state.BatchImportIds |> Option.bind (MirrorBatchState.find state ImportIdSystem))

/// Die andere Seite in BB, die zu YNABs Gegenbuchung `obs` gehört: die Seite zu `transfer_transaction_id` zeigt per
/// `TransferEntryId` auf sie. `None` für eine gelöschte Beobachtung (dort ist `transfer_transaction_id` uneinheitlich,
/// Probelauf ledger-q5p0v), eine mit `import_id` und eine ohne Übertrag. Rein über den Stand des Laufs.
let private bbCounterpartCandidate (state: MirrorBatchState) (obs: YnabObservation) : Entry option =
    if obs.Deleted || obs.ImportId.IsSome then
        None
    else
        obs.TransferYnabTransactionId
        |> Option.bind (sideOfYnabId state)
        |> Option.bind (MirrorBatchState.entry state)
        |> Option.bind (fun side -> side.TransferEntryId)
        |> Option.bind (MirrorBatchState.entry state)

/// Vierte Stufe (ledger-g6x1m): die Gegenbuchung aus BB, die noch auf YNABs wartet, nicht gelöscht ist und im
/// Kassenbuch-Konto der Beobachtung liegt. Eine schon verknüpfte wartet nicht mehr, so gewinnt bei zwei Beobachtungen
/// die erste.
let private bbCounterpartOf (state: MirrorBatchState) (obs: YnabObservation) : EntryId option =
    match bbCounterpartCandidate state obs, Map.tryFind obs.AccountId state.Resolution with
    | Some counterpart, Some account when
        counterpart.AwaitsCounterpartLink && counterpart.Removal.IsNone && counterpart.AccountId = account ->
        Some counterpart.Id
    | _ -> None

/// Sucht die Buchung zu einer Beobachtung: erst über die YNAB-Id, dann über die
/// ImportId, dann über die offene Erfassung (ledger-ay81j), dann über die Gegenbuchung aus BB (ledger-g6x1m), sonst
/// ist sie neu. Eine offene Erfassung, die der Lauf schon anders verknüpft hat, zählt nicht mehr. Liest nur, das
/// Anhängen übernimmt `runMirror`.
let private resolveEntry (state: MirrorBatchState) (obs: YnabObservation) : EntryMatch =
    match MirrorBatchState.find state YnabSystem obs.YnabTransactionId with
    | Some entryId -> MatchedByYnabId entryId
    | None ->
        let byImportId = obs.ImportId |> Option.bind (MirrorBatchState.find state ImportIdSystem)

        match byImportId with
        | Some entryId -> MatchedByImportId entryId
        | None ->
            let stillOpen =
                Map.tryFind obs.YnabTransactionId state.OpenCaptureLinks
                |> Option.filter (fun entryId ->
                    MirrorBatchState.entry state entryId |> Option.exists isOpenCapture)
            match stillOpen with
            | Some entryId -> MatchedByOpenCapture entryId
            | None ->
                match bbCounterpartOf state obs with
                | Some entryId -> MatchedByBbCounterpart entryId
                | None -> NewEntry (newEntryId ())

/// Das Ereignis der dritten Match-Stufe (ledger-ay81j): `EntryLinkedToYnab` mit Actor
/// `YnabMirror`, wie im Standardzweig von `importIdMatchEvents`. Es beendet einen offenen
/// Fehlschlag. Rein.
let openCaptureMatchEvents (now: DateTime) (entryId: EntryId) (obs: YnabObservation) : LedgerEvent list =
    [ { EntryId = entryId
        OccurredAt = now
        Actor = YnabMirror
        Body = EntryLinkedToYnab { YnabTransactionId = obs.YnabTransactionId } } ]

/// Verknuepft die Gegenbuchung eines Uebertrags, nachdem die Beobachtung selbst
/// geschrieben ist (ADR 0015, `EntryTransferCounterpartObservedInYnab`, ledger-t7v2q).
///
/// Bedingungen, alle erfuellt, sonst passiert nichts (kein Fehler, der Normalfall):
/// die Beobachtung ist nicht gelöscht, trägt eine `transfer_transaction_id`, der
/// Lookup über die YNAB-Verknüpfung findet die Gegenbuchung im Kassenbuch, und die
/// aufgelöste Gegenbuchungs-Id weicht von der eigenen ab (fünfter Fall, ledger-v5hkt:
/// ein Lookup über BBs eigene Verknüpfungstabelle kann auf die gerade eben
/// beobachtete Buchung selbst zeigen, auch ohne dass YNAB das so meint, weil ADR 0015
/// nur System plus Wert eindeutig macht, nicht Buchung plus System). Beide
/// Zustaende werden geladen; je Seite entsteht nur dann ein Ereignis, wenn ihr
/// `TransferEntryId` noch nicht auf die jeweils andere Buchung zeigt (Idempotenz sitzt
/// hier, im Erzeuger, nicht in `apply`). Das heilt auch den halbseitigen Fall: kommt die
/// Gegenseite erst in einem spaeteren Lauf, traegt dieser Aufruf die Verknuepfung auf
/// BEIDEN Buchungen nach, obwohl nur eine der beiden in diesem Lauf tatsaechlich
/// beobachtet wurde. Die ein oder zwei entstehenden Ereignisse gehen in einen
/// `appendAndApply`-Aufruf (eine Transaktion).
let private linkTransferCounterpart
    (now: DateTime)
    (state: MirrorBatchState)
    (entryId: EntryId)
    (obs: YnabObservation)
    : Async<unit> =
    async {
        if obs.Deleted then
            return ()
        else
            match obs.TransferYnabTransactionId with
            | None -> return ()
            | Some counterpartYnabTxId ->
                match MirrorBatchState.find state YnabSystem counterpartYnabTxId with
                | None ->
                    // Kein Treffer ist der Normalfall: die Gegenbuchung ist im
                    // Kassenbuch (noch) nicht bekannt.
                    return ()
                | Some counterpartId when counterpartId = entryId ->
                    // Selbstbezug: der Lookup über die eigene Verknüpfungstabelle
                    // zeigt auf die gerade eben beobachtete Buchung selbst. Kein
                    // Ereignis bauen, denn `apply` (Domain.fs) lehnt das laut ab und
                    // würde den ganzen Lauf abbrechen (ADR 0014: ein abgebrochener
                    // Lauf holt beim nächsten Mal dasselbe Delta erneut, der
                    // Selbstbezug in den Daten verschwindet nicht von allein).
                    // Stilles Überspringen statt Abbruch: die Verknüpfung ist
                    // ohnehin nur ein Nachtrag, kein Beobachtungsergebnis.
                    let (EntryId id) = entryId
                    printfn
                        "Übertrags-Verknüpfung übersprungen: Buchung %O zeigt auf sich selbst (YNAB-Transaktion %s)"
                        id
                        obs.YnabTransactionId
                    return ()
                | Some counterpartId ->
                    let thisEntry = MirrorBatchState.entry state entryId
                    let counterpartEntry = MirrorBatchState.entry state counterpartId

                    let linkEvent (side: EntryId) (counterpart: EntryId) (counterpartYnabTransactionId: string) =
                        {
                            EntryId = side
                            OccurredAt = now
                            Actor = YnabMirror
                            Body =
                                EntryTransferCounterpartObservedInYnab {
                                    CounterpartEntryId = counterpart
                                    CounterpartYnabTransactionId = counterpartYnabTransactionId
                                }
                        }

                    let events =
                        [
                            match thisEntry with
                            | Some e when e.TransferEntryId <> Some counterpartId ->
                                linkEvent entryId counterpartId counterpartYnabTxId
                            | _ -> ()

                            match counterpartEntry with
                            | Some e when e.TransferEntryId <> Some entryId ->
                                linkEvent counterpartId entryId obs.YnabTransactionId
                            | _ -> ()
                        ]

                    do! MirrorBatchState.append state events
    }

/// Verknüpft die Gegenbuchungen der Übertrags-Split-Zeilen einer Buchung (ADR 0046,
/// `EntrySplitTransferCounterpartObservedInYnab`, ledger-h4nxz). Läuft in einem Nachlauf
/// nach der Beobachtungs-Schleife, weil nur die Split-Seite die Fremd-Id trägt: liegt die
/// Gegenbuchung im selben Batch hinter der Split-Buchung, fände ein Aufruf innerhalb der
/// Schleife sie nicht, und kein künftiges Delta brächte beide erneut vorbei.
///
/// Je Zeile mit `transfer_transaction_id`: kein `findEntryByLink`-Treffer ist der
/// Normalfall (kein Ereignis, kein Fehler), ein Selbstbezug wird still übersprungen.
/// Ein Ereignis auf der Split-Buchung nur, wenn ihre Map den Schlüssel noch nicht auf
/// diese Gegenbuchung zeigen hat, eines auf der Gegenbuchung (bestehendes
/// `EntryTransferCounterpartObservedInYnab`) nur, wenn deren `TransferEntryId` noch nicht
/// auf die Split-Buchung zeigt. Alle Ereignisse einer Beobachtung gehen in einen
/// `appendAndApply`-Aufruf. Die Zähler des Laufs bleiben unberührt.
let private linkSplitTransferCounterparts
    (now: DateTime)
    (state: MirrorBatchState)
    (entryId: EntryId)
    (obs: YnabObservation)
    : Async<unit> =
    async {
        if not obs.Deleted then
            let events = ResizeArray<LedgerEvent>()

            for split in obs.SplitTransfers do
                match split.TransferYnabTransactionId with
                | None -> ()
                | Some counterpartYnabTxId ->
                    match MirrorBatchState.find state YnabSystem counterpartYnabTxId with
                    | None -> ()
                    | Some counterpartId when counterpartId = entryId ->
                        let (EntryId id) = entryId
                        printfn
                            "Split-Übertrags-Verknüpfung übersprungen: Buchung %O zeigt auf sich selbst (YNAB-Transaktion %s)"
                            id
                            obs.YnabTransactionId
                    | Some counterpartId ->
                        let thisEntry = MirrorBatchState.entry state entryId
                        let counterpartEntry = MirrorBatchState.entry state counterpartId

                        match thisEntry with
                        | Some e when
                            Map.tryFind split.YnabSubtransactionId e.SplitTransferCounterparts
                            <> Some counterpartId ->
                            events.Add {
                                EntryId = entryId
                                OccurredAt = now
                                Actor = YnabMirror
                                Body =
                                    EntrySplitTransferCounterpartObservedInYnab {
                                        YnabSubtransactionId = split.YnabSubtransactionId
                                        CounterpartEntryId = counterpartId
                                        CounterpartYnabTransactionId = counterpartYnabTxId
                                        SplitAmount = split.Amount
                                    }
                            }
                        | _ -> ()

                        match counterpartEntry with
                        | Some e when e.TransferEntryId <> Some entryId ->
                            events.Add {
                                EntryId = counterpartId
                                OccurredAt = now
                                Actor = YnabMirror
                                Body =
                                    EntryTransferCounterpartObservedInYnab {
                                        CounterpartEntryId = entryId
                                        CounterpartYnabTransactionId = obs.YnabTransactionId
                                    }
                            }
                        | _ -> ()

            if events.Count > 0 then
                do! MirrorBatchState.append state (List.ofSeq events)
    }

/// Die Ereignisse, wenn der Spiegel eine Buchung über die ImportId findet (ADR 0021 Nachtrag,
/// ledger-r6wn3): `EntryLinkedToYnab`. Ist die ImportId die eines offenen Ersatzes (ledger-f8bjm),
/// schließt der Spiegel ihn ab, mit dem Ereignis, das die POST-Antwort geschrieben hätte (Actor
/// `YnabMirror`): `EntryReplacedInYnab` samt Ende der offenen Kategorie- und Betrags-Fehlschläge
/// (YNAB hält jetzt den BB-Stand) bzw. `EntryRestoredInBb`. Rein.
let importIdMatchEvents (now: DateTime) (existing: Entry option) (entryId: EntryId) (obs: YnabObservation) : LedgerEvent list =
    let event body = { EntryId = entryId; OccurredAt = now; Actor = YnabMirror; Body = body }
    match existing |> Option.bind (fun e -> e.PendingReplacement |> Option.map (fun p -> e, p)) with
    | Some (entry, pending) when obs.ImportId = Some pending.NewImportId ->
        match pending.Kind with
        | Replace ->
            [
                event (
                    EntryReplacedInYnab {
                        OldYnabTransactionId = pending.OldYnabTransactionId
                        NewYnabTransactionId = obs.YnabTransactionId
                        NewImportId = Some pending.NewImportId
                    }
                )
                if entry.CategorizationWriteBackFailure.IsSome then event EntryCategorizationWrittenBackToYnab
                if entry.AmountWriteBackFailure.IsSome then event EntryAmountWrittenBackToYnab
            ]
        | Restore ->
            [
                event (
                    EntryRestoredInBb {
                        OldYnabTransactionId = Some pending.OldYnabTransactionId
                        NewYnabTransactionId = Some obs.YnabTransactionId
                        NewImportId = Some pending.NewImportId
                    }
                )
            ]
    | _ -> [ event (EntryLinkedToYnab { YnabTransactionId = obs.YnabTransactionId }) ]

/// Ist diese Beobachtung die Lösch-Beobachtung einer abgelösten YNAB-Id (ADR 0058, Punkt 5)?
/// Abgelöst ist eine Id, wenn ein Ersatz sie festgehalten hat (Verknüpfung
/// `YnabSupersededSystem`) oder wenn das DELETE gelungen und die Neuanlage noch offen ist
/// (`YnabDeletedTransactionId` am offenen Fehlschlag). Beides lässt `Removal` aus.
let private isSupersededDeletion (state: MirrorBatchState) (existing: Entry option) (obs: YnabObservation) : bool =
    if not obs.Deleted then
        false
    else
        let pendingDeletion =
            existing
            |> Option.bind (fun e -> e.CategorizationWriteBackFailure)
            |> Option.bind (fun f -> f.YnabDeletedTransactionId)
        // ledger-f8bjm: auch die alte Id eines offenen Ersatzes, wenn ihre Lösch-Beobachtung im
        // Lauf vor der Ersatzbuchung kommt und kein Fehlschlag die gelöschte Id trägt.
        let pendingReplacement =
            existing |> Option.bind (fun e -> e.PendingReplacement) |> Option.map (fun p -> p.OldYnabTransactionId)
        pendingDeletion = Some obs.YnabTransactionId
        || pendingReplacement = Some obs.YnabTransactionId
        || (MirrorBatchState.find state YnabSupersededSystem obs.YnabTransactionId).IsSome

/// Die bleibende Buchung einer Beobachtung vor der Schleife des Spiegel-Laufs, aufgelöst wie dort
/// (`resolveEntry`, beim Treffer über die ImportId im Stand nach `importIdMatchEvents`). Ihr
/// `observe` ändert für eine ungelöschte Beobachtung nichts, was die Regel prüft.
let private survivorBeforeRun (now: DateTime) (state: MirrorBatchState) (obs: YnabObservation) : MergeSurvivor =
    let existing entryId = MirrorBatchState.entry state entryId
    match resolveEntry state obs with
    | MatchedByYnabId entryId -> existing entryId |> Option.map ExistingSurvivor |> Option.defaultValue NewSurvivor
    | MatchedByImportId entryId ->
        existing entryId
        |> Option.map (fun entry ->
            importIdMatchEvents now (Some entry) entryId obs
            |> List.fold (fun st ev -> apply (Some st) ev) entry
            |> ExistingSurvivor)
        |> Option.defaultValue NewSurvivor
    | MatchedByOpenCapture entryId
    | MatchedByBbCounterpart entryId ->
        existing entryId
        |> Option.map (fun entry ->
            openCaptureMatchEvents now entryId obs
            |> List.fold (fun st ev -> apply (Some st) ev) entry
            |> ExistingSurvivor)
        |> Option.defaultValue NewSurvivor
    | NewEntry _ -> NewSurvivor

/// Der Grund einer abgelehnten Zusammenlegung für die Log-Zeile.
let private mergeRejectionText (rejection: MergeRejection) : string =
    match rejection with
    | NoMatchObserved -> "kein Abgleich"
    | MatchedIdUnknown -> "BB kennt die abgeglichene Buchung nicht"
    | AlreadyMerged -> "die Zusammenlegung steht schon"
    | MutualOrMany ->
        "mehrere YNAB-Buchungen zeigen auf dieselbe, oder die bleibende ist selbst Ziel einer anderen Zusammenlegung"
    | NotTransferIntoBankImport -> "BB legt nur einen Bankimport (Comdirect oder ING) in einen Übertrag zusammen"
    | AbsorbedNotEligible ->
        "die abgeglichene Buchung ist gelöscht, schon aufgenommen, wartet als mögliches Duplikat oder hat einen offenen Ersatz"
    | SameEntry -> "beide YNAB-Buchungen gehören zu derselben Buchung in BB"
    | SurvivorNotEligible -> "die bleibende Buchung ist gelöscht, schon aufgenommen oder wartet als mögliches Duplikat"

/// Ein Spiegel-Lauf: Beobachtungen holen, Konten nachziehen, je Beobachtung die Buchung
/// suchen, den Snapshot gegen den Zustand vergleichen und nur bei Unterschied Ereignisse
/// schreiben. Am Ende steht das `server_knowledge` des Laufs in den Settings und der
/// Lauf-Status ist abrufbar — auch (und gerade) im Fehlerfall (ADR 0014).
///
/// `now` und die Abrufe kommen von aussen; die Funktion selbst kennt weder Uhr noch HTTP. `log`
/// bekommt die Log-Zeilen der dritten Match-Stufe (offene Erfassung nicht verknüpft); live ist das
/// die Konsole (`runMirror`), ein Test sammelt sie.
let runMirrorWith
    (log: string -> unit)
    (now: DateTime)
    (fetchers: MirrorFetchers)
    (budgetId: YnabBudgetId)
    : Async<Result<MirrorRunSummary, string>> =
    async {
        let finish (result: Result<MirrorRunSummary, string>) =
            async {
                let outcome =
                    match result with
                    | Ok summary -> MirrorRunSucceeded summary
                    | Error message -> MirrorRunFailed message

                do! saveLastMirrorRun { RanAt = now; Outcome = outcome }
                return result
            }

        try
            let! storedKnowledge = loadServerKnowledge budgetId
            // ADR 0014, Nachtrag 2026-11-13: weicht die Vollabruf-Generation ab, liest der Lauf
            // alles neu. Der Marker steht erst nach einem gelungenen Lauf.
            let! generationCurrent = isFullReadGenerationCurrent budgetId
            let knowledge = if generationCurrent then storedKnowledge else None

            // Konten bewusst **vollstaendig**, ohne `last_knowledge_of_server`: ein
            // Konten-Delta laesst unveraenderte Konten weg, und eine Buchung kann auf
            // genau so ein Konto zeigen. Der Request kostet gleich viel (ADR 0014,
            // Rate-Limit-Rechnung: ein Lauf = zwei Requests).
            match! fetchers.FetchAccounts None with
            | Error error -> return! finish (Error (ynabErrorText error))
            | Ok accountBatch ->
                // Erst der Schattenvergleich gegen den Stand vor diesem Lauf, dann das Nachziehen (ADR 0111 Punkt 4).
                try
                    do! fetchers.CompareAccounts now accountBatch.Accounts
                with ex ->
                    eprintfn "Konten: Schattenvergleich übersprungen (%s)" (ex.GetType().Name)
                let! resolution = syncAccounts accountBatch.Accounts

                match! fetchers.FetchTransactions knowledge with
                | Error error -> return! finish (Error (ynabErrorText error))
                | Ok batch ->
                    let! state = MirrorBatchState.load log batch.Observations resolution
                    // Die Abgleiche des Batches (ledger-nkwqb, ADR 0015 Nachtrag 2026-11-13), vor der
                    // Schleife: nur Ziele zugelassener Abgleiche überspringen ihr `observe`.
                    let mergeDecisions =
                        planMergesObservedInYnab batch.Observations (survivorBeforeRun now state) (mergeCandidate state)
                    let absorbedYnabIds = absorbedYnabIdsOf mergeDecisions
                    let mergeDecisionOf =
                        mergeDecisions |> List.map (fun d -> d.SurvivorYnabTransactionId, d) |> Map.ofList
                    let mutable newEntries = 0
                    let mutable changedEntries = 0
                    let mutable deletedEntries = 0
                    let mutable failure = None
                    // Beobachtungen mit Übertrags-Split-Zeilen, für den Nachlauf (ADR 0046).
                    let splitTransferObservations = ResizeArray<EntryId * YnabObservation>()

                    for obs in batch.Observations do
                        if failure.IsNone then
                            // ADR 0118: YNABs Übertragsziel wird nach `syncAccounts` aufs Kassenbuch-Konto umgeschlüsselt.
                            // Ein Ziel, das der Konten-Abruf nicht kennt, beendet den Lauf wie ein unbekanntes Konto.
                            let transferTarget =
                                obs.TransferAccountId |> Option.map (fun target -> target, Map.tryFind target resolution)
                            match Map.tryFind obs.AccountId resolution, transferTarget with
                            | None, _ ->
                                let (YnabAccountId accountId) = obs.AccountId
                                failure <-
                                    Some
                                        $"Buchung {obs.YnabTransactionId} zeigt auf das YNAB-Konto {accountId}, das der Konten-Abruf nicht kennt"
                            | Some _, Some (YnabAccountId targetId, None) ->
                                failure <-
                                    Some
                                        $"Buchung {obs.YnabTransactionId} ist ein Übertrag auf das YNAB-Konto {targetId}, das der Konten-Abruf nicht kennt"
                            | Some _, _ when isHiddenByMerge state absorbedYnabIds obs ->
                                // ledger-nkwqb: die Buchung ist in YNAB zusammengelegt oder wird es in
                                // diesem Batch. Ihre YNAB-Id ist verdeckt, kein `observe` (es prüft
                                // `Removal` bei ungelöschten Beobachtungen nicht).
                                printfn
                                    "Beobachtung übersprungen: YNAB-Buchung %s ist in YNAB mit einer anderen zusammengelegt"
                                    obs.YnabTransactionId
                            | Some ledgerAccountId, _ ->
                                let ledgerTransferTarget = transferTarget |> Option.bind snd
                                let entryMatch = resolveEntry state obs

                                // Treffer über die ImportId: die YNAB-Verknüpfung geht als
                                // `EntryLinkedToYnab` mit den Ereignissen der Beobachtung in
                                // einem Anhängen ins Log, damit Replay sie herstellt
                                // (ADR 0021 Nachtrag, ledger-r6wn3).
                                let entryId, known, linkEvents =
                                    match entryMatch with
                                    | MatchedByYnabId id -> id, true, []
                                    | MatchedByImportId id ->
                                        id,
                                        true,
                                        importIdMatchEvents now (MirrorBatchState.entry state id) id obs
                                    // ledger-ay81j: offene Erfassung, gleiche Verknüpfung wie über die ImportId.
                                    | MatchedByOpenCapture id -> id, true, openCaptureMatchEvents now id obs
                                    // ledger-g6x1m: Gegenbuchung aus BB, dieselbe Verknüpfung. Weicht YNABs Stand in
                                    // Betrag oder Datum ab, gilt er (F2): `observe` schreibt ihn als Beobachtung.
                                    | MatchedByBbCounterpart id ->
                                        match MirrorBatchState.entry state id with
                                        | Some counterpart when counterpart.Amount <> obs.Amount || counterpart.Date <> obs.Date ->
                                            let day (d: DateTime) = d.ToString("yyyy-MM-dd")
                                            log
                                                $"Gegenbuchung aus BB mit Abweichung verknüpft: YNAB-Buchung {obs.YnabTransactionId}, in BB {counterpart.Amount.Amount} am {day counterpart.Date}, in YNAB {obs.Amount.Amount} am {day obs.Date}"
                                        | _ -> ()
                                        state.CounterpartsLinkedInRun <- Set.add id state.CounterpartsLinkedInRun
                                        id, true, openCaptureMatchEvents now id obs
                                    | NewEntry id ->
                                        // ledger-g6x1m: zwei Beobachtungen zeigen auf dieselbe andere Seite, die erste
                                        // hat die Gegenbuchung aus BB schon verknüpft; diese wird neu angelegt.
                                        match bbCounterpartCandidate state obs with
                                        | Some taken when state.CounterpartsLinkedInRun.Contains taken.Id ->
                                            let (EntryId takenId) = taken.Id
                                            log
                                                $"Gegenbuchung aus BB schon verknüpft: YNAB-Buchung {obs.YnabTransactionId} wird neu angelegt, Buchung {takenId} trägt schon eine andere"
                                        | _ -> ()
                                        id, false, []

                                // `observe` vergleicht mit dem Stand nach den Verknüpfungs-Ereignissen
                                // (ledger-f8bjm: nach dem Abschluss eines Wiederherstellens ist die
                                // Buchung nicht mehr gelöscht, die offenen Fehlschläge sind beendet).
                                let existing =
                                    if known then
                                        MirrorBatchState.entry state entryId
                                        |> Option.map (fun e -> linkEvents |> List.fold (fun st ev -> apply (Some st) ev) e)
                                    else
                                        None

                                // ADR 0058, Punkt 5: das Löschen der ersetzten Id ist BBs eigenes
                                // Werk und darf die Buchung nicht als "in YNAB gelöscht" markieren.
                                let supersededDeletion = isSupersededDeletion state existing obs

                                let events =
                                    if supersededDeletion then []
                                    else
                                        observe
                                            { EntryId = entryId
                                              AccountId = ledgerAccountId
                                              TransferAccountId = ledgerTransferTarget
                                              ObservedAt = now }
                                            existing
                                            obs

                                do! MirrorBatchState.append state (linkEvents @ events)

                                // Zusammenlegung in YNAB (ledger-nkwqb): nach dem `observe` der
                                // bleibenden Buchung, damit sie auch dann existiert, wenn sie in
                                // diesem Lauf erst entsteht. Beide Ereignisse in einem Anhängen.
                                // Dieselbe Regel wie vor der Schleife, jetzt mit dem Stand nach dem `observe`
                                // und mit den Buchungen, die der Lauf bis hier gestiftet hat.
                                match Map.tryFind obs.YnabTransactionId mergeDecisionOf, MirrorBatchState.entry state entryId with
                                | Some decision, Some survivor ->
                                    let candidate = mergeCandidate state decision.MatchedYnabTransactionId
                                    let outcome =
                                        match decision.Rejection with
                                        | Some MutualOrMany -> Error MutualOrMany
                                        | _ -> mergeObservedInYnab now obs survivor candidate
                                    match outcome with
                                    | Ok mergeEvents -> do! MirrorBatchState.append state mergeEvents
                                    // Keine Zeile, wenn BB die Matched-Id nicht als Buchung kennt: alte
                                    // Abgleiche innerhalb von YNAB, im Vollabruf zahlreich.
                                    // Auch keine bei einer Zusammenlegung, die ein früherer Lauf geschrieben hat.
                                    | Error (NoMatchObserved | MatchedIdUnknown | AlreadyMerged) -> ()
                                    | Error _ when candidate.IsNone -> ()
                                    | Error rejection ->
                                        printfn
                                            "Zusammenlegung abgelehnt: YNAB hat %s mit %s abgeglichen, %s"
                                            obs.YnabTransactionId
                                            decision.MatchedYnabTransactionId
                                            (mergeRejectionText rejection)
                                | _ -> ()

                                // Uebertrags-Verknuepfung (ADR 0015): erst nachdem die
                                // Beobachtung selbst steht, sonst findet der Lookup die
                                // gerade eben geschriebene Buchung nicht. Zaehlt bewusst
                                // NICHT in changedEntries/newEntries/deletedEntries: die
                                // Zaehler beschreiben, was sich in YNAB geaendert hat,
                                // die Verknuepfung ist BBs eigener Nachtrag.
                                do! linkTransferCounterpart now state entryId obs

                                if not (List.isEmpty obs.SplitTransfers) then
                                    splitTransferObservations.Add((entryId, obs))

                                if events |> List.exists (fun e ->
                                        match e.Body with
                                        | EntryObservedInYnab _ -> true
                                        | _ -> false) then
                                    newEntries <- newEntries + 1

                                if events |> List.exists (fun e ->
                                        match e.Body with
                                        | EntryDetailsChangeObservedInYnab _
                                        | EntryCategorizationChangeObservedInYnab _
                                        | EntryClearedStateChangeObservedInYnab _
                                        | EntryApprovalChangeObservedInYnab _
                                        | EntryFlagChangeObservedInYnab _ -> true
                                        | _ -> false) then
                                    changedEntries <- changedEntries + 1

                                if events |> List.exists (fun e -> e.Body = EntryDeletionObservedInYnab) then
                                    deletedEntries <- deletedEntries + 1

                    match failure with
                    | Some message -> return! finish (Error message)
                    | None ->
                        // Nachlauf (ADR 0046): jetzt sind alle Buchungen des Batches
                        // geschrieben, die Gegenbuchung ist auffindbar, egal wo sie liegt.
                        for (entryId, obs) in splitTransferObservations do
                            do! linkSplitTransferCounterparts now state entryId obs

                        // Erst wenn alle Beobachtungen verarbeitet sind, ruecken wir das
                        // Gedaechtnis vor: ein abgebrochener Lauf holt beim naechsten Mal
                        // dasselbe Delta erneut, was dank Idempotenz folgenlos ist.
                        do! saveServerKnowledge budgetId batch.ServerKnowledge
                        do! saveFullReadGeneration budgetId

                        // Nach der eigentlichen Arbeit, bestes Bemühen (ADR 0039,
                        // Punkt 4): ein 429 aus diesem Abruf darf einen Lauf nicht
                        // kippen, der seine Buchungen schon geschrieben hat.
                        do! refreshCategories now fetchers

                        return!
                            finish (
                                Ok {
                                    NewEntries = newEntries
                                    ChangedEntries = changedEntries
                                    DeletedEntries = deletedEntries
                                    ServerKnowledge = batch.ServerKnowledge
                                })
        with ex ->
            return! finish (Error $"Spiegel-Lauf abgebrochen: {ex.Message}")
    }

/// Die Schreib-Sperre (ADR 0055, Punkt 6, Nachtrag 2026-11-07): der Spiegel-Lauf (Abruf und
/// `observe`) und jeder Kassenbuch-Befehl, der ein Ereignis schreibt und danach zu YNAB
/// pusht, laufen nicht ineinander. Sonst kann ein Lauf, der zwischen Ereignis und Push
/// abruft, den alten YNAB-Stand als Änderung beobachten und die BB-Entscheidung
/// zurückdrehen (Kategorie, Split, Memo, Flag, Prüfvermerk), oder er sieht eine gerade
/// angelegte YNAB-Buchung ohne Partner und legt sie ein zweites Mal an (Neue Buchung, Bob,
/// Erneut senden; ledger-kfd5m). Ein Befehl wartet höchstens auf einen laufenden Lauf (oder
/// einen anderen Befehl). `internal`, damit ein Test die Sperre halten kann
/// (`InternalsVisibleTo "Tests"`).
///
/// Kein Verschachteln: `SemaphoreSlim` ist nicht wiedereintrittsfähig. Kein gesperrter
/// Befehl ruft einen anderen gesperrten Befehl, und kein gesperrter Abschnitt ruft
/// `triggerMirror` (der Spiegel-Lauf nimmt dieselbe Sperre); der Auslöser läuft erst nach
/// der Freigabe. Bobs `bookingGate` (`BotApi`) wird immer vor dieser Sperre genommen,
/// nie umgekehrt: `bookPreview` hält `bookingGate` und ruft darin `addCashExpense`. Ebenso nimmt das
/// Umschalten auf „ohne YNAB“ diese Sperre unter `Categories.CategoryCommandGuard` (ynab-sync-f21nv), nie umgekehrt.
module internal WriteGuard =
    let private gate = new System.Threading.SemaphoreSlim(1, 1)
    let private waiting = ref 0

    /// Wie viele Aufrufe gerade an der Sperre stehen. Damit belegt ein Test, dass ein Aufruf wartet, ohne eine feste
    /// Zeit abzuwarten.
    let waitingCount () : int = System.Threading.Volatile.Read(&waiting.contents)

    /// Führt `work` aus, sobald die Sperre frei ist, und gibt sie danach wieder frei,
    /// auch bei einer Ausnahme.
    let exclusive (work: Async<'a>) : Async<'a> =
        async {
            System.Threading.Interlocked.Increment(&waiting.contents) |> ignore
            do! gate.WaitAsync() |> Async.AwaitTask
            System.Threading.Interlocked.Decrement(&waiting.contents) |> ignore
            try
                return! work
            finally
                gate.Release() |> ignore
        }

// ============================================
// Einzel-Flug-Schutz: zwei gleichzeitige Auslöser ergeben nur einen Lauf
// ============================================
//
// ADR 0014 Punkt 3 verlangt, dass ein bereits laufender Spiegel nicht ein zweites Mal
// gestartet wird. Der Client-Zustand (`MirrorRunning`) hält das nur pro Tab; zwei
// Browser-Tabs oder ein Seiten-Öffnen, das mit einem Post-Push-Auslöser
// zusammentrifft, müssen serverseitig geteilt werden (ledger-h4p6c, Task-Nachtrag).
// `runGuarded` hält den gerade laufenden Task fest: ein zweiter Aufruf während eines
// Laufs startet keinen zweiten YNAB-Abruf, sondern wartet auf denselben Task und teilt
// sein Ergebnis (single flight). Die Freigabe steht in `finally`, damit sie auch nach
// einem fehlgeschlagenen oder abgebrochenen Lauf greift: der nächste Auslöser darf es
// dann erneut versuchen, statt dauerhaft zu blockieren (ledger-h4p6c, Verifier-Fund
// Iteration 1). `internal` statt `private`, damit `runGuarded` selbst mit einem
// werfenden Lauf getestet werden kann (`InternalsVisibleTo "Tests"`), ohne den Umweg
// über `runMirror`s eigenes Fehlerhandling.
module internal MirrorGuard =
    open System.Threading.Tasks

    let private gate = obj ()
    let mutable private inFlight : Task<Result<MirrorRunSummary, string>> option = None

    let runGuarded
        (run: unit -> Async<Result<MirrorRunSummary, string>>)
        : Async<Result<MirrorRunSummary, string>> =
        async {
            let task =
                lock gate (fun () ->
                    match inFlight with
                    | Some running -> running
                    | None ->
                        let started = Async.StartAsTask(run ())
                        inFlight <- Some started
                        started)

            try
                return! Async.AwaitTask task
            finally
                // Nur der Aufrufer, dessen Task noch der aktuelle ist, räumt den
                // Platzhalter wieder ab: ein späterer, schon neuerer Lauf darf dadurch
                // nicht versehentlich verworfen werden. `finally` statt eines Schritts
                // nach `let!`, damit die Freigabe auch bei einem fehlgeschlagenen oder
                // abgebrochenen Task läuft, nicht nur beim normalen Abschluss.
                lock gate (fun () ->
                    match inFlight with
                    | Some current when obj.ReferenceEquals(current, task) -> inFlight <- None
                    | _ -> ())
        }

/// Der Spiegel-Lauf mit der Konsole als Log (`runMirrorWith`).
let runMirror (now: DateTime) (fetchers: MirrorFetchers) (budgetId: YnabBudgetId) : Async<Result<MirrorRunSummary, string>> =
    runMirrorWith (printfn "%s") now fetchers budgetId

/// `runMirror`, aber mit dem Einzel-Flug-Schutz: der Auslöser für alle drei
/// Wege aus ADR 0014 (Seitenaufruf/Vordergrund über den manuellen Endpunkt, Lauf nach
/// Push, "Jetzt spiegeln").
let runMirrorGuarded
    (now: DateTime)
    (fetchers: MirrorFetchers)
    (budgetId: YnabBudgetId)
    : Async<Result<MirrorRunSummary, string>> =
    MirrorGuard.runGuarded (fun () -> WriteGuard.exclusive (runMirror now fetchers budgetId))

// ============================================
// Erfassen und Bob: Kassenbuch zuerst, dann Push, dann Verknuepfung (ADR 0021)
// ============================================

/// Die Eingabe einer erfassten Buchung (Neue Buchung oder Bob): Kassenbuch-Konto (nicht das
/// YNAB-Konto), Betrag, Payee, Memo, Kategorie. Das Konto aufzulösen ist Sache des Aufrufers
/// (`Server.Api`, `Server.BotApi`).
type CashExpenseInput = {
    AccountId: LedgerAccountId
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    Category: CategoryRef option
}

/// Wie der Versand einer Buchung an YNAB ausging (ledger-xqqnv), gleich für die Barbuchung,
/// „Erneut senden“, „Ist neu“ und den Import-Sammelpush.
type PushArrival =
    /// YNAB hat die Buchung angelegt, die Antwort nennt ihre YNAB-Id.
    | ArrivedLinked of ynabTransactionId: string
    /// YNAB kennt die `import_id` schon: ein früherer Versand kam an, nur seine Antwort nicht
    /// (ledger-p3vq8). Keine YNAB-Id; ob die Buchung dort noch lebt, klärt der Spiegel, der sie
    /// über die `import_id` verknüpft (ADR 0058 Probelauf 3). Seit ledger-ay81j nur noch für
    /// Comdirect-Importe sowie Ersatz und Wiederherstellen mit Ersatz-`import_id`: der erste Push und
    /// das Erneut senden einer in BB erfassten Buchung gehen ohne `import_id` hinaus und bekommen
    /// kein 409.
    | ArrivedWithoutId
    /// Der Versand ist gescheitert, mit Grund.
    | PushFailedBecause of reason: string

/// Der Ausgang eines Einzel-Posts: `Ok id` ist verknüpft, 409 (`ImportIdAlreadyInYnab`)
/// angekommen ohne Id, jeder andere Fehler gescheitert. Rein.
let singlePushArrival (result: YnabResult<string>) : PushArrival =
    match result with
    | Ok ynabTransactionId -> ArrivedLinked ynabTransactionId
    | Error ImportIdAlreadyInYnab -> ArrivedWithoutId
    | Error err -> PushFailedBecause (ynabErrorText err)

/// Der Ausgang einer Buchung im Sammel-Post: ihre Id in `Created` ist verknüpft, ihre
/// `import_id` in `DuplicateImportIds` angekommen ohne Id (YNAB antwortet dann mit 201, nicht
/// 409), sonst gescheitert (nicht angelegt, nicht auswertbar oder Sende-Fehler). Rein.
let batchPushArrival
    (prepared: Ynab.PreparedTransaction)
    (sendResult: YnabResult<Ynab.TransactionCreateResult>)
    : PushArrival =
    match sendResult with
    | Error err -> PushFailedBecause (ynabErrorText err)
    | Ok created ->
        match created.Created |> List.tryFind (fun c -> c.TransactionId = prepared.TransactionId) with
        | Some c -> ArrivedLinked c.YnabTransactionId
        | None when created.ResponseUnparseable -> PushFailedBecause "Die Antwort von YNAB war nicht auswertbar"
        | None when created.DuplicateImportIds |> List.contains prepared.ImportId -> ArrivedWithoutId
        | None -> PushFailedBecause "YNAB hat die Buchung nicht angelegt"

/// Das Ereignis nach einem Versand: verknüpft `EntryLinkedToYnab`, angekommen ohne Id keins,
/// gescheitert `EntryPushToYnabFailed` mit Grund. Rein.
let arrivalEvent (arrival: PushArrival) : LedgerEventBody option =
    match arrival with
    | ArrivedLinked ynabTransactionId -> Some (EntryLinkedToYnab { YnabTransactionId = ynabTransactionId })
    | ArrivedWithoutId -> None
    | PushFailedBecause reason -> Some (EntryPushToYnabFailed { Reason = reason })

/// Stößt der Ausgang den Spiegel an? Verknüpft und angekommen ja, gescheitert nie. Rein.
let arrivalTriggersMirror (arrival: PushArrival) : bool =
    match arrival with
    | ArrivedLinked _
    | ArrivedWithoutId -> true
    | PushFailedBecause _ -> false

/// Schreibt zuerst die Kassenbuch-Buchung (`CashExpenseAdded`, Actor `actor`: `UserInBb`
/// für "Neue Buchung", `Bob` für die `/bot/`-Schnittstelle, ADR 0066), ruft
/// danach `push` auf und verknüpft bei Erfolg mit `EntryLinkedToYnab` (ADR 0021): `push`
/// liefert die YNAB-Transaction-Id aus der Antwort des Einzel-Posts. Die Buchung geht ohne
/// `import_id` hinaus, das Ereignis trägt keine (ADR 0004 Nachtrag 2026-11-13, ledger-ay81j):
/// YNAB glich Buchungen mit `import_id` gegen Handbuchungen ab und verschluckte echte Zahlungen.
/// Geht die Antwort verloren oder scheitert das Schreiben der Verknüpfung, verknüpft der Spiegel
/// die YNAB-Buchung als offene Erfassung (gleiches Konto, Tag, Betrag und Payee, ADR 0021
/// Nachtrag 2026-11-13). Scheitert der Push, bleibt die Kassenbuch-Buchung unverändert stehen, kein
/// Rollback (ADR 0021, Punkt 2); der Fehler wird durchgereicht, die Buchung bleibt ohne
/// YNAB-Verknüpfung bis zu einem erneuten Push oder dem nächsten Spiegel-Lauf. Der
/// Fehlschlag steht danach als `EntryPushToYnabFailed` mit Grund im Log (ledger-rynk5). Den
/// 409-Zweig (`singlePushArrival`, ledger-xqqnv) erreicht eine Buchung ohne `import_id` nicht mehr.
///
/// Ereignis, Push und Verknüpfung laufen unter der Schreib-Sperre (`WriteGuard`,
/// ledger-kfd5m): ein Lauf zwischen Push und `EntryLinkedToYnab` hängte sonst die
/// Verknüpfung über die offene Erfassung an, und das Schreiben der Verknüpfung durch den
/// Befehl scheiterte danach an der schon bestehenden.
/// Nach erfolgreichem oder angekommenem Push stößt `triggerMirror` den Spiegel an (ADR 0014
/// Punkt 2): erst wenn `EntryLinkedToYnab` geschrieben und die Sperre wieder frei ist, nie davor
/// (Task-Nachtrag, ADR 0021; der Lauf nimmt dieselbe Sperre).
///
/// `now`, `push` und `triggerMirror` kommen von außen, damit der Ablauf ohne Uhr, ohne
/// Netz und ohne Spiegel-Lauf testbar ist (Muster wie `MirrorFetchers` beim
/// Spiegel-Lauf).
///
/// Die `entryId` legt der Aufrufer vorab fest ("Neue Buchung" mit `newEntryId ()`, die
/// Bot-Schnittstelle je Vorschau, ledger-z71ka). Sie gilt auch, wenn der Push scheitert:
/// Dann steht die Buchung unter genau dieser Id im Kassenbuch, und `Error` meldet nur den
/// Push-Fehler. So kann ein Aufrufer nach einem Abbruch im Kassenbuch nachsehen, ob die
/// Buchung schon steht.
///
/// `followUps` (ledger-at63w): Ereignisse, die mit `CashExpenseAdded` im selben Schritt vor dem
/// Push stehen, etwa `EntryTransferTargetSetInBb` für eine erfasste Buchung auf ein anderes Konto. `pairEventsOf`
/// (ledger-g6x1m): Ereignisse an anderen Buchungen im selben Anhängen, aus dem Stand der neuen Buchung nach den
/// Folge-Ereignissen, etwa die Gegenbuchung eines Übertrags (`transferPairEvents`).
///
/// Ohne YNAB-Ziel (`push = None`, ADR 0112 Punkt 3, ledger-t8k2h) schreibt der Befehl nur die Ereignisse: kein
/// Push, kein Fehlschlag, kein Spiegel-Auslöser, `Ok entryId`.
let private addCashExpenseWith
    (followUps: LedgerEventBody list)
    (pairEventsOf: Entry -> LedgerEvent list)
    (actor: Actor)
    (now: DateTime)
    (entryId: EntryId)
    (push: (unit -> Async<YnabResult<string>>) option)
    (triggerMirror: unit -> unit)
    (input: CashExpenseInput)
    : Async<YnabResult<EntryId>> =
    async {
        // Ereignis, Push und Verknüpfung unter der Schreib-Sperre (ledger-kfd5m): ein Lauf
        // dazwischen sähe die neue YNAB-Buchung ohne Partner und legte eine zweite an.
        let! result =
            WriteGuard.exclusive (
                async {
                    let cashExpenseAdded = {
                        EntryId = entryId
                        OccurredAt = now
                        Actor = actor
                        Body =
                            CashExpenseAdded {
                                AccountId = input.AccountId
                                Date = input.Date
                                Amount = input.Amount
                                Payee = input.Payee
                                Memo = input.Memo
                                Category = input.Category
                                // Manuelle Eintraege sind immer uncleared (ADR 0004, Punkt 4).
                                Cleared = Uncleared
                                // Eine erfasste Buchung sendet kein `approved`; YNAB legt sie
                                // unbestätigt an (ADR 0032).
                                Approved = false
                                // In BB erfasst: ohne `import_id`, im Ereignis wie im Push
                                // (ADR 0004 Nachtrag 2026-11-13, ledger-ay81j).
                                ImportId = None
                            }
                    }
                    let followUpEvents =
                        followUps |> List.map (fun body -> { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body })
                    let ownEvents = cashExpenseAdded :: followUpEvents
                    let pairEvents =
                        match replay ownEvents with
                        | Some entry -> pairEventsOf entry
                        | None -> []
                    do! Ledger.Persistence.appendAndApply (ownEvents @ pairEvents)

                    match push with
                    | None -> return Ok entryId
                    | Some push ->
                        let! pushed = push ()
                        let arrival = singlePushArrival pushed
                        match arrivalEvent arrival with
                        | Some body ->
                            do! Ledger.Persistence.appendAndApply [ { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body } ]
                        | None -> ()
                        // Angekommen ohne Id (409) meldet wie „Erneut senden“ Erfolg (ledger-xqqnv); ohne
                        // `import_id` kommt der Fall hier nicht mehr vor (ledger-ay81j).
                        match pushed, arrival with
                        | Error err, PushFailedBecause _ -> return Error err
                        | _ -> return Ok entryId
                }
            )

        // Der Auslöser erst nach der Freigabe: der Lauf nimmt dieselbe Sperre. Ohne Ziel gibt es keinen Lauf.
        if Result.isOk result && push.IsSome then triggerMirror ()
        return result
    }

/// Die Barbuchung ohne Folge-Ereignisse (Bob). "Neue Buchung" nimmt `addCashExpenseWith`. `push = None` heißt ohne
/// YNAB-Ziel (ADR 0112 Punkt 7, ledger-c9j4q): reicht nur durch, der Kern schreibt dann nur `CashExpenseAdded`.
let addCashExpense
    (actor: Actor)
    (now: DateTime)
    (entryId: EntryId)
    (push: (unit -> Async<YnabResult<string>>) option)
    (triggerMirror: unit -> unit)
    (input: CashExpenseInput)
    : Async<YnabResult<EntryId>> =
    addCashExpenseWith [] (fun _ -> []) actor now entryId push triggerMirror input

// ============================================
// Barbuchung: Befehl für Bob (ledger-bk3q8)
// ============================================

/// Eine Barbuchung auf dem Quick-Add-Konto, wie Bob sie fachlich angibt:
/// `Amount` ohne Vorzeichen, die Richtung steht in `IsOutflow`. Payee und Memo kommen
/// roh; Trimmen und das Weglassen leerer Werte macht `cashBookingParts`.
type CashBooking = {
    AccountId: LedgerAccountId
    Date: DateTime
    Amount: decimal
    IsOutflow: bool
    Payee: string
    Memo: string option
    Category: CategoryRef option
}

/// Kassenbuch-Eingabe und YNAB-Request einer Barbuchung aus denselben Werten
/// (ledger-bk3q8): Eine Ausgabe steht mit negativem Betrag im Kassenbuch und geht mit
/// positivem Betrag und `IsOutflow = true` an YNAB, eine Einnahme umgekehrt. Ein leerer
/// Payee steht im Kassenbuch als `None` und geht als leerer Text an YNAB, ein leeres Memo
/// fällt an beiden Stellen weg. Die Kategorie trägt im Kassenbuch Id und Namen, im
/// Request nur die Id. Rein.
let cashBookingParts (booking: CashBooking) : CashExpenseInput * ManualTransactionRequest =
    let payee =
        if String.IsNullOrWhiteSpace booking.Payee then None else Some (booking.Payee.Trim())
    let memo =
        booking.Memo
        |> Option.filter (fun m -> not (String.IsNullOrWhiteSpace m))
        |> Option.map (fun m -> m.Trim())
    let signedAmount = if booking.IsOutflow then -booking.Amount else booking.Amount
    let input : CashExpenseInput = {
        AccountId = booking.AccountId
        Date = booking.Date
        Amount = { Amount = signedAmount; Currency = "EUR" }
        Payee = payee
        Memo = memo
        Category = booking.Category
    }
    let request : ManualTransactionRequest = {
        Amount = booking.Amount
        IsOutflow = booking.IsOutflow
        PayeeName = payee |> Option.defaultValue ""
        CategoryId = booking.Category |> Option.map (fun c -> c.CategoryId)
        Date = booking.Date
        Memo = memo
    }
    input, request

/// Die Form von `addCashExpense` als Port: Bobs Umgebung reicht sie durch, damit Tests
/// dort Ausnahmen vor und nach dem Schreiben auslösen können (ledger-z71ka).
type AddCashExpense =
    Actor
        -> DateTime
        -> EntryId
        -> (unit -> Async<YnabResult<string>>) option
        -> (unit -> unit)
        -> CashExpenseInput
        -> Async<YnabResult<EntryId>>

/// Barbuchung (Bob mit Actor `Bob`, ADR 0066): bildet Kassenbuch-Eingabe und YNAB-Request aus
/// denselben Werten (`cashBookingParts`) und bucht über `addExpense`, in Produktion
/// `addCashExpense`, das die Schreib-Sperre hält (ledger-kfd5m). Der Befehl nimmt die Sperre
/// nicht selbst. Bobs Umgebung reicht `addExpense` als Port durch (`AddCashExpense`). `push`
/// bekommt nur den Request, keine `import_id` (ledger-ay81j), und bindet Token, Budget und das
/// YNAB-Konto an. Die `entryId` gilt wie bei `addCashExpense` auch nach einem Push-Fehler
/// (ledger-z71ka). `push = None` heißt ohne YNAB-Ziel (ADR 0112 Punkt 7, ledger-c9j4q): kein Push, kein
/// Fehlschlag-Ereignis, kein Spiegel-Auslöser.
let addCashBookingWith
    (addExpense: AddCashExpense)
    (actor: Actor)
    (now: DateTime)
    (entryId: EntryId)
    (push: (ManualTransactionRequest -> Async<YnabResult<string>>) option)
    (triggerMirror: unit -> unit)
    (booking: CashBooking)
    : Async<YnabResult<EntryId>> =
    let input, request = cashBookingParts booking
    // Ohne `import_id` (ledger-ay81j): `push` kennt keine.
    addExpense actor now entryId (push |> Option.map (fun push -> fun () -> push request)) triggerMirror input

// ============================================
// Erneut senden: Push einer nicht verknüpften Buchung (ledger-cks06, ADR 0021)
// ============================================

/// Der Einzel-Push einer Kassenbuch-Buchung nach YNAB, injiziert wie `addCashExpense`s
/// `push`: bekommt den aktuellen Stand der Buchung und liefert die YNAB-Transaction-Id
/// aus der Antwort.
type EntryPush = Entry -> Async<YnabResult<string>>

/// Die Flag-Farbe, die ein Push dieser Buchung mitsendet (ynab-sync-d9e51): die Farbe des
/// BB-Stands, ohne Flag keine. "Erneut senden" nach einem gescheiterten Import-Push schickt
/// so die Rückfrage Lena mit, mit der die Buchung entstanden ist. Nur die Farbe, nie der Name
/// (ADR 0056).
let pushFlagColorOf (entry: Entry) : string option = entry.FlagColor

/// Der Grund, wenn die Buchung zu keinem YNAB-Konto gehört (BB-eigenes Konto).
let pushNotPossibleReason = "Das Konto der Buchung ist nicht mit YNAB verbunden"

/// Der Einzel-Push einer nicht verknüpften Buchung samt Ergebnis-Ereignis (Actor `UserInBb`):
/// Erfolg schreibt `EntryLinkedToYnab`, ein Fehlschlag `EntryPushToYnabFailed`, eine schon
/// vorhandene `import_id` nichts. Läuft beim Aufrufer unter der Schreib-Sperre
/// (`retryPushToYnab`, `confirmEntryIsNew`).
let private pushEntryAndRecord (now: DateTime) (push: EntryPush) (entry: Entry) : Async<PushToYnabWriteBack> =
    async {
        let! pushed = push entry
        let arrival = singlePushArrival pushed
        match arrivalEvent arrival with
        | Some body -> do! Ledger.Persistence.appendAndApply [ { EntryId = entry.Id; OccurredAt = now; Actor = UserInBb; Body = body } ]
        | None -> ()
        match arrival with
        | PushFailedBecause reason -> return PushToYnabFailed reason
        | ArrivedLinked _
        | ArrivedWithoutId -> return PushToYnabSent
    }

/// Der Satz, wenn „Erneut senden“ einer in BB erfassten Buchung YNAB vorher nicht abfragen kann
/// (ledger-ay81j). Er erscheint im Toast „Noch nicht in YNAB: …“.
let retryMirrorUnavailableText = "BB konnte YNAB gerade nicht abfragen. Nichts gesendet, bitte später erneut senden."

/// Der Satz, wenn „Erneut senden“ eine Gegenbuchung aus BB trifft, die auf YNABs wartet (ledger-g6x1m): sie geht nie
/// selbst nach YNAB, ein Push legte dort eine zweite Buchung samt zweiter Gegenbuchung an.
let retryCounterpartAwaitsText = "Die Gegenbuchung kommt mit dem Übertrag aus YNAB, sie wird nicht selbst gesendet"

/// Die Ablehnungen von „Erneut senden“ vor jedem Push, `Ok` heißt: senden.
let private retryRefusal (withoutYnab: bool) (entry: Entry option) : Result<Entry, string> =
    match entry with
    | None -> Error "Buchung nicht gefunden"
    | Some entry when isHeldAsPossibleDuplicate entry -> Error possibleDuplicateLockedText
    | Some (Removed removal) -> Error (removedRefusal withoutYnab removal)
    | Some entry when entry.LinkedToYnab -> Error "Die Buchung ist schon in YNAB"
    | Some entry when entry.AwaitsCounterpartLink -> Error retryCounterpartAwaitsText
    | Some entry -> Ok entry

/// "Erneut senden" am Hinweis "Noch nicht in YNAB" (ledger-cks06): pusht genau diese
/// eine Buchung über denselben Weg wie die Neuanlage. Erfolg schreibt `EntryLinkedToYnab`
/// (löst den offenen Fehlschlag auf) und stößt den Spiegel an, ein Fehlschlag schreibt
/// `EntryPushToYnabFailed` mit Grund (ersetzt den alten Fehlschlag, Zeitpunkt `now`).
/// Eine unbekannte, in YNAB gelöschte oder schon verknüpfte Buchung wird abgelehnt, ohne
/// dass `push` aufgerufen wird (eine zweite YNAB-Buchung wäre die Folge). Läuft unter der
/// Schreib-Sperre (`WriteGuard`, ledger-kfd5m), der Auslöser erst nach der Freigabe.
///
/// Eine in BB erfasste Buchung (`origin`, `isCapturedInBb`) geht ohne `import_id`, deshalb
/// lässt der Befehl vorher den Spiegel laufen (`runMirrorNow`, ledger-ay81j, ADR 0021 Nachtrag
/// 2026-11-13), außerhalb der Sperre, denn der Lauf nimmt dieselbe. Kam ein früherer Push an,
/// verknüpft der Lauf die Buchung als offene Erfassung, und der Befehl meldet `PushToYnabSent`
/// ohne Push. Scheitert der Lauf, sendet er nichts und schreibt nichts
/// (`retryMirrorUnavailableText`). Ein Comdirect-Import läuft ohne Spiegel; meldet YNAB seine
/// `import_id` als schon vorhanden (409), ist das kein Fehlschlag (ledger-p3vq8), und der
/// Spiegel verknüpft die Buchung über die `import_id`.
let retryPushToYnab
    (now: DateTime)
    (origin: EntryId -> Async<(Actor * LedgerEventBody) option>)
    (runMirrorNow: unit -> Async<Result<MirrorRunSummary, string>>)
    (push: EntryPush)
    (triggerMirror: unit -> unit)
    (entryId: EntryId)
    : Async<Result<PushToYnabWriteBack, string>> =
    async {
        // Ohne Sperre lesen: die Ablehnungen, dann bei einer erfassten Buchung der Spiegel.
        let! before = Ledger.Persistence.loadEntry entryId
        let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
        match retryRefusal withoutYnab before with
        | Error reason -> return Error reason
        | Ok _ ->
            let! entryOrigin = origin entryId
            let captured = isCapturedInBb entryOrigin
            let! mirrored =
                if captured then
                    async {
                        try
                            match! runMirrorNow () with
                            | Ok _ -> return Ok ()
                            | Error message ->
                                printfn "Erneut senden ohne Spiegel abgebrochen: %s" message
                                return Error retryMirrorUnavailableText
                        with ex ->
                            printfn "Erneut senden ohne Spiegel abgebrochen: %s" ex.Message
                            return Error retryMirrorUnavailableText
                    }
                else
                    async.Return (Ok ())
            match mirrored with
            | Error reason -> return Error reason
            | Ok () ->
                // Push und Verknüpfung unter der Schreib-Sperre (ledger-kfd5m), wie `addCashExpense`.
                let! result =
                    WriteGuard.exclusive (
                        async {
                            let! current = Ledger.Persistence.loadEntry entryId
                            match current with
                            // Der Spiegel hat die erfasste Buchung eben verknüpft: angekommen, kein Push.
                            | Some entry when captured && entry.LinkedToYnab && entry.Removal.IsNone ->
                                return Ok (PushToYnabSent, false)
                            | _ ->
                                match retryRefusal withoutYnab current with
                                | Error reason -> return Error reason
                                | Ok entry ->
                                    let! outcome = pushEntryAndRecord now push entry
                                    return Ok (outcome, true)
                        }
                    )

                // Der Auslöser erst nach der Freigabe: der Lauf nimmt dieselbe Sperre.
                if result = Ok (PushToYnabSent, true) then triggerMirror ()
                return result |> Result.map fst
    }

// ============================================
// Wartende Buchung: Ist neu, Ist doppelt verwerfen, Rückgängig (ledger-r7h2w, ADR 0093 Punkt 4)
// ============================================

/// Die Sätze, mit denen die drei Befehle eine Buchung ablehnen (ledger-r7h2w).
let duplicateNotAwaitingText = "Die Buchung wartet nicht als vielleicht doppelt"
let duplicateAlreadyDiscardedText = "Die Buchung ist schon als doppelt verworfen"
let duplicateAlreadyInYnabText = "Die Buchung ist schon in YNAB"
let duplicateNotDiscardedText = "Nur eine als doppelt verworfene Buchung lässt sich zurückholen"

/// Die Ablehnung für „Ist neu“ und „Ist doppelt, verwerfen“: nur eine wartende, nicht verworfene,
/// nicht verknüpfte Buchung. Rein, Spiegel der Invariante in `apply`.
let duplicateDecisionRefusal (entry: Entry option) : string option =
    match entry with
    | None -> Some "Buchung nicht gefunden"
    | Some e when isDiscardedAsDuplicate e -> Some duplicateAlreadyDiscardedText
    | Some e when e.LinkedToYnab -> Some duplicateAlreadyInYnabText
    | Some e when not (isAwaitingDuplicateDecision e) -> Some duplicateNotAwaitingText
    | Some _ -> None

/// „Ist neu“ (ledger-r7h2w, ADR 0093 Punkt 4): schreibt `EntryConfirmedAsNewInBb` (Actor `UserInBb`)
/// und pusht die Buchung danach wie „Erneut senden“ (`EntryPush` mit ihrer `import_id`). Erfolg
/// schreibt `EntryLinkedToYnab`, ein Fehlschlag `EntryPushToYnabFailed`; kein Rollback (ADR 0021),
/// danach ist sie eine gewöhnliche Buchung nicht in YNAB. Abgelehnt ohne Ereignis und ohne Push,
/// wenn sie nicht wartet (`duplicateDecisionRefusal`). Unter der Schreib-Sperre, der Spiegel erst
/// nach der Freigabe. Ohne Push (`None`, kein YNAB-Ziel, ADR 0112 Punkt 3, banking-import-m7b3z) schreibt es nur
/// `EntryConfirmedAsNewInBb`, ohne Push, Fehlschlag und Spiegel-Auslöser, und liefert `WrittenInBbOnly`.
let confirmEntryIsNew
    (now: DateTime)
    (push: EntryPush option)
    (triggerMirror: unit -> unit)
    (entryId: EntryId)
    : Async<Result<PushToYnabWriteBack, string>> =
    async {
        let! result =
            WriteGuard.exclusive (
                async {
                    let! loaded = Ledger.Persistence.loadEntry entryId
                    match duplicateDecisionRefusal loaded with
                    | Some reason -> return Error reason
                    | None ->
                        do!
                            Ledger.Persistence.appendAndApply [
                                { EntryId = entryId; OccurredAt = now; Actor = UserInBb; Body = EntryConfirmedAsNewInBb }
                            ]
                        match push with
                        | None -> return Ok WrittenInBbOnly
                        | Some push ->
                            match! Ledger.Persistence.loadEntry entryId with
                            | None -> return Error "Buchung nicht gefunden"
                            | Some confirmed ->
                                let! outcome = pushEntryAndRecord now push confirmed
                                return Ok outcome
                }
            )
        if result = Ok PushToYnabSent then triggerMirror ()
        return result
    }

/// Das Payload des Verwerfens aus der Wartemarke: eine leere YNAB-Id des Treffers (der Abruf fand
/// ihn nicht wieder) wird `None`. Rein.
let discardedAsDuplicatePayloadOf (held: EntryHeldAsPossibleDuplicatePayload) : EntryDiscardedAsDuplicateInBbPayload =
    { MatchedYnabTransactionId =
        if String.IsNullOrWhiteSpace held.MatchYnabTransactionId then None
        else Some held.MatchYnabTransactionId
      MatchedEntryId = held.MatchEntryId }

/// „Ist doppelt, verwerfen“ (ledger-r7h2w, ADR 0093 Punkt 4): schreibt
/// `EntryDiscardedAsDuplicateInBb` (Actor `UserInBb`). Kein YNAB-Aufruf, sie war nie in YNAB; danach
/// zählt sie nirgends. Abgelehnt ohne Ereignis wie „Ist neu“. Unter der Schreib-Sperre.
let discardDuplicateEntry (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            let! loaded = Ledger.Persistence.loadEntry entryId
            match duplicateDecisionRefusal loaded, loaded |> Option.bind (fun e -> e.PossibleDuplicate) with
            | Some reason, _ -> return Error reason
            | None, None -> return Error duplicateNotAwaitingText
            | None, Some held ->
                do!
                    Ledger.Persistence.appendAndApply [
                        { EntryId = entryId
                          OccurredAt = now
                          Actor = UserInBb
                          Body = EntryDiscardedAsDuplicateInBb (discardedAsDuplicatePayloadOf held) }
                    ]
                return Ok ()
        }
    )

/// Rückgängig des Verwerfens (ledger-r7h2w, ADR 0093 Punkt 4): schreibt `EntryDiscardRevokedInBb`
/// (Actor `UserInBb`), die Buchung wartet wieder. Ohne Zeitgrenze (wie ADR 0091 Punkt 4), kein
/// YNAB-Aufruf. Nur für eine als doppelt verworfene Buchung. Unter der Schreib-Sperre.
let restoreDiscardedDuplicate (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when not (isDiscardedAsDuplicate entry) -> return Error duplicateNotDiscardedText
            | Some _ ->
                do!
                    Ledger.Persistence.appendAndApply [
                        { EntryId = entryId; OccurredAt = now; Actor = UserInBb; Body = EntryDiscardRevokedInBb }
                    ]
                return Ok ()
        }
    )

// ============================================
// Rückgängig des Ersetzens beim Abruf (ledger-xbgv2, ADR 0113 Nachtrag ledger-xbgv2)
// ============================================

/// Rückgängig, nachdem der Abruf mit dieser Buchung die Gegenbuchung eines Übertrags ersetzt hat (ledger-xbgv2, Actor
/// `UserInBb`): BBs Gegenbuchung lebt wieder und ist Partner der Partnerseite, die Buchung ist kein Übertrag mehr und
/// wartet als „doppelt?“ mit der Gegenbuchung als Treffer (`counterpartTakeoverRevokedEvents`, ein Anhängen). Nur solange
/// seit dem Ersetzen an der Buchung und an der Partnerseite nichts geändert wurde (`counterpartTakeoverUndo`); sonst
/// Ablehnung ohne Ereignis mit `counterpartTakeoverChangedText`. Kein YNAB-Aufruf: ersetzt wird nur ohne YNAB-Ziel. Unter
/// der Schreib-Sperre.
let revokeCounterpartTakeover (now: DateTime) (entryId: EntryId) : Async<Result<unit, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some _ ->
                let! recorded = Ledger.Persistence.loadEventsForEntry entryId
                let bodies = recorded |> List.map (fun r -> r.Event.Body)
                match counterpartTakeoverOf bodies with
                | None -> return Error counterpartTakeoverMissingText
                | Some takeover ->
                    let! partnerEvents = Ledger.Persistence.loadEventsForEntry takeover.PartnerEntryId
                    let! counterpart = Ledger.Persistence.loadEntry takeover.ReplacedCounterpartEntryId
                    let partnerLast = partnerEvents |> List.tryLast |> Option.map (fun r -> r.Event.Body)
                    match counterpartTakeoverUndo entryId bodies partnerLast counterpart with
                    | Error reason -> return Error reason
                    | Ok (p, counterpart) ->
                        do! Ledger.Persistence.appendAndApply (counterpartTakeoverRevokedEvents now entryId counterpart p.PartnerEntryId)
                        return Ok ()
        }
    )

// ============================================
// Import-Push: Kassenbuch zuerst, dann YNAB, dann Verknüpfung (ADR 0021, Teil 2)
// ============================================

/// Eine zu importierende Bank-Buchung, wie sie für den Kassenbuch-Schreibpfad vor
/// dem Push nötig ist: das vorbereitete YNAB-Request-Objekt (`Ynab.prepareTransactions`,
/// trägt TransactionId und ImportId) plus Herkunft, Rohdaten und Review-Spur, aus denen
/// `recordImportPush` die Ereignisfolge baut.
type ImportCandidate = {
    Prepared: Ynab.PreparedTransaction
    /// Woher die Buchung kommt (`FromComdirect reference` oder `FromIng`). Bestimmt das Entstehungs-Ereignis und den Actor
    /// (`importActorOf`) von Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag; die Ereignisse der
    /// Review-Schritte behalten ihren eigenen Actor (`Rule`, `UserInBb`, `OrderIdMatch`).
    Origin: ImportOrigin
    Date: DateTime
    Amount: Money
    /// Wie im tatsächlich gesendeten Request (`Prepared.Request.PayeeName`), also mit
    /// einem zu diesem Zeitpunkt schon aktiven Override.
    Payee: string option
    /// Der rohe, von der Bank gelieferte Payee (`BankTransaction.Payee`), unabhängig
    /// von jedem Override. Fallback in `recordImportPush`, wenn ein Review-Schritt
    /// keinen Override (mehr) trägt (ledger-jkb0f).
    RawPayee: string option
    Memo: string option
    ReviewSteps: ReviewStep list
    /// Gesetzt, wenn der Abruf die neue Buchung als unsicheres Duplikat zurückhält (ADR 0093
    /// Punkt 3): dann folgt der Entstehung `EntryHeldAsPossibleDuplicate` statt des Pushs.
    Hold: EntryHeldAsPossibleDuplicatePayload option
    /// Darf die neue Buchung ohne YNAB-Ziel eine offene Gegenbuchung im Konto ersetzen (ledger-xbgv2)? Der Abruf setzt es
    /// für jeden Umsatz ohne Wartemarke aus der Prüfung seiner Quelle (bei der ING „Bei der ING geändert?“); eine
    /// Wartemarke der Duplikatprüfung schließt es nicht aus, das Ersetzen geht ihr vor.
    MayReplaceCounterpart: bool
}

/// Wie eine einzelne Buchung aus einem Push-Versuch hervorgegangen ist.
type ImportPushOutcome =
    /// Kassenbuch geschrieben, an YNAB gesendet und über die Push-Antwort verknüpft.
    | Linked of EntryId * ynabTransactionId: string
    /// Kassenbuch geschrieben und gesendet, aber (noch) nicht verknüpft: Push
    /// fehlgeschlagen (mit `EntryPushToYnabFailed`), die Antwort war nicht auswertbar
    /// (ebenso), oder YNAB kannte die `import_id` schon (`duplicate_import_ids`, ohne
    /// Ereignis: angekommen, der Spiegel verknüpft, ledger-xqqnv). ADR 0021 Punkt 2, kein
    /// Rollback.
    | WrittenNotLinked of EntryId
    /// Ohne YNAB-Ziel (kein Push, ADR 0112 Punkt 3 und 8, banking-import-m7b3z): nur ins Kassenbuch geschrieben, nicht
    /// gesendet, kein Ereignis außer der Entstehung. Zählt als gebucht, nicht als „noch nicht in YNAB“.
    | BookedInBbOnly of EntryId
    /// Schon eine mit YNAB verknüpfte Buchung für diese ImportId (ADR 0021 Punkt 3):
    /// kein zweites Entstehen, diese Buchung wurde nicht erneut gesendet. Eine Buchung
    /// mit dieser ImportId, aber noch OHNE `ynab`-Verknüpfung (vorheriger Push-Versuch
    /// gescheitert, bevor verknüpft wurde) ist hier NICHT gemeint: die läuft als
    /// `Linked`/`WrittenNotLinked` über dieselbe Buchungs-Id erneut durch Senden und
    /// Verknüpfen (kein zweites Entstehen, aber ein erneuter Versand).
    | AlreadyImported of EntryId
    /// Das Kassenbuch-Schreiben ist gescheitert: nicht gesendet (Task-Notes, Schritt 7b).
    | LedgerWriteFailed of string
    /// Neu gebucht und als unsicheres Duplikat zurückgehalten, nicht gesendet (ADR 0093 Punkt 3).
    | HeldAsPossibleDuplicate of EntryId
    /// Ohne YNAB-Ziel neu gebucht als andere Seite eines Übertrags, an der Stelle der offenen Gegenbuchung, die BB beim
    /// Setzen angelegt hatte (ledger-xbgv2). Zählt als gebucht, nicht als „Vielleicht doppelt“.
    | ReplacedTransferCounterpart of EntryId
    /// Schon im Kassenbuch und wartend oder verworfen: kein Ereignis, nicht gesendet (ADR 0093
    /// Punkt 7, `knownImportDecision`). Ohne YNAB-Ziel auch eine schon gebuchte, nicht verknüpfte
    /// Buchung, die mit Ziel erneut ginge (banking-import-m7b3z).
    | SkippedKnownImport of EntryId

/// Ergebnis eines Import-Push-Versuchs: die Herkunft je Buchung, plus das rohe
/// Sende-Ergebnis (`None`, wenn nichts zu senden war). Der Aufrufer (`Server.Api`)
/// braucht `SendResult` zusätzlich zu `Outcomes`, um z. B. einen Netzwerkfehler oder
/// eine nicht auswertbare Antwort als eigenen API-Fehler zu melden, obwohl die
/// Kassenbuch-Buchungen unverändert stehen bleiben (ADR 0021 Punkt 2).
type ImportPushResult = {
    Outcomes: Map<TransactionId, ImportPushOutcome>
    SendResult: YnabResult<Ynab.TransactionCreateResult> option
}

/// Der Grund, wenn ein erneuter Abruf eine schon gebuchte Buchung nicht im Sammel-Push senden
/// kann: ein in BB gesetzter Übertrag braucht die Übertrags-Payee, die nur „Erneut senden“ kennt.
let importResendTransferReason =
    "Die Buchung ist ein Übertrag. Über „Erneut senden“ geht sie nach YNAB."

/// Der Request für eine schon gebuchte, noch nicht verknüpfte Bank-Buchung, die ein erneuter
/// Abruf wieder sendet (ADR 0093 Punkt 7): BBs Stand aus dem Kassenbuch (Datum, Betrag, Payee, Memo,
/// Kategorie oder Splits, Flag-Farbe wie `planEntryPush`), nicht die frisch klassifizierten Bankdaten.
/// Konto und `import_id` bleiben die des vorbereiteten Requests. Ein in BB gesetzter Übertrag, auch als
/// Split-Zeile, ist `importResendTransferReason`. Rein.
let importResendRequest (request: Ynab.YnabTransactionRequest) (entry: Entry) : Result<Ynab.YnabTransactionRequest, string> =
    let fromLedger =
        { request with
            Date = entry.Date.ToString("yyyy-MM-dd")
            Amount = int (entry.Amount.Amount * 1000m)
            PayeeName = entry.Payee |> Option.defaultValue ""
            Memo = entry.Memo |> Option.defaultValue ""
            CategoryId = None
            Subtransactions = None
            FlagColor = pushFlagColorOf entry }
    match entry.Splits with
    | splits when splits.Length >= 2 ->
        match Ynab.resolveSplits Map.empty splits with
        | Ok subtransactions -> Ok { fromLedger with Subtransactions = Some subtransactions }
        | Error _ -> Error importResendTransferReason
    | _ ->
        match entry.Category, entry.TransferAccountId with
        | Some category, _ ->
            let (YnabCategoryId categoryId) = category.CategoryId
            Ok { fromLedger with CategoryId = Some (categoryId.ToString()) }
        | None, Some _ -> Error importResendTransferReason
        | None, None -> Ok fromLedger

/// Was das Schreiben je Kandidat ergab: nicht zu senden (mit Ausgang), zu senden oder gescheitert.
type private ImportWrite =
    | NotToSend of ImportPushOutcome
    /// Geschrieben oder wiedergefunden; `Some entry` bei einer schon gebuchten Buchung, die erneut
    /// geht (ihr Request kommt dann aus dem Kassenbuch, `importResendRequest`).
    | ToSend of EntryId * Entry option
    | WriteFailed of string

/// Schreibt `events` und meldet eine Ausnahme als `false` mit Log-Zeile, statt sie zu werfen: eine
/// Buchung, deren Verknüpfung scheitert, nimmt den übrigen Buchungen des Abrufs ihren Ausgang nicht.
let private appendSafely (what: string) (events: LedgerEvent list) : Async<bool> =
    async {
        try
            do! Ledger.Persistence.appendAndApply events
            return true
        with ex ->
            eprintfn "Import-Push: %s nicht geschrieben: %s" what ex.Message
            return false
    }

/// Die offenen Gegenbuchungen, die neue Umsätze ohne YNAB-Ziel ersetzen (ledger-xbgv2, `assignCounterpartTakeovers`):
/// je `import_id` die Gegenbuchung, ihre Partnerseite und der Name des Kontos der Partnerseite. Fehlt dieses Konto im
/// Kassenbuch, ersetzt der Umsatz nicht und läuft durch die Duplikatprüfung. Mit YNAB-Ziel (`withoutTarget = false`) oder
/// ohne Kandidaten leer, ohne Abfrage.
let private counterpartTakeoversOf
    (withoutTarget: bool)
    (accountId: LedgerAccountId)
    (candidates: ImportCandidate list)
    : Async<Map<string, Entry * Entry * string>> =
    async {
        if not withoutTarget || candidates.IsEmpty then
            return Map.empty
        else
            let! counterparts = Ledger.Persistence.loadCounterpartCandidates accountId
            if counterparts |> List.exists isOpenCounterpart |> not then
                return Map.empty
            else
                let! accounts = Ledger.Persistence.loadAccounts ()
                let imports =
                    candidates
                    |> List.map (fun c -> { Key = c.Prepared.ImportId; AccountId = accountId; Amount = c.Amount; Date = c.Date })
                return
                    assignCounterpartTakeovers counterparts imports
                    |> Map.toList
                    |> List.choose (fun (key, (counterpart, partner)) ->
                        ledgerAccountNameIn accounts partner.AccountId
                        |> Option.map (fun name -> key, (counterpart, partner, name)))
                    |> Map.ofList
    }

/// Kassenbuch zuerst, dann Push, dann Verknüpfung (ADR 0021), für den Import-Push
/// einer Bank. Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag tragen den Actor der Herkunft
/// (`importActorOf`), die Ereignisse der Review-Schritte ihren eigenen. `push` postet genau die übergebene, vorbereitete Liste
/// (`Ynab.sendPrepared`) und ist injiziert, damit der Ablauf ohne Netz testbar ist
/// (Muster wie `addCashExpense`/`MirrorFetchers`).
///
/// Je Buchung: existiert schon eine Buchung mit ihrer ImportId, entscheidet
/// `knownImportDecision` (ADR 0093 Punkt 7): wartend oder verworfen nie senden
/// (`SkippedKnownImport`), verknüpft nicht (`AlreadyImported`), sonst erneut senden, mit
/// BBs Stand aus dem Kassenbuch (`importResendRequest`). Existiert noch keine Buchung,
/// schreibt `appendAndApply` die Ereignisfolge aus `recordImportPush`. Gesendet wird nur,
/// was geschrieben (oder wiedergefunden) wurde (Task-Notes, Schritt 8). Den Ausgang je
/// Buchung ordnet `batchPushArrival` ein: eine angelegte Buchung wird mit `EntryLinkedToYnab`
/// verknüpft; eine `import_id` in `duplicate_import_ids` heißt angekommen (ein früherer
/// Versand kam an, nur die Antwort nicht, ledger-xqqnv) und schreibt kein Ereignis; ein
/// Push-Fehler, eine nicht angelegte Buchung oder eine nicht auswertbare Antwort schreiben
/// `EntryPushToYnabFailed` mit Grund. Unverknüpfte Buchungen bleiben stehen (kein Rollback). Scheitert das
/// Schreiben einer Verknüpfung, bleibt diese eine Buchung `WrittenNotLinked` (der Spiegel
/// verknüpft sie über die `import_id`), die übrigen behalten ihren Ausgang.
///
/// Schreiben, Push und Verknüpfung laufen unter der Schreib-Sperre (`WriteGuard`, wie
/// `addCashExpense`): ein Spiegel-Lauf zwischen Push und `EntryLinkedToYnab` hängte sonst die
/// Verknüpfung über die `import_id` an, und das Verknüpfen hier scheiterte an der schon
/// bestehenden (Review-Fund zu banking-import-d0fey).
///
/// `triggerMirror` stößt den Spiegel an (ADR 0014 Punkt 2), wenn mindestens eine gesendete
/// Buchung ankam (verknüpft oder angekommen ohne Id), erst nach der Freigabe der Sperre (der
/// Lauf nimmt dieselbe). Ohne Sendung (nichts Neues, alles schon `AlreadyImported`) oder wenn
/// keine Buchung ankam (Sende-Fehler, nicht angelegt, nicht auswertbar) bleibt der Auslöser
/// aus: der nächste Spiegel-Lauf (Frische-Kriterium oder ein erneuter Push) holt das nach.
///
/// Ohne Push (`None`, kein YNAB-Ziel, ADR 0112 Punkt 3 und 8, banking-import-m7b3z) schreibt der Befehl neue
/// Buchungen samt Wartemarke wie oben, sendet nichts, schreibt kein `EntryPushToYnabFailed` und löst den Spiegel
/// nicht aus. Eine neue Buchung ist `BookedInBbOnly`, eine schon gebuchte, nicht verknüpfte `SkippedKnownImport`.
let pushBankImports
    (now: DateTime)
    (push: (Ynab.PreparedTransaction list -> Async<YnabResult<Ynab.TransactionCreateResult>>) option)
    (triggerMirror: unit -> unit)
    (accountId: LedgerAccountId)
    (candidates: ImportCandidate list)
    : Async<ImportPushResult> =
    async {
        let! result =
            WriteGuard.exclusive (
                async {
                    // Kategorie-Namen-Resolver (ledger-jkb0f): einmal vorab geladen (Muster wie
                    // `loadCategoryGroups`, ADR 0039), damit `recordImportPush` einen frischeren
                    // Namen liefern kann als der Review-Schritt selbst kennt, ohne je Buchung
                    // erneut nachzuschlagen.
                    let! categoryNames = Ledger.Persistence.loadCategoryNames ()
                    let resolveCategoryName (YnabCategoryId id) = Map.tryFind id categoryNames

                    // Dieselbe ImportId zweimal in einem Aufruf entstünde sonst zweimal.
                    let candidates = candidates |> List.distinctBy (fun c -> c.Prepared.ImportId)

                    // Die schon gebuchten Buchungen gebündelt, nicht je Kandidat (Review-Fund, N+1).
                    let! knownIds =
                        Ledger.Persistence.findEntriesByLinks ImportIdSystem (candidates |> List.map (fun c -> c.Prepared.ImportId))
                    let! knownEntries = Ledger.Persistence.loadEntries (knownIds |> Map.toList |> List.map snd)

                    // Ohne YNAB-Ziel ersetzt ein neuer Umsatz die offene Gegenbuchung eines Übertrags im Konto (ledger-xbgv2),
                    // unter derselben Sperre wie das Schreiben: kein Befehl ändert die Gegenbuchung dazwischen.
                    let! takeovers =
                        counterpartTakeoversOf
                            (push.IsNone)
                            accountId
                            (candidates |> List.filter (fun c -> c.MayReplaceCounterpart && not (knownIds.ContainsKey c.Prepared.ImportId)))

                    let! writeResults =
                        candidates
                        |> List.map (fun candidate ->
                            async {
                                let prepared = candidate.Prepared

                                match Map.tryFind prepared.ImportId knownIds with
                                | Some entryId ->
                                    // Schon eine Buchung für diese ImportId (ADR 0021 Punkt 3): kein
                                    // zweites Entstehen. Ob sie erneut gesendet wird, entscheidet
                                    // `knownImportDecision` (ADR 0093 Punkt 7): wartend oder verworfen nie,
                                    // verknüpft nicht, sonst ja (ein vorheriger Versuch scheiterte vor der
                                    // Verknüpfung, ohne zweiten Versand erreichte die Buchung YNAB nie).
                                    match Map.tryFind entryId knownEntries with
                                    | Some entry ->
                                        match knownImportDecision entry with
                                        | SkipKnownImport -> return candidate, NotToSend (SkippedKnownImport entryId)
                                        | AlreadyLinkedImport -> return candidate, NotToSend (AlreadyImported entryId)
                                        | SendImportAgain -> return candidate, ToSend (entryId, Some entry)
                                    | None -> return candidate, WriteFailed "Buchung zur ImportId nicht lesbar"
                                | None ->
                                    let entryId = newEntryId ()
                                    let takeover = Map.tryFind prepared.ImportId takeovers
                                    let creation =
                                        recordImportPush resolveCategoryName {
                                            EntryId = entryId
                                            AccountId = accountId
                                            ImportId = prepared.ImportId
                                            Origin = candidate.Origin
                                            Date = candidate.Date
                                            Amount = candidate.Amount
                                            // Als andere Seite eines Übertrags (ledger-xbgv2) der Payee der Bank ohne
                                            // Regel-Override, und keine Regel: ein Übertrag hat keine Kategorie.
                                            Payee =
                                                match takeover with
                                                | Some _ -> Some (Server.PayeeFormatting.resolvePayeeName None candidate.RawPayee)
                                                | None -> candidate.Payee
                                            RawPayee = candidate.RawPayee
                                            Memo = candidate.Memo
                                            PushedAt = now
                                            ReviewSteps = if takeover.IsSome then [] else candidate.ReviewSteps
                                            // Kein Flag beim Import: "Lena fragen" geht im Kassenbuch (ADR 0093).
                                            LenaFlagColor = None
                                        }
                                    let hold =
                                        match takeover with
                                        | Some (counterpart, partner, partnerAccountName) ->
                                            counterpartTakeoverEvents
                                                now (importActorOf candidate.Origin) entryId counterpart partner partnerAccountName
                                        | None ->
                                            candidate.Hold
                                            |> Option.map (fun payload ->
                                                { EntryId = entryId
                                                  OccurredAt = now
                                                  Actor = importActorOf candidate.Origin
                                                  Body = EntryHeldAsPossibleDuplicate payload })
                                            |> Option.toList

                                    try
                                        do! Ledger.Persistence.appendAndApply (creation @ hold)
                                        if takeover.IsSome then
                                            return candidate, NotToSend (ReplacedTransferCounterpart entryId)
                                        elif candidate.Hold.IsSome then
                                            return candidate, NotToSend (HeldAsPossibleDuplicate entryId)
                                        else
                                            return candidate, ToSend (entryId, None)
                                    with ex ->
                                        return candidate, WriteFailed ex.Message
                            })
                        |> Async.Sequential

                    // Ohne YNAB-Ziel geht nichts hinaus: neu Geschriebenes steht nur in BB, eine schon gebuchte
                    // Buchung bleibt ohne Ereignis, wie sie ist.
                    let writeResults =
                        match push with
                        | Some _ -> writeResults
                        | None ->
                            writeResults
                            |> Array.map (function
                                | candidate, ToSend (entryId, None) -> candidate, NotToSend (BookedInBbOnly entryId)
                                | candidate, ToSend (entryId, Some _) -> candidate, NotToSend (SkippedKnownImport entryId)
                                | other -> other)

                    let pushFailed actor entryId reason =
                        { EntryId = entryId
                          OccurredAt = now
                          Actor = actor
                          Body = EntryPushToYnabFailed { Reason = reason } }

                    // Der Request je zu sendender Buchung; eine erneut gesendete trägt BBs Stand.
                    let toSend, unsendable =
                        writeResults
                        |> Array.choose (function
                            | candidate, ToSend (entryId, known) ->
                                let request =
                                    match known with
                                    | Some entry -> importResendRequest candidate.Prepared.Request entry
                                    | None -> Ok candidate.Prepared.Request
                                Some (candidate.Prepared, (entryId, importActorOf candidate.Origin), request)
                            | _ -> None)
                        |> Array.toList
                        |> List.partition (fun (_, _, request) -> Result.isOk request)
                    let toSend =
                        toSend
                        |> List.choose (fun (prepared, written, request) ->
                            match request with
                            | Ok request -> Some ({ prepared with Request = request }, written)
                            | Error _ -> None)

                    let! unsendableOutcomes =
                        unsendable
                        |> List.map (fun (prepared, (entryId, actor), request) ->
                            async {
                                let reason = match request with Error reason -> reason | Ok _ -> ""
                                let! _ = appendSafely "Fehlschlag" [ pushFailed actor entryId reason ]
                                return prepared.TransactionId, WrittenNotLinked entryId
                            })
                        |> Async.Sequential

                    let! sendResultOpt =
                        match push with
                        | Some push when not toSend.IsEmpty -> async { let! r = push (toSend |> List.map fst) in return Some r }
                        | _ -> async.Return None
                    let sendResult = sendResultOpt |> Option.defaultValue (Ok Ynab.emptyCreateResult)

                    // Je gesendeter Buchung derselbe Ausgang wie beim Einzel-Post (`batchPushArrival`):
                    // verknüpft schreibt `EntryLinkedToYnab`, angekommen ohne Id (`import_id` schon in
                    // YNAB) nichts, gescheitert `EntryPushToYnabFailed` mit Grund (ADR 0021 Punkt 2,
                    // kein Rollback, ledger-rynk5).
                    let! sentOutcomes =
                        toSend
                        |> List.map (fun (prepared, (entryId, actor)) ->
                            async {
                                let txId = prepared.TransactionId
                                let arrival = batchPushArrival prepared sendResult
                                let event =
                                    arrivalEvent arrival
                                    |> Option.map (fun body -> { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body })
                                match arrival, event with
                                | ArrivedLinked ynabId, Some linked ->
                                    match! appendSafely "Verknüpfung" [ linked ] with
                                    | true -> return arrival, (txId, Linked (entryId, ynabId))
                                    | false -> return arrival, (txId, WrittenNotLinked entryId)
                                | _, Some failed ->
                                    let! _ = appendSafely "Fehlschlag" [ failed ]
                                    return arrival, (txId, WrittenNotLinked entryId)
                                | _, None -> return arrival, (txId, WrittenNotLinked entryId)
                            })
                        |> Async.Sequential
                    let anyArrived = sentOutcomes |> Array.exists (fst >> arrivalTriggersMirror)
                    let sentOutcomes = sentOutcomes |> Array.map snd

                    let outcomeMap =
                        [
                            yield!
                                writeResults
                                |> Array.choose (function
                                    | candidate, NotToSend outcome -> Some (candidate.Prepared.TransactionId, outcome)
                                    | candidate, WriteFailed msg -> Some (candidate.Prepared.TransactionId, LedgerWriteFailed msg)
                                    | _, ToSend _ -> None)
                            yield! unsendableOutcomes
                            yield! sentOutcomes
                        ]
                        |> Map.ofList

                    return { Outcomes = outcomeMap; SendResult = sendResultOpt }, anyArrived
                }
            )

        // Nach dem Push (ADR 0014 Punkt 2) und nach der Freigabe der Sperre: nur wenn
        // mindestens eine Buchung ankam (verknüpft oder mit schon bekannter `import_id`), nicht
        // bei einem leeren Versuch, einem Sende-Fehler oder einer nicht auswertbaren Antwort.
        let result, anyArrived = result
        if anyArrived then triggerMirror ()

        return result
    }

/// Fasst die `LedgerWriteFailed`-Fälle aus einem Push-Ergebnis zusammen: Anzahl und eine
/// zusammengefasste Fehlermeldung. `None`, wenn keine Buchung gescheitert ist. Pure,
/// extrahiert damit `Server.Api.importToYnab` das Sichtbarmachen eines gescheiterten
/// Kassenbuch-Schreibens (Session nicht abschließen, Fehler melden statt still
/// schlucken) ohne HTTP testen kann (Verifier-Fund, Iteration 3).
let summarizeLedgerWriteFailures (result: ImportPushResult) : (int * string) option =
    let failures =
        result.Outcomes
        |> Map.toList
        |> List.choose (fun (_, outcome) -> match outcome with LedgerWriteFailed msg -> Some msg | _ -> None)
    if failures.IsEmpty then None else Some (failures.Length, String.concat "; " failures)

/// Die schon gebuchten Importe unter diesen ImportIds, über die `import_id`-Verknüpfung ohne Konto, und was
/// ein erneuter Abruf mit ihnen tut (ADR 0093 Punkt 7, `knownImportDecision`). Eine ImportId ohne Buchung
/// fehlt in der Map. Die ImportIds bildet das Schema der Quelle (`ImportScheme.ImportIdOf`).
let knownImports (importIds: string list) : Async<Map<string, KnownImportDecision>> =
    async {
        let! found = Ledger.Persistence.findEntriesByLinks ImportIdSystem importIds
        let! entries = Ledger.Persistence.loadEntries (found |> Map.toList |> List.map snd)
        return
            found
            |> Map.toList
            |> List.choose (fun (importId, entryId) ->
                Map.tryFind entryId entries |> Option.map (fun e -> importId, knownImportDecision e))
            |> Map.ofList
    }

/// Die Buchungen im Kassenbuch zu YNAB-Ids, soweit BB sie über die `ynab`-Verknüpfung kennt.
let entriesOfYnabTransactions (ynabTransactionIds: string list) : Async<Map<string, EntryId>> =
    Ledger.Persistence.findEntriesByLinks YnabSystem ynabTransactionIds

/// Die Abrufe des Spiegel-Laufs gegen den echten YNAB-Client und die Standard-Verbindung. Die einzige Stelle in ledger,
/// die budgeting nennt: der Rückruf schließt BBs Kategorienliste an (Schattenvergleich und Upsert, budgeting-c4t7k).
/// Sie bleibt hier, weil `mirrorYnabBudget` und `triggerMirrorInBackground` in ledger diese Abrufe bauen.
let liveMirrorFetchers (token: string) (budgetId: YnabBudgetId) : MirrorFetchers = {
    FetchAccounts = fun knowledge -> Server.YnabClient.getAccountsDelta token budgetId knowledge
    FetchTransactions = fun knowledge -> Server.YnabClient.getTransactionsDelta token budgetId knowledge
    FetchCategories = fun () -> Server.YnabClient.getMirroredCategories token budgetId
    PrepareCategoryMirror = Server.Budgeting.CategoryList.prepareMirrorWith Server.Budgeting.CategoryList.livePort
    CompareAccounts = compareAccountsInShadow liveAccountShadowPort
}

/// Der Lauf ohne Settings und Netz (ynab-sync-t62zr): das YNAB-Ziel aus `YnabTarget.resolveWith`, mit Ziel `run`
/// (der Lauf samt Einzel-Flug-Schutz), ohne Ziel der Grund als Ergebnis, ohne YNAB-Aufruf und ohne Lauf-Status. Läuft BB
/// ohne YNAB, ist der Grund „BB läuft ohne YNAB.“.
let mirrorYnabBudgetWith
    (setting: string -> Async<string option>)
    (run: Server.YnabTarget.YnabTarget -> Async<Result<MirrorRunSummary, string>>)
    : Async<Result<MirrorRunSummary, string>> =
    async {
        match! Server.YnabTarget.resolveWith setting with
        | Ok target -> return! run target
        | Error Server.YnabTarget.NoTarget.TokenMissing -> return Error "Kein YNAB-Token hinterlegt"
        | Error Server.YnabTarget.NoTarget.BudgetMissing -> return Error "Kein Standard-Budget gewählt"
        | Error Server.YnabTarget.NoTarget.WithoutYnab -> return Error Server.YnabTarget.WithoutYnabText
    }

/// Verdrahtet den Lauf mit dem echten YNAB-Client und den gespeicherten Einstellungen.
/// Die eine Stelle, durch die alle drei Auslöser aus ADR 0014 laufen: der manuelle
/// Knopf ("Jetzt spiegeln"), das Frische-Kriterium (Seitenaufruf/Vordergrund, über
/// denselben Endpunkt vom Client angestoßen) und der Lauf nach Push
/// (`triggerMirrorInBackground`). Der Einzel-Flug-Schutz (`runMirrorGuarded`) sorgt
/// dafür, dass zwei gleichzeitige Auslöser nur einen YNAB-Abruf auslösen.
let mirrorYnabBudget () : Async<Result<MirrorRunSummary, string>> =
    mirrorYnabBudgetWith Core.Settings.getSetting (fun target ->
        runMirrorGuarded DateTime.UtcNow (liveMirrorFetchers target.Token target.Budget) target.Budget)

/// Der Async-Rumpf von `triggerMirrorInBackground`, mit `run` injiziert: testbar ohne
/// echten Spiegel-Lauf und ohne `Async.Start`, sodass ein Test synchron auf das Ergebnis
/// warten kann. Fängt jede Ausnahme aus `run` ab, einschließlich einer, die schon vor
/// `runMirror`s eigenem try geworfen wird (z. B. `Core.Settings.getSetting`) oder aus
/// einem fehlgeschlagenen Task im Einzel-Flug-Schutz kommt: `Async.Start` lässt
/// Ausnahmen sonst unbehandelt auf dem Thread-Pool landen und kann den Prozess
/// mitreißen (Verifier-Fund Iteration 1). Best effort wird der Fehler zusätzlich als
/// Lauf-Status gespeichert (ADR 0014: Fehler sichtbar, nicht verschluckt); scheitert
/// auch das (z. B. weil die Datenbank selbst der Grund war), bleibt wenigstens die
/// Log-Ausgabe.
let runMirrorInBackground (run: unit -> Async<Result<MirrorRunSummary, string>>) : Async<unit> =
    async {
        try
            let! _ = run ()
            return ()
        with ex ->
            printfn "Spiegel-Lauf im Hintergrund fehlgeschlagen: %s" ex.Message
            try
                do! saveLastMirrorRun { RanAt = DateTime.UtcNow; Outcome = MirrorRunFailed ex.Message }
            with _ -> ()
    }

/// Stößt `mirrorYnabBudget` im Hintergrund an, ohne auf sein Ende zu warten: der
/// Aufrufer (die Push-Antwort an Roman) soll nicht auf einen weiteren YNAB-Roundtrip
/// warten (ADR 0014, "Roman wartet nie auf den Spiegel"). Der Einzel-Flug-Schutz in
/// `mirrorYnabBudget` sorgt dafür, dass ein gleichzeitiger zweiter Auslöser (z. B.
/// ein Seitenaufruf kurz danach) denselben Lauf teilt statt einen zweiten anzustoßen.
let triggerMirrorInBackground () : unit =
    Async.Start (runMirrorInBackground mirrorYnabBudget)

// ============================================
// Prüfvermerk setzen und nach YNAB zurückschreiben (ADR 0050, ledger-r777c)
// ============================================

/// Der Push des Prüfvermerks, injiziert wie `push` bei `addCashExpense`: bekommt die
/// YNAB-Transaction-Id, `approved` und `cleared` (nur wenn geändert, nie `reconciled`).
/// Der Aufrufer (`Server.Api`) bindet Token und Budget ein
/// (`Ynab.updateReviewMark`).
type ReviewMarkPush = string -> bool -> Ynab.ReviewMarkCleared option -> Async<YnabResult<unit>>

let private toReviewClearedState (c: ClearedState) : ReviewClearedState =
    match c with
    | Uncleared -> ReviewUncleared
    | Cleared -> ReviewCleared
    | Reconciled -> ReviewReconciled

let private fromReviewClearedState (c: ReviewClearedState) : ClearedState =
    match c with
    | ReviewUncleared -> Uncleared
    | ReviewCleared -> Cleared
    | ReviewReconciled -> Reconciled

let private toReviewMarkState (approved: bool, cleared: ClearedState) : ReviewMarkState =
    { IsApproved = approved; ClearedState = toReviewClearedState cleared }

/// Der Grund, wenn die Buchung noch keine YNAB-Verknüpfung hat (ADR 0050, Punkt 12).
let reviewMarkNotLinkedReason = "noch nicht in YNAB verknüpft"

/// Der `cleared`-Wert für den Push: nur, wenn er sich ändert, und nie `reconciled`
/// (ADR 0050, Punkt 6).
let private clearedForPush (oldCleared: ClearedState) (newCleared: ClearedState) : Ynab.ReviewMarkCleared option =
    if oldCleared = newCleared then None
    else
        match newCleared with
        | Cleared -> Some Ynab.SendCleared
        | Uncleared -> Some Ynab.SendUncleared
        | Reconciled -> None

/// Die aktuelle YNAB-Id aus den Verknüpfungen einer Buchung: die YNAB-Verknüpfung, die
/// nicht als abgelöst festgehalten ist (ADR 0058, Punkt 5). Nach einem Ersatz zeigen zwei
/// YNAB-Verknüpfungen auf die Buchung, nur die neue gilt. Rein.
let currentYnabTransactionId (links: EntryLink list) : string option =
    let superseded =
        links |> List.filter (fun l -> l.System = YnabSupersededSystem) |> List.map (fun l -> l.Value) |> Set.ofList
    links
    |> List.tryPick (fun l ->
        if l.System = YnabSystem && not (Set.contains l.Value superseded) then Some l.Value else None)

let private tryYnabTransactionId (entryId: EntryId) : Async<string option> =
    async {
        let! links = Ledger.Persistence.linksForEntry entryId
        return currentYnabTransactionId links
    }

/// Die gültige YNAB-Id je Buchung aus den einmal geladenen Verknüpfungen einer Auswahl
/// (ledger-r8h19, kein N+1 in den Sammelbefehlen).
let private ynabTransactionIdIn (links: Map<EntryId, EntryLink list>) (entryId: EntryId) : string option =
    links |> Map.tryFind entryId |> Option.defaultValue [] |> currentYnabTransactionId

let private reviewMarkEvent (entryId: EntryId) (now: DateTime) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = now; Actor = actor; Body = body }

/// Schickt den Prüfvermerk und schreibt bei einem Fehlschlag das Ereignis. Liefert das
/// Ergebnis des Zurückschreibens. Bei Erfolg schreibt diese Funktion kein Ereignis
/// (ADR 0050, Punkt 5), das tut nur das erneute Senden (`retryReviewMarkWriteBack`).
let private sendReviewMark
    (now: DateTime)
    (push: ReviewMarkPush option)
    (entryId: EntryId)
    (approved: bool)
    (cleared: Ynab.ReviewMarkCleared option)
    : Async<ReviewMarkWriteBack> =
    async {
        let fail (reason: string) =
            async {
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent entryId now UserInBb (EntryReviewMarkWriteBackFailed { Reason = reason })
                    ]
                return ReviewMarkSendFailed reason
            }

        // Ohne YNAB-Ziel schreibt nur BB (ADR 0112 Punkt 3): vor der Verknüpfung geprüft, sonst entstünde
        // der Fehlschlag „nicht verknüpft“.
        match push with
        | None -> return ReviewMarkNotSent
        | Some push ->
            match! tryYnabTransactionId entryId with
            | None -> return! fail reviewMarkNotLinkedReason
            | Some ynabTransactionId ->
                match! push ynabTransactionId approved cleared with
                | Ok () -> return ReviewMarkSent
                | Error err -> return! fail (ynabErrorText err)
    }

/// Gemeinsamer Ablauf für `setReviewMark` und `restoreReviewMark`: lädt die Buchung,
/// lehnt gelöschte ab, bestimmt den Zielzustand (`resolveTarget`), schreibt bei einer
/// Änderung zuerst `EntryReviewMarkChangedInBb` und ruft danach den Push (ADR 0050,
/// Punkt 3 bis 5, 12). Ziel gleich Ist: kein Ereignis, kein Push, `ReviewMarkUnchanged`.
/// Läuft unter der Schreib-Sperre (`WriteGuard`, ledger-kfd5m): ein Lauf zwischen Ereignis
/// und PATCH sähe das alte `approved` in YNAB als Änderung und drehte den Haken zurück.
let private changeReviewMark
    (now: DateTime)
    (push: ReviewMarkPush option)
    (entryId: EntryId)
    (resolveTarget: Entry -> bool * ClearedState)
    : Async<Result<ReviewMarkOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry ->
                let previous = reviewMarkOf entry
                let newApproved, newCleared = resolveTarget entry
                let oldApproved, oldCleared = previous

                if newApproved = oldApproved && newCleared = oldCleared then
                    return
                        Ok {
                            Previous = toReviewMarkState previous
                            Change = ReviewMarkUnchanged
                            WriteBack = ReviewMarkNotSent
                        }
                else
                    do!
                        Ledger.Persistence.appendAndApply [
                            reviewMarkEvent entryId now UserInBb (
                                EntryReviewMarkChangedInBb {
                                    OldApproved = oldApproved
                                    NewApproved = newApproved
                                    OldCleared = oldCleared
                                    NewCleared = newCleared
                                }
                            )
                        ]

                    let! writeBack = sendReviewMark now push entryId newApproved (clearedForPush oldCleared newCleared)

                    return
                        Ok {
                            Previous = toReviewMarkState previous
                            Change = ReviewMarkChanged
                            WriteBack = writeBack
                        }
        }
    )

/// "Geprüft" / "Ungeprüft" (ADR 0050). Kassenbuch zuerst, dann der Push; kein Rollback.
let setReviewMark
    (now: DateTime)
    (push: ReviewMarkPush option)
    (entryId: EntryId)
    (target: ReviewMarkTarget)
    : Async<Result<ReviewMarkOutcome, string>> =
    changeReviewMark now push entryId (reviewMarkTarget target)

/// "Rückgängig": stellt `approved` und `cleared` des Vorzustands her. Fasst `Reconciled`
/// nie an (ADR 0050, Punkt 2 und 10).
let restoreReviewMark
    (now: DateTime)
    (push: ReviewMarkPush option)
    (entryId: EntryId)
    (previous: ReviewMarkState)
    : Async<Result<ReviewMarkOutcome, string>> =
    let previousState = previous.IsApproved, fromReviewClearedState previous.ClearedState
    changeReviewMark now push entryId (reviewMarkRestoreTarget previousState)

/// "Erneut senden" am Hinweis "Prüfvermerk nicht in YNAB" (ADR 0050, Punkt 9): sendet
/// den aktuellen Stand. Erfolg schreibt `EntryReviewMarkWrittenBackToYnab` (Actor
/// `UserInBb`), ein erneuter Fehlschlag ersetzt den Grund. Ohne offenen Fehlschlag tut
/// der Befehl nichts. Läuft unter der Schreib-Sperre (`WriteGuard`, ledger-kfd5m).
let retryReviewMarkWriteBack
    (now: DateTime)
    (push: ReviewMarkPush option)
    (entryId: EntryId)
    : Async<Result<ReviewMarkWriteBack, string>> =
    WriteGuard.exclusive (
        async {
            let! loaded = Ledger.Persistence.loadEntry entryId
            match loaded, push with
            | None, _ -> return Error "Buchung nicht gefunden"
            | Some entry, _ when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal), _ -> return! refuseRemoved removal
            | Some entry, _ when entry.ReviewMarkWriteBackFailure.IsNone -> return Ok ReviewMarkNotSent
            // Ohne YNAB-Ziel (ADR 0112 Punkt 3): kein Aufruf, kein Ereignis, der alte Fehlschlag bleibt stehen.
            | Some _, None -> return Ok ReviewMarkNotSent
            | Some entry, Some push ->
                // Der Ist-Stand geht hinaus; `cleared` nur, wenn er nicht Reconciled ist.
                let cleared =
                    match entry.Cleared with
                    | Cleared -> Some Ynab.SendCleared
                    | Uncleared -> Some Ynab.SendUncleared
                    | Reconciled -> None

                match! tryYnabTransactionId entryId with
                | None ->
                    do!
                        Ledger.Persistence.appendAndApply [
                            reviewMarkEvent entryId now UserInBb (
                                EntryReviewMarkWriteBackFailed { Reason = reviewMarkNotLinkedReason }
                            )
                        ]
                    return Ok (ReviewMarkSendFailed reviewMarkNotLinkedReason)
                | Some ynabTransactionId ->
                    match! push ynabTransactionId entry.Approved cleared with
                    | Ok () ->
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb EntryReviewMarkWrittenBackToYnab
                            ]
                        return Ok ReviewMarkSent
                    | Error err ->
                        let reason = ynabErrorText err
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb (EntryReviewMarkWriteBackFailed { Reason = reason })
                            ]
                        return Ok (ReviewMarkSendFailed reason)
        }
    )

// ============================================
// Prüfvermerk für eine ganze Auswahl, ein Sammel-PATCH (ledger-nhwrt)
// ============================================

/// Der Sammel-Push des Prüfvermerks, injiziert wie `ReviewMarkPush`: bekommt je geänderter
/// Buchung YNAB-Id, `approved` und `cleared` (nur wenn geändert, nie `reconciled`) und
/// liefert die Ids, die YNAB nicht als gespeichert nennt. Ein `Error` trifft den ganzen
/// Stapel (`Ynab.updateReviewMarkBatch`).
type ReviewMarkBatchPush = Ynab.ReviewMarkBatchItem list -> Async<YnabResult<string list>>

/// Der Grund für eine Buchung, die YNAB in der Antwort des Sammel-PATCH nicht nennt.
let reviewMarkNotSavedReason = "YNAB hat die Buchung im Sammelaufruf nicht gespeichert"

/// Löst die Auswahl des Clients in Buchungs-Ids auf. `BatchPicked`: genau diese Ids.
/// `BatchAllExcept`: der Treffer der Seitenanfrage (alle Seiten, derselbe Filter wie
/// `getLedgerEntriesPage`) ohne die Ausnahmen, auch die Buchungen, die der Client nie
/// geladen hat.
let resolveReviewMarkBatchSelection (selection: ReviewMarkBatchSelection) : Async<EntryId list> =
    async {
        match selection with
        | BatchPicked ids -> return ids |> List.distinct |> List.map EntryId
        | BatchAllExcept (query, excluded) ->
            let accountId = query.AccountId |> Option.map LedgerAccountId
            let filter = Ledger.Persistence.entryFilterOfPageQuery query
            // Das `Sort` der Anfrage wird nicht gelesen (ADR 0051 Punkt 3): die aufgelöste Menge
            // hat keine Reihenfolge, und der teure F#-Pfad bleibt aus dem Stapel-Befehl heraus.
            let! entries = Ledger.Persistence.loadEntriesPage accountId 0 Int32.MaxValue filter LedgerSort.defaultSort
            let excludedSet = Set.ofList excluded
            return
                entries
                |> List.map (fun e -> e.Id)
                |> List.filter (fun (EntryId id) -> not (excludedSet.Contains id))
    }

type private BatchCandidate = {
    EntryId: EntryId
    Previous: bool * ClearedState
    Target: bool * ClearedState
    YnabTransactionId: string option
}

/// Gemeinsamer Ablauf für `setReviewMarkBatch` und `restoreReviewMarkBatch`: prüft jede
/// Buchung wie `changeReviewMark` (gelöscht oder unbekannt: gescheitert, ohne Ereignis;
/// Ziel gleich Ist: unverändert, ohne Ereignis), schreibt für jede geänderte Buchung ein
/// eigenes `EntryReviewMarkChangedInBb` und sendet danach EINEN Sammel-PATCH mit den
/// verknüpften Buchungen. Mit YNAB-Ziel bekommt eine nicht verknüpfte geänderte Buchung wie im
/// Einzelweg `EntryReviewMarkWriteBackFailed` mit `reviewMarkNotLinkedReason`, im selben Schreiben
/// wie ihr Ereignis und vor dem PATCH (ADR 0050 Punkt 12, ledger-y67ys); ohne Ziel nur die
/// Ereignisse, jede Buchung `ReviewMarkNotSent` (ADR 0112 Punkt 3). Scheitert der PATCH, trägt jede Buchung darin denselben Grund; nennt die
/// Antwort einzelne nicht gespeicherte Buchungen, gelten nur diese als gescheitert. Ohne
/// geänderte verknüpfte Buchung geht kein PATCH hinaus. Läuft unter der
/// Schreib-Sperre (`WriteGuard`, ledger-kfd5m): Laden der Buchungen, Ereignisse und PATCH
/// liegen im selben gesperrten Abschnitt.
let private changeReviewMarkBatch
    (now: DateTime)
    (push: ReviewMarkBatchPush option)
    (targets: (EntryId * (Entry -> bool * ClearedState)) list)
    : Async<Result<ReviewMarkBatchOutcome, string>> =
    WriteGuard.exclusive (
        async {
            let candidates = ResizeArray<BatchCandidate>()
            let mutable unchanged = 0
            let mutable failed = 0
            let mutable held = 0
            let ids = targets |> List.map fst
            let! entries = Ledger.Persistence.loadEntries ids
            let! links = Ledger.Persistence.linksForEntries ids

            for entryId, resolveTarget in targets do
                match Map.tryFind entryId entries with
                | None -> failed <- failed + 1
                | Some entry when isHeldAsPossibleDuplicate entry -> held <- held + 1
                | Some (Removed _) -> failed <- failed + 1
                | Some entry ->
                    let previous = reviewMarkOf entry
                    let target = resolveTarget entry
                    if target = previous then
                        unchanged <- unchanged + 1
                    else
                        candidates.Add {
                            EntryId = entryId
                            Previous = previous
                            Target = target
                            YnabTransactionId = ynabTransactionIdIn links entryId
                        }

            let changed = candidates |> Seq.toList

            if List.isEmpty changed then
                return Ok { Changed = []; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
            else
                // Ein Schreiben, eine Transaktion: mit YNAB-Ziel bekommt eine nicht verknüpfte Buchung ihren Fehlvermerk
                // direkt hinter ihrem `EntryReviewMarkChangedInBb` (ohne Ziel keinen, ADR 0112 Punkt 3). Bricht der Ablauf danach ab (Push wirft, Neustart),
                // steht sie nie geprüft ohne Grund da, und „Erneut senden“ greift (ADR 0050 Punkt 12).
                do!
                    Ledger.Persistence.appendAndApply [
                        for c in changed do
                            yield
                                reviewMarkEvent c.EntryId now UserInBb (
                                    EntryReviewMarkChangedInBb {
                                        OldApproved = fst c.Previous
                                        NewApproved = fst c.Target
                                        OldCleared = snd c.Previous
                                        NewCleared = snd c.Target
                                    }
                                )
                            // Ohne YNAB-Ziel kein Fehlvermerk (ADR 0112 Punkt 3).
                            if c.YnabTransactionId.IsNone && push.IsSome then
                                yield
                                    reviewMarkEvent c.EntryId now UserInBb (
                                        EntryReviewMarkWriteBackFailed { Reason = reviewMarkNotLinkedReason }
                                    )
                    ]

                match push with
                | None ->
                    let (outcomes: ReviewMarkBatchChange list) =
                        [ for c in changed ->
                            let (EntryId id) = c.EntryId
                            { EntryId = id; Previous = toReviewMarkState c.Previous; WriteBack = ReviewMarkNotSent } ]

                    return Ok { Changed = outcomes; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
                | Some push ->
                    let items : Ynab.ReviewMarkBatchItem list =
                        changed
                        |> List.choose (fun c ->
                            c.YnabTransactionId
                            |> Option.map (fun ynabId ->
                                ({ YnabTransactionId = ynabId
                                   Approved = fst c.Target
                                   Cleared = clearedForPush (snd c.Previous) (snd c.Target) }: Ynab.ReviewMarkBatchItem)))

                    let! pushed =
                        if List.isEmpty items then async { return Ok [] } else push items

                    let reasonOf (c: BatchCandidate) : string option =
                        match c.YnabTransactionId, pushed with
                        | None, _ -> Some reviewMarkNotLinkedReason
                        | Some ynabId, Ok notSaved when notSaved |> List.contains ynabId -> Some reviewMarkNotSavedReason
                        | Some _, Ok _ -> None
                        | Some _, Error err -> Some (ynabErrorText err)

                    let writeBacks = changed |> List.map (fun c -> c, reasonOf c)

                    // Nur die Fehler aus dem PATCH; der Fehlvermerk einer nicht verknüpften Buchung steht schon.
                    do!
                        Ledger.Persistence.appendAndApply [
                            for c, reason in writeBacks do
                                match c.YnabTransactionId, reason with
                                | Some _, Some r -> reviewMarkEvent c.EntryId now UserInBb (EntryReviewMarkWriteBackFailed { Reason = r })
                                | _ -> ()
                        ]

                    let (outcomes: ReviewMarkBatchChange list) =
                        [ for c, reason in writeBacks ->
                            let (EntryId id) = c.EntryId
                            { EntryId = id
                              Previous = toReviewMarkState c.Previous
                              WriteBack =
                                (match reason with
                                 | Some r -> ReviewMarkSendFailed r
                                 | None -> ReviewMarkSent) } ]

                    return Ok { Changed = outcomes; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
        }
    )

/// "Geprüft" für die ganze Auswahl (ledger-nhwrt): löst die Auswahl auf dem Server auf
/// und setzt `Reviewed` je Buchung, mit einem Sammel-PATCH.
let setReviewMarkBatch
    (now: DateTime)
    (push: ReviewMarkBatchPush option)
    (selection: ReviewMarkBatchSelection)
    : Async<Result<ReviewMarkBatchOutcome, string>> =
    async {
        // Die Auflösung der Auswahl liegt vor der Sperre, wie bei `setLenaFlagBatch`: sie
        // bestimmt nur die Ids. Ist- und Zielstand jeder Buchung liest `changeReviewMarkBatch`
        // erst unter der Sperre, darum liegen Ereignis und PATCH auf demselben Stand. Ein Lauf
        // zwischen Auflösung und Sperre verschiebt höchstens, welche Buchungen ein Filter
        // trifft, wie jeder Lauf zwischen Anzeige und Klick (ledger-kfd5m).
        let! ids = resolveReviewMarkBatchSelection selection
        return! changeReviewMarkBatch now push [ for id in ids -> id, reviewMarkTarget Reviewed ]
    }

/// Ein "Rückgängig" für den ganzen Stapel: stellt für jede genannte Buchung den Vorzustand
/// wieder her (Logik von `restoreReviewMark`, `Reconciled` bleibt unberührt), je ein
/// Ereignis und ein Sammel-PATCH. Buchungen, die schon im Vorzustand stehen, bleiben
/// unangetastet.
let restoreReviewMarkBatch
    (now: DateTime)
    (push: ReviewMarkBatchPush option)
    (items: ReviewMarkRestoreItem list)
    : Async<Result<ReviewMarkBatchOutcome, string>> =
    changeReviewMarkBatch now push [
        for item in items ->
            let previousState = item.Previous.IsApproved, fromReviewClearedState item.Previous.ClearedState
            EntryId item.EntryId, reviewMarkRestoreTarget previousState
    ]

// ============================================
// Kategorie ändern und nach YNAB zurückschreiben (ADR 0055, ledger-k2rbn)
// ============================================

/// Der Push der Kategorie, injiziert wie `ReviewMarkPush`: bekommt die YNAB-Transaction-Id
/// und die Kategorie (`None` heißt "ohne Kategorie", im Body `category_id = null`). Der
/// Aufrufer (`Server.Api`) bindet Token und Budget ein (`Ynab.updateCategory`).
type CategoryPush = string -> YnabCategoryId option -> Async<YnabResult<unit>>

/// Der Grund-Text für den Hinweis "Kategorie nicht in YNAB". Wie
/// `ynabErrorText`, nur die Ablehnung nennt die Kategorie.
let describeCategoryPushError (error: YnabError) : string =
    match error with
    | YnabError.InvalidResponse msg -> $"YNAB hat die Kategorie abgelehnt: {msg}"
    | other -> ynabErrorText other

/// Der Grund, wenn die Buchung noch keine YNAB-Verknüpfung hat (ADR 0055, Punkt 4).
let categoryNotLinkedReason = reviewMarkNotLinkedReason

let private categoryFailureEventWith
    (entryId: EntryId)
    (now: DateTime)
    (reason: string)
    (baselineCategory: CategoryRef option, baselineSplits: TransactionSplit list)
    (ynabDeleted: string option)
    : LedgerEvent =
    reviewMarkEvent entryId now UserInBb (
        EntryCategorizationWriteBackFailed {
            Reason = reason
            BaselineCategory = baselineCategory
            BaselineSplits = baselineSplits
            YnabDeletedTransactionId = ynabDeleted
            BaselineTransferAccountId = None
        }
    )

let private categoryFailureEvent entryId now reason baseline =
    categoryFailureEventWith entryId now reason baseline None

/// Die Baseline eines neuen Fehlschlags: bei einem schon offenen die erste, sonst der
/// Stand vor der Änderung (ADR 0055, Punkt 4).
let private categoryBaseline (entry: Entry) (before: CategoryRef option * TransactionSplit list) =
    match entry.CategorizationWriteBackFailure with
    | Some failure -> failure.BaselineCategory, failure.BaselineSplits
    | None -> before

/// Schickt die Kategorie. Scheitert der Push (oder fehlt die Verknüpfung), schreibt die
/// Funktion `EntryCategorizationWriteBackFailed`. Bei Erfolg schreibt sie kein Ereignis
/// (ADR 0055, Punkt 2), außer ein früherer Fehlschlag war offen: dann ist er mit dem
/// Erfolg beendet (`EntryCategorizationWrittenBackToYnab`).
let private pushCategory
    (now: DateTime)
    (push: CategoryPush option)
    (entry: Entry)
    (baseline: CategoryRef option * TransactionSplit list)
    (target: YnabCategoryId option)
    : Async<CategoryWriteBack> =
    async {
        let entryId = entry.Id

        let fail (reason: string) =
            async {
                do! Ledger.Persistence.appendAndApply [ categoryFailureEvent entryId now reason baseline ]
                return CategorySendFailed reason
            }

        // Ohne YNAB-Ziel schreibt nur BB (ADR 0112 Punkt 3), vor der Verknüpfung geprüft.
        match push with
        | None -> return CategoryNotSent
        | Some push ->
            match! tryYnabTransactionId entryId with
            | None -> return! fail categoryNotLinkedReason
            | Some ynabTransactionId ->
                match! push ynabTransactionId target with
                | Ok () ->
                    if entry.CategorizationWriteBackFailure.IsSome then
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb EntryCategorizationWrittenBackToYnab
                            ]
                    return CategorySent
                | Error err -> return! fail (describeCategoryPushError err)
    }

let private categoryChoiceOf (names: Map<Guid, string>) (category: CategoryRef) : CategoryChoice =
    {
        CategoryId = category.CategoryId
        CategoryName = Ledger.Persistence.liveCategoryName names category.CategoryId category.CategoryName
    }

/// Warum die Kategorie einer Buchung nicht änderbar ist (ADR 0055, Punkt 7), oder `None`.
/// Die eine Quelle der Prüfung: `categoryNotChangeableText` (Text für den Einzelweg) und
/// `setEntryCategoryBatch` (Überspring-Grund) lesen beide diese Funktion. `withoutYnab` ist der Schalter „ohne YNAB“
/// für das Wort des Löschgrunds (`removalShown`, ledger-k2p9w).
let private categoryNotChangeable (withoutYnab: bool) (entry: Entry) : CategorySkipReason option =
    match entry.Removal with
    | Some removal -> Some (SkipRemoved (removalShown withoutYnab removal))
    | None ->
    if not (List.isEmpty entry.Splits) then Some SkipSplit
    elif
        entry.CategorizationWriteBackFailure
        |> Option.exists (fun f -> not (List.isEmpty f.BaselineSplits))
    then
        // YNAB hält noch den alten Split (oder gar keine Buchung): eine Kategorie würde
        // dort still ignoriert (ADR 0058, Punkt 4). Erst "Erneut senden" im Split-Editor.
        Some SkipSplitNotAdjusted
    elif entry.Category.IsNone && (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome) then
        Some SkipTransfer
    else None

/// Der Text zu einem Grund, warum die Kategorie einer Buchung nicht änderbar ist.
let private categoryNotChangeableText (reason: CategorySkipReason) : string =
    match reason with
    | SkipRemoved removal -> removedRefusalText removal
    | SkipSplit -> "Die Buchung ist aufgeteilt, die Kategorien ändert der Split-Editor"
    | SkipSplitNotAdjusted -> "Der Split der Buchung ist in YNAB noch nicht angepasst, bitte erneut senden"
    | SkipTransfer -> "Ein Übertrag zwischen Budget-Konten hat keine Kategorie"
    | SkipNotFound -> "Buchung nicht gefunden"
    | SkipPossibleDuplicate -> possibleDuplicateLockedText

// ============================================
// Buchung zum Übertrag machen und zurück (ledger-qvjvs)
// ============================================

/// Die YNAB-Seite des Übertrags-Schreibwegs, injiziert wie `SplitWriteTools`: der PUT einer Buchung
/// (`Ynab.updateTransfer`) und YNABs Payee-Liste (`Ynab.getPayees`) als Rückfall für ein Ziel ohne gespeicherte
/// Übertrags-Payee (`withTransferPayeeFallback`). Die Ziele prüft BB gegen die Kassenbuch-Konten
/// (`loadTransferAccounts`, ledger-a7k4t).
type TransferWriteTools = {
    Push: string -> Ynab.TransferWrite -> Async<YnabResult<unit>>
    FetchPayees: unit -> Async<YnabResult<YnabPayee list>>
}

/// Die Konten des Kassenbuchs als mögliche Übertrags-Ziele (ADR 0111 Punkt 11, ledger-a7k4t): jedes gespiegelte Konto
/// mit Name, geschlossen und der Übertrags-Payee aus `ledger_accounts`. Jedes Konto gilt als Budget-Konto (ADR 0107
/// Nachtrag Punkt 2). Ein BB-eigenes Konto hat keine YNAB-Konto-Id und ist kein Ziel. Rein.
let transferAccountsOf (accounts: LedgerAccount list) (payees: Map<YnabAccountId, string>) : Ynab.TransferAccount list =
    accounts
    |> List.choose (fun a ->
        match a.Link with
        | YnabMirrored id ->
            Some { Id = id; Name = a.Name; OnBudget = true; Closed = a.Closed; TransferPayeeId = Map.tryFind id payees }
        | BbOwned -> None)

/// `transferAccountsOf` aus `ledger_accounts`, ohne YNAB-Aufruf.
let loadTransferAccounts () : Async<Ynab.TransferAccount list> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! payees = Ledger.Persistence.loadTransferPayees ()
        return transferAccountsOf accounts payees
    }

/// Die Übertrags-Payees aus `ledger_accounts` als YNAB-Payee-Ids, für den Push eines Splits und einer Neuanlage
/// (`Ynab.transferPayeesWith`, ledger-a7k4t). Eine nicht lesbare Id fehlt, dann greift dort der Rückfall.
let loadKnownTransferPayees () : Async<Map<YnabAccountId, YnabPayeeId>> =
    async {
        let! payees = Ledger.Persistence.loadTransferPayees ()
        return
            payees
            |> Map.toList
            |> List.choose (fun (account, text) ->
                match Guid.TryParse text with
                | true, id -> Some (account, YnabPayeeId id)
                | false, _ -> None)
            |> Map.ofList
    }

/// Prüft ein Übertrags-Ziel mit `check` gegen die Kassenbuch-Konten `accounts`. Scheitert die Prüfung nur an der
/// fehlenden Übertrags-Payee eines offenen Ziels (Konto seit dem Bau noch nicht gespiegelt,
/// `Validation.transferNoPayeeText`), holt BB sie einmal über YNABs Payee-Liste (`Ynab.transferPayeesWith`, derselbe
/// Rückfall wie beim Push eines Splits) und prüft erneut. Scheitert der Abruf oder kennt YNAB die Payee nicht, bleibt
/// die Ablehnung. Jede andere Ablehnung und ein Ziel mit gespeicherter Payee fragen YNAB nicht (ledger-a7k4t).
let private withTransferPayeeFallback
    (fetchPayees: unit -> Async<YnabResult<YnabPayee list>>)
    (target: YnabAccountId)
    (check: Ynab.TransferAccount list -> Result<'T, string>)
    (accounts: Ynab.TransferAccount list)
    : Async<Result<'T, string>> =
    async {
        match check accounts with
        | Error reason when reason = Server.Validation.transferNoPayeeText ->
            match! Ynab.transferPayeesWith Map.empty fetchPayees [ target ] with
            | Ok payees ->
                match Map.tryFind target payees with
                | Some (YnabPayeeId payee) ->
                    let filled =
                        accounts
                        |> List.map (fun a -> if a.Id = target then { a with TransferPayeeId = Some (string payee) } else a)
                    return check filled
                | None -> return Error reason
            | Error _ -> return Error reason
        | result -> return result
    }

/// Der Payee, den YNAB einem Übertrag gibt: "Transfer : <Kontoname>". BB schreibt ihn mit dem
/// Ereignis, damit der Spiegel nach dem Push keine Payee-Änderung sieht.
let transferPayeeName (accountName: string) : string = transferPayeeOf accountName

let transferSplitReason = "Die Buchung ist aufgeteilt, ein Übertrag geht nur für eine einzelne Buchung"
let transferNotLinkedReason = "Die Buchung ist noch nicht mit YNAB verknüpft"
let transferUnknownPayeeReason = "BB kennt den Payee vor dem Übertrag nicht, bitte in YNAB ändern"
/// R1 (Roman, 2026-12-07, ledger-g6x1m): Ziel wechseln und Aufheben verschöben bzw. löschten die andere Seite mit.
/// Ist sie ein Bankimport, wiche ihr Konto danach von der Bank ab, und der Abruf brächte ihn nicht wieder.
let transferPartnerBankImportReason = "Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort ändern."
/// Ohne YNAB-Ziel (ledger-n2c7d): ein Übertrag, dessen andere Seite BB nicht als Partner führt (Alt-Übertrag ohne
/// Verweis, `wholeTransferPartner` ist `None`). Ziel wechseln, Aufheben, Löschen und Verwerfen ließen die andere Seite
/// stehen, und ohne YNAB verknüpft sie kein Spiegel mehr.
let transferPartnerUnknownReason = "BB kennt die andere Seite dieses Übertrags nicht."

/// Ziel wechseln und Aufheben an der Gegenbuchung einer Übertragszeile ohne YNAB-Ziel (ledger-s2f8v): die Zeile gehört
/// der Aufteilung der Ursprungsbuchung. Den Betrag sperrt `amountSplitCounterpartReason`.
let splitCounterpartTransferReason =
    "Diese Gegenbuchung gehört zu einer Aufteilung. Ziel und Betrag ändern sich über die Aufteilung der Ursprungsbuchung."

/// Der Grund-Text für den Hinweis "Kategorie nicht in YNAB" beim Übertrag.
let describeTransferPushError (error: YnabError) : string =
    match error with
    | YnabError.InvalidResponse msg -> $"YNAB hat den Übertrag abgelehnt: {msg}"
    | other -> ynabErrorText other

/// Ein Übertrag zwischen Budget-Konten: ohne Kategorie, ohne Split, mit Ziel.
let private isBudgetTransfer (entry: Entry) : bool =
    entry.Category.IsNone
    && List.isEmpty entry.Splits
    && (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome)

/// Die Baseline eines Übertrags-Fehlschlags: bei einem offenen die erste, sonst der Stand vor
/// der Änderung samt Übertrags-Ziel.
let private transferBaseline (entry: Entry) =
    match entry.CategorizationWriteBackFailure with
    | Some failure -> failure.BaselineCategory, failure.BaselineSplits, failure.BaselineTransferAccountId
    | None -> entry.Category, entry.Splits, entry.TransferAccountId

/// Schickt den Übertrag (oder den Weg zurück) nach YNAB. Fehlschlag wie beim Kategorie-Push:
/// `EntryCategorizationWriteBackFailed` mit Baseline samt Übertrags-Ziel; ein Erfolg beendet
/// einen vorher offenen Fehlschlag (`EntryCategorizationWrittenBackToYnab`).
let private pushTransfer
    (now: DateTime)
    (tools: TransferWriteTools)
    (entryId: EntryId)
    (baseline: CategoryRef option * TransactionSplit list * LedgerAccountId option)
    (hadOpenFailure: bool)
    (write: Ynab.TransferWrite)
    : Async<CategoryWriteBack> =
    async {
        let baselineCategory, baselineSplits, baselineTransfer = baseline

        let fail (reason: string) =
            async {
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent entryId now UserInBb (
                            EntryCategorizationWriteBackFailed {
                                Reason = reason
                                BaselineCategory = baselineCategory
                                BaselineSplits = baselineSplits
                                YnabDeletedTransactionId = None
                                BaselineTransferAccountId = baselineTransfer
                            }
                        )
                    ]
                return CategorySendFailed reason
            }

        match! tryYnabTransactionId entryId with
        | None -> return! fail categoryNotLinkedReason
        | Some ynabTransactionId ->
            match! tools.Push ynabTransactionId write with
            | Ok () ->
                if hadOpenFailure then
                    do!
                        Ledger.Persistence.appendAndApply [
                            reviewMarkEvent entryId now UserInBb EntryCategorizationWrittenBackToYnab
                        ]
                return CategorySent
            | Error err -> return! fail (describeTransferPushError err)
    }

/// Das YNAB-Konto eines Kassenbuch-Kontos unter `accounts`, wenn es ein gespiegeltes ist. Rein.
let private ynabAccountIn (accounts: LedgerAccount list) (accountId: LedgerAccountId) : YnabAccountId option =
    accounts
    |> List.tryFind (fun a -> a.Id = accountId)
    |> Option.bind (fun a ->
        match a.Link with
        | YnabMirrored id -> Some id
        | BbOwned -> None)

/// Wie `ynabAccountIn`, mit den Konten aus `ledger_accounts`; für Wege, die die Konten sonst nicht brauchen.
let private ynabAccountOf (accountId: LedgerAccountId) : Async<YnabAccountId option> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        return ynabAccountIn accounts accountId
    }

/// Prüft das Ziel mit `Validation.checkTransferTarget` gegen die Kassenbuch-Konten (`accounts` aus `ledger_accounts`,
/// als Ziele über `transferAccountsOf`, ledger-a7k4t): nicht das eigene Konto, ein offenes Konto, mit Übertrags-Payee.
/// Fehlt nur die Payee, holt `withTransferPayeeFallback` sie aus YNAB; sonst kein YNAB-Aufruf. Liefert Name und
/// `transfer_payee_id`. Beim Setzen und beim Erneut senden dieselbe Prüfung.
let private resolveTransferTarget
    (fetchPayees: unit -> Async<YnabResult<YnabPayee list>>)
    (accounts: LedgerAccount list)
    (entry: Entry)
    (target: YnabAccountId)
    : Async<Result<string * string, string>> =
    async {
        let ownAccount = ynabAccountIn accounts entry.AccountId
        if ownAccount = Some target then
            return Error Server.Validation.transferOwnAccountText
        else
            let! payees = Ledger.Persistence.loadTransferPayees ()
            let accounts = transferAccountsOf accounts payees
            let! checkedTarget =
                withTransferPayeeFallback
                    fetchPayees
                    target
                    (fun accounts -> Server.Validation.checkTransferTarget accounts ownAccount target)
                    accounts
            return checkedTarget |> Result.map (fun t -> t.TargetName, t.TransferPayeeId)
    }

/// Die andere Seite eines ganzen Übertrags aus dem Kassenbuch (`wholeTransferPartner`, ledger-g6x1m), oder `None`.
let private loadPairPartner (entry: Entry) : Async<Entry option> =
    async {
        match entry.TransferEntryId with
        | None -> return None
        | Some partnerId ->
            let! partner = Ledger.Persistence.loadEntry partnerId
            return wholeTransferPartner entry partner
    }

/// Ist die Buchung ein Bankimport (`isBankImport` über ihre Verknüpfungen)?
let private entryIsBankImport (entryId: EntryId) : Async<bool> =
    async {
        let! links = Ledger.Persistence.linksForEntry entryId
        return isBankImport links
    }

/// Ist die andere Seite ein Bankimport (R1, ledger-g6x1m)? Ohne bekannte andere Seite nein.
let private partnerIsBankImport (partner: Entry option) : Async<bool> =
    match partner with
    | None -> async.Return false
    | Some p -> entryIsBankImport p.Id

/// Das Kassenbuch-Konto zu einem YNAB-Konto.
let private ledgerAccountOfYnab (accounts: LedgerAccount list) (ynabAccount: YnabAccountId) : LedgerAccount option =
    accounts |> List.tryFind (fun a -> a.Link = YnabMirrored ynabAccount)

/// Das YNAB-Konto eines Übertragsziels (ADR 0118): an der Remoting-Grenze trägt `PreviousTransferAccountId` bis
/// ledger-fb961 noch die YNAB-Konto-Id. Jedes Übertragsziel ist in diesem Schritt ein gespiegeltes Konto (auch ein
/// Platzhalter-Konto trägt seine YNAB-Konto-Id); ein Ziel ohne YNAB-Konto-Id hat keine, deshalb `None`.
let private ynabTransferTargetOf (accounts: LedgerAccount list) (target: LedgerAccountId option) : YnabAccountId option =
    target
    |> Option.bind (fun id -> accounts |> List.tryFind (fun a -> a.Id = id))
    |> Option.bind (fun a ->
        match a.Link with
        | YnabMirrored ynabId -> Some ynabId
        | BbOwned -> None)

/// Das Übertragsziel, das die andere Seite eines Übertrags von `own` bekommt (ADR 0118): das Kassenbuch-Konto, wenn es
/// gespiegelt ist, sonst keines (wie vor ADR 0118, als dort YNABs Konto-Id stand).
let private counterpartTransferTargetOf (own: LedgerAccount) : LedgerAccountId option =
    match own.Link with
    | YnabMirrored _ -> Some own.Id
    | BbOwned -> None

/// Die Ereignisse an der anderen Seite beim Setzen oder Wechseln eines Ziels (ledger-g6x1m) und die andere Seite, auf
/// die das Ereignis an `entry` zeigt: Kennt BB die andere Seite, zieht sie ins Konto des neuen Ziels; ist `entry` noch
/// kein Übertrag, legt BB im Konto des Ziels eine neue an (`newCounterpartId`). Ein Übertrag, dessen andere Seite BB
/// nicht kennt, bleibt ohne (wie vor ledger-g6x1m, der Spiegel verknüpft YNABs).
let private targetPairEvents
    (now: DateTime)
    (accounts: LedgerAccount list)
    (entry: Entry)
    (partner: Entry option)
    (target: LedgerAccountId)
    (newCounterpartId: EntryId)
    : EntryId option * LedgerEvent list =
    let isTransfer = entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome
    match partner, accounts |> List.tryFind (fun a -> a.Id = target), accounts |> List.tryFind (fun a -> a.Id = entry.AccountId) with
    | Some p, Some targetAccount, _ ->
        Some p.Id, transferPairEvents now entry (Some p) (CounterpartMoved (targetAccount.Id, targetAccount.Name))
    | None, Some targetAccount, Some own when not isTransfer ->
        Some newCounterpartId,
        transferPairEvents
            now
            entry
            None
            (CounterpartAdded (newCounterpartId, targetAccount.Id, counterpartTransferTargetOf own, own.Name))
    // Ein Übertrag, dessen andere Seite BB nicht kennt: wie vor ledger-g6x1m. Fehlt dagegen das Kassenbuch-Konto des
    // Ziels oder der Buchung, entstünde ein halb verknüpftes Paar; das ist nicht erreichbar. `setEntryTransfer` ruft die
    // Funktion erst, nachdem `resolveTransferTarget` das Ziel gegen `transferAccountsOf accounts` geprüft hat, und die
    // kennt nur gespiegelte Kassenbuch-Konten aus derselben Liste `accounts`. Beides liest der Befehl unter der Schreib-Sperre,
    // die auch der Spiegel-Lauf nimmt; die Buchung steht in einem Kassenbuch-Konto, Konten löscht BB nicht.
    | _ -> None, []

/// Hat eine Aufteilung eine Übertragszeile?
let private hasTransferLine (splits: TransactionSplit list) : bool =
    splits
    |> List.exists (fun split ->
        match split.Target with
        | ToTransfer _ -> true
        | _ -> false)

/// Fasst die Buchung einen Übertrag an: ganz (Ziel oder Gegenbuchung) oder als Zeile einer Aufteilung?
let private touchesTransfer (entry: Entry) : bool =
    entry.TransferAccountId.IsSome
    || entry.TransferEntryId.IsSome
    || hasTransferLine entry.Splits
    || not entry.SplitTransferCounterparts.IsEmpty

/// Ohne YNAB-Ziel (ledger-n2c7d): warum ein Befehl die andere Seite eines Übertrags nicht allein mitführen kann, oder
/// `None`. Eine aufgeteilte Buchung mit Übertrag und die Gegenbuchung einer Übertragszeile lehnen mit `splitReason` ab:
/// Ziel wechseln und Aufheben (`setTransferWithoutYnab`, `clearTransferWithoutYnab`) mit
/// `splitCounterpartTransferReason`; Löschen, Verwerfen und Wiederherstellen führen eine solche Gruppe vorher selbst
/// (`loadSplitGroup`, ledger-s2f8v) und landen hier nur ohne bekannte Gruppe (`splitCounterpartUnknownReason`). Ein ganzer
/// Übertrag braucht die andere Seite als Partner (`partner`, aus `loadPairPartner`), sonst `transferPartnerUnknownReason`.
/// Löschen und Verwerfen nehmen den Partner im selben Anhängen mit, Ziel wechseln und Aufheben fragen nur ohne Partner.
let private removalRefusalWithoutYnab (splitReason: string) (entry: Entry) (partner: Entry option) : Async<string option> =
    async {
        if hasTransferLine entry.Splits || not entry.SplitTransferCounterparts.IsEmpty then
            return Some splitReason
        elif partner.IsSome || (entry.TransferAccountId.IsNone && entry.TransferEntryId.IsNone) then
            return None
        else
            let! linked =
                match entry.TransferEntryId with
                | Some id -> Ledger.Persistence.loadEntry id
                | None -> async.Return None
            match linked with
            | Some side when not (List.isEmpty side.Splits) -> return Some splitReason
            | _ -> return Some transferPartnerUnknownReason
    }

/// Die Ereignisse beider Seiten eines Paars in ihrer Reihenfolge, zuerst `entry`, dann `other`: die Eingabe der reinen
/// Paarfragen `linkedPairCategoryOnUnlink` und `transferPairOrigin`.
let private pairEventBodies (entry: Entry) (other: Entry) : Async<LedgerEventBody list * LedgerEventBody list> =
    async {
        let! own = Ledger.Persistence.loadEventsForEntry entry.Id
        let! others = Ledger.Persistence.loadEventsForEntry other.Id
        let bodies (recorded: RecordedLedgerEvent list) = recorded |> List.map (fun r -> r.Event.Body)
        return bodies own, bodies others
    }

/// Ist das Paar aus `entry` und seiner anderen Seite `other` durch Verbinden entstanden (ledger-g4d0b)? Dann die
/// Kategorie, die `other` nach dem Lösen trägt (`Ledger.Domain.linkedPairCategoryOnUnlink`), sonst `None`.
let private linkedPairCategory (entry: Entry) (other: Entry) : Async<CategoryRef option option> =
    async {
        let! own, others = pairEventBodies entry other
        return linkedPairCategoryOnUnlink entry.Id own other.Id others
    }

/// Ist die andere Seite `other` des Übertrags an `entry` BBs eigene Gegenbuchung oder eine vorhandene Buchung
/// (ledger-s5ytq, `Ledger.Domain.transferPairOrigin`)?
let private transferPairOriginOf (entry: Entry) (other: Entry) : Async<TransferPairOrigin> =
    async {
        let! own, others = pairEventBodies entry other
        return transferPairOrigin entry.Id own other.Id others
    }

/// Übertrag setzen oder Ziel wechseln ohne YNAB-Ziel (ledger-n2c7d, ADR 0112 Punkt 4): ein eigener Zweig neben dem
/// Weg mit Ziel, der am Schalter allein bleibt. Das Ziel prüft BB nur gegen die eigene Kontenliste
/// (`Validation.checkTransferTargetInLedger`), ohne Übertrags-Payee und ohne YNABs Payee-Liste; keine Verknüpfung nötig.
/// Ziel gleich Ist: `CategoryUnchanged` vor der Prüfung der anderen Seite. Ist die Buchung schon ein Übertrag, muss BB die andere
/// Seite kennen (`removalRefusalWithoutYnab`: an der Gegenbuchung einer Split-Zeile `splitCounterpartTransferReason`, sonst
/// `transferPartnerUnknownReason`), R1 gilt wie mit Ziel. Ereignisse beider Seiten in einem Anhängen
/// (`targetPairEvents`), kein Push, kein Fehlschlag, kein Spiegel. Ist die Buchung noch kein Übertrag und steht im
/// Kassenbuch-Konto des Ziels eine passende Buchung (`transferLinkFor`, ledger-g4d0b), verbindet BB sie als andere Seite
/// (`TransferCounterpartLinkedInBb`) statt eine Gegenbuchung anzulegen; die Antwort trägt dann ihr Datum
/// (`LinkedCounterpartDate`, `OtherSideEntryId`). Dafür braucht BB den Namen des eigenen Kontos; fehlt es im Kassenbuch,
/// `transferSetAccountUnknownText`. Ziel wechseln an einem Paar mit vorhandener Buchung (`transferPairOrigin`: verbunden
/// oder ein Import, der die Gegenbuchung ersetzt hat) lehnt ohne Ereignis ab (`linkedPairRetargetReason`, Roman
/// 2026-12-13, ledger-s5ytq): die vorhandene Buchung ist eine echte Buchung ihres Kontos und zöge sonst mit ins neue
/// Zielkonto. An der Partnerseite eines ersetzten Paars ist die andere Seite der Bankimport, dort gilt R1
/// (`transferPartnerBankImportReason`), weil Aufheben erst am Import die Verbindung löst.
let private setTransferWithoutYnab
    (now: DateTime)
    (entry: Entry)
    (target: YnabAccountId)
    : Async<Result<CategoryChangeOutcome, string>> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let ownAccount = ynabAccountIn accounts entry.AccountId
        match Server.Validation.checkTransferTargetInLedger accounts ownAccount target with
        | Error reason -> return Error reason
        | Ok targetAccount ->
            let isTransfer = entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome
            let unchanged = entry.TransferAccountId = Some targetAccount.Id && isBudgetTransfer entry
            let! names = Ledger.Persistence.loadCategoryNames ()
            let outcome change (linked: Entry option) =
                { Previous = entry.Category |> Option.map (categoryChoiceOf names)
                  Change = change
                  WriteBack = CategoryNotSent
                  PreviousTransferAccountId = ynabTransferTargetOf accounts entry.TransferAccountId
                  LinkedCounterpartDate = linked |> Option.map (fun e -> e.Date)
                  OtherSideEntryId = linked |> Option.map (fun e -> let (EntryId g) = e.Id in g) }
            if unchanged then
                return Ok (outcome CategoryUnchanged None)
            else
                let! partner = loadPairPartner entry
                let! refusal =
                    if isTransfer && partner.IsNone then removalRefusalWithoutYnab splitCounterpartTransferReason entry partner
                    else async.Return None
                let! pairBodies =
                    match partner with
                    | Some p -> async { let! bodies = pairEventBodies entry p in return Some (p, bodies) }
                    | None -> async.Return None
                let linkedPair =
                    pairBodies
                    |> Option.bind (fun (p, (own, others)) -> linkedPairCategoryOnUnlink entry.Id own p.Id others)
                let withExistingEntry =
                    match pairBodies with
                    | Some (p, (own, others)) ->
                        match transferPairOrigin entry.Id own p.Id others with
                        | WithExistingEntry _ -> true
                        | WithOwnCounterpart -> false
                    | None -> false
                let! partnerIsImport = partnerIsBankImport partner
                let own = accounts |> List.tryFind (fun a -> a.Id = entry.AccountId)
                match refusal with
                | Some reason -> return Error reason
                | None when linkedPair.IsSome -> return Error linkedPairRetargetReason
                | None when partnerIsImport -> return Error transferPartnerBankImportReason
                // ledger-s5ytq: am Import, der die Gegenbuchung ersetzt hat. Ein neues Ziel nähme ihn sonst als Übertrag
                // ins neue Konto mit, und Verwerfen der Erfassung nähme danach den Bankimport weg.
                | None when withExistingEntry -> return Error linkedPairRetargetReason
                | None when not isTransfer && own.IsNone -> return Error transferSetAccountUnknownText
                | None ->
                    // Nur eine Buchung, die noch kein Übertrag ist, verbindet BB; Ziel wechseln zieht die bekannte andere
                    // Seite mit (`targetPairEvents`), auch wenn im neuen Zielkonto eine passende Buchung steht.
                    let! linked =
                        if isTransfer then async.Return None
                        else
                            async {
                                let! candidates = Ledger.Persistence.loadTransferLinkCandidates targetAccount.Id entry.Date
                                return transferLinkFor entry targetAccount.Id candidates
                            }
                    let counterpartId, pairEvents =
                        match linked, own with
                        | Some other, Some own ->
                            Some other.Id,
                            transferPairEvents
                                now
                                entry
                                (Some other)
                                (CounterpartLinked (counterpartTransferTargetOf own, own.Name))
                        // Ohne Treffer anlegen oder mitziehen; ein Treffer ohne eigenes Konto ist oben abgelehnt.
                        | _ -> targetPairEvents now accounts entry partner targetAccount.Id (newEntryId ())
                    do!
                        Ledger.Persistence.appendAndApply (
                            reviewMarkEvent entry.Id now UserInBb (
                                EntryTransferTargetSetInBb {
                                    OldCategory = entry.Category
                                    OldPayee = entry.Payee
                                    OldTransferAccountId = entry.TransferAccountId
                                    NewTransferAccountId = targetAccount.Id
                                    NewTransferAccountName = targetAccount.Name
                                    TransferPayeeId = None
                                    NewPayee = Some (transferPayeeName targetAccount.Name)
                                    CounterpartEntryId = counterpartId
                                }
                            )
                            :: pairEvents
                        )
                    return Ok (outcome CategoryChanged linked)
    }

/// Der Befehl `setEntryTransfer` (ledger-qvjvs): macht eine Buchung zum Übertrag auf ein
/// anderes Budget-Konto oder wechselt das Ziel. Dieselben Ablehnungen wie `setEntryCategory`
/// (unbekannt, in YNAB gelöscht, Split), dazu: nicht verknüpft, das eigene Konto, kein offenes
/// Budget-Konto. Jede Ablehnung ohne Ereignis und ohne Push. Ziel gleich Ist: kein Ereignis,
/// kein Push. Sonst zuerst `EntryTransferTargetSetInBb` (Version 2) und im selben Anhängen die andere Seite
/// (`targetPairEvents`, ledger-g6x1m): eine neu angelegte Gegenbuchung im Konto des Ziels oder die bekannte andere Seite
/// ins neue Konto verschoben. Ist diese ein Bankimport, lehnt der Befehl ab (R1, `transferPartnerBankImportReason`).
/// Dann der PUT mit der `transfer_payee_id` des Ziels und ohne `category_id`. Unter der Schreib-Sperre; nach
/// erfolgreichem PUT stößt `triggerMirror` den Spiegel an (F4). Ohne YNAB-Ziel (`tools = None`) geht der Befehl nach den
/// Sperren der Buchung in den eigenen Zweig `setTransferWithoutYnab` (ledger-n2c7d).
let setEntryTransfer
    (now: DateTime)
    (tools: TransferWriteTools option)
    (triggerMirror: unit -> unit)
    (entryId: EntryId)
    (target: YnabAccountId)
    : Async<Result<CategoryChangeOutcome, string>> =
    async {
        let! result =
            WriteGuard.exclusive (
                async {
                    match! Ledger.Persistence.loadEntry entryId with
                    | None -> return Error "Buchung nicht gefunden"
                    | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                    | Some entry ->
                        let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
                        match categoryNotChangeable withoutYnab entry with
                        | Some SkipSplit -> return Error transferSplitReason
                        | Some SkipTransfer
                        | None ->
                          match tools with
                          | None -> return! setTransferWithoutYnab now entry target
                          | Some tools ->
                            let! links = Ledger.Persistence.linksForEntry entryId
                            // ADR 0118: an der Remoting-Grenze kommt das Ziel als YNAB-Konto-Id, im Kassenbuch ist es das
                            // Kassenbuch-Konto. Ein Ziel ohne Kassenbuch-Konto lehnt `resolveTransferTarget` ab, es kennt
                            // nur gespiegelte Kassenbuch-Konten (`transferAccountsOf`). Die Konten liest der Befehl einmal.
                            let! accounts = Ledger.Persistence.loadAccounts ()
                            let targetAccount = ledgerAccountOfYnab accounts target |> Option.map (fun a -> a.Id)
                            let unchanged =
                                targetAccount.IsSome && entry.TransferAccountId = targetAccount && isBudgetTransfer entry
                            let! partner = loadPairPartner entry
                            let! partnerIsImport = if unchanged then async.Return false else partnerIsBankImport partner
                            if (currentYnabTransactionId links).IsNone then
                                return Error transferNotLinkedReason
                            elif partnerIsImport then
                                return Error transferPartnerBankImportReason
                            else
                                let! resolved = resolveTransferTarget tools.FetchPayees accounts entry target
                                match resolved, targetAccount with
                                | Error reason, _ -> return Error reason
                                | Ok _, None -> return Error Server.Validation.transferTargetNotBudgetText
                                | Ok (accountName, payeeId), Some targetAccount ->
                                    let! names = Ledger.Persistence.loadCategoryNames ()
                                    let previous = entry.Category |> Option.map (categoryChoiceOf names)
                                    let outcome change writeBack =
                                        { Previous = previous
                                          Change = change
                                          WriteBack = writeBack
                                          PreviousTransferAccountId = ynabTransferTargetOf accounts entry.TransferAccountId
                                          LinkedCounterpartDate = None
                                          OtherSideEntryId = None }
                                    if unchanged then
                                        return Ok (outcome CategoryUnchanged CategoryNotSent)
                                    else
                                        let baseline = transferBaseline entry
                                        let counterpartId, pairEvents =
                                            targetPairEvents now accounts entry partner targetAccount (newEntryId ())
                                        do!
                                            Ledger.Persistence.appendAndApply (
                                                reviewMarkEvent entryId now UserInBb (
                                                    EntryTransferTargetSetInBb {
                                                        OldCategory = entry.Category
                                                        OldPayee = entry.Payee
                                                        OldTransferAccountId = entry.TransferAccountId
                                                        NewTransferAccountId = targetAccount
                                                        NewTransferAccountName = accountName
                                                        TransferPayeeId = Some payeeId
                                                        NewPayee = Some (transferPayeeName accountName)
                                                        CounterpartEntryId = counterpartId
                                                    }
                                                )
                                                :: pairEvents
                                            )
                                        let! writeBack =
                                            pushTransfer
                                                now
                                                tools
                                                entryId
                                                baseline
                                                entry.CategorizationWriteBackFailure.IsSome
                                                (Ynab.MakeTransfer payeeId)
                                        return Ok (outcome CategoryChanged writeBack)
                        | Some reason -> return Error (categoryNotChangeableText reason)
                }
            )
        // F4 (ledger-g6x1m): nach erfolgreichem PUT den Spiegel anstoßen, erst nach der Freigabe (der Lauf nimmt
        // dieselbe Sperre). Er verknüpft YNABs Gegenbuchung mit der von BB angelegten.
        match result with
        | Ok { Change = CategoryChanged; WriteBack = CategorySent } -> triggerMirror ()
        | _ -> ()
        return result
    }

// ============================================
// Buchung im Kassenbuch erfassen (ledger-at63w)
// ============================================

/// Die Umgebung des Erfassens: Kassenbuch-Konten, das Import-Konto, die Übertrags-Ziele (offen, Übertrags-Payee, aus
/// `ledger_accounts`, `loadTransferAccounts`), YNABs Payee-Liste als Rückfall für ein Ziel ohne gespeicherte Payee
/// (`withTransferPayeeFallback`), die Kategorie-Auflösung, der Einzel-Post und der Spiegel-Auslöser. Tests setzen
/// Fälschungen ein. Ohne YNAB-Ziel (ADR 0112 Punkt 3, ledger-t8k2h) sind `FetchPayees` und `Push` `None`.
type LedgerBookingTools = {
    LedgerAccounts: unit -> Async<LedgerAccount list>
    ImportAccount: unit -> Async<YnabAccountId option>
    TransferAccounts: unit -> Async<Ynab.TransferAccount list>
    FetchPayees: (unit -> Async<YnabResult<YnabPayee list>>) option
    ResolveCategory: YnabCategoryId -> Async<Result<CategoryRef, string>>
    /// Der Einzel-Post ohne `import_id` (ledger-ay81j): YNAB-Konto, Übertrags-Payee (`None` ohne
    /// Übertrag), Request.
    Push: (YnabAccountId -> string option -> ManualTransactionRequest -> Async<YnabResult<string>>) option
    TriggerMirror: unit -> unit
}

/// Solange ein Ersatz offen ist (ledger-f8bjm), kann die Ersatzbuchung in YNAB schon leben. Ein
/// Löschen ohne DELETE und ein späteres Rückgängig legten dort eine zweite Buchung an; ein anderer
/// Inhalt ginge mit derselben Ersatz-`import_id` hinaus, bekäme 409 und gälte fälschlich als
/// angekommen. Gesperrt sind deshalb Löschen und jede Änderung von Aufteilung oder Betrag.
let replacementPendingText =
    "Der Ersatz ist in YNAB noch nicht bestätigt. Erneut senden oder den Spiegel abwarten."

/// Derselbe offene Ersatz ohne YNAB-Ziel: „Erneut senden“ und der Spiegel bewirken dann nichts, Verwerfen, Löschen
/// und Wiederherstellen lehnen mit diesem Satz ab.
let replacementPendingWithoutYnabReason =
    "Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB."

/// Derselbe offene Ersatz nach dem Umschalten auf „ohne YNAB“ (ynab-sync-hvgyk): der Satz nennt YNAB nicht. Derselbe
/// Wortlaut steht im Client (`Ledger.Types.replacementPendingAfterYnabText`).
let replacementPendingAfterYnabReason =
    "Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht."

/// Der Satz zum offenen Ersatz ohne YNAB-Ziel, nach dem Schalter „ohne YNAB“. Rein.
let replacementPendingReasonFor (withoutYnab: bool) : string =
    if withoutYnab then replacementPendingAfterYnabReason else replacementPendingWithoutYnabReason

/// Lehnt einen Befehl an einer Buchung mit offenem Ersatz ohne YNAB-Ziel ab; den Satz wählt der Schalter.
let private refuseReplacementPending () : Async<Result<'T, string>> =
    async {
        let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
        return Error (replacementPendingReasonFor withoutYnab)
    }

let entryDeleteDeletedText = "Die Buchung ist schon gelöscht"
let entryRestoreMergedText = "Die Buchung ist in YNAB mit einer anderen zusammengelegt."

// --------------------------------------------
// Übertragszeilen im Split ohne YNAB-Ziel (ledger-s2f8v, ADR 0113 Nachtrag ledger-s2f8v)
// --------------------------------------------

/// Eine aufgeteilte Buchung mit Übertragszeile, zu der BB nicht so viele lebende Gegenbuchungen kennt, wie sie
/// Übertragszeilen hat (Alt-Split aus YNAB, bis ledger-v7c6q den Altbestand verknüpft). Split ändern, Löschen, Verwerfen
/// und Wiederherstellen ohne YNAB-Ziel lehnen ab: BB könnte die Gegenbuchung nicht mitführen.
let splitCounterpartUnknownReason = "BB kennt die Gegenbuchung dieser Übertragszeile nicht."

// Sperrsätze für eine andere Buchung der Gruppe (Roman, 2026-12-09: eigene Sätze, die die gesperrte Buchung nennen). Sie
// gelten für Split ändern, Löschen, Verwerfen und Wiederherstellen ohne Ziel; die Buchung, an der Roman selbst handelt,
// behält ihre bisherigen Sätze.

/// Eine Gegenbuchung der Aufteilung ist mit einer anderen zusammengelegt.
let splitCounterpartMergedReason = "Eine Gegenbuchung dieser Aufteilung ist mit einer anderen zusammengelegt."
/// Eine Gegenbuchung der Aufteilung ist als mögliche Doublette zurückgehalten.
let splitCounterpartHeldReason = "Eine Gegenbuchung dieser Aufteilung ist als mögliche Doublette zurückgehalten."
/// Eine Gegenbuchung der Aufteilung hat einen offenen Ersatz.
let splitCounterpartReplacementPendingReason = "Eine Gegenbuchung dieser Aufteilung wartet auf einen Ersatz."
/// Die aufgeteilte Buchung ist mit einer anderen zusammengelegt (Roman handelt an einer Gegenbuchung).
let splitOriginMergedReason = "Die aufgeteilte Ursprungsbuchung ist mit einer anderen zusammengelegt."
/// Die aufgeteilte Buchung ist als mögliche Doublette zurückgehalten (Roman handelt an einer Gegenbuchung).
let splitOriginHeldReason = "Die aufgeteilte Ursprungsbuchung ist als mögliche Doublette zurückgehalten."
/// Die aufgeteilte Buchung hat einen offenen Ersatz (Roman handelt an einer Gegenbuchung).
let splitOriginReplacementPendingReason = "Die aufgeteilte Ursprungsbuchung wartet auf einen Ersatz."

/// Eine aufgeteilte Buchung mit Übertrag und die Gegenbuchungen ihrer Übertragszeilen, wie BB sie führt (ledger-s2f8v).
type private SplitGroup = {
    Split: Entry
    /// Je Schlüssel von `Split.SplitTransferCounterparts` die Gegenbuchung, wenn sie per `TransferEntryId` auf `Split`
    /// zeigt; gelöschte mit. In der Reihenfolge der Schlüssel.
    Counterparts: (string * Entry) list
}

/// Die Gruppe einer Buchung (ledger-s2f8v): ist sie aufgeteilt mit Übertragszeile oder Zuordnung, ist sie selbst die
/// aufgeteilte Buchung; zeigt sie per `TransferEntryId` auf eine aufgeteilte Buchung, deren Zuordnung sie enthält, ist sie
/// die Gegenbuchung einer Zeile und die Gruppe die der aufgeteilten. Sonst `None`: ein veralteter Zeiger (etwa nach
/// `EntryReplacedInYnab`, das die Zuordnung leert) macht keine Gruppe, sonst nähmen Löschen und Wiederherstellen an ihr
/// eine fremde Aufteilung mit (Review-Fund zu ledger-s2f8v).
let private loadSplitGroup (entry: Entry) : Async<SplitGroup option> =
    async {
        let isSplitWithTransfer (e: Entry) =
            not (List.isEmpty (splitTransferLines e.Splits)) || not e.SplitTransferCounterparts.IsEmpty
        let! split =
            if isSplitWithTransfer entry then
                async.Return (Some entry)
            else
                match entry.TransferEntryId with
                | Some id ->
                    async {
                        let! linked = Ledger.Persistence.loadEntry id
                        return
                            linked
                            |> Option.filter (fun s ->
                                s.Id <> entry.Id
                                && not (List.isEmpty s.Splits)
                                && s.SplitTransferCounterparts |> Map.exists (fun _ counterpartId -> counterpartId = entry.Id))
                    }
                | None -> async.Return None
        match split with
        | None -> return None
        | Some split ->
            let keys = split.SplitTransferCounterparts |> Map.toList
            let! loaded = Ledger.Persistence.loadEntries (keys |> List.map snd)
            let counterparts =
                keys
                |> List.choose (fun (key, id) ->
                    Map.tryFind id loaded
                    |> Option.filter (fun c -> c.Id <> split.Id && c.TransferEntryId = Some split.Id)
                    |> Option.map (fun c -> key, c))
            return Some { Split = split; Counterparts = counterparts }
    }

/// Die Gegenbuchungen der Gruppe, die als lebend zählen: nicht gelöscht, oder zusammengelegt (dann gesperrt, siehe
/// `groupMemberLockReason`). Rein.
let private liveSplitCounterparts (group: SplitGroup) : (string * Entry) list =
    group.Counterparts |> List.filter (fun (_, c) -> c.Removal.IsNone || c.MergedIntoEntryId.IsSome)

/// Kennt BB weniger Gegenbuchungen (`known`), als die Aufteilung Übertragszeilen hat? Rein.
let private splitCounterpartsMissing (splits: TransactionSplit list) (known: int) : bool =
    List.length (splitTransferLines splits) > known

/// Warum ein Befehl eine Buchung der Gruppe nicht mitführen kann (ledger-s2f8v): zurückgehalten, zusammengelegt oder mit
/// offenem Ersatz. Sonst `None`. Die Sätze nennen die gesperrte Buchung: die aufgeteilte Buchung (`splitOrigin…`), eine
/// Gegenbuchung (`splitCounterpart…`); für `acting`, die Buchung, an der Roman handelt, gelten ihre eigenen Sätze. Rein.
let private groupMemberLockReason (withoutYnab: bool) (group: SplitGroup) (acting: Entry) (member': Entry) : string option =
    let held, merged, pending =
        if member'.Id = acting.Id then
            possibleDuplicateLockedText, entryRestoreMergedText, replacementPendingReasonFor withoutYnab
        elif member'.Id = group.Split.Id then
            splitOriginHeldReason, splitOriginMergedReason, splitOriginReplacementPendingReason
        else
            splitCounterpartHeldReason, splitCounterpartMergedReason, splitCounterpartReplacementPendingReason
    if isHeldAsPossibleDuplicate member' then Some held
    elif member'.MergedIntoEntryId.IsSome then Some merged
    elif member'.PendingReplacement.IsSome then Some pending
    else None

/// Löschen und Verwerfen einer Gruppe ohne YNAB-Ziel (ledger-s2f8v): warum es nicht geht, oder `None`. `acting` ist die
/// Buchung, an der Roman handelt (ihre eigenen Sperren prüft der Befehl vorher). Jede andere Buchung der Gruppe darf nicht
/// gesperrt sein (`groupMemberLockReason`; geprüft vor dem Löschstand, weil eine zusammengelegte aufgeteilte Buchung
/// auch als gelöscht gilt). Ist `acting` eine Gegenbuchung, darf die aufgeteilte Buchung nicht schon gelöscht sein. BB
/// muss zu jeder Übertragszeile eine lebende Gegenbuchung kennen.
let private groupRemovalRefusal (acting: Entry) (group: SplitGroup) : string option =
    let live = liveSplitCounterparts group
    let others =
        (if group.Split.Id = acting.Id then [] else [ group.Split ])
        @ (live |> List.map snd |> List.filter (fun c -> c.Id <> acting.Id))
    // `others` enthält `acting` nie: der Zweig mit dem Satz zum offenen Ersatz von `acting` ist hier unerreichbar, der
    // Schalter „ohne YNAB“ spielt keine Rolle.
    match others |> List.tryPick (groupMemberLockReason false group acting) with
    | Some reason -> Some reason
    | None when group.Split.Id <> acting.Id && group.Split.Removal.IsSome -> Some entryDeleteDeletedText
    | None when splitCounterpartsMissing group.Split.Splits (List.length live) -> Some splitCounterpartUnknownReason
    | None -> None

/// Die Ereignisse beim Löschen oder Verwerfen einer Gruppe: an der aufgeteilten Buchung `splitEvent`, an jeder lebenden
/// Gegenbuchung `TransferCounterpartRemovedInBb` mit `reason` (`PartnerEntryId` ist die aufgeteilte Buchung).
let private groupRemovalEvents
    (now: DateTime)
    (group: SplitGroup)
    (splitEvent: LedgerEventBody)
    (reason: TransferCounterpartRemovalReason)
    : LedgerEvent list =
    // Hier nur nicht gelöschte, anders als `liveSplitCounterparts`: eine zusammengelegte hat `groupRemovalRefusal` vorher
    // abgelehnt, und eine gelöschte bekommt kein zweites Wegnehmen.
    let live = group.Counterparts |> List.map snd |> List.filter (fun c -> c.Removal.IsNone)
    { EntryId = group.Split.Id; OccurredAt = now; Actor = UserInBb; Body = splitEvent }
    :: splitGroupEvents now group.Split live (CounterpartRemoved reason)

/// „Neue Buchung“ als Übertrag ohne YNAB-Ziel (ledger-n2c7d, ADR 0112 Punkt 4), ein eigener Zweig neben dem Weg mit
/// Ziel: das Konto wie bei jeder erfassten Buchung (`Validation.resolveLedgerBookingAccounts`), das Ziel nur gegen die
/// Kassenbuch-Konten (`Validation.checkTransferTargetInLedger`, ohne Übertrags-Payee, ohne YNABs Payee-Liste). Dann
/// `CashExpenseAdded`, `EntryTransferTargetSetInBb` ohne `TransferPayeeId` und die Gegenbuchung im Konto des Ziels in
/// einem Anhängen (`addCashExpenseWith` ohne Push): kein Aufruf, kein Fehlschlag, kein Spiegel.
let private addTransferBookingWithoutYnab
    (now: DateTime)
    (entryId: EntryId)
    (tools: LedgerBookingTools)
    (request: LedgerBookingRequest)
    (target: YnabAccountId)
    : Async<Result<LedgerBookingCreated, string>> =
    async {
        let! ledgerAccounts = tools.LedgerAccounts ()
        let! importAccount = tools.ImportAccount ()
        let resolved =
            Server.Validation.resolveLedgerBookingAccounts true ledgerAccounts [] importAccount { request with Target = None }
            |> Result.bind (fun (account, _) ->
                Server.Validation.checkTransferTargetInLedger ledgerAccounts (Some account.YnabAccountId) target
                |> Result.map (fun targetAccount -> account, targetAccount))
        match resolved with
        | Error reason -> return Error reason
        | Ok (account, targetAccount) ->
            let input, _ =
                cashBookingParts {
                    AccountId = account.LedgerAccountId
                    Date = request.Date
                    Amount = request.Amount
                    IsOutflow = request.IsOutflow
                    Payee = request.PayeeName
                    Memo = request.Memo
                    Category = None
                }
            let counterpartId = newEntryId ()
            let followUps =
                [ EntryTransferTargetSetInBb {
                      OldCategory = None
                      OldPayee = input.Payee
                      OldTransferAccountId = None
                      NewTransferAccountId = targetAccount.Id
                      NewTransferAccountName = targetAccount.Name
                      TransferPayeeId = None
                      NewPayee = Some (transferPayeeName targetAccount.Name)
                      CounterpartEntryId = Some counterpartId } ]
            let pairEventsOf (side: Entry) =
                transferPairEvents
                    now
                    side
                    None
                    (CounterpartAdded (counterpartId, targetAccount.Id, Some account.LedgerAccountId, account.Name))
            // Ohne Push liefert `addCashExpenseWith` heute immer `Ok`; ein `Error` meldete wie der Weg mit Ziel den Grund.
            let! result = addCashExpenseWith followUps pairEventsOf UserInBb now entryId None tools.TriggerMirror input
            let (EntryId id) = entryId
            return
                Ok {
                    EntryId = id
                    AccountName = account.Name
                    PushFailure =
                        match result with
                        | Ok _ -> None
                        | Error err -> Some (ynabErrorText err)
                }
    }

/// Der Befehl "Buchung erfassen" (ledger-at63w): eine Buchung auf einem Konto ohne Import, mit
/// Actor `UserInBb`. `request` ist an der API-Grenze geprüft (`Validation.validateLedgerBooking`).
/// Konto und Ziel prüft `Validation.resolveLedgerBookingAccounts`; jede Ablehnung ohne Ereignis
/// und ohne Push. Dann derselbe Weg wie Bob (`addCashExpenseWith`, ADR 0021):
/// `CashExpenseAdded` ohne `import_id` (ledger-ay81j), der Push, `EntryLinkedToYnab`. Ist das Ziel
/// ein Konto, steht `EntryTransferTargetSetInBb` im selben Schritt hinter `CashExpenseAdded`, und
/// der Push trägt `payee_id` gleich der Übertrags-Payee, ohne `category_id`. Ein gescheiterter
/// Push ist kein Fehler: die Buchung steht im Kassenbuch, `PushFailure` nennt den Grund. Ohne YNAB-Ziel
/// (`tools.Push = None`, ledger-t8k2h) steht die Buchung nur in BB, `PushFailure = None`; ein Übertrag geht dann in den
/// eigenen Zweig `addTransferBookingWithoutYnab` (ledger-n2c7d).
let addLedgerBooking
    (now: DateTime)
    (entryId: EntryId)
    (tools: LedgerBookingTools)
    (request: LedgerBookingRequest)
    : Async<Result<LedgerBookingCreated, string>> =
    async {
        match request.Target, tools.Push with
        | Some (BookAsTransfer target), None -> return! addTransferBookingWithoutYnab now entryId tools request target
        | _ ->
            let! ledgerAccounts = tools.LedgerAccounts ()
            let! importAccount = tools.ImportAccount ()
            let! budget = tools.TransferAccounts ()
            let resolve budget =
                Server.Validation.resolveLedgerBookingAccounts tools.Push.IsNone ledgerAccounts budget importAccount request
            let! resolved =
                match request.Target with
                | Some (BookAsTransfer target) ->
                    match tools.FetchPayees with
                    | Some fetchPayees -> withTransferPayeeFallback fetchPayees target resolve budget
                    // Nicht erreichbar: ohne Ziel nimmt ein Übertrag oben den eigenen Zweig.
                    | None -> async.Return (resolve budget)
                | _ -> async.Return (resolve budget)
            match resolved with
            | Error reason -> return Error reason
            | Ok (account, transfer) ->
                let! category =
                    match request.Target with
                    | Some (BookOnCategory categoryId) ->
                        async {
                            let! resolved = tools.ResolveCategory categoryId
                            return resolved |> Result.map Some
                        }
                    | _ -> async.Return (Ok None)
                match category with
                | Error reason -> return Error reason
                // ADR 0118: das Ziel steht im Ereignis als Kassenbuch-Konto. `resolveLedgerBookingAccounts` prüft es gegen
                // die Übertrags-Ziele aus `ledger_accounts`, ein Ziel ohne Kassenbuch-Konto kommt hier also nicht an.
                | Ok _ when
                    transfer
                    |> Option.exists (fun t -> (ledgerAccountOfYnab ledgerAccounts t.TargetAccountId).IsNone)
                    ->
                    return Error Server.Validation.transferTargetNotBudgetText
                | Ok category ->
                    let booking : CashBooking = {
                        AccountId = account.LedgerAccountId
                        Date = request.Date
                        Amount = request.Amount
                        IsOutflow = request.IsOutflow
                        Payee = request.PayeeName
                        Memo = request.Memo
                        Category = category
                    }
                    let input, manualRequest = cashBookingParts booking
                    // ledger-g6x1m: die Gegenbuchung eines Übertrags legt BB im selben Schritt im Konto des Ziels an.
                    let counterpart =
                        transfer
                        |> Option.bind (fun t -> ledgerAccountOfYnab ledgerAccounts t.TargetAccountId)
                        |> Option.map (fun targetAccount -> newEntryId (), targetAccount)
                    let followUps =
                        match transfer, counterpart with
                        | None, _
                        | _, None -> []
                        | Some t, Some (_, targetAccount) ->
                            [ EntryTransferTargetSetInBb {
                                  OldCategory = None
                                  OldPayee = input.Payee
                                  OldTransferAccountId = None
                                  NewTransferAccountId = targetAccount.Id
                                  NewTransferAccountName = t.TargetName
                                  TransferPayeeId = Some t.TransferPayeeId
                                  NewPayee = Some (transferPayeeName t.TargetName)
                                  CounterpartEntryId = counterpart |> Option.map fst } ]
                    let pairEventsOf (side: Entry) =
                        match counterpart with
                        | Some (counterpartId, targetAccount) ->
                            transferPairEvents
                                now
                                side
                                None
                                (CounterpartAdded (counterpartId, targetAccount.Id, Some account.LedgerAccountId, account.Name))
                        | None -> []
                    let transferPayee = transfer |> Option.map (fun t -> t.TransferPayeeId)
                    let push = tools.Push |> Option.map (fun push () -> push account.YnabAccountId transferPayee manualRequest)
                    let! result = addCashExpenseWith followUps pairEventsOf UserInBb now entryId push tools.TriggerMirror input
                    let (EntryId id) = entryId
                    return
                        Ok {
                            EntryId = id
                            AccountName = account.Name
                            PushFailure =
                                match result with
                                | Ok _ -> None
                                | Error err -> Some (ynabErrorText err)
                        }
    }

let discardNotCapturedText = "Nur eine in BB erfasste Buchung lässt sich so zurücknehmen"
let discardNotLinkedText = "Die Buchung ist noch nicht in YNAB"
let discardReconciledText = "Die Buchung ist abgeglichen"

/// "Rückgängig" nach dem Erfassen (ledger-at63w, ADR "Erfasste Buchung verwerfen"): löscht die
/// Buchung zuerst in YNAB und schreibt erst danach `EntryDiscardedInBb` (Actor `UserInBb`). Nur
/// für eine Buchung, die mit `CashExpenseAdded` durch `UserInBb` entstand, mit YNAB verknüpft,
/// nicht gelöscht und nicht abgeglichen ist; sonst Ablehnung ohne Aufruf und ohne Ereignis.
/// Eine wartende Buchung lehnt der erste Zweig mit dem Satz der Wartesperre ab (ADR 0093 Punkt 6).
/// Scheitert das Löschen, bleibt alles, wie es war. Unter der Schreib-Sperre, der Spiegel danach.
/// `origin` liefert den Actor des ersten Ereignisses der Buchung.
/// Ohne YNAB-Ziel (`deleteInYnab = None`, ADR 0112 Punkt 4, ledger-t8k2h) braucht es keine Verknüpfung: BB schreibt
/// `EntryDiscardedInBb` ohne YNAB-Id, ohne Aufruf und ohne Spiegel, bei einem ganzen Übertrag mit dem Wegnehmen der
/// anderen Seite im selben Anhängen (ledger-n2c7d); ist die andere Seite eine vorhandene Buchung (verbunden oder ein Import,
/// der die Gegenbuchung ersetzt hat, `transferPairOrigin`), löst BB stattdessen die Verbindung
/// (`TransferCounterpartUnlinkedInBb` mit ihrer Kategorie von davor, ledger-s5ytq; ohne Konto der Erfassung im Kassenbuch
/// `discardUnlinkAccountUnknownText`). Eine Aufteilung mit Übertragszeilen verwirft BB mit dem Wegnehmen jeder
/// lebenden Gegenbuchung ihrer Zeilen (`PartnerDiscarded`) im selben Anhängen (ledger-s2f8v, `groupRemovalEvents`). Ein
/// offener Ersatz, ein Übertrag mit unbekannter anderer Seite (`transferPartnerUnknownReason`), eine Übertragszeile ohne
/// bekannte Gegenbuchung (`splitCounterpartUnknownReason`) und eine gesperrte Gegenbuchung (`groupRemovalRefusal`) lehnen
/// dann ab.
let discardCapturedBooking
    (now: DateTime)
    (origin: EntryId -> Async<(Actor * LedgerEventBody) option>)
    (deleteInYnab: (string -> Async<YnabResult<unit>>) option)
    (triggerMirror: unit -> unit)
    (entryId: EntryId)
    : Async<Result<unit, string>> =
    async {
        let! result =
            WriteGuard.exclusive (
                async {
                    match! Ledger.Persistence.loadEntry entryId with
                    | None -> return Error "Buchung nicht gefunden"
                    | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                    | Some (Removed removal) -> return! refuseRemoved removal
                    | Some entry ->
                        match! origin entryId with
                        | Some (UserInBb, CashExpenseAdded _) ->
                            // ledger-g6x1m: die andere Seite eines Übertrags fällt im selben Schritt weg.
                            let! partner = loadPairPartner entry
                            let record (ynabTransactionId: string option) (otherSide: TransferPairChange) =
                                async {
                                    do!
                                        Ledger.Persistence.appendAndApply (
                                            { EntryId = entryId
                                              OccurredAt = now
                                              Actor = UserInBb
                                              Body = EntryDiscardedInBb { YnabTransactionId = ynabTransactionId } }
                                            :: transferPairEvents now entry partner otherSide
                                        )
                                    return Ok ()
                                }
                            match deleteInYnab with
                            | _ when entry.Cleared = Reconciled -> return Error discardReconciledText
                            | None when entry.PendingReplacement.IsSome -> return! refuseReplacementPending ()
                            | None ->
                                // ledger-s2f8v: eine Aufteilung mit Übertragszeilen nimmt die Gegenbuchungen der Zeilen mit.
                                match! loadSplitGroup entry with
                                | Some group ->
                                    match groupRemovalRefusal entry group with
                                    | Some reason -> return Error reason
                                    | None ->
                                        do!
                                            Ledger.Persistence.appendAndApply (
                                                groupRemovalEvents
                                                    now
                                                    group
                                                    (EntryDiscardedInBb { YnabTransactionId = None })
                                                    PartnerDiscarded
                                            )
                                        return Ok ()
                                | None ->
                                    match! removalRefusalWithoutYnab splitCounterpartUnknownReason entry partner with
                                    | Some reason -> return Error reason
                                    | None ->
                                        // ledger-s5ytq: ist die andere Seite eine vorhandene Buchung, löst BB die
                                        // Verbindung, statt sie wegzunehmen.
                                        let! origin =
                                            match partner with
                                            | Some p -> transferPairOriginOf entry p
                                            | None -> async.Return WithOwnCounterpart
                                        match origin with
                                        | WithOwnCounterpart -> return! record None (CounterpartRemoved PartnerDiscarded)
                                        | WithExistingEntry category ->
                                            let! accounts = Ledger.Persistence.loadAccounts ()
                                            match ledgerAccountNameIn accounts entry.AccountId with
                                            | None -> return Error discardUnlinkAccountUnknownText
                                            | Some ownName -> return! record None (CounterpartUnlinked (ownName, category))
                            | Some deleteInYnab ->
                                let! links = Ledger.Persistence.linksForEntry entryId
                                match currentYnabTransactionId links with
                                | None -> return Error discardNotLinkedText
                                | Some ynabTransactionId ->
                                    match! deleteInYnab ynabTransactionId with
                                    | Error err -> return Error (ynabErrorText err)
                                    | Ok () -> return! record (Some ynabTransactionId) (CounterpartRemoved PartnerDiscarded)
                        | _ -> return Error discardNotCapturedText
                }
            )
        if Result.isOk result && deleteInYnab.IsSome then triggerMirror ()
        return result
    }

/// Der Weg zurück (ledger-qvjvs): ein Übertrag zwischen Budget-Konten wird wieder eine
/// normale Buchung mit Kategorie und dem Payee aus BB vor dem Übertrag. Kennt BB die andere Seite (ledger-g6x1m), fällt
/// sie im selben Schritt weg (`TransferCounterpartRemovedInBb`), und ohne Payee davor wird die Buchung „ohne Payee“ (ADR
/// 0089 Punkt 3 fällt); ist die andere Seite ein Bankimport, lehnt der Befehl ab (R1). Ohne bekannte andere Seite und
/// ohne Payee davor lehnt er wie bisher ab. Läuft innerhalb von `setEntryCategory`.
let private clearTransfer
    (now: DateTime)
    (tools: TransferWriteTools)
    (entry: Entry)
    (names: Map<Guid, string>)
    (newCategory: CategoryRef option)
    : Async<Result<CategoryChangeOutcome, string>> =
    async {
        let! partner = loadPairPartner entry
        match entry.TransferAccountId, entry.PayeeBeforeTransfer, partner with
        | None, _, _
        | _, None, None -> return Error transferUnknownPayeeReason
        | Some oldTarget, payee, _ ->
            let! partnerIsImport = partnerIsBankImport partner
            let! links = Ledger.Persistence.linksForEntry entry.Id
            if partnerIsImport then
                return Error transferPartnerBankImportReason
            elif (currentYnabTransactionId links).IsNone then
                return Error transferNotLinkedReason
            else
                let baseline = transferBaseline entry
                do!
                    Ledger.Persistence.appendAndApply (
                        reviewMarkEvent entry.Id now UserInBb (
                            EntryTransferTargetClearedInBb {
                                OldTransferAccountId = oldTarget
                                NewCategory = newCategory
                                OldPayee = entry.Payee
                                NewPayee = payee
                            }
                        )
                        :: transferPairEvents now entry partner (CounterpartRemoved TransferCleared)
                    )
                let write = Ynab.BackToCategory (newCategory |> Option.map (fun c -> c.CategoryId), payee)
                let! writeBack =
                    pushTransfer now tools entry.Id baseline entry.CategorizationWriteBackFailure.IsSome write
                let! accounts = Ledger.Persistence.loadAccounts ()
                return
                    Ok
                        { Previous = entry.Category |> Option.map (categoryChoiceOf names)
                          Change = CategoryChanged
                          WriteBack = writeBack
                          PreviousTransferAccountId = ynabTransferTargetOf accounts (Some oldTarget)
                          LinkedCounterpartDate = None
                          OtherSideEntryId = None }
    }

/// Der Weg zurück ohne YNAB-Ziel (ledger-n2c7d, ADR 0112 Punkt 4), ein eigener Zweig neben `clearTransfer`: BB muss die
/// andere Seite kennen (`removalRefusalWithoutYnab`: an der Gegenbuchung einer Split-Zeile `splitCounterpartTransferReason`,
/// sonst `transferPartnerUnknownReason`). Dann `EntryTransferTargetClearedInBb` (Payee von vor dem Übertrag, ohne ihn
/// „ohne Payee“) und im selben Anhängen die Folge an der anderen Seite: BB nimmt sie weg (`TransferCleared`). Ist sie ein
/// Bankimport, gilt R1 (`transferPartnerBankImportReason`, Ablehnung ohne Ereignis), außer die handelnde Seite ist selbst
/// ein Bankimport: dann löst BB die Verbindung (`TransferCounterpartUnlinkedInBb`, ledger-xbgv2, Roman 2026-12-13), beide
/// bleiben als normale Buchungen stehen. Ist das Paar durch Verbinden entstanden (ledger-g4d0b), löst BB immer, auch ohne
/// Bankimport, und die andere Seite trägt ihre Kategorie von vor dem Verbinden (`linkedPairCategory`). Fehlt dafür das
/// eigene Konto im Kassenbuch, `transferUnlinkAccountUnknownText`. Nach dem Lösen nennt die Antwort die gelöste Seite
/// (`OtherSideEntryId`), damit der Client ihre Zeile neu lädt.
/// Keine Verknüpfung nötig, kein Push, kein Fehlschlag. Läuft innerhalb von `setEntryCategory`.
let private clearTransferWithoutYnab
    (now: DateTime)
    (entry: Entry)
    (names: Map<Guid, string>)
    (newCategory: CategoryRef option)
    : Async<Result<CategoryChangeOutcome, string>> =
    async {
        let! partner = loadPairPartner entry
        match entry.TransferAccountId, partner with
        | Some oldTarget, Some p ->
            let! partnerIsImport = partnerIsBankImport partner
            let! linkedCategory = linkedPairCategory entry p
            let! accounts = Ledger.Persistence.loadAccounts ()
            let unlink (newCategory: CategoryRef option) =
                async {
                    match ledgerAccountNameIn accounts entry.AccountId with
                    | None -> return Error transferUnlinkAccountUnknownText
                    | Some ownName ->
                        let (EntryId other) = p.Id
                        return
                            Ok (
                                transferPairEvents now entry partner (CounterpartUnlinked (ownName, newCategory)),
                                Some other
                            )
                }
            let! otherSide =
                async {
                    match linkedCategory with
                    | Some newCategory -> return! unlink newCategory
                    | None when not partnerIsImport ->
                        return Ok (transferPairEvents now entry partner (CounterpartRemoved TransferCleared), None)
                    | None ->
                        let! selfIsImport = entryIsBankImport entry.Id
                        if not selfIsImport then return Error transferPartnerBankImportReason
                        else return! unlink None
                }
            match otherSide with
            | Error reason -> return Error reason
            | Ok (otherSideEvents, unlinkedSide) ->
                do!
                    Ledger.Persistence.appendAndApply (
                        reviewMarkEvent entry.Id now UserInBb (
                            EntryTransferTargetClearedInBb {
                                OldTransferAccountId = oldTarget
                                NewCategory = newCategory
                                OldPayee = entry.Payee
                                NewPayee = entry.PayeeBeforeTransfer
                            }
                        )
                        :: otherSideEvents
                    )
                return
                    Ok
                        { Previous = entry.Category |> Option.map (categoryChoiceOf names)
                          Change = CategoryChanged
                          WriteBack = CategoryNotSent
                          PreviousTransferAccountId = ynabTransferTargetOf accounts (Some oldTarget)
                          LinkedCounterpartDate = None
                          OtherSideEntryId = unlinkedSide }
        | _ ->
            let! refusal = removalRefusalWithoutYnab splitCounterpartTransferReason entry partner
            return Error (refusal |> Option.defaultValue transferPartnerUnknownReason)
    }

/// Der Befehl `setEntryCategory` (ADR 0055): lädt die Buchung, lehnt Unzulässiges ab
/// (Fehler, kein Ereignis), schreibt bei einer Änderung zuerst `EntryRecategorized`
/// (Actor `UserInBb`) und ruft danach den Push. Ziel gleich Ist (`categorizationIdentity`):
/// kein Ereignis, kein Push, `CategoryUnchanged`. Läuft unter der Schreib-Sperre
/// (`WriteGuard`), nie während eines Spiegel-Laufs. Bei einem Übertrag zwischen
/// Budget-Konten ist es der Weg zurück zur normalen Buchung (`clearTransfer`, ledger-qvjvs); ohne
/// Übertrags-Werkzeuge (`transfer = None`, ohne YNAB-Ziel) der eigene Zweig `clearTransferWithoutYnab` (ledger-n2c7d).
let setEntryCategory
    (now: DateTime)
    (push: CategoryPush option)
    (transfer: TransferWriteTools option)
    (entryId: EntryId)
    (target: YnabCategoryId option)
    : Async<Result<CategoryChangeOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry ->
                let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
                match categoryNotChangeable withoutYnab entry with
                | Some reason when reason <> SkipTransfer -> return Error (categoryNotChangeableText reason)
                | blocked ->
                    let! names = Ledger.Persistence.loadCategoryNames ()

                    let targetRef : Result<CategoryRef option, string> =
                        match target with
                        | None -> Ok None
                        | Some categoryId ->
                            let (YnabCategoryId id) = categoryId
                            match Map.tryFind id names with
                            | Some name -> Ok (Some { CategoryId = categoryId; CategoryName = name })
                            | None -> Error "Unbekannte Kategorie"

                    match targetRef with
                    | Error reason -> return Error reason
                    | Ok newCategory when blocked = Some SkipTransfer ->
                        // Den Weg wählen allein die Übertrags-Werkzeuge (`transfer`); `push` spielt beim Aufheben keine Rolle.
                        match transfer with
                        | Some transfer -> return! clearTransfer now transfer entry names newCategory
                        | None -> return! clearTransferWithoutYnab now entry names newCategory
                    | Ok newCategory ->
                        let previous = entry.Category |> Option.map (categoryChoiceOf names)

                        if categorizationIdentity entry.Category entry.Splits = categorizationIdentity newCategory [] then
                            return Ok { Previous = previous; Change = CategoryUnchanged; WriteBack = CategoryNotSent; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }
                        else
                            do!
                                Ledger.Persistence.appendAndApply [
                                    reviewMarkEvent entryId now UserInBb (
                                        EntryRecategorized {
                                            OldCategory = entry.Category
                                            NewCategory = newCategory
                                            OldSplits = []
                                            NewSplits = []
                                            OldPayee = entry.Payee
                                            NewPayee = entry.Payee
                                            SplitTransferCounterparts = None
                                        }
                                    )
                                ]

                            let baseline = categoryBaseline entry (entry.Category, entry.Splits)
                            let! writeBack = pushCategory now push entry baseline target
                            return Ok { Previous = previous; Change = CategoryChanged; WriteBack = writeBack; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }
        }
    )

// ============================================
// Kategorie für eine ganze Auswahl, ein Sammel-PATCH (ledger-w29y6)
// ============================================

/// Der Sammel-Push der Kategorie, injiziert wie `ReviewMarkBatchPush`: bekommt je
/// geänderter, verknüpfter Buchung YNAB-Id und Ziel-Kategorie und liefert die Ids, die YNAB
/// nicht als gespeichert nennt. Ein `Error` trifft den ganzen Stapel (`Ynab.updateCategoryBatch`).
type CategoryBatchPush = Ynab.CategoryBatchItem list -> Async<YnabResult<string list>>

/// Der Grund für eine Buchung, die YNAB in der Antwort des Sammel-PATCH nicht nennt.
let categoryNotSavedReason = "YNAB hat die Buchung im Sammelaufruf nicht gespeichert"

/// Setzt die Kategorie (oder "ohne Kategorie") für die ganze Auswahl. Eine unbekannte
/// Ziel-Kategorie lehnt den ganzen Befehl ab (Fehler, kein Ereignis). Je Buchung wie
/// `setEntryCategory`: nicht änderbar (`categoryNotChangeable`) oder Ziel gleich Ist
/// (`categorizationIdentity`) wird übersprungen, ohne Ereignis und ohne PATCH. Für jede
/// geänderte Buchung steht ein eigenes `EntryRecategorized`, danach geht EIN Sammel-PATCH
/// mit den verknüpften hinaus (ohne verknüpfte kein PATCH). Mit YNAB-Ziel bekommt eine nicht
/// verknüpfte Buchung `EntryCategorizationWriteBackFailed` (Grund `categoryNotLinkedReason`);
/// ohne Ziel bleibt es bei den Ereignissen, jedes `WriteBack` ist `CategoryNotSent` (ADR 0112
/// Punkt 3). Scheitert der PATCH, trägt jede Buchung darin einen Fehlschlag mit der Baseline aus
/// `categoryBaseline`; nennt die Antwort einzelne nicht gespeicherte Ids, gelten nur diese
/// als gescheitert. Erfolg bei offenem früheren Fehlschlag schreibt
/// `EntryCategorizationWrittenBackToYnab`. Läuft unter der Schreib-Sperre (`WriteGuard`).
let setEntryCategoryBatch
    (now: DateTime)
    (push: CategoryBatchPush option)
    (selection: ReviewMarkBatchSelection)
    (target: YnabCategoryId option)
    : Async<Result<CategoryBatchOutcome, string>> =
    WriteGuard.exclusive (
        async {
            let! names = Ledger.Persistence.loadCategoryNames ()

            let targetRef : Result<CategoryRef option, string> =
                match target with
                | None -> Ok None
                | Some categoryId ->
                    let (YnabCategoryId id) = categoryId
                    match Map.tryFind id names with
                    | Some name -> Ok (Some { CategoryId = categoryId; CategoryName = name })
                    | None -> Error "Unbekannte Kategorie"

            match targetRef with
            | Error reason -> return Error reason
            | Ok newCategory ->
                let! ids = resolveReviewMarkBatchSelection selection
                let candidates = ResizeArray<Entry>()
                let skipped = ResizeArray<CategorySkipReason>()
                let mutable unchanged = 0

                let! entries = Ledger.Persistence.loadEntries ids
                let! withoutYnab = Server.YnabTarget.withoutYnabNow ()

                for entryId in ids do
                    match Map.tryFind entryId entries with
                    | None -> skipped.Add SkipNotFound
                    | Some entry when isHeldAsPossibleDuplicate entry -> skipped.Add SkipPossibleDuplicate
                    | Some entry ->
                        match categoryNotChangeable withoutYnab entry with
                        | Some reason -> skipped.Add reason
                        | None ->
                            if categorizationIdentity entry.Category entry.Splits = categorizationIdentity newCategory [] then
                                unchanged <- unchanged + 1
                            else
                                candidates.Add entry

                let changed = candidates |> Seq.toList

                if List.isEmpty changed then
                    return Ok { Changed = []; UnchangedCount = unchanged; Skipped = skipped |> Seq.toList }
                else
                    do!
                        Ledger.Persistence.appendAndApply [
                            for entry in changed ->
                                reviewMarkEvent entry.Id now UserInBb (
                                    EntryRecategorized {
                                        OldCategory = entry.Category
                                        NewCategory = newCategory
                                        OldSplits = []
                                        NewSplits = []
                                        OldPayee = entry.Payee
                                        NewPayee = entry.Payee
                                        SplitTransferCounterparts = None
                                    }
                                )
                        ]

                    // Ohne YNAB-Ziel nur die Ereignisse, kein Aufruf und kein Fehlvermerk (ADR 0112 Punkt 3).
                    match push with
                    | None ->
                        let outcomes : CategoryBatchChange list =
                            [ for entry in changed ->
                                let (EntryId id) = entry.Id
                                { EntryId = id
                                  Previous = entry.Category |> Option.map (categoryChoiceOf names)
                                  WriteBack = CategoryNotSent } ]

                        return Ok { Changed = outcomes; UnchangedCount = unchanged; Skipped = skipped |> Seq.toList }
                    | Some push ->
                        let linked = ResizeArray<Entry * string>()
                        let unlinked = ResizeArray<Entry>()
                        let! links = Ledger.Persistence.linksForEntries [ for entry in changed -> entry.Id ]

                        for entry in changed do
                            match ynabTransactionIdIn links entry.Id with
                            | Some ynabId -> linked.Add((entry, ynabId))
                            | None -> unlinked.Add entry

                        let linked = linked |> Seq.toList

                        let! pushed =
                            if List.isEmpty linked then
                                async { return Ok [] }
                            else
                                push [ for _, ynabId in linked -> ({ YnabTransactionId = ynabId; CategoryId = target }: Ynab.CategoryBatchItem) ]

                        let reasonOfLinked (ynabId: string) : string option =
                            match pushed with
                            | Ok notSaved when notSaved |> List.contains ynabId -> Some categoryNotSavedReason
                            | Ok _ -> None
                            | Error err -> Some (describeCategoryPushError err)

                        let results : (Entry * string option) list =
                            [ for entry in changed ->
                                match linked |> List.tryFind (fun (e, _) -> e.Id = entry.Id) with
                                | Some (_, ynabId) -> entry, reasonOfLinked ynabId
                                | None -> entry, Some categoryNotLinkedReason ]

                        do!
                            Ledger.Persistence.appendAndApply [
                                for entry, reason in results do
                                    match reason with
                                    | Some r ->
                                        let baseline = categoryBaseline entry (entry.Category, entry.Splits)
                                        categoryFailureEvent entry.Id now r baseline
                                    | None ->
                                        if entry.CategorizationWriteBackFailure.IsSome then
                                            reviewMarkEvent entry.Id now UserInBb EntryCategorizationWrittenBackToYnab
                            ]

                        let outcomes : CategoryBatchChange list =
                            [ for entry, reason in results ->
                                let (EntryId id) = entry.Id
                                { EntryId = id
                                  Previous = entry.Category |> Option.map (categoryChoiceOf names)
                                  WriteBack =
                                    (match reason with
                                     | Some r -> CategorySendFailed r
                                     | None -> CategorySent) } ]

                        return Ok { Changed = outcomes; UnchangedCount = unchanged; Skipped = skipped |> Seq.toList }
        }
    )

/// "Erneut senden" am Hinweis "Kategorie nicht in YNAB" (ADR 0055, Punkt 4): sendet den
/// aktuellen BB-Stand. Erfolg schreibt `EntryCategorizationWrittenBackToYnab` (Actor
/// `UserInBb`), ein erneuter Fehlschlag ersetzt den Grund (die Baseline bleibt). Ohne
/// offenen Fehlschlag tut der Befehl nichts (`CategoryNotSent`).
let retryCategorizationWriteBack
    (now: DateTime)
    (push: CategoryPush option)
    (entryId: EntryId)
    : Async<Result<CategoryWriteBack, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry when entry.CategorizationWriteBackFailure.IsNone -> return Ok CategoryNotSent
            // Ohne YNAB-Ziel (ADR 0112 Punkt 3): kein Aufruf, kein Ereignis, der alte Fehlschlag bleibt stehen.
            | Some _ when push.IsNone -> return Ok CategoryNotSent
            | Some entry when not (List.isEmpty entry.Splits) ->
                return Error "Die Buchung ist aufgeteilt, die Kategorien ändert der Split-Editor"
            | Some entry ->
                let baseline = categoryBaseline entry (entry.Category, entry.Splits)
                let target = entry.Category |> Option.map (fun c -> c.CategoryId)
                let! writeBack = pushCategory now push entry baseline target
                return Ok writeBack
        }
    )

// ============================================
// Split-Schreibweg (ADR 0058, ledger-kxme4)
// ============================================

/// Die YNAB-Aufrufe des Split-Schreibwegs, injiziert wie `CategoryPush`. Der Aufrufer
/// (`Server.Api`) bindet Token und Budget ein; ein Test ersetzt sie durch Aufzeichner. Ohne YNAB-Ziel bekommen die
/// Befehle `None` (ADR 0112 Punkt 3, ledger-h5d2n).
type SplitWriteTools = {
    /// Ist das Konto (YNAB-Id) ein Tracking-Konto? Auf Tracking-Konten gibt es keine Splits.
    IsTrackingAccount: YnabAccountId -> Async<YnabResult<bool>>
    /// Eine Zeile mit Kategorie auf einer in YNAB unaufgeteilten Buchung: gewöhnlicher
    /// Kategorie-PUT (wie `setEntryCategory`).
    PutCategory: CategoryPush
    /// Aufteilen einer in YNAB unaufgeteilten Buchung per PUT (ADR 0058, Punkt 1). `Error`
    /// auch dann, wenn die Antwort keine `subtransactions` trägt.
    PutSplits: string -> TransactionSplit list -> Async<YnabResult<unit>>
    /// DELETE der alten Buchung (ADR 0058, Punkt 2, erster Schritt).
    Delete: string -> Async<YnabResult<unit>>
    /// POST der Ersatzbuchung (zweiter Schritt), liefert die neue YNAB-Id.
    Create: Ynab.SplitReplacement -> Async<YnabResult<string>>
    /// Stößt den Spiegel an, nach Freigabe der Schreib-Sperre: wenn YNAB die Ersatzbuchung schon
    /// kennt (409, ledger-f8bjm), verknüpft der Spiegel ihre neue YNAB-Id.
    TriggerMirror: unit -> unit
}

/// Das längste `import_id`, das YNAB annimmt.
[<Literal>]
let ImportIdMaxLength = 36

let private replacementSuffix = System.Text.RegularExpressions.Regex(@"^(.*):r(\d+)$")

/// Zerlegt eine `import_id` in Stamm und Zahl der bisherigen Ersätze (`BB:abc:r2` ist
/// `BB:abc` und 2; ohne Suffix ist die Zahl 0). Rein.
let private splitReplacementSuffix (importId: string) : string * int =
    let m = replacementSuffix.Match importId
    if m.Success then m.Groups.[1].Value, int m.Groups.[2].Value else importId, 0

/// Die aktuelle `import_id` einer Buchung: unter ihren `import_id`-Verknüpfungen die mit der
/// höchsten Ersatz-Zahl (ADR 0058, Punkt 2). Rein.
let currentImportId (links: EntryLink list) : string option =
    links
    |> List.filter (fun l -> l.System = ImportIdSystem)
    |> List.sortBy (fun l -> snd (splitReplacementSuffix l.Value))
    |> List.tryLast
    |> Option.map (fun l -> l.Value)

/// Was der Einzel-Push einer Buchung an YNAB schickt: Konto, Request, `import_id` und
/// Flag-Farbe.
type EntryPushPlan = {
    YnabAccountId: YnabAccountId
    Request: ManualTransactionRequest
    ImportId: string option
    FlagColor: string option
    /// Die Übertrags-Payee einer Buchung ohne Kategorie und ohne Split mit Übertrags-Ziel
    /// (ledger-at63w): der Push geht dann mit ihr hinaus (`transferPayeeIdFor`), nicht mit dem
    /// Payee-Namen. `None` ohne Übertrag.
    TransferPayeeId: string option
}

/// Die Übertrags-Payee eines in BB gesetzten Übertrags auf `target`: aus dem letzten
/// `EntryTransferTargetSetInBb` mit diesem Ziel im Log der Buchung (ledger-at63w). Rein.
let transferPayeeIdFor (events: LedgerEvent list) (target: LedgerAccountId) : string option =
    events
    |> List.choose (fun e ->
        match e.Body with
        | EntryTransferTargetSetInBb p when p.NewTransferAccountId = target -> p.TransferPayeeId
        | _ -> None)
    |> List.tryLast

let transferPayeeUnknownReason = "Für das Übertrags-Ziel kennt BB keinen Übertrags-Payee"

/// Der Push einer Kassenbuch-Buchung (ledger-bk3q8, vorher inline in `Server.Api.entryPush`):
/// Betrag ohne Vorzeichen, die Richtung als `IsOutflow`, ein fehlender Payee als leerer
/// Text, die Kategorie als Id, die aktuelle `import_id` aus den Verknüpfungen
/// (`currentImportId`, auch nach einem Ersatz) und die Flag-Farbe des BB-Stands. Eine in BB
/// erfasste Buchung (`isCapturedInBb origin`) geht ohne `import_id`, auch mit einer alten
/// `BB:`-Verknüpfung (ledger-ay81j, ADR 0004 Nachtrag 2026-11-13). Ein
/// Übertrag ohne Kategorie und ohne Split geht mit der Übertrags-Payee aus `events` (dem Log
/// der Buchung); kennt das Log keine, ist das `transferPayeeUnknownReason`. Gehört das Konto
/// zu keinem YNAB-Konto, gibt es keinen Request, sondern `pushNotPossibleReason`. Rein.
let planEntryPush
    (accounts: LedgerAccount list)
    (origin: (Actor * LedgerEventBody) option)
    (links: EntryLink list)
    (events: LedgerEvent list)
    (entry: Entry)
    : Result<EntryPushPlan, string> =
    let transferPayee =
        match entry.TransferAccountId with
        | Some target when entry.Category.IsNone && List.isEmpty entry.Splits ->
            match transferPayeeIdFor events target with
            | Some payeeId -> Ok (Some payeeId)
            | None -> Error transferPayeeUnknownReason
        | _ -> Ok None
    match accounts |> List.tryFind (fun a -> a.Id = entry.AccountId), transferPayee with
    | Some { Link = YnabMirrored _ }, Error reason -> Error reason
    | Some { Link = YnabMirrored ynabAccountId }, Ok transferPayeeId ->
        Ok {
            YnabAccountId = ynabAccountId
            Request = {
                Amount = abs entry.Amount.Amount
                IsOutflow = entry.Amount.Amount < 0m
                PayeeName = entry.Payee |> Option.defaultValue ""
                CategoryId = entry.Category |> Option.map (fun c -> c.CategoryId)
                Date = entry.Date
                Memo = entry.Memo
            }
            ImportId = if isCapturedInBb origin then None else currentImportId links
            FlagColor = pushFlagColorOf entry
            TransferPayeeId = transferPayeeId
        }
    | _ -> Error pushNotPossibleReason

/// Lädt, was `planEntryPush` braucht (Konten, Verknüpfungen, das Log der Buchung einmal für
/// Ursprung und Übertrags-Payee), und plant den Push (ledger-at63w, vorher inline in
/// `Server.Api.entryPushWith`).
let loadEntryPushPlan (entry: Entry) : Async<Result<EntryPushPlan, string>> =
    async {
        let! accounts = Ledger.Persistence.loadAccounts ()
        let! links = Ledger.Persistence.linksForEntry entry.Id
        let! recorded = Ledger.Persistence.loadEventsForEntry entry.Id
        let events = recorded |> List.map (fun r -> r.Event)
        return planEntryPush accounts (originOf events) links events entry
    }

/// Die `import_id` der Ersatzbuchung: der Stamm der aktuellen plus `:r<n>`, n ist die Zahl
/// der bisherigen Ersätze plus 1 (ADR 0058, Punkt 2). Wäre das länger als
/// `ImportIdMaxLength`, wird der Stamm von hinten gekürzt (Nachtrag 2026-11-09, ledger-m7k2d:
/// Barbuchungen und erzwungene Importe tragen 35 Zeichen). Der gekürzte Stamm ist ein Präfix
/// des ursprünglichen; kurze `import_id`s bleiben ungekürzt. Ohne `import_id` keine. Rein.
/// Gekürzt werden die letzten Hex-Stellen einer Guid (EntryId v7 oder Zufalls-Guid), also ihr
/// Zufallsteil; von 32 bleiben 30 (ab `:r10` 29), zwei Buchungen fallen praktisch nie zusammen.
/// Ungefährlich nur, solange keine Comdirect-`import_id` (`generateImportId`, `BB:` plus
/// Reference) gekürzt wird: `matchesImportId` braucht `BB:<Reference>` voll, das gilt für
/// References bis 30 Zeichen (ab `:r10` 29). Ein ING-Schlüssel (`ING:` plus 28 Hex-Zeichen, 32 Zeichen) bleibt
/// bis `:r99` ungekürzt; `knownImports` findet ihn weiter über die ursprünglichen `importid`- und
/// `ing`-Verknüpfungen.
let replacementImportId (current: string option) : string option =
    current
    |> Option.map (fun id ->
        let stem, replaced = splitReplacementSuffix id
        let suffix = $":r{replaced + 1}"
        let maxStem = ImportIdMaxLength - suffix.Length
        let kept = if stem.Length > maxStem then stem.Substring(0, maxStem) else stem
        kept + suffix)

/// Die `import_id`, aus der Ersatz und Wiederherstellen ihre Ersatz-`import_id` rechnen
/// (`replacementImportId`): die aktuelle. Eine in BB erfasste Buchung, die seit ledger-ay81j ohne
/// `import_id` an YNAB geht und darum keine `importid`-Verknüpfung hat, nimmt den Stamm
/// `BB:<EntryId>` (die EntryId als Guid ohne Bindestriche, 35 Zeichen, wie vor ledger-ay81j die
/// feste `import_id`). So schickt ein Wiederholen nach verlorener Antwort dieselbe
/// Ersatz-`import_id`, und YNAB fängt es per 409 ab, statt eine zweite Buchung anzulegen
/// (Owner-Entscheidung 2026-11-13). Eine Buchung aus YNAB ohne `import_id` hat keine. Rein.
let replacementBaseImportId (capturedInBb: bool) (entryId: EntryId) (current: string option) : string option =
    match current with
    | Some _ -> current
    | None when capturedInBb ->
        let (EntryId id) = entryId
        Some $"{ImportIdPrefix}:{id:N}"
    | None -> None

/// Die Form einer Split-Anfrage nach der Prüfung: eine Kategorie (Aufheben oder
/// gewöhnliche Kategorie) oder mindestens zwei Zeilen.
type SplitRequest =
    | SingleLine of CategoryRef option
    | MultipleLines of TransactionSplit list

let private formatAmount (value: decimal) : string =
    value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)

/// Prüft die Zeilen einer Split-Anfrage gegen den Buchungsbetrag (ADR 0058, Punkt 1; die
/// Invarianten stehen in `Shared.Domain.mkSplits`, ADR 0006). Leere Liste: abgelehnt. Eine
/// Zeile: Kategorie oder unkategorisiert, voller Betrag; eine einzelne Übertrags-Zeile ist
/// abgelehnt. Zwei oder mehr: `mkSplits`. Rein. Die Kategorie-Namen prüft der Befehl danach
/// gegen den Bestand (`SingleLine` trägt hier nur die Id mit dem übergebenen Namen).
let classifySplitLines (total: Money) (lines: TransactionSplit list) : Result<SplitRequest, string> =
    match lines with
    | [] -> Error "Es fehlen die Zeilen des Splits"
    | [ single ] ->
        if single.Amount.Currency <> total.Currency || abs (single.Amount.Amount - total.Amount) > 0.01m then
            Error "Eine einzelne Zeile muss den ganzen Buchungsbetrag tragen"
        else
            match single.Target with
            | ToTransfer _ -> Error "Eine einzelne Übertrags-Zeile ist kein Split"
            | ToCategory (id, name) -> Ok (SingleLine (Some { CategoryId = id; CategoryName = name }))
            | Uncategorized -> Ok (SingleLine None)
    | many ->
        match mkSplits total many with
        | Ok splits -> Ok (MultipleLines splits)
        | Error (SumMismatch (expected, actual)) ->
            Error $"Die Summe der Zeilen ({formatAmount actual}) weicht vom Betrag ({formatAmount expected}) ab"
        | Error CurrencyMismatch -> Error "Die Zeilen haben nicht dieselbe Währung wie die Buchung"
        | Error (TooFewLines _) -> Error "Ein Split braucht mindestens zwei Zeilen"

/// Setzt die Namen der Kategorien aus dem Bestand ein und lehnt unbekannte ab.
let private resolveSplitNames
    (names: Map<Guid, string>)
    (request: SplitRequest)
    : Result<CategoryRef option * TransactionSplit list, string> =
    let live (YnabCategoryId id as categoryId) (name: string) =
        match Map.tryFind id names with
        | Some current -> Some (categoryId, Ledger.Persistence.liveCategoryName names categoryId name)
        | None -> None

    match request with
    | SingleLine None -> Ok (None, [])
    | SingleLine (Some category) ->
        match live category.CategoryId category.CategoryName with
        | Some (id, name) -> Ok (Some { CategoryId = id; CategoryName = name }, [])
        | None -> Error "Unbekannte Kategorie"
    | MultipleLines lines ->
        let resolved =
            lines
            |> List.map (fun line ->
                match line.Target with
                | ToCategory (id, name) ->
                    match live id name with
                    | Some (resolvedId, resolvedName) ->
                        Ok { line with Target = ToCategory (resolvedId, resolvedName) }
                    | None -> Error "Unbekannte Kategorie"
                | _ -> Ok line)
        match resolved |> List.tryPick (function Error e -> Some e | Ok _ -> None) with
        | Some e -> Error e
        | None -> Ok (None, resolved |> List.choose (function Ok l -> Some l | Error _ -> None))

/// Warum eine Buchung nicht aufgeteilt oder in ihrem Split geändert werden kann (ADR 0058,
/// Punkt 6 und 7), oder `None`. `withoutYnab` ist der Schalter „ohne YNAB“ für das Wort des Löschgrunds
/// (ledger-k2p9w). Rein.
let splitNotChangeableReason (withoutYnab: bool) (entry: Entry) : string option =
    match entry.Removal with
    | Some removal -> Some (removedRefusal withoutYnab removal)
    | None ->
    if entry.Cleared = Reconciled then Some "Abgeglichene Buchungen lassen sich nicht aufteilen"
    elif entry.Category.IsNone
         && List.isEmpty entry.Splits
         && (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome) then
        Some "Ein Übertrag zwischen Budget-Konten lässt sich nicht aufteilen"
    else None

/// Die in YNAB schon gelöschte alte Id eines halben Ersatzes (ADR 0058 Punkt 3): aus dem
/// Fehlschlag, oder aus einem offenen Ersatz der Art `Replace`, auch wenn (nach einem Absturz
/// zwischen `EntryReplacementSentToYnab` und dem Fehlschlag) kein Fehlschlag sie trägt
/// (ledger-f8bjm). Dann geht "Erneut senden" nur noch als POST. Rein.
let deletedForReplacement (entry: Entry) : string option =
    match entry.CategorizationWriteBackFailure |> Option.bind (fun f -> f.YnabDeletedTransactionId) with
    | Some id -> Some id
    | None ->
        entry.PendingReplacement
        |> Option.filter (fun p -> p.Kind = Replace)
        |> Option.map (fun p -> p.OldYnabTransactionId)

/// Steht ein Split- oder Betrags-Ersatz offen (`PendingReplacement` der Art `Replace`)? Rein.
let hasOpenReplace (entry: Entry) : bool =
    entry.PendingReplacement |> Option.exists (fun p -> p.Kind = Replace)

/// Die Texte der Sperren, vom Befehl und vom Lesepfad gemeinsam benutzt.
let trackingSplitReason = "Auf einem Tracking-Konto lassen sich Buchungen nicht aufteilen"

let foreignImportIdChangeReason =
    "Eine Split-Buchung mit einer import_id aus YNAB lässt sich nur aufteilen, nicht ändern oder aufheben"

/// Die Sperren des Split-Schreibwegs für den Lesepfad (ledger-pafkp), nach denselben Regeln wie
/// `setEntrySplits`: lokale Sperren aus `splitNotChangeableReason`, Tracking-Konto, und eine
/// Fremd-`import_id` (sperrt nur Ändern und Aufheben, und nur solange das DELETE nicht schon
/// gelungen ist; bei einer unaufgeteilten Buchung heißt das: eine Aufteilung ließe sich danach
/// nicht mehr zurücknehmen, der Client lässt "Rückgängig" dann weg). `isTracking` und
/// `importId` kommen von außen (Konten-Abruf, Verknüpfungen), die Funktion bleibt rein.
/// `None`, wenn nichts gesperrt und nichts offen ist.
let splitLocksOf (withoutYnab: bool) (isTracking: bool) (importId: string option) (entry: Entry) : SplitLocks option =
    let cannotSplit =
        match splitNotChangeableReason withoutYnab entry with
        | Some reason -> Some reason
        | None -> if isTracking then Some trackingSplitReason else None

    let pendingDeleted = deletedForReplacement entry

    let foreign =
        pendingDeleted.IsNone
        && (match importId with
            | Some id -> not (isBbOwnImportId id)
            | None -> false)

    let cannotChange =
        match cannotSplit with
        | Some reason -> Some reason
        | None -> if foreign then Some foreignImportIdChangeReason else None

    if cannotSplit.IsNone && cannotChange.IsNone && pendingDeleted.IsNone then
        None
    else
        Some {
            CannotSplitReason = cannotSplit
            CannotChangeReason = cannotChange
            ReplacementPending = pendingDeleted.IsSome
        }

/// Hat YNAB den POST einer Ersatzbuchung sicher nicht angelegt (ledger-f8bjm)? Nur, wenn der POST
/// gesendet wurde und YNAB mit 400 oder 404 abgelehnt hat; die Regel hält der Adapter, der die
/// Antwort zuordnet (`Ynab.replacementRejectedByYnab`). Alles andere lässt den offenen Ersatz offen:
/// im Zweifel schließt der Spiegel ab, eine neue Ersatz-`import_id` legte in YNAB doppelt an. Rein.
let replacementRejected (error: YnabError) : bool = Ynab.replacementRejectedByYnab error

/// Führt einen Befehl des Split-Schreibwegs aus und stößt danach, nach Freigabe der
/// Schreib-Sperre, den Spiegel an, wenn YNAB die Ersatzbuchung schon kannte (409, ledger-f8bjm).
/// `command` bekommt die Meldung, die `pushSplitState` in diesem Fall ruft. Ohne YNAB-Ziel (`None`) kein Spiegel.
let private withMirrorAfterArrival (tools: SplitWriteTools option) (command: (unit -> unit) -> Async<'a>) : Async<'a> =
    async {
        let arrived = ref false
        let! result = command (fun () -> arrived.Value <- true)
        if arrived.Value then tools |> Option.iter (fun t -> t.TriggerMirror ())
        return result
    }

/// Was ein Ersatz im Split-Schreibweg nach YNAB trägt, für den Grund-Text eines Fehlschlags.
let splitPushSubject = "die Aufteilung"
let splitAndAmountPushSubject = "Betrag und Aufteilung"
let amountPushSubject = "den Betrag"

/// Der Grund, wenn YNABs Antwort im Split-Schreibweg unlesbar war: YNAB kann die Änderung
/// übernommen haben, das ist keine Ablehnung.
let splitPushUnreadableText =
    $"{Ynab.unreadableResponseText}. Der Spiegel klärt, ob die Buchung in YNAB angekommen ist."

let private rejectionText (subject: string) (error: YnabError) : string =
    match error with
    | YnabError.ReplacementRejectedByYnab reason
    | YnabError.InvalidResponse reason -> $"YNAB hat {subject} abgelehnt: {reason}"
    | other -> ynabErrorText other

/// Der Grund-Text eines gescheiterten Schritts im Split-Schreibweg ("Kategorie nicht in YNAB",
/// "Betrag nicht in YNAB", aus `pushSplitState`). `subject` nennt, was der Ersatz trägt
/// (`splitPushSubject`, `splitAndAmountPushSubject`, `amountPushSubject`). Abgelehnt heißt nur,
/// was YNAB abgelehnt hat: der Ersatz-POST (`ReplacementRejectedByYnab`) und ein
/// `InvalidResponse` aus PUT, DELETE oder den Payees. Eine unlesbare Antwort ist
/// `splitPushUnreadableText`. Rein.
let describeSplitPushErrorOf (subject: string) (error: YnabError) : string =
    match error with
    | YnabError.InvalidResponse msg when msg = Ynab.unreadableResponseText -> splitPushUnreadableText
    | other -> rejectionText subject other

/// Der Grund-Text für Fehler um den Split-Schreibweg herum (Konto-Prüfung, Budget-Konten), ohne
/// den Satz zum Spiegel: dort geht keine Buchung hinaus.
let describeSplitPushError (error: YnabError) : string = rejectionText splitPushSubject error

/// Der Grund, wenn die Prüfung auf ein Tracking-Konto scheitert (Split und Betrag eines Übertrags).
let accountCheckFailedText (error: YnabError) : string =
    $"Das Konto konnte nicht geprüft werden: {describeSplitPushError error}"

let private clearedToYnab (cleared: ClearedState) : string =
    match cleared with
    | Uncleared -> "uncleared"
    | Cleared -> "cleared"
    | Reconciled -> "reconciled"

/// Ein geänderter Betrag, der mit dem Ersatz einer Split-Buchung nach YNAB geht (ADR 0092,
/// Punkt 3): die Baseline (der Betrag, den YNAB vermutlich noch hat) und ob vor dem Befehl schon
/// ein Betrags-Fehlschlag offen war.
type SplitAmountWrite = {
    BaselineAmount: Money
    HadOpenFailure: bool
}

/// Der offene Betrags-Fehlschlag einer Buchung als `SplitAmountWrite` ("Erneut senden"), sonst `None`.
let private openAmountWrite (entry: Entry) : SplitAmountWrite option =
    entry.AmountWriteBackFailure
    |> Option.map (fun f -> { BaselineAmount = f.BaselineAmount; HadOpenFailure = true })

/// Schickt den BB-Stand einer Buchung (`entry`, nach dem Ereignis) nach YNAB. Der Weg
/// folgt dem, was YNAB vermutlich hält (die Baseline, ADR 0055 Punkt 4): ohne Split dort
/// ein PUT (Kategorie oder Aufteilen), mit Split dort DELETE und POST (ADR 0058). Scheitert
/// ein Schritt, schreibt die Funktion `EntryCategorizationWriteBackFailed`; ist das DELETE
/// gelungen und das POST gescheitert, trägt der Fehlschlag die gelöschte Id, und
/// "Erneut senden" ruft nur noch das POST (`pendingDeleted`). Erfolg beendet einen vorher
/// offenen Fehlschlag (`EntryCategorizationWrittenBackToYnab`), ein Ersatz schreibt
/// zusätzlich `EntryReplacedInYnab`. Geht ein geänderter Betrag mit (`amountWrite`, ADR 0092),
/// hält ein Fehlschlag zusätzlich `EntryAmountWriteBackFailed` mit der Baseline fest, und ein
/// Erfolg beendet einen vorher offenen Betrags-Fehlschlag.
let private pushSplitState
    (now: DateTime)
    (tools: SplitWriteTools)
    (entry: Entry)
    (baseline: CategoryRef option * TransactionSplit list)
    (hadOpenFailure: bool)
    (pendingDeleted: string option)
    (amountWrite: SplitAmountWrite option)
    (subject: string)
    (arrivedWithoutId: unit -> unit)
    : Async<CategoryWriteBack> =
    async {
        let entryId = entry.Id
        let describe = describeSplitPushErrorOf subject
        // ledger-f8bjm: ein offener Ersatz heißt, das DELETE ist gelungen, auch wenn (nach einem
        // Absturz) kein Fehlschlag die gelöschte Id trägt.
        let pendingDeleted = pendingDeleted |> Option.orElse (deletedForReplacement entry)

        let fail (reason: string) (deleted: string option) =
            async {
                let amountFailed =
                    match amountWrite with
                    | Some write ->
                        [ reviewMarkEvent entryId now UserInBb (
                              EntryAmountWriteBackFailed { Reason = reason; BaselineAmount = write.BaselineAmount }
                          ) ]
                    | None -> []
                do!
                    Ledger.Persistence.appendAndApply (
                        categoryFailureEventWith entryId now reason baseline deleted :: amountFailed
                    )
                return CategorySendFailed reason
            }

        let succeed (extra: LedgerEvent list) =
            async {
                let ended =
                    if hadOpenFailure then
                        [ reviewMarkEvent entryId now UserInBb EntryCategorizationWrittenBackToYnab ]
                    else
                        []
                let amountEnded =
                    match amountWrite with
                    | Some write when write.HadOpenFailure ->
                        [ reviewMarkEvent entryId now UserInBb EntryAmountWrittenBackToYnab ]
                    | _ -> []
                let events = extra @ ended @ amountEnded
                if not (List.isEmpty events) then
                    do! Ledger.Persistence.appendAndApply events
                return CategorySent
            }

        match! tryYnabTransactionId entryId with
        | None -> return! fail categoryNotLinkedReason None
        | Some currentId ->
            // Ist das DELETE schon gelungen, hält YNAB nichts mehr, das ein PUT ändern könnte; auch
            // dann nicht, wenn die Baseline (ohne Fehlschlag: der BB-Stand) unaufgeteilt ist.
            if List.isEmpty (snd baseline) && pendingDeleted.IsNone then
                let! result =
                    if List.isEmpty entry.Splits then
                        tools.PutCategory currentId (entry.Category |> Option.map (fun c -> c.CategoryId))
                    else
                        tools.PutSplits currentId entry.Splits
                match result with
                | Ok () -> return! succeed []
                | Error err -> return! fail (describe err) None
            else
                let! deleteResult =
                    match pendingDeleted with
                    | Some _ -> async.Return (Ok ())
                    | None -> tools.Delete currentId

                match deleteResult with
                | Error err -> return! fail (describe err) None
                | Ok () ->
                    let oldId = defaultArg pendingDeleted currentId
                    let newlyDeleted = if pendingDeleted.IsNone then Some oldId else None
                    let! links = Ledger.Persistence.linksForEntry entryId
                    // Nur das erste Ereignis, nicht das ganze Log (`loadEntryOrigin`).
                    let! origin = Ledger.Persistence.loadEntryOrigin entryId
                    // ledger-f8bjm: steht ein Ersatz offen, gilt seine Ersatz-import_id; neu
                    // gerechnet ergäbe sie wegen ihrer Verknüpfung schon `:r<n+1>` und legte in
                    // YNAB eine zweite Buchung an. Eine in BB erfasste Buchung ohne eigene
                    // `import_id` rechnet vom Stamm `BB:<EntryId>` (`replacementBaseImportId`).
                    let openReplacement = entry.PendingReplacement |> Option.filter (fun p -> p.Kind = Replace)
                    let newImportId =
                        match openReplacement with
                        | Some pending -> Some pending.NewImportId
                        | None ->
                            replacementImportId (
                                replacementBaseImportId (isCapturedInBb origin) entryId (currentImportId links)
                            )

                    match! ynabAccountOf entry.AccountId with
                    | None -> return! fail "Das Konto der Buchung ist nicht mit YNAB verknüpft" newlyDeleted
                    | Some ynabAccount ->
                        let request : Ynab.SplitReplacement = {
                            AccountId = ynabAccount
                            Date = entry.Date
                            Amount = entry.Amount
                            Payee = entry.Payee
                            Memo = entry.Memo
                            FlagColor = entry.FlagColor
                            Cleared = clearedToYnab entry.Cleared
                            Approved = entry.Approved
                            ImportId = newImportId
                            CategoryId = entry.Category |> Option.map (fun c -> c.CategoryId)
                            Splits = entry.Splits
                            TransferAccountId = None
                        }

                        // ledger-f8bjm: die Ersatz-import_id steht vor dem POST im Kassenbuch
                        // (ADR 0021), damit der Spiegel die Ersatzbuchung auch bei verlorener
                        // Antwort der Buchung zuordnet.
                        match newImportId, openReplacement with
                        | Some importId, None ->
                            do!
                                Ledger.Persistence.appendAndApply [
                                    reviewMarkEvent entryId now UserInBb (
                                        EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = importId }
                                    )
                                ]
                        | _ -> ()

                        let! created = tools.Create request
                        match created, singlePushArrival created with
                        | _, ArrivedWithoutId when newImportId.IsSome ->
                            // YNAB kennt die Ersatz-import_id: ein früherer POST kam an, nur seine
                            // Antwort nicht. Kein Fehlschlag; der Spiegel verknüpft die neue Id und
                            // beendet die offenen Fehlschläge.
                            arrivedWithoutId ()
                            return CategorySent
                        | Ok newId, _ ->
                            return!
                                succeed [
                                    reviewMarkEvent entryId now UserInBb (
                                        EntryReplacedInYnab {
                                            OldYnabTransactionId = oldId
                                            NewYnabTransactionId = newId
                                            NewImportId = newImportId
                                        }
                                    )
                                ]
                        | Error err, _ when replacementRejected err ->
                            match newImportId with
                            | Some importId ->
                                // ledger-f8bjm: YNAB hat abgelehnt, unter der Ersatz-import_id steht
                                // dort nichts. Der offene Ersatz endet, sonst bliebe die Buchung
                                // gesperrt; die gelöschte alte Id trägt jetzt der Fehlschlag.
                                do!
                                    Ledger.Persistence.appendAndApply [
                                        reviewMarkEvent entryId now UserInBb (
                                            EntryReplacementRejectedByYnab { OldYnabTransactionId = oldId; NewImportId = importId }
                                        )
                                    ]
                                return! fail (describe err) (Some oldId)
                            | None -> return! fail (describe err) newlyDeleted
                        | Error err, _ -> return! fail (describe err) newlyDeleted
    }

// ============================================
// Betrag ändern: Sperren (ADR 0092, ledger-m7mye)
// ============================================

/// Der Sperrgrund für den Betrag einer Buchung, die nicht mehr zählt, etwa „Gelöscht, der Betrag lässt sich nicht
/// ändern“ (ledger-k2p9w).
let amountRemovedReason (removal: EntryRemovalView) : string =
    removedLockReason removal "der Betrag lässt sich nicht ändern"
let amountReconciledReason = "Abgeglichen, der Betrag lässt sich nicht ändern"
let amountNotInYnabReason = "Noch nicht in YNAB, der Betrag lässt sich erst danach ändern"
/// Ein Übertrag, dessen Gegenbuchung BB noch nicht kennt (ledger-t4rk8): BB könnte sie nach dem
/// Update nicht mitziehen.
let amountTransferUnlinkedReason =
    "Die Gegenbuchung ist noch nicht im Kassenbuch, der Betrag lässt sich danach ändern"
/// Die Gegenbuchung einer Split-Übertrags-Zeile (ledger-t4rk8): YNAB lehnt das Update mit 400 ab
/// (ADR 0092, Nachtrag 2026-11-10).
let amountSplitCounterpartReason =
    "Gegenbuchung einer Aufteilung, der Betrag ändert sich über die Aufteilung der Ursprungsbuchung"
/// Ein Übertrag mit einem Tracking-Konto auf einer der beiden Seiten (Roman, 2026-12-02).
let amountTrackingTransferReason =
    "Übertrag mit einem Tracking-Konto, der Betrag lässt sich vorerst nur in YNAB ändern"
let amountSplitPendingReason =
    "Die Aufteilung ist noch nicht in YNAB, bitte zuerst erneut senden"
/// `setEntrySplitsWithAmount` für eine unaufgeteilte Buchung: ihr Betrag geht über `setEntryAmount`.
let amountNotSplitReason = "Die Buchung ist nicht aufgeteilt, der Betrag geht ohne Aufteilung"

/// Ist die Buchung ein Übertrag (ganz, auf Buchungsebene)?
let private isWholeTransfer (entry: Entry) : bool =
    entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome

/// Warum der Betrag einer Buchung sich nicht ändern lässt (ADR 0092 Punkt 3 mit Nachtrag
/// 2026-11-10), oder `None`. Die eine Quelle der Regel: die Befehle (`setEntryAmount`,
/// `setEntrySplitsWithAmount`) und der Lesepfad (`LedgerEntryView.AmountLockReason`) lesen beide
/// diese Funktion. `partner` ist die Gegenbuchung eines Übertrags (`TransferEntryId` aufgelöst).
/// Gesperrt sind Buchungen, die nicht mehr zählen (mit dem Wort ihres Grunds, `withoutYnab` ist der Schalter „ohne
/// YNAB“, ledger-k2p9w), abgeglichene und auf YNAB wartende Buchungen (nicht verknüpft bei
/// aktivem YNAB-Ziel, `ynabTargetActive`, ADR 0112 Punkt 4); bei einem
/// Übertrag zusätzlich: Gegenbuchung nicht im Kassenbuch, Gegenbuchung einer Aufteilung (der
/// Partner ist aufgeteilt, YNAB antwortet 400), Gegenbuchung weggenommen oder abgeglichen
/// (YNAB änderte ihren Betrag mit); zuletzt eine Buchung, deren Kategorie oder Aufteilung noch
/// nicht in YNAB angekommen ist und die in BB oder in YNAB aufgeteilt ist (YNAB ignoriert den
/// Betrag einer Split-Buchung still, ADR 0058). Die Sperre für Überträge mit einem Tracking-Konto
/// braucht die YNAB-Kontenliste und sitzt deshalb im Befehl (`setEntryAmount`) und im Lesepfad
/// (`ReadModel.withTransferTrackingLock`). Rein.
let amountNotChangeableReason
    (withoutYnab: bool)
    (ynabTargetActive: bool)
    (entry: Entry)
    (partner: Entry option)
    : string option =
    let removed (removal: EntryRemoval) = Some (amountRemovedReason (removalShown withoutYnab removal))
    let splitPending =
        match entry.CategorizationWriteBackFailure with
        | Some failure -> not (List.isEmpty entry.Splits) || not (List.isEmpty failure.BaselineSplits)
        | None -> false
    let partnerReason =
        if not (isWholeTransfer entry) then
            None
        else
            match partner with
            | None -> Some amountTransferUnlinkedReason
            | Some p when not (List.isEmpty p.Splits) -> Some amountSplitCounterpartReason
            | Some (Removed removal) -> removed removal
            | Some p when p.Cleared = Reconciled -> Some amountReconciledReason
            | Some _ -> None
    match entry.Removal with
    | Some removal -> removed removal
    | None ->
    if entry.Cleared = Reconciled then Some amountReconciledReason
    elif ynabTargetActive && not entry.LinkedToYnab then Some amountNotInYnabReason
    elif partnerReason.IsSome then partnerReason
    elif splitPending then Some amountSplitPendingReason
    else None

/// Die Gegenbuchung eines Übertrags aus dem Kassenbuch (`TransferEntryId`), oder `None`.
let private loadTransferPartner (entry: Entry) : Async<Entry option> =
    match entry.TransferEntryId with
    | Some partnerId -> Ledger.Persistence.loadEntry partnerId
    | None -> async.Return None

/// Plant ohne YNAB-Ziel die Gegenbuchungen der Übertragszeilen beim Speichern einer Aufteilung (ledger-s2f8v,
/// `splitCounterpartEvents`). Abgelehnt, ohne Ereignis: zu einer alten Übertragszeile kennt BB keine lebende Gegenbuchung
/// (`splitCounterpartUnknownReason`), ein neues Zeilenziel ist unbekannt, geschlossen oder das eigene Konto
/// (`Validation.checkTransferTargetInLedger`, die festen Sätze wie beim Übertrag), oder eine Gegenbuchung, an der ein
/// Ereignis stünde, ist zurückgehalten, zusammengelegt oder hat einen offenen Ersatz (`groupMemberLockReason`, die Sätze
/// `splitCounterpart…`).
let private planSplitCounterpartsWithoutYnab
    (now: DateTime)
    (entry: Entry)
    (lines: TransactionSplit list)
    : Async<Result<SplitCounterpartPlan, string>> =
    async {
        let! group = loadSplitGroup entry
        let live =
            match group with
            | Some g when g.Split.Id = entry.Id -> liveSplitCounterparts g
            | _ -> []
        if splitCounterpartsMissing entry.Splits (List.length live) then
            return Error splitCounterpartUnknownReason
        else
            let! accounts = Ledger.Persistence.loadAccounts ()
            // Die Buchung steht in einem Kassenbuch-Konto, und Konten löscht BB nicht: fehlt es hier, ist das ein
            // Programmierfehler, kein Fall für einen leeren Namen im Payee der neuen Gegenbuchung.
            let own =
                match accounts |> List.tryFind (fun a -> a.Id = entry.AccountId) with
                | Some account -> account
                | None -> invalidOp $"Kein Kassenbuch-Konto {entry.AccountId} für die aufgeteilte Buchung {entry.Id}"
            let ownYnab =
                match own.Link with
                | YnabMirrored id -> Some id
                | BbOwned -> None
            let checkedTargets =
                splitTransferLines lines
                |> List.map fst
                |> List.distinct
                |> List.map (fun target ->
                    target, Server.Validation.checkTransferTargetInLedger accounts ownYnab target)
            match checkedTargets |> List.tryPick (fun (_, r) -> match r with Error e -> Some e | Ok _ -> None) with
            | Some reason -> return Error reason
            | None ->
                let targets =
                    checkedTargets
                    |> List.choose (fun (target, r) ->
                        match r with
                        | Ok account -> Some (target, { Account = account.Id; AccountName = account.Name })
                        | Error _ -> None)
                    |> Map.ofList
                let newIds = lines |> List.map (fun _ -> newEntryId ())
                let plan =
                    splitCounterpartEvents now entry (counterpartTransferTargetOf own) own.Name live lines targets newIds
                let touched = plan.Events |> List.map (fun e -> e.EntryId) |> Set.ofList
                // `live` sind Gegenbuchungen, `entry` ist die aufgeteilte Buchung: der Zweig für `acting` in
                // `groupMemberLockReason` ist unerreichbar, der Schalter „ohne YNAB“ spielt keine Rolle.
                let lock =
                    match group with
                    | Some g ->
                        live
                        |> List.tryPick (fun (_, c) ->
                            if touched.Contains c.Id then groupMemberLockReason false g entry c else None)
                    | None -> None
                match lock with
                | Some reason -> return Error reason
                | None -> return Ok plan
    }

/// Der gemeinsame Ablauf von `setEntrySplits` und `setEntrySplitsWithAmount`. `newAmount`: der
/// neue Betrag mit Vorzeichen (ADR 0092 Punkt 3), dann gelten zusätzlich die Betrags-Sperren, die
/// Zeilen werden gegen den neuen Betrag geprüft, und vor `EntryRecategorized` steht
/// `EntryAmountChangedInBb`; beides geht als ein Ersatz nach YNAB. Ohne YNAB-Ziel (`tools = None`, ADR 0112 Punkt 3
/// und 4, ledger-h5d2n) schreibt der Befehl nur seine Ereignisse: kein Verknüpfungszwang, keine Prüfung auf ein
/// Tracking-Konto, kein Push, kein Fehlschlag, `CategoryNotSent`, einen offenen Ersatz lehnt er mit
/// `replacementPendingWithoutYnabReason` ab. Die Gegenbuchungen der Übertragszeilen führt BB dann selbst (ledger-s2f8v,
/// `planSplitCounterpartsWithoutYnab`): ihre Ereignisse stehen im selben Anhängen hinter `EntryRecategorized`, das die neue
/// Zuordnung trägt (`SplitTransferCounterparts = Some`). Mit YNAB-Ziel trägt es `None`, die Zuordnung bleibt Sache des
/// Spiegels (`linkSplitTransferCounterparts`). `reloadEntry` lädt die Buchung nach dem Schreiben für den Push neu
/// (in der Produktion `Ledger.Persistence.loadEntry`); `internal`, damit ein Test den Fall „nach dem Schreiben nicht
/// mehr da“ herstellen kann (infrastructure-hmg3f).
let internal changeSplitsWith
    (reloadEntry: EntryId -> Async<Entry option>)
    (now: DateTime)
    (tools: SplitWriteTools option)
    (entryId: EntryId)
    (lines: TransactionSplit list)
    (newAmount: decimal option)
    : Async<Result<CategoryChangeOutcome, string>> =
    withMirrorAfterArrival tools (fun arrived ->
      WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry ->
                let! partner = loadTransferPartner entry
                let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
                let amountLock =
                    match newAmount with
                    | None -> None
                    | Some _ when List.isEmpty entry.Splits ->
                        Some amountNotSplitReason
                    | Some _ -> amountNotChangeableReason withoutYnab tools.IsSome entry partner
                match amountLock, splitNotChangeableReason withoutYnab entry with
                | Some reason, _ -> return Error reason
                | None, Some reason -> return Error reason
                | None, None ->
                    let total =
                        match newAmount with
                        | Some amount -> { entry.Amount with Amount = amount }
                        | None -> entry.Amount
                    let amountChanged = total <> entry.Amount
                    // Ohne YNAB-Ziel die Gegenbuchungen der Übertragszeilen (ledger-s2f8v). Die Übertragszeilen ändert die
                    // Namensauflösung nicht, deshalb plant BB auf den eingegangenen Zeilen.
                    let! counterpartPlan =
                        match tools with
                        | Some _ -> async.Return (Ok None)
                        | None ->
                            async {
                                let! plan = planSplitCounterpartsWithoutYnab now entry lines
                                return plan |> Result.map Some
                            }
                    match counterpartPlan, classifySplitLines total lines with
                    | Error reason, _ -> return Error reason
                    | _, Error reason -> return Error reason
                    | Ok counterpartPlan, Ok request ->
                        let! names = Ledger.Persistence.loadCategoryNames ()

                        match resolveSplitNames names request with
                        | Error reason -> return Error reason
                        | Ok (newCategory, newSplits) ->
                            let! links = Ledger.Persistence.linksForEntry entryId
                            let previous = entry.Category |> Option.map (categoryChoiceOf names)

                            // Ohne YNAB-Ziel gibt es keinen Verknüpfungszwang (ADR 0112 Punkt 4).
                            if tools.IsSome && (currentYnabTransactionId links).IsNone then
                                return Error "Die Buchung ist noch nicht mit YNAB verknüpft"
                            else
                                let baseline = categoryBaseline entry (entry.Category, entry.Splits)
                                let pendingDeleted =
                                    entry.CategorizationWriteBackFailure
                                    |> Option.bind (fun f -> f.YnabDeletedTransactionId)
                                // YNAB hält die Buchung (vermutlich) aufgeteilt: Ändern und
                                // Aufheben laufen über DELETE und POST (ADR 0058, Punkt 2).
                                let replaceRoute = not (List.isEmpty (snd baseline))
                                let categorizationChanged =
                                    categorizationIdentity entry.Category entry.Splits
                                    <> categorizationIdentity newCategory newSplits

                                if not categorizationChanged && not amountChanged then
                                    return Ok { Previous = previous; Change = CategoryUnchanged; WriteBack = CategoryNotSent; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }
                                elif entry.PendingReplacement |> Option.exists (fun p -> p.Kind = Replace) then
                                    // ledger-f8bjm: YNAB hält unter der Ersatz-import_id vielleicht schon
                                    // den gesendeten Stand. Ein anderer Inhalt bekäme 409 und gälte als
                                    // angekommen, der Spiegel überschriebe ihn danach mit dem gesendeten.
                                    if tools.IsSome then return Error replacementPendingText
                                    else return! refuseReplacementPending ()
                                else
                                    let foreignImportId =
                                        match currentImportId links with
                                        | Some id when not (isBbOwnImportId id) -> Some id
                                        | _ -> None

                                    if replaceRoute && pendingDeleted.IsNone && foreignImportId.IsSome then
                                        return Error foreignImportIdChangeReason
                                    else
                                        // Ohne YNAB-Ziel gilt kein Konto als Tracking-Konto (ADR 0112 Punkt 4).
                                        let! tracking =
                                            match tools with
                                            | None -> async.Return (Ok false)
                                            | Some tools ->
                                                async {
                                                    match! ynabAccountOf entry.AccountId with
                                                    | Some account -> return! tools.IsTrackingAccount account
                                                    | None -> return Ok false
                                                }

                                        match tracking with
                                        | Ok true -> return Error trackingSplitReason
                                        | Error err ->
                                            return Error (accountCheckFailedText err)
                                        | Ok false ->
                                            // Der Betrag zuerst: `EntryRecategorized` prüft die Zeilen
                                            // gegen den Betrag der Buchung (`requireCategoryXorSplits`).
                                            let amountEvent =
                                                if amountChanged then
                                                    [ reviewMarkEvent entryId now UserInBb (
                                                          EntryAmountChangedInBb { OldAmount = entry.Amount; NewAmount = total }
                                                      ) ]
                                                else
                                                    []
                                            let recategorized =
                                                if categorizationChanged then
                                                    [ reviewMarkEvent entryId now UserInBb (
                                                          EntryRecategorized {
                                                              OldCategory = entry.Category
                                                              NewCategory = newCategory
                                                              OldSplits = entry.Splits
                                                              NewSplits = newSplits
                                                              OldPayee = entry.Payee
                                                              NewPayee = entry.Payee
                                                              SplitTransferCounterparts =
                                                                  counterpartPlan |> Option.map (fun p -> p.Counterparts)
                                                          }
                                                      ) ]
                                                else
                                                    []
                                            let counterpartEvents =
                                                counterpartPlan |> Option.map (fun p -> p.Events) |> Option.defaultValue []
                                            do!
                                                Ledger.Persistence.appendAndApply (
                                                    amountEvent @ recategorized @ counterpartEvents
                                                )

                                            let amountWrite =
                                                if amountChanged then
                                                    Some {
                                                        BaselineAmount =
                                                            entry.AmountWriteBackFailure
                                                            |> Option.map (fun f -> f.BaselineAmount)
                                                            |> Option.defaultValue entry.Amount
                                                        HadOpenFailure = entry.AmountWriteBackFailure.IsSome
                                                    }
                                                else
                                                    openAmountWrite entry

                                            // Ohne YNAB-Ziel kein Push und kein Fehlschlag (ADR 0112 Punkt 3).
                                            let! writeBack =
                                                match tools with
                                                | None -> async.Return CategoryNotSent
                                                | Some tools ->
                                                    async {
                                                        // Die Änderung ist schon gespeichert: fehlt die Buchung beim
                                                        // Nachladen, bleibt sie in BB stehen, ohne Push.
                                                        match! reloadEntry entryId with
                                                        | None ->
                                                            // Unter der Schreib-Sperre eine Anomalie: im Log auffindbar machen.
                                                            let (EntryId id) = entryId
                                                            eprintfn "Split-Push: Buchung %O nach dem Schreiben nicht nachladbar, nicht an YNAB gesendet" id
                                                            return CategoryNotSent
                                                        | Some updated ->
                                                            return!
                                                                pushSplitState
                                                                    now
                                                                    tools
                                                                    updated
                                                                    baseline
                                                                    entry.CategorizationWriteBackFailure.IsSome
                                                                    pendingDeleted
                                                                    amountWrite
                                                                    (if amountChanged then splitAndAmountPushSubject else splitPushSubject)
                                                                    arrived
                                                    }
                                            return Ok { Previous = previous; Change = CategoryChanged; WriteBack = writeBack; PreviousTransferAccountId = None; LinkedCounterpartDate = None; OtherSideEntryId = None }
        }
      ))

let private changeSplits = changeSplitsWith Ledger.Persistence.loadEntry

/// Der Befehl `setEntrySplits` (ADR 0058): lädt die Buchung, lehnt Unzulässiges ab (Fehler,
/// kein Ereignis, kein Schreib-Aufruf an YNAB), schreibt bei einer Änderung zuerst
/// `EntryRecategorized` (Actor `UserInBb`, mit `NewSplits` bzw. beim Aufheben `NewCategory`)
/// und ruft danach den Push (`pushSplitState`). Ziel gleich Ist: kein Ereignis, kein Push.
/// Läuft unter der Schreib-Sperre (`WriteGuard`), nie während eines Spiegel-Laufs. Ohne YNAB-Ziel (`None`) nur in BB
/// (`changeSplits`, ledger-h5d2n).
let setEntrySplits
    (now: DateTime)
    (tools: SplitWriteTools option)
    (entryId: EntryId)
    (lines: TransactionSplit list)
    : Async<Result<CategoryChangeOutcome, string>> =
    changeSplits now tools entryId lines None

/// Betrag und Aufteilung einer aufgeteilten Buchung zusammen (ADR 0092 Punkt 3, ledger-m7mye):
/// wie `setEntrySplits`, die Zeilen werden gegen `newAmount` (mit Vorzeichen) geprüft
/// (`mkSplits`). Zuerst `EntryAmountChangedInBb`, dann `EntryRecategorized`, danach ein Ersatz in
/// YNAB (DELETE und POST mit neuem Betrag und neuen Zeilen, Ersatz-`import_id`, ADR 0058 Punkt 2).
/// Abgelehnt ohne Ereignis und ohne Aufruf, was `amountNotChangeableReason` sperrt, und eine
/// unaufgeteilte Buchung (ihr Betrag geht über `setEntryAmount`). Ohne YNAB-Ziel (`None`) nur in BB, ohne
/// `EntryAmountWriteBackFailed` (`changeSplits`, ledger-h5d2n).
let setEntrySplitsWithAmount
    (now: DateTime)
    (tools: SplitWriteTools option)
    (entryId: EntryId)
    (lines: TransactionSplit list)
    (newAmount: decimal)
    : Async<Result<CategoryChangeOutcome, string>> =
    changeSplits now tools entryId lines (Some newAmount)

/// "Erneut senden" am Hinweis "Kategorie nicht in YNAB", für Kategorie und Split zugleich
/// (ADR 0055 Punkt 4, ADR 0058 Punkt 3). Hält YNAB (laut Baseline) keinen Split und trägt die
/// Buchung keinen, ist es der Kategorie-Weg (`retryCategorizationWriteBack`); sonst der
/// Split-Weg: PUT zum Aufteilen, oder bei einem Split in YNAB DELETE und POST, bzw. nur das
/// POST, wenn das DELETE schon gelungen ist. Ohne YNAB-Ziel (ein `None` unter Push und Werkzeugen) tut der Befehl
/// nichts (`CategoryNotSent`).
let retryCategorizationOrSplitWriteBack
    (now: DateTime)
    (categoryPush: CategoryPush option)
    (tools: SplitWriteTools option)
    (transfer: TransferWriteTools option)
    (entryId: EntryId)
    : Async<Result<CategoryWriteBack, string>> =
    withMirrorAfterArrival tools (fun arrived ->
      WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            // Ohne YNAB-Ziel (ADR 0112 Punkt 3): kein Aufruf, kein Ereignis, kein Spiegel, Split- und
            // Übertrags-Werkzeuge bleiben ungerufen, ein alter Fehlschlag bleibt stehen.
            | Some _ when categoryPush.IsNone -> return Ok CategoryNotSent
            | Some entry ->
              match tools, transfer with
              | None, _
              | _, None -> return Ok CategoryNotSent
              | Some tools, Some transfer ->
                let openReplacement = hasOpenReplace entry
                let subject = if entry.AmountWriteBackFailure.IsSome then splitAndAmountPushSubject else splitPushSubject
                match entry.CategorizationWriteBackFailure with
                // ledger-f8bjm: ein offener Ersatz ohne Fehlschlag (Absturz zwischen Senden und
                // Fehlschlag) ist ein halber Ersatz; "Erneut senden" schickt nur das POST.
                | None when openReplacement ->
                    let baseline = categoryBaseline entry (entry.Category, entry.Splits)
                    let! writeBack =
                        pushSplitState now tools entry baseline false None (openAmountWrite entry) subject arrived
                    return Ok writeBack
                | None -> return Ok CategoryNotSent
                // Ein Übertrag betrifft den Fehlschlag (ledger-qvjvs, `categorizationFailureConcernsTransfer`, dieselbe
                // Frage wie in `observe`): gesendet wird der BB-Stand, der Übertrag mit der Payee des Ziels oder der Weg
                // zurück mit Kategorie und Payee.
                | Some failure when categorizationFailureConcernsTransfer failure entry ->
                    let baseline = transferBaseline entry
                    let! accounts = Ledger.Persistence.loadAccounts ()
                    // ADR 0118: nach YNAB geht das Ziel mit seiner YNAB-Konto-Id.
                    match entry.TransferAccountId, ynabTransferTargetOf accounts entry.TransferAccountId with
                    | Some _, None when isBudgetTransfer entry -> return Error Server.Validation.transferTargetNotBudgetText
                    | Some _, Some target when isBudgetTransfer entry ->
                        match! resolveTransferTarget transfer.FetchPayees accounts entry target with
                        | Error reason -> return Error reason
                        | Ok (_, payeeId) ->
                            let! writeBack = pushTransfer now transfer entryId baseline true (Ynab.MakeTransfer payeeId)
                            return Ok writeBack
                    | _ ->
                        let write = Ynab.BackToCategory (entry.Category |> Option.map (fun c -> c.CategoryId), entry.Payee)
                        let! writeBack = pushTransfer now transfer entryId baseline true write
                        return Ok writeBack
                | Some failure ->
                    let baseline = categoryBaseline entry (entry.Category, entry.Splits)
                    if List.isEmpty failure.BaselineSplits && List.isEmpty entry.Splits && not openReplacement then
                        let target = entry.Category |> Option.map (fun c -> c.CategoryId)
                        let! writeBack = pushCategory now categoryPush entry baseline target
                        return Ok writeBack
                    else
                        let! writeBack =
                            pushSplitState
                                now
                                tools
                                entry
                                baseline
                                true
                                failure.YnabDeletedTransactionId
                                (openAmountWrite entry)
                                subject
                                arrived
                        return Ok writeBack
        }
      ))

// ============================================
// Buchung löschen und Rückgängig (ledger-z6sya, ADR 0092)
// ============================================

let entryDeleteNotLinkedText = discardNotLinkedText
let entryDeleteReconciledText = discardReconciledText
let entryRestoreNotDeletedInBbText = "Nur eine in BB gelöschte Buchung lässt sich wiederherstellen"

/// Der Stand einer Buchung vor dem Löschen, wie ihn `EntryDeletedInBb` festhält. Rein.
let deletedInBbPayloadOf (entry: Entry) (ynabTransactionId: string option) (importId: string option) : EntryDeletedInBbPayload =
    { YnabTransactionId = ynabTransactionId
      Date = entry.Date
      Amount = entry.Amount
      Payee = entry.Payee
      Memo = entry.Memo
      Category = entry.Category
      Splits = entry.Splits
      TransferAccountId = entry.TransferAccountId
      FlagColor = entry.FlagColor
      Cleared = entry.Cleared
      Approved = entry.Approved
      ImportId = importId }

/// Die Neuanlage in YNAB aus dem Stand vor dem Löschen (ADR 0092 Punkt 2): alle Felder des
/// Ereignisses, die Ersatz-`import_id` (`replacementImportId`, ADR 0058 Punkt 2 und Nachtrag),
/// ohne `import_id` keine. Eine in BB erfasste Buchung (`capturedInBb`) ohne eigene rechnet vom
/// Stamm `BB:<EntryId>` (`replacementBaseImportId`). Ein Übertrag ohne Split geht mit seinem Ziel
/// (`payee_id` der Übertrags-Payee), eine aufgeteilte Buchung mit ihren Zeilen samt
/// Übertrags-Zeilen. Das Ziel steht im Ereignis als Kassenbuch-Konto (ADR 0118), nach YNAB geht seine YNAB-Konto-Id
/// (`ynabTransferTarget`, vom Aufrufer aus den Kassenbuch-Konten aufgelöst). Rein.
let restoreRequestOf
    (capturedInBb: bool)
    (entryId: EntryId)
    (ynabAccount: YnabAccountId)
    (ynabTransferTarget: YnabAccountId option)
    (deleted: EntryDeletedInBbPayload)
    : Ynab.SplitReplacement =
    { AccountId = ynabAccount
      Date = deleted.Date
      Amount = deleted.Amount
      Payee = deleted.Payee
      Memo = deleted.Memo
      FlagColor = deleted.FlagColor
      Cleared = clearedToYnab deleted.Cleared
      Approved = deleted.Approved
      ImportId = replacementImportId (replacementBaseImportId capturedInBb entryId deleted.ImportId)
      CategoryId =
        if List.isEmpty deleted.Splits then deleted.Category |> Option.map (fun c -> c.CategoryId) else None
      Splits = deleted.Splits
      TransferAccountId = if List.isEmpty deleted.Splits then ynabTransferTarget else None }

/// Das noch nicht zurückgenommene Löschen einer Buchung: das letzte `EntryDeletedInBb` im Log,
/// wenn danach kein `EntryRestoredInBb` folgt. Rein.
let pendingDeletionIn (events: LedgerEvent list) : EntryDeletedInBbPayload option =
    events
    |> List.choose (fun e ->
        match e.Body with
        | EntryDeletedInBb p -> Some (Some p)
        | EntryRestoredInBb _ -> Some None
        | _ -> None)
    |> List.tryLast
    |> Option.flatten

/// Der Befehl *BuchungLöschen* (ledger-z6sya, ADR 0092 Punkt 1): für jede Buchung außer
/// abgeglichenen, schon gelöschten und nicht mit YNAB verknüpften (dann Ablehnung ohne Aufruf und
/// ohne Ereignis, ADR 0091 Punkt 3). Unter der Schreib-Sperre zuerst das YNAB-DELETE auf die
/// aktuelle YNAB-Id, nur bei Erfolg danach `EntryDeletedInBb` (Actor `UserInBb`) mit dem Stand
/// vor dem Löschen; der Spiegel-Auslöser nach der Freigabe. Scheitert das DELETE, schreibt BB
/// nichts, der Fehler trägt den Grund. Ist das DELETE eines Split-Ersatzes schon gelungen und nur
/// das POST offen (`YnabDeletedTransactionId` am Kategorie-Fehlschlag), geht kein DELETE mehr
/// hinaus: `EntryDeletedInBb` hält die schon gelöschte Id fest, Rückgängig legt den BB-Stand neu an.
/// Ohne YNAB-Ziel (`deleteInYnab = None`, ADR 0112 Punkt 4, ledger-t8k2h) braucht es keine Verknüpfung: BB schreibt
/// `EntryDeletedInBb` ohne YNAB-Id, ohne Aufruf und ohne Spiegel; bei halbem Split-Ersatz mit der in YNAB schon
/// gelöschten Id. Einen ganzen Übertrag löscht BB dann mit dem Wegnehmen der anderen Seite im selben Anhängen
/// (ledger-n2c7d); ein Übertrag mit unbekannter anderer Seite (`transferPartnerUnknownReason`) und ein offener Ersatz
/// (`replacementPendingWithoutYnabReason`) lehnen ab. Eine Aufteilung mit Übertragszeilen löscht BB ohne Ziel samt jeder
/// lebenden Gegenbuchung ihrer Zeilen in einem Anhängen (ledger-s2f8v, F3): `EntryDeletedInBb` an der aufgeteilten
/// Buchung, `TransferCounterpartRemovedInBb` (`PartnerDeleted`) an jeder Gegenbuchung, auch wenn Roman an der Gegenbuchung
/// einer Zeile löscht und auch, wenn die aufgeteilte Buchung ein Bankimport ist. Abgelehnt mit `groupRemovalRefusal`:
/// eine Übertragszeile ohne bekannte Gegenbuchung, eine gesperrte Buchung der Gruppe, eine schon gelöschte Aufteilung.
let deleteEntry
    (now: DateTime)
    (deleteInYnab: (string -> Async<YnabResult<unit>>) option)
    (triggerMirror: unit -> unit)
    (entryId: EntryId)
    : Async<Result<unit, string>> =
    async {
        let! result =
            WriteGuard.exclusive (
                async {
                    match! Ledger.Persistence.loadEntry entryId with
                    | None -> return Error "Buchung nicht gefunden"
                    | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                    | Some (Removed removal) -> return! refuseRemoved removal
                    | Some entry when entry.Cleared = Reconciled -> return Error entryDeleteReconciledText
                    | Some entry when entry.PendingReplacement.IsSome ->
                        if deleteInYnab.IsSome then return Error replacementPendingText
                        else return! refuseReplacementPending ()
                    | Some entry ->
                        let! links = Ledger.Persistence.linksForEntry entryId
                        // ledger-g6x1m: die andere Seite eines Übertrags fällt im selben Schritt weg, auch ein Bankimport
                        // (F3). Mit YNAB-Ziel löscht YNAB sie mit, ein zweites DELETE bekäme 404 (Probelauf ledger-q5p0v).
                        let! partner = loadPairPartner entry
                        let record (ynabTransactionId: string option) =
                            async {
                                do!
                                    Ledger.Persistence.appendAndApply (
                                        { EntryId = entryId
                                          OccurredAt = now
                                          Actor = UserInBb
                                          Body =
                                            EntryDeletedInBb (
                                                deletedInBbPayloadOf entry ynabTransactionId (currentImportId links)
                                            ) }
                                        :: transferPairEvents now entry partner (CounterpartRemoved PartnerDeleted)
                                    )
                                return Ok ()
                            }
                        let alreadyDeleted =
                            entry.CategorizationWriteBackFailure |> Option.bind (fun f -> f.YnabDeletedTransactionId)
                        // ledger-s2f8v: eine Aufteilung mit Übertragszeilen, an ihr oder an der Gegenbuchung einer Zeile.
                        let! splitGroup =
                            match deleteInYnab with
                            | None -> loadSplitGroup entry
                            | Some _ -> async.Return None
                        let deleteSplitGroup (group: SplitGroup) =
                            async {
                                match groupRemovalRefusal entry group with
                                | Some reason -> return Error reason
                                | None ->
                                    let! splitLinks =
                                        if group.Split.Id = entryId then async.Return links
                                        else Ledger.Persistence.linksForEntry group.Split.Id
                                    let splitAlreadyDeleted =
                                        group.Split.CategorizationWriteBackFailure
                                        |> Option.bind (fun f -> f.YnabDeletedTransactionId)
                                    do!
                                        Ledger.Persistence.appendAndApply (
                                            groupRemovalEvents
                                                now
                                                group
                                                (EntryDeletedInBb (
                                                    deletedInBbPayloadOf group.Split splitAlreadyDeleted (currentImportId splitLinks)
                                                ))
                                                PartnerDeleted
                                        )
                                    return Ok ()
                            }
                        let! refusalWithoutYnab =
                            match deleteInYnab with
                            | None -> removalRefusalWithoutYnab splitCounterpartUnknownReason entry partner
                            | Some _ -> async.Return None
                        // Gruppe und Ablehnung gibt es nur ohne Ziel (beide oben `None` mit `deleteInYnab`).
                        match splitGroup, refusalWithoutYnab with
                        | Some group, _ -> return! deleteSplitGroup group
                        | None, Some reason -> return Error reason
                        | None, None ->
                            match deleteInYnab, alreadyDeleted, currentYnabTransactionId links with
                            // Halber Split-Ersatz ohne Ziel: YNAB hat die Buchung schon gelöscht. Das Ereignis hält die
                            // Id fest, damit ein späteres Wiederherstellen mit Ziel sie per POST neu anlegt.
                            | None, Some deletedId, _ -> return! record (Some deletedId)
                            | None, None, _ -> return! record None
                            // Halber Split-Ersatz (ADR 0058 Punkt 3): das DELETE ist schon gelungen, in
                            // YNAB ist die Buchung weg. Ein zweites DELETE scheiterte nur an YNABs 404.
                            | Some _, Some deletedId, _ -> return! record (Some deletedId)
                            | Some _, None, None -> return Error entryDeleteNotLinkedText
                            | Some deleteInYnab, None, Some ynabTransactionId ->
                                match! deleteInYnab ynabTransactionId with
                                | Error err -> return Error (ynabErrorText err)
                                | Ok () -> return! record (Some ynabTransactionId)
                }
            )
        if Result.isOk result && deleteInYnab.IsSome then triggerMirror ()
        return result
    }

/// Wiederherstellen einer Aufteilung mit Übertragszeilen ohne YNAB-Ziel (ledger-s2f8v), an der aufgeteilten Buchung oder
/// an einer ihrer mit weggenommenen Gegenbuchungen (`acting`): `EntryRestoredInBb` ohne YNAB-Ids an der aufgeteilten
/// Buchung und `TransferCounterpartRestoredInBb` an jeder gelöschten Gegenbuchung, in einem Anhängen. `actingDeletion`
/// ist das offene Löschen von `acting` selbst, wenn es eins gibt. Abgelehnt, ohne Ereignis und alle Seiten bleiben
/// gelöscht: die aufgeteilte Buchung ist nicht in BB gelöscht (`entryRestoreNotDeletedInBbText`; hat `acting` ein eigenes
/// Löschen, `splitCounterpartUnknownReason`), sie oder eine Gegenbuchung ist zurückgehalten, zusammengelegt oder hat einen
/// offenen Ersatz (`groupMemberLockReason`), oder BB kennt zu einer Übertragszeile keine Gegenbuchung (im Zustand oder im
/// Lösch-Ereignis, `splitCounterpartUnknownReason`).
let private restoreSplitGroupWithoutYnab
    (now: DateTime)
    (acting: Entry)
    (group: SplitGroup)
    (actingDeletion: EntryDeletedInBbPayload option)
    : Async<Result<unit, string>> =
    async {
        let split = group.Split
        let! splitDeletion =
            if split.Id = acting.Id then
                async.Return actingDeletion
            else
                async {
                    let! recorded = Ledger.Persistence.loadEventsForEntry split.Id
                    return pendingDeletionIn (recorded |> List.map (fun r -> r.Event))
                }
        let counterparts = group.Counterparts |> List.map snd
        match splitDeletion with
        | Some deleted when split.Removal.IsSome ->
            let lineCount =
                max (List.length (splitTransferLines split.Splits)) (List.length (splitTransferLines deleted.Splits))
            let others = (if split.Id = acting.Id then [] else [ split ]) @ counterparts
            let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
            match others |> List.tryPick (groupMemberLockReason withoutYnab group acting) with
            | Some reason -> return Error reason
            | None when lineCount > List.length counterparts -> return Error splitCounterpartUnknownReason
            | None ->
                do!
                    Ledger.Persistence.appendAndApply (
                        { EntryId = split.Id
                          OccurredAt = now
                          Actor = UserInBb
                          Body = EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None } }
                        :: splitGroupEvents now split counterparts CounterpartRestored
                    )
                return Ok ()
        | _ when actingDeletion.IsSome -> return Error splitCounterpartUnknownReason
        | _ -> return Error entryRestoreNotDeletedInBbText
    }

/// Wiederherstellen einer Buchung mit Übertrag ohne YNAB-Ziel (ledger-w4r8t, ADR 0112 Punkt 4, ADR 0113): ein eigener
/// Zweig neben dem Weg mit Ziel, der am Schalter allein bleibt. Ein ganzer Übertrag kommt an beiden Seiten zurück:
/// `EntryRestoredInBb` ohne YNAB-Ids an `entry` und, ist die andere Seite gelöscht, `TransferCounterpartRestoredInBb`
/// an ihr, in einem Anhängen (`transferPairEvents` mit `CounterpartRestored`). Die andere Seite findet
/// `wholeTransferPartnerEvenIfDeleted`; wie sie gelöscht wurde, zählt nicht. Eine Aufteilung mit Übertragszeilen und die
/// Gegenbuchung einer Zeile gehen über `restoreSplitGroupWithoutYnab` (ledger-s2f8v). Ablehnung ohne Ereignis: eine
/// Übertragszeile nur im Lösch-Ereignis ohne bekannte Gruppe (`splitCounterpartUnknownReason`), ein Übertrag mit
/// unbekannter anderer Seite
/// (`transferPartnerUnknownReason`, auch wenn nur das Lösch-Ereignis das Ziel trägt) und eine andere Seite, die
/// zusammengelegt, zurückgehalten ist oder einen offenen Ersatz hat (die Sätze, die für die Buchung selbst gelten).
let private restoreTransferWithoutYnab (now: DateTime) (entry: Entry) (deleted: EntryDeletedInBbPayload) : Async<Result<unit, string>> =
    async {
        match! loadSplitGroup entry with
        | Some group -> return! restoreSplitGroupWithoutYnab now entry group (Some deleted)
        | None ->
            let! partner =
                match entry.TransferEntryId with
                | None -> async.Return None
                | Some partnerId ->
                    async {
                        let! loaded = Ledger.Persistence.loadEntry partnerId
                        return wholeTransferPartnerEvenIfDeleted entry loaded
                    }
            let! refusal =
                if hasTransferLine deleted.Splits then
                    async.Return (Some splitCounterpartUnknownReason)
                else
                    removalRefusalWithoutYnab splitCounterpartUnknownReason entry partner
            match refusal, partner with
            | Some reason, _ -> return Error reason
            | None, None when deleted.TransferAccountId.IsSome -> return Error transferPartnerUnknownReason
            | None, Some p when isHeldAsPossibleDuplicate p -> return Error possibleDuplicateLockedText
            | None, Some p when p.MergedIntoEntryId.IsSome -> return Error entryRestoreMergedText
            | None, Some p when p.PendingReplacement.IsSome -> return! refuseReplacementPending ()
            // Ohne Partner kommt hier nichts an: `restoreDeletedEntry` ruft nur bei einem Übertrag im Zustand oder im
            // Lösch-Ereignis, und jeder dieser Fälle ohne Partner ist oben abgelehnt (`removalRefusalWithoutYnab` bzw. das
            // Ziel im Lösch-Ereignis). Eine Seite kommt deshalb nie allein zurück.
            | None, _ ->
                do!
                    Ledger.Persistence.appendAndApply (
                        { EntryId = entry.Id
                          OccurredAt = now
                          Actor = UserInBb
                          Body = EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None } }
                        :: transferPairEvents now entry partner CounterpartRestored
                    )
                return Ok ()
    }

/// Der Befehl *GelöschteBuchungWiederherstellen* (ledger-z6sya, ADR 0092 Punkt 2), "Rückgängig"
/// nach dem Löschen: unter der Schreib-Sperre ein POST mit dem Stand aus `EntryDeletedInBb`
/// (`restoreRequestOf`), nur bei Erfolg danach `EntryRestoredInBb` (Actor `UserInBb`) mit der
/// neuen YNAB-Id; die alte gilt dann als abgelöst (ADR 0058 Punkt 5). Nur für eine Buchung, deren
/// letztes Löschen ein `EntryDeletedInBb` ist und die noch als gelöscht gilt; eine wartende Buchung
/// lehnt der erste Zweig mit dem Satz der Wartesperre ab (ADR 0093 Punkt 6). Scheitert der POST,
/// bleibt die Buchung gelöscht, kein Ereignis.
/// Ohne YNAB-Ziel (`createInYnab = None`, ADR 0112 Punkt 4, ledger-t8k2h) schreibt BB `EntryRestoredInBb` ohne
/// YNAB-Ids, ohne YNAB-Konto, ohne `EntryRestoreSentToYnab`, ohne Aufruf und ohne Spiegel, auch wenn das Löschen eine
/// YNAB-Id festhält (die alte Verknüpfung bleibt die aktuelle); ein offener Ersatz
/// (`replacementPendingWithoutYnabReason`) lehnt dann ab. Eine Buchung mit Übertrag läuft in
/// `restoreTransferWithoutYnab` (ledger-w4r8t): ein ganzer Übertrag kommt samt anderer Seite zurück, eine Aufteilung mit
/// Übertragszeilen samt ihren Gegenbuchungen (ledger-s2f8v, `restoreSplitGroupWithoutYnab`). An der mit weggenommenen
/// Gegenbuchung einer Übertragszeile (ohne eigenes Löschen) holt „Rückgängig“ ohne Ziel die ganze Aufteilung zurück. Mit Ziel und
/// einem Löschen ohne YNAB-Id stellt BB nur in BB wieder her, ohne POST und ohne Spiegel: YNAB hat die Buchung nie
/// gelöscht.
let restoreDeletedEntry
    (now: DateTime)
    (createInYnab: (Ynab.SplitReplacement -> Async<YnabResult<string>>) option)
    (triggerMirror: unit -> unit)
    (entryId: EntryId)
    : Async<Result<unit, string>> =
    async {
        // Ging ein POST zu YNAB hinaus? Nur dann hat der Spiegel etwas nachzuziehen.
        let sentToYnab = ref false
        let! result =
            WriteGuard.exclusive (
                async {
                    match! Ledger.Persistence.loadEntry entryId with
                    | None -> return Error "Buchung nicht gefunden"
                    | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                    // ledger-nkwqb: eine in YNAB zusammengelegte Buchung lässt sich nicht neu anlegen.
                    | Some entry when entry.MergedIntoEntryId.IsSome -> return Error entryRestoreMergedText
                    | Some entry when entry.Removal.IsNone -> return Error entryRestoreNotDeletedInBbText
                    | Some entry ->
                        let! recorded = Ledger.Persistence.loadEventsForEntry entryId
                        let events = recorded |> List.map (fun r -> r.Event)
                        let capturedInBb = isCapturedInBb (originOf events)
                        let restoredInBbOnly () =
                            async {
                                do!
                                    Ledger.Persistence.appendAndApply [
                                        { EntryId = entryId
                                          OccurredAt = now
                                          Actor = UserInBb
                                          Body =
                                            EntryRestoredInBb {
                                                OldYnabTransactionId = None
                                                NewYnabTransactionId = None
                                                NewImportId = None
                                            } }
                                    ]
                                return Ok ()
                            }
                        // ledger-s2f8v: die mit weggenommene Gegenbuchung einer Übertragszeile hat kein eigenes Löschen; sie
                        // holt die ganze Aufteilung zurück.
                        let! counterpartGroup =
                            match createInYnab with
                            | None ->
                                async {
                                    let! group = loadSplitGroup entry
                                    return group |> Option.filter (fun g -> g.Split.Id <> entryId)
                                }
                            | Some _ -> async.Return None
                        // `counterpartGroup` gibt es nur ohne Ziel (oben `None` mit `createInYnab`).
                        match pendingDeletionIn events, createInYnab, counterpartGroup with
                        | None, _, Some group -> return! restoreSplitGroupWithoutYnab now entry group None
                        | None, _, None -> return Error entryRestoreNotDeletedInBbText
                        | Some _, None, _ when entry.PendingReplacement.IsSome -> return! refuseReplacementPending ()
                        // Zustand und Lösch-Ereignis können sich unterscheiden: nach einem Löschen ohne YNAB hält YNAB die
                        // Buchung noch, ein späterer Spiegel-Lauf mit Ziel ändert dann Kategorie, Aufteilung oder Übertrag
                        // der gelöschten Buchung (`observe` läuft auch auf ihr). Deshalb beide Prüfungen.
                        | Some deleted, None, _ when
                            touchesTransfer entry
                            || deleted.TransferAccountId.IsSome
                            || hasTransferLine deleted.Splits
                            ->
                            return! restoreTransferWithoutYnab now entry deleted
                        | Some _, None, _ -> return! restoredInBbOnly ()
                        | Some deleted, Some createInYnab, _ ->
                            match deleted.YnabTransactionId with
                            | None -> return! restoredInBbOnly ()
                            | Some oldYnabTransactionId ->
                                let! accounts = Ledger.Persistence.loadAccounts ()
                                match ynabAccountIn accounts entry.AccountId with
                                | None -> return Error pushNotPossibleReason
                                | Some ynabAccount ->
                                    let ynabTransferTarget = ynabTransferTargetOf accounts deleted.TransferAccountId
                                    // ledger-f8bjm: steht das Wiederherstellen schon offen, gilt seine
                                    // Ersatz-import_id; sonst steht sie vor dem POST im Kassenbuch.
                                    let request =
                                        let fresh =
                                            restoreRequestOf capturedInBb entryId ynabAccount ynabTransferTarget deleted
                                        match entry.PendingReplacement with
                                        | Some pending when pending.Kind = Restore -> { fresh with ImportId = Some pending.NewImportId }
                                        | _ -> fresh
                                    match request.ImportId, entry.PendingReplacement with
                                    | Some importId, None ->
                                        do!
                                            Ledger.Persistence.appendAndApply [
                                                { EntryId = entryId
                                                  OccurredAt = now
                                                  Actor = UserInBb
                                                  Body =
                                                    EntryRestoreSentToYnab {
                                                        OldYnabTransactionId = oldYnabTransactionId
                                                        NewImportId = importId
                                                    } }
                                            ]
                                    | _ -> ()
                                    let! created = createInYnab request
                                    sentToYnab.Value <- true
                                    match created, singlePushArrival created with
                                    // YNAB kennt die Ersatz-import_id: ein früherer POST kam an, nur seine
                                    // Antwort nicht. Angekommen; der Spiegel findet die neue Buchung über die
                                    // import_id und schreibt `EntryRestoredInBb`.
                                    | _, ArrivedWithoutId when request.ImportId.IsSome -> return Ok ()
                                    | Error err, _ -> return Error (ynabErrorText err)
                                    | Ok newId, _ ->
                                        do!
                                            Ledger.Persistence.appendAndApply [
                                                { EntryId = entryId
                                                  OccurredAt = now
                                                  Actor = UserInBb
                                                  Body =
                                                    EntryRestoredInBb {
                                                        OldYnabTransactionId = Some oldYnabTransactionId
                                                        NewYnabTransactionId = Some newId
                                                        NewImportId = request.ImportId
                                                    } }
                                            ]
                                        return Ok ()
                }
            )
        if Result.isOk result && sentToYnab.Value then triggerMirror ()
        return result
    }

// ============================================
// Lena fragen: Flag setzen und nach YNAB zurückschreiben (ADR 0056, ledger-xfjcp)
// ============================================

/// Der Push des Flags, injiziert wie `CategoryPush`: bekommt die YNAB-Transaction-Id und die
/// Farbe (`None` heißt "kein Flag", im Body `flag_color = null`). Der Name geht nie hinaus
/// (ADR 0056, Punkt 4). Der Aufrufer (`Server.Api`) bindet Token und Budget ein
/// (`Ynab.updateFlag`).
type FlagPush = string -> string option -> Async<YnabResult<unit>>

/// Der Grund-Text für den Hinweis "Flag nicht in YNAB". Wie `ynabErrorText`,
/// nur die Ablehnung nennt das Flag.
let describeFlagPushError (error: YnabError) : string =
    match error with
    | YnabError.InvalidResponse msg -> $"YNAB hat das Flag abgelehnt: {msg}"
    | other -> ynabErrorText other

/// Der Grund, wenn die Buchung noch keine YNAB-Verknüpfung hat (ADR 0056, Punkt 5).
let flagNotLinkedReason = reviewMarkNotLinkedReason

let private flagPairOf (entry: Entry) : string option * string option = entry.FlagColor, entry.FlagName

let private flagStateOf (entry: Entry) : FlagState = { Color = entry.FlagColor; Name = entry.FlagName }

/// Die Baseline eines neuen Fehlschlags: bei einem schon offenen die erste, sonst der Stand
/// vor der Änderung (ADR 0056, Nachtrag).
let private flagBaseline (entry: Entry) (before: string option * string option) =
    match entry.FlagWriteBackFailure with
    | Some failure -> failure.BaselineFlagColor, failure.BaselineFlagName
    | None -> before

/// Schickt die Farbe. Scheitert der Push (oder fehlt die Verknüpfung), schreibt die Funktion
/// `EntryFlagWriteBackFailed`. Bei Erfolg schreibt sie kein Ereignis (ADR 0056, Punkt 4),
/// außer ein früherer Fehlschlag war offen: dann ist er mit dem Erfolg beendet
/// (`EntryFlagWrittenBackToYnab`).
let private pushFlag
    (now: DateTime)
    (push: FlagPush option)
    (entry: Entry)
    (baseline: string option * string option)
    (color: string option)
    : Async<FlagWriteBack> =
    async {
        let entryId = entry.Id

        let fail (reason: string) =
            async {
                let baselineColor, baselineName = baseline
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent entryId now UserInBb (
                            EntryFlagWriteBackFailed {
                                Reason = reason
                                BaselineFlagColor = baselineColor
                                BaselineFlagName = baselineName
                            }
                        )
                    ]
                return FlagSendFailed reason
            }

        // Ohne YNAB-Ziel schreibt nur BB (ADR 0112 Punkt 3), vor der Verknüpfung geprüft.
        match push with
        | None -> return FlagNotSent
        | Some push ->
            match! tryYnabTransactionId entryId with
            | None -> return! fail flagNotLinkedReason
            | Some ynabTransactionId ->
                match! push ynabTransactionId color with
                | Ok () ->
                    if entry.FlagWriteBackFailure.IsSome then
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb EntryFlagWrittenBackToYnab
                            ]
                    return FlagSent
                | Error err -> return! fail (describeFlagPushError err)
    }

/// Gemeinsamer Ablauf für `setLenaFlag` und `restoreFlag`: lädt die Buchung, lehnt gelöschte
/// ab, bestimmt das Ziel (`resolveTarget`: `Error` lehnt ab, `Ok None` heißt nichts zu tun),
/// schreibt bei einer Änderung zuerst `EntryFlagChangedInBb` und ruft danach den Push
/// (ADR 0056, Punkt 2 bis 5). Ziel gleich Ist: kein Ereignis, kein Push, `FlagUnchanged`.
/// Läuft unter der Schreib-Sperre (`WriteGuard`), nie während eines Spiegel-Laufs.
let private changeFlag
    (now: DateTime)
    (push: FlagPush option)
    (entryId: EntryId)
    (resolveTarget: Entry -> Result<(string option * string option) option, string>)
    : Async<Result<FlagOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry ->
                match resolveTarget entry with
                | Error reason -> return Error reason
                | Ok None ->
                    return Ok { Previous = flagStateOf entry; Change = FlagUnchanged; WriteBack = FlagNotSent }
                | Ok (Some (newColor, newName)) when (newColor, newName) = flagPairOf entry ->
                    return Ok { Previous = flagStateOf entry; Change = FlagUnchanged; WriteBack = FlagNotSent }
                | Ok (Some (newColor, newName)) ->
                    do!
                        Ledger.Persistence.appendAndApply [
                            reviewMarkEvent entryId now UserInBb (
                                EntryFlagChangedInBb {
                                    OldFlagColor = entry.FlagColor
                                    OldFlagName = entry.FlagName
                                    NewFlagColor = newColor
                                    NewFlagName = newName
                                }
                            )
                        ]

                    let baseline = flagBaseline entry (flagPairOf entry)
                    let! writeBack = pushFlag now push entry baseline newColor
                    return Ok { Previous = flagStateOf entry; Change = FlagChanged; WriteBack = writeBack }
        }
    )

/// Das Ziel-Flag einer Buchung für "Lena fragen" bzw. "Rückfrage zurücknehmen" (ADR 0056):
/// `Error` lehnt ab (fehlende Farbe), `Ok None` heißt nichts zu tun, `Ok (Some (Farbe, Name))`
/// ist das neue Flag. Die eine Quelle für den Einzelweg `setLenaFlag` und den Stapel
/// `setLenaFlagBatch`.
let private lenaFlagTargetOf
    (lenaColor: string option)
    (target: LenaFlagTarget)
    (entry: Entry)
    : Result<(string option * string option) option, string> =
    let isLena = isLenaFlagName entry.FlagName
    match target with
    | AssignLena ->
        match lenaColor with
        | Some color when List.contains color ynabFlagColors ->
            if isLena then Ok None else Ok (Some (Some color, Some lenaFlagName))
        | _ -> Error lenaColorMissingReason
    | WithdrawLena -> if isLena then Ok (Some (None, None)) else Ok None

/// "Lena fragen" und "Rückfrage zurücknehmen" (ADR 0056). `lenaColor` ist die Einstellung
/// `lena_flag_color`.
///
/// `AssignLena`: ohne gültige Farbe abgelehnt (Fehler, kein Ereignis); deutet der Ist-Stand
/// schon als *Rückfrage Lena* (Flag-Name "Lena"), nichts zu tun; sonst schreibt der Befehl
/// Farbe und Name "Lena" und überschreibt ein anderes Flag (*Markiert*). `WithdrawLena`:
/// schreibt "kein Flag", aber nur, wenn die Buchung *Rückfrage Lena* ist; ein anderes Flag
/// bleibt stehen, weil "Rückfrage zurücknehmen" nur die Lena-Rückfrage meint.
let setLenaFlag
    (now: DateTime)
    (push: FlagPush option)
    (lenaColor: string option)
    (entryId: EntryId)
    (target: LenaFlagTarget)
    : Async<Result<FlagOutcome, string>> =
    changeFlag now push entryId (lenaFlagTargetOf lenaColor target)

/// "Rückgängig": stellt Farbe und Name des Vorzustands her, auch ein anderes Flag wie
/// *Markiert* (ADR 0056, Punkt 2). Der Push sendet nur die Farbe.
let restoreFlag
    (now: DateTime)
    (push: FlagPush option)
    (entryId: EntryId)
    (previous: FlagState)
    : Async<Result<FlagOutcome, string>> =
    changeFlag now push entryId (fun _ -> Ok (Some (previous.Color, previous.Name)))

/// "Erneut senden" am Hinweis "Flag nicht in YNAB" (ADR 0056, Punkt 5): sendet die Farbe des
/// aktuellen BB-Stands. Erfolg schreibt `EntryFlagWrittenBackToYnab` (Actor `UserInBb`), ein
/// erneuter Fehlschlag ersetzt den Grund (die Baseline bleibt). Ohne offenen Fehlschlag tut
/// der Befehl nichts (`FlagNotSent`).
let retryFlagWriteBack
    (now: DateTime)
    (push: FlagPush option)
    (entryId: EntryId)
    : Async<Result<FlagWriteBack, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry when entry.FlagWriteBackFailure.IsNone -> return Ok FlagNotSent
            | Some entry ->
                let baseline = flagBaseline entry (flagPairOf entry)
                let! writeBack = pushFlag now push entry baseline entry.FlagColor
                return Ok writeBack
        }
    )

// ============================================
// Memo bearbeiten und nach YNAB zurückschreiben (ADR 0062, ledger-fa1fp)
// ============================================

/// Der Push des Memos, injiziert wie `FlagPush`: bekommt die YNAB-Transaction-Id und das Memo
/// (`None` heißt "kein Memo", im Body `memo = null`). Der Aufrufer (`Server.Api`) bindet Token
/// und Budget ein (`Ynab.updateMemo`).
type MemoPush = string -> string option -> Async<YnabResult<unit>>

/// Der Grund-Text für den Hinweis "Memo nicht in YNAB". Wie `describeFlagPushError`.
let describeMemoPushError (error: YnabError) : string =
    match error with
    | YnabError.InvalidResponse msg -> $"YNAB hat das Memo abgelehnt: {msg}"
    | other -> ynabErrorText other

/// Der Grund, wenn die Buchung noch keine YNAB-Verknüpfung hat (ADR 0062).
let memoNotLinkedReason = reviewMarkNotLinkedReason

/// Die Baseline eines neuen Fehlschlags: bei einem schon offenen die erste, sonst der Stand
/// vor der Änderung (ADR 0062).
let private memoBaseline (entry: Entry) (before: string option) : string option =
    match entry.MemoWriteBackFailure with
    | Some failure -> failure.BaselineMemo
    | None -> before

/// Schickt das Memo. Scheitert der Push (oder fehlt die Verknüpfung), schreibt die Funktion
/// `EntryMemoWriteBackFailed`. Bei Erfolg schreibt sie kein Ereignis, außer ein früherer
/// Fehlschlag war offen: dann ist er mit dem Erfolg beendet (`EntryMemoWrittenBackToYnab`).
let private pushMemo
    (now: DateTime)
    (push: MemoPush option)
    (entry: Entry)
    (baseline: string option)
    (memo: string option)
    : Async<MemoWriteBack> =
    async {
        let entryId = entry.Id

        let fail (reason: string) =
            async {
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent entryId now UserInBb (
                            EntryMemoWriteBackFailed { Reason = reason; BaselineMemo = baseline }
                        )
                    ]
                return MemoSendFailed reason
            }

        // Ohne YNAB-Ziel schreibt nur BB (ADR 0112 Punkt 3), vor der Verknüpfung geprüft.
        match push with
        | None -> return MemoNotSent
        | Some push ->
            match! tryYnabTransactionId entryId with
            | None -> return! fail memoNotLinkedReason
            | Some ynabTransactionId ->
                match! push ynabTransactionId memo with
                | Ok () ->
                    if entry.MemoWriteBackFailure.IsSome then
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb EntryMemoWrittenBackToYnab
                            ]
                    return MemoSent
                | Error err -> return! fail (describeMemoPushError err)
    }

/// Ohne YNAB-Ziel (ledger-s2f8v): ändert sich das Memo einer aufgeteilten Buchung, folgt die Gegenbuchung jeder
/// Übertragszeile ohne eigenes Memo (`splitCounterpartMemo`). Kennt BB nicht zu jeder Übertragszeile eine lebende
/// Gegenbuchung (Alt-Split), folgt keine; eine gesperrte Gegenbuchung (`groupMemberLockReason`) folgt nicht. Die
/// Zuordnung von Zeile und Gegenbuchung ist die von `splitCounterpartEvents`, davon zählen nur die Memo-Ereignisse.
let private splitCounterpartMemoEvents (now: DateTime) (entry: Entry) (newMemo: string option) : Async<LedgerEvent list> =
    async {
        match! loadSplitGroup entry with
        | Some group when group.Split.Id = entry.Id ->
            let live = liveSplitCounterparts group
            if splitCounterpartsMissing entry.Splits (List.length live) then
                return []
            else
                let! accounts = Ledger.Persistence.loadAccounts ()
                let targets =
                    splitTransferLines entry.Splits
                    |> List.choose (fun (target, _) ->
                        ledgerAccountOfYnab accounts target
                        |> Option.map (fun a -> target, { Account = a.Id; AccountName = a.Name }))
                    |> Map.ofList
                let complete = splitTransferLines entry.Splits |> List.forall (fun (target, _) -> targets.ContainsKey target)
                if not complete then
                    return []
                else
                    // `live` sind Gegenbuchungen, `entry` ist die aufgeteilte Buchung: der Zweig für `acting` ist
                    // unerreichbar, `false` statt des Schalters „ohne YNAB“.
                    let unlocked =
                        live |> List.filter (fun (_, c) -> (groupMemberLockReason false group entry c).IsNone)
                    let plan =
                        splitCounterpartEvents
                            now { entry with Memo = newMemo } None "" live entry.Splits targets
                            (entry.Splits |> List.map (fun _ -> newEntryId ()))
                    let unlockedIds = unlocked |> List.map (fun (_, c) -> c.Id) |> Set.ofList
                    return
                        plan.Events
                        |> List.filter (fun e ->
                            unlockedIds.Contains e.EntryId
                            && (match e.Body with
                                | EntryMemoChangedInBb _ -> true
                                | _ -> false))
        | _ -> return []
    }

/// Memo setzen, ändern oder leeren (ADR 0062) und "Rückgängig" (derselbe Befehl mit dem alten
/// Memo). Die Eingabe läuft durch `normalizeMemo`: getrimmt, leer heißt "kein Memo", zu lang
/// wird abgelehnt (kein Ereignis, kein Push). Gelöschte und unbekannte Buchungen werden
/// abgelehnt. Ziel gleich Ist: weder Ereignis noch Push (`MemoUnchanged`). Sonst schreibt der
/// Befehl zuerst `EntryMemoChangedInBb` und ruft danach den Push (Reihenfolge wie ADR 0050,
/// Punkt 5). Läuft unter der Schreib-Sperre (`WriteGuard`), nie während eines Spiegel-Laufs. Die andere Seite eines ganzen
/// Übertrags trägt im selben Anhängen dasselbe Memo (ledger-g6x1m), ohne YNAB-Ziel nur im Paar mit BBs eigener
/// Gegenbuchung (`transferPairOrigin`, ledger-s5ytq); ohne YNAB-Ziel folgt an einer Aufteilung die
/// Gegenbuchung jeder Übertragszeile ohne eigenes Memo (`splitCounterpartMemoEvents`, ledger-s2f8v).
let setEntryMemo
    (now: DateTime)
    (push: MemoPush option)
    (entryId: EntryId)
    (text: string)
    : Async<Result<MemoOutcome, string>> =
    match normalizeMemo text with
    | Error reason -> async { return Error reason }
    | Ok newMemo ->
        WriteGuard.exclusive (
            async {
                match! Ledger.Persistence.loadEntry entryId with
                | None -> return Error "Buchung nicht gefunden"
                | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                | Some (Removed removal) -> return! refuseRemoved removal
                | Some entry ->
                    let previous = memoKey entry.Memo
                    if newMemo = previous then
                        return
                            Ok {
                                PreviousMemo = previous
                                CurrentMemo = previous
                                MemoChange = MemoUnchanged
                                MemoWriteBack = MemoNotSent
                            }
                    else
                        // ledger-g6x1m: die andere Seite eines Übertrags trägt im selben Schritt dasselbe Memo; YNAB führt
                        // es ebenso nach (Probelauf ledger-q5p0v), der Spiegel sieht danach keine Änderung.
                        let! partner = loadPairPartner entry
                        let! splitMemoEvents =
                            match push with
                            | None -> splitCounterpartMemoEvents now entry newMemo
                            | Some _ -> async.Return []
                        // ledger-s5ytq: ohne YNAB-Ziel folgt das Memo nur im Paar mit BBs eigener Gegenbuchung; eine
                        // vorhandene Buchung (verbunden oder ein Import, der ersetzt hat) behält ihr Memo.
                        // Ohne bekannte andere Seite plant `transferPairEvents` ohnehin kein Ereignis.
                        let! origin =
                            match push, partner with
                            | None, Some p -> transferPairOriginOf entry p
                            | _ -> async.Return WithOwnCounterpart
                        let pairMemoEvents =
                            match origin with
                            | WithOwnCounterpart -> transferPairEvents now entry partner (MemoFollowed newMemo)
                            | WithExistingEntry _ -> []
                        do!
                            Ledger.Persistence.appendAndApply (
                                reviewMarkEvent entryId now UserInBb (
                                    EntryMemoChangedInBb { OldMemo = previous; NewMemo = newMemo }
                                )
                                :: pairMemoEvents
                                @ splitMemoEvents
                            )

                        let baseline = memoBaseline entry previous
                        let! writeBack = pushMemo now push entry baseline newMemo
                        return
                            Ok {
                                PreviousMemo = previous
                                CurrentMemo = newMemo
                                MemoChange = MemoChanged
                                MemoWriteBack = writeBack
                            }
            }
        )

/// "Erneut senden" am Hinweis "Memo nicht in YNAB" (ADR 0062): sendet das Memo des aktuellen
/// BB-Stands. Erfolg schreibt `EntryMemoWrittenBackToYnab` (Actor `UserInBb`), ein erneuter
/// Fehlschlag ersetzt den Grund (die Baseline bleibt). Ohne offenen Fehlschlag tut der Befehl
/// nichts (`MemoNotSent`).
let retryMemoWriteBack
    (now: DateTime)
    (push: MemoPush option)
    (entryId: EntryId)
    : Async<Result<MemoWriteBack, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) -> return! refuseRemoved removal
            | Some entry when entry.MemoWriteBackFailure.IsNone -> return Ok MemoNotSent
            | Some entry ->
                let baseline = memoBaseline entry (memoKey entry.Memo)
                let! writeBack = pushMemo now push entry baseline (memoKey entry.Memo)
                return Ok writeBack
        }
    )

// ============================================
// Payee ändern und nach YNAB zurückschreiben (ledger-fxt09, Muster ADR 0062)
// ============================================

/// Der Push des Payees, injiziert wie `MemoPush`: bekommt die YNAB-Transaction-Id und den
/// getrimmten Payee (`None`: Payee entfernen, ledger-pkrwd). Der Aufrufer (`Server.Api`) bindet
/// Token und Budget ein (`Ynab.updatePayee`: `payee_id` null und `payee_name`).
type PayeePush = string -> string option -> Async<YnabResult<unit>>

/// Der Grund-Text für den Hinweis "Payee nicht in YNAB". Wie `describeMemoPushError`.
let describePayeePushError (error: YnabError) : string =
    match error with
    | YnabError.InvalidResponse msg -> $"YNAB hat den Payee abgelehnt: {msg}"
    | other -> ynabErrorText other

/// Warum sich der Payee dieser Buchung nicht ändern lässt (`Shared.Domain.payeeLockReason`). Auf YNAB
/// wartet sie nur mit YNAB-Ziel (`ynabTargetActive`, ADR 0112 Punkt 4).
let payeeNotChangeableReason (withoutYnab: bool) (ynabTargetActive: bool) (entry: Entry) : string option =
    payeeLockReason
        (entry.Removal |> Option.map (removalShown withoutYnab))
        (ynabTargetActive && not entry.LinkedToYnab)
        (entry.TransferAccountId.IsSome || entry.TransferEntryId.IsSome)

/// Die Baseline eines neuen Fehlschlags: bei einem schon offenen die erste, sonst der Stand vor
/// der Änderung (wie ADR 0062).
let private payeeBaseline (entry: Entry) (before: string option) : string option =
    match entry.PayeeWriteBackFailure with
    | Some failure -> failure.BaselinePayee
    | None -> before

/// Schickt den Payee. Scheitert der Push (oder fehlt die Verknüpfung), schreibt die Funktion
/// `EntryPayeeWriteBackFailed`. Bei Erfolg schreibt sie kein Ereignis, außer ein früherer
/// Fehlschlag war offen: dann ist er mit dem Erfolg beendet (`EntryPayeeWrittenBackToYnab`).
let private pushPayee
    (now: DateTime)
    (push: PayeePush option)
    (entry: Entry)
    (baseline: string option)
    (payee: string option)
    : Async<PayeeWriteBack> =
    async {
        let entryId = entry.Id

        let fail (reason: string) =
            async {
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent entryId now UserInBb (
                            EntryPayeeWriteBackFailed { Reason = reason; BaselinePayee = baseline }
                        )
                    ]
                return PayeeSendFailed reason
            }

        // Ohne YNAB-Ziel schreibt nur BB (ADR 0112 Punkt 3), vor der Verknüpfung geprüft.
        match push with
        | None -> return PayeeNotSent
        | Some push ->
            match! tryYnabTransactionId entryId with
            | None -> return! fail reviewMarkNotLinkedReason
            | Some ynabTransactionId ->
                match! push ynabTransactionId payee with
                | Ok () ->
                    if entry.PayeeWriteBackFailure.IsSome then
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb EntryPayeeWrittenBackToYnab
                            ]
                    return PayeeSent
                | Error err -> return! fail (describePayeePushError err)
    }

/// Den Payee einer Buchung ändern (ledger-fxt09) und "Rückgängig" (derselbe Befehl mit dem alten
/// Payee). Das Ziel läuft durch `normalizePayeeTarget`: ein Text wird getrimmt, leer und zu lang
/// werden abgelehnt; `None` entfernt den Payee (ledger-pkrwd, Ziel gleich Ist, wenn die Buchung
/// schon keinen hat).
/// Abgelehnt ohne Ereignis und ohne Push: unbekannte Buchung und was `payeeNotChangeableReason`
/// sperrt (in YNAB gelöscht, wartet auf YNAB, Übertrag). Abgeglichene Buchungen bleiben
/// änderbar. Ziel gleich Ist (getrimmt, ohne Groß- und Kleinschreibung, `payeeKey`): weder Ereignis
/// noch Push (`PayeeUnchanged`). Sonst zuerst `EntryPayeeChangedInBb`, danach der Push (Reihenfolge
/// wie ADR 0021 Punkt 5). Läuft unter der Schreib-Sperre (`WriteGuard`). Die `import_id` und die
/// Bank-Referenz eines Comdirect-Imports bleiben: das Update schickt nur `payee_id` und
/// `payee_name`.
let setEntryPayee
    (now: DateTime)
    (push: PayeePush option)
    (entryId: EntryId)
    (target: string option)
    : Async<Result<PayeeOutcome, string>> =
    match normalizePayeeTarget target with
    | Error reason -> async { return Error reason }
    | Ok newPayee ->
        WriteGuard.exclusive (
            async {
                match! Ledger.Persistence.loadEntry entryId with
                | None -> return Error "Buchung nicht gefunden"
                | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
                | Some entry ->
                    let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
                    match payeeNotChangeableReason withoutYnab push.IsSome entry with
                    | Some reason -> return Error reason
                    | None ->
                        let previous = entry.Payee
                        if payeeKey newPayee = payeeKey previous then
                            return
                                Ok {
                                    PreviousPayee = previous
                                    CurrentPayee = previous
                                    PayeeChange = PayeeUnchanged
                                    PayeeWriteBack = PayeeNotSent
                                }
                        else
                            do!
                                Ledger.Persistence.appendAndApply [
                                    reviewMarkEvent entryId now UserInBb (
                                        EntryPayeeChangedInBb { OldPayee = previous; NewPayee = newPayee }
                                    )
                                ]

                            let baseline = payeeBaseline entry previous
                            let! writeBack = pushPayee now push entry baseline newPayee
                            return
                                Ok {
                                    PreviousPayee = previous
                                    CurrentPayee = newPayee
                                    PayeeChange = PayeeChanged
                                    PayeeWriteBack = writeBack
                                }
            }
        )

/// "Erneut senden" am Hinweis "Payee nicht in YNAB" (ledger-fxt09): sendet den Payee des aktuellen
/// BB-Stands. Erfolg schreibt `EntryPayeeWrittenBackToYnab` (Actor `UserInBb`), ein erneuter
/// Fehlschlag ersetzt den Grund (die Baseline bleibt). Ohne offenen Fehlschlag tut der Befehl
/// nichts (`PayeeNotSent`). Abgelehnt wie `setEntryPayee`.
let retryPayeeWriteBack
    (now: DateTime)
    (push: PayeePush option)
    (entryId: EntryId)
    : Async<Result<PayeeWriteBack, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry ->
                let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
                match payeeNotChangeableReason withoutYnab push.IsSome entry with
                | Some reason -> return Error reason
                | None when entry.PayeeWriteBackFailure.IsNone -> return Ok PayeeNotSent
                | None ->
                    // Ohne Payee (nach "Payee entfernen", ledger-pkrwd) geht wieder `null` hinaus.
                    let baseline = payeeBaseline entry entry.Payee
                    let! writeBack = pushPayee now push entry baseline entry.Payee
                    return Ok writeBack
        }
    )

// ============================================
// Betrag ändern und nach YNAB zurückschreiben (ADR 0092, ledger-m7mye)
// ============================================

/// Der Push des Betrags, injiziert wie `MemoPush`: bekommt die YNAB-Transaction-Id und den Betrag
/// mit Vorzeichen. Der Aufrufer (`Server.Api`) bindet Token und Budget ein (`Ynab.updateAmount`).
type AmountPush = string -> Money -> Async<YnabResult<unit>>

/// Der Grund-Text für den Hinweis "Betrag nicht in YNAB". Wie `describeMemoPushError`.
let describeAmountPushError (error: YnabError) : string =
    match error with
    | YnabError.InvalidResponse msg -> $"YNAB hat den Betrag abgelehnt: {msg}"
    | other -> ynabErrorText other

/// Der Grund, wenn eine aufgeteilte Buchung über `setEntryAmount` statt über
/// `setEntrySplitsWithAmount` kommt.
let amountSplitRouteReason =
    "Die Buchung ist aufgeteilt, der Betrag geht nur zusammen mit der Aufteilung"

/// Die Baseline eines neuen Fehlschlags: bei einem schon offenen die erste, sonst der Betrag
/// vor der Änderung (ADR 0092, wie ADR 0062).
let private amountBaseline (entry: Entry) (before: Money) : Money =
    match entry.AmountWriteBackFailure with
    | Some failure -> failure.BaselineAmount
    | None -> before

/// Schickt den Betrag einer unaufgeteilten Buchung. Scheitert der Push (oder fehlt die
/// Verknüpfung), schreibt die Funktion `EntryAmountWriteBackFailed`. Bei Erfolg schreibt sie kein
/// Ereignis, außer ein früherer Fehlschlag war offen: dann ist er mit dem Erfolg beendet
/// (`EntryAmountWrittenBackToYnab`).
let private pushAmount
    (now: DateTime)
    (push: AmountPush option)
    (entry: Entry)
    (baseline: Money)
    (amount: Money)
    : Async<AmountWriteBack> =
    async {
        let entryId = entry.Id

        let fail (reason: string) =
            async {
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent entryId now UserInBb (
                            EntryAmountWriteBackFailed { Reason = reason; BaselineAmount = baseline }
                        )
                    ]
                return AmountSendFailed reason
            }

        // Ohne YNAB-Ziel schreibt nur BB (ADR 0112 Punkt 3), vor der Verknüpfung geprüft.
        match push with
        | None -> return AmountNotSent
        | Some push ->
            match! tryYnabTransactionId entryId with
            | None -> return! fail reviewMarkNotLinkedReason
            | Some ynabTransactionId ->
                match! push ynabTransactionId amount with
                | Ok () ->
                    if entry.AmountWriteBackFailure.IsSome then
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb EntryAmountWrittenBackToYnab
                            ]
                    return AmountSent
                | Error err -> return! fail (describeAmountPushError err)
    }

/// Zieht die Gegenbuchung eines ganzen Übertrags nach einem erfolgreichen Update in BB nach
/// (ADR 0092 Nachtrag 2026-11-10, ledger-t4rk8): YNAB hat ihren Betrag mit umgekehrtem Vorzeichen
/// mitgeändert, BB schreibt dasselbe als `EntryAmountChangedInBb` (Actor `UserInBb`) auf den Partner.
/// Steht der Partner schon dort, kein Betrags-Ereignis; trägt er dann noch einen offenen
/// Betrags-Fehlschlag, ist der mit dem Update beendet (`EntryAmountWrittenBackToYnab`, Actor
/// `UserInBb`). Ist er aufgeteilt (keine ganze Gegenbuchung), kein Ereignis. Liefert die Id des
/// nachgezogenen Partners.
let private followTransferCounterpart (now: DateTime) (entry: Entry) (amount: Money) : Async<Guid option> =
    async {
        match! loadTransferPartner entry with
        | Some partner when List.isEmpty partner.Splits ->
            let target = { partner.Amount with Amount = -amount.Amount }
            if target <> partner.Amount then
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent partner.Id now UserInBb (
                            EntryAmountChangedInBb { OldAmount = partner.Amount; NewAmount = target }
                        )
                    ]
            elif partner.AmountWriteBackFailure.IsSome then
                // YNAB steht jetzt auf dem BB-Stand des Partners (Review ledger-t4rk8).
                do!
                    Ledger.Persistence.appendAndApply [
                        reviewMarkEvent partner.Id now UserInBb EntryAmountWrittenBackToYnab
                    ]
            let (EntryId partnerId) = partner.Id
            return Some partnerId
        | _ -> return None
    }

/// Die Sperre für einen Übertrag mit einem Tracking-Konto (Roman, 2026-12-02): liegt die Buchung
/// oder ihr Partner auf einem Konto außerhalb des Budgets, bleibt der Betrag gesperrt. Ein
/// gescheiterter Konten-Abruf sperrt mit seinem Grund.
let private transferTrackingLock
    (isTrackingAccount: YnabAccountId -> Async<YnabResult<bool>>)
    (entry: Entry)
    (partner: Entry)
    : Async<string option> =
    async {
        let! ledgerAccounts = Ledger.Persistence.loadAccounts ()
        let own = ynabAccountIn ledgerAccounts entry.AccountId
        let other = ynabAccountIn ledgerAccounts partner.AccountId
        let accounts = [ own; other ] |> List.choose id |> List.distinct
        let rec check (remaining: YnabAccountId list) =
            async {
                match remaining with
                | [] -> return None
                | account :: rest ->
                    match! isTrackingAccount account with
                    | Ok true -> return Some amountTrackingTransferReason
                    | Ok false -> return! check rest
                    | Error err -> return Some (accountCheckFailedText err)
            }
        return! check accounts
    }

/// Der Sperrgrund für den Betrag samt Tracking-Sperre eines ganzen Übertrags: erst
/// `amountNotChangeableReason`, nur ohne Grund dort fragt `transferTrackingLock` den Port. Ohne Port (ohne YNAB-Ziel,
/// ledger-h5d2n) gilt kein Konto als Tracking-Konto. Mit YNAB-Ziel, aber ohne Port (der Endpoint liest Push und
/// Werkzeuge getrennt, dazwischen kann die Einstellung wechseln) sperrt ein ganzer Übertrag geschlossen mit
/// `accountCheckFailedText`, wie vor ledger-h5d2n der Rückfall ohne Token (Review ledger-h5d2n).
let private amountLockReason
    (ynabTargetActive: bool)
    (isTrackingAccount: (YnabAccountId -> Async<YnabResult<bool>>) option)
    (entry: Entry)
    (partner: Entry option)
    : Async<string option> =
    async {
        let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
        match amountNotChangeableReason withoutYnab ynabTargetActive entry partner, partner, isTrackingAccount with
        | None, Some p, Some isTracking when isWholeTransfer entry -> return! transferTrackingLock isTracking entry p
        | None, Some _, None when ynabTargetActive && isWholeTransfer entry ->
            return Some (accountCheckFailedText (YnabError.Unauthorized "No YNAB token configured"))
        | reason, _, _ -> return reason
    }

/// Der Betrag eines ganzen Übertrags ohne YNAB-Ziel (ledger-n2c7d, ADR 0112 Punkt 4), ein eigener Zweig in
/// `setEntryAmount`: dieselben Sperren wie im Lesepfad (`amountNotChangeableReason` ohne Ziel), dazu muss BB die andere
/// Seite als Partner führen (`wholeTransferPartner`, sonst `amountTransferUnlinkedReason`). Dann
/// `EntryAmountChangedInBb` an beiden Seiten in einem Anhängen, die andere mit dem Gegenbetrag (I2). Kein Push, kein
/// Fehlschlag, `AmountNotSent`.
let private transferAmountWithoutYnab (now: DateTime) (entry: Entry) (newAmount: decimal) : Async<Result<AmountOutcome, string>> =
    async {
        let! loaded = loadTransferPartner entry
        let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
        match amountNotChangeableReason withoutYnab false entry loaded, wholeTransferPartner entry loaded with
        | Some reason, _ -> return Error reason
        | None, None -> return Error amountTransferUnlinkedReason
        | None, Some partner ->
            let previous = entry.Amount
            let target = { previous with Amount = newAmount }
            if target = previous then
                return
                    Ok {
                        PreviousAmount = previous
                        CurrentAmount = previous
                        AmountChange = AmountUnchanged
                        AmountWriteBack = AmountNotSent
                        CounterpartEntryId = None
                    }
            else
                let partnerTarget = { partner.Amount with Amount = -newAmount }
                let partnerEvents =
                    if partnerTarget = partner.Amount then
                        []
                    else
                        [ reviewMarkEvent partner.Id now UserInBb (
                              EntryAmountChangedInBb { OldAmount = partner.Amount; NewAmount = partnerTarget }
                          ) ]
                do!
                    Ledger.Persistence.appendAndApply (
                        reviewMarkEvent entry.Id now UserInBb (EntryAmountChangedInBb { OldAmount = previous; NewAmount = target })
                        :: partnerEvents
                    )
                let (EntryId partnerId) = partner.Id
                return
                    Ok {
                        PreviousAmount = previous
                        CurrentAmount = target
                        AmountChange = AmountChanged
                        AmountWriteBack = AmountNotSent
                        CounterpartEntryId = Some partnerId
                    }
    }

/// Den Betrag einer unaufgeteilten Buchung ändern (ADR 0092 Punkt 3) und "Rückgängig" (derselbe
/// Befehl mit dem alten Betrag). `newAmount` trägt das Vorzeichen (geprüft an der API-Grenze,
/// `Server.Validation.validateAmountChange`). Abgelehnt ohne Ereignis und ohne Push: unbekannte
/// Buchung, was `amountNotChangeableReason` sperrt, ein Übertrag mit einem Tracking-Konto auf
/// einer der beiden Seiten (`isTrackingAccount`, live geprüft) und eine aufgeteilte Buchung (ihr
/// Betrag geht mit der Aufteilung, `setEntrySplitsWithAmount`). Ziel gleich Ist: weder Ereignis
/// noch Push (`AmountUnchanged`). Sonst zuerst `EntryAmountChangedInBb`, danach der Push
/// (Reihenfolge wie ADR 0050, Punkt 5). Bei einem ganzen Übertrag zieht YNAB die Gegenbuchung mit;
/// erst nach dem erfolgreichen Update bekommt sie in BB ihr eigenes `EntryAmountChangedInBb`
/// (ledger-t4rk8). Scheitert das Update, bleibt sie unverändert, sonst setzte der Spiegel sie auf
/// YNABs alten Betrag zurück. Läuft unter der Schreib-Sperre (`WriteGuard`). Die `import_id` und
/// die Bank-Referenz eines Comdirect-Imports bleiben: das Update schickt nur `amount`. `isTrackingAccount` ist ohne
/// YNAB-Ziel `None` (ledger-h5d2n): dann gilt kein Konto als Tracking-Konto. Einen ganzen Übertrag ohne YNAB-Ziel
/// (`push = None`) ändert der eigene Zweig `transferAmountWithoutYnab` an beiden Seiten (ledger-n2c7d). Eine aufgeteilte
/// Buchung geht auch mit Verweis auf eine Gegenbuchung den Weg der Aufteilung (`amountSplitRouteReason`).
let setEntryAmount
    (now: DateTime)
    (push: AmountPush option)
    (isTrackingAccount: (YnabAccountId -> Async<YnabResult<bool>>) option)
    (entryId: EntryId)
    (newAmount: decimal)
    : Async<Result<AmountOutcome, string>> =
    WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some entry when push.IsNone && isWholeTransfer entry && List.isEmpty entry.Splits ->
                return! transferAmountWithoutYnab now entry newAmount
            | Some entry ->
                let! partner = loadTransferPartner entry
                let! lockReason = amountLockReason push.IsSome isTrackingAccount entry partner
                match lockReason with
                | Some reason -> return Error reason
                | None when not (List.isEmpty entry.Splits) -> return Error amountSplitRouteReason
                | None ->
                    let previous = entry.Amount
                    let target = { previous with Amount = newAmount }
                    if target = previous then
                        return
                            Ok {
                                PreviousAmount = previous
                                CurrentAmount = previous
                                AmountChange = AmountUnchanged
                                AmountWriteBack = AmountNotSent
                                CounterpartEntryId = None
                            }
                    else
                        do!
                            Ledger.Persistence.appendAndApply [
                                reviewMarkEvent entryId now UserInBb (
                                    EntryAmountChangedInBb { OldAmount = previous; NewAmount = target }
                                )
                            ]

                        let baseline = amountBaseline entry previous
                        let! writeBack = pushAmount now push entry baseline target
                        let! counterpart =
                            match writeBack with
                            | AmountSent -> followTransferCounterpart now entry target
                            | _ -> async.Return None
                        return
                            Ok {
                                PreviousAmount = previous
                                CurrentAmount = target
                                AmountChange = AmountChanged
                                AmountWriteBack = writeBack
                                CounterpartEntryId = counterpart
                            }
        }
    )

/// Bildet das Ergebnis des Split-Ersatzes auf das des Betrags ab ("Erneut senden" einer
/// aufgeteilten Buchung).
let private amountWriteBackOf (writeBack: CategoryWriteBack) : AmountWriteBack =
    match writeBack with
    | CategorySent -> AmountSent
    | CategorySendFailed reason -> AmountSendFailed reason
    | CategoryNotSent -> AmountNotSent

/// "Erneut senden" am Hinweis "Betrag nicht in YNAB" (ADR 0092): sendet den Betrag des aktuellen
/// BB-Stands. Eine unaufgeteilte Buchung per Update; eine aufgeteilte als Ersatz mit ihren Zeilen
/// (DELETE und POST, bzw. nur das POST, wenn das DELETE schon gelungen ist), was auch einen
/// offenen Kategorie-Fehlschlag beendet. Bei einem ganzen Übertrag gelten vorher dieselben Sperren
/// wie in `setEntryAmount` (Gegenbuchung und Tracking-Konto), gesperrt ohne Aufruf und ohne
/// Ereignis. Erfolg schreibt `EntryAmountWrittenBackToYnab` (Actor
/// `UserInBb`), ein erneuter Fehlschlag ersetzt den Grund (die Baseline bleibt). Ohne offenen
/// Fehlschlag tut der Befehl nichts (`AmountNotSent`).
let retryAmountWriteBack
    (now: DateTime)
    (push: AmountPush option)
    (tools: SplitWriteTools option)
    (entryId: EntryId)
    : Async<Result<AmountWriteBack, string>> =
    withMirrorAfterArrival tools (fun arrived ->
      WriteGuard.exclusive (
        async {
            match! Ledger.Persistence.loadEntry entryId with
            | None -> return Error "Buchung nicht gefunden"
            | Some entry when isHeldAsPossibleDuplicate entry -> return Error possibleDuplicateLockedText
            | Some (Removed removal) ->
                let! withoutYnab = Server.YnabTarget.withoutYnabNow ()
                return Error (amountRemovedReason (removalShown withoutYnab removal))
            // Ohne YNAB-Ziel (ADR 0112 Punkt 3): kein Aufruf, kein Ereignis, kein Spiegel, die Split-Werkzeuge
            // bleiben ungerufen, ein alter Fehlschlag bleibt stehen.
            | Some _ when push.IsNone || tools.IsNone -> return Ok AmountNotSent
            // ledger-f8bjm: ein offener Ersatz (auch ohne Fehlschlag, nach einem Absturz zwischen
            // Senden und Fehlschlag) ist ein halber Ersatz; er geht nur als POST, nie als Update.
            | Some entry when entry.AmountWriteBackFailure.IsNone && not (hasOpenReplace entry) ->
                return Ok AmountNotSent
            | Some entry when List.isEmpty entry.Splits && not (hasOpenReplace entry) ->
                // Ein ganzer Übertrag: YNAB zieht die Gegenbuchung mit. Ist sie seit dem Fehlschlag
                // abgeglichen, gelöscht oder aufgeteilt (oder liegt ein Konto außerhalb des Budgets),
                // geht kein Update hinaus, dieselben Sperren wie in `setEntryAmount`.
                let! lockReason =
                    if isWholeTransfer entry then
                        async {
                            let! partner = loadTransferPartner entry
                            // `push` und `tools` sind hier immer `Some`: ohne Ziel kehrt der Befehl oben schon zurück.
                            return! amountLockReason push.IsSome (tools |> Option.map (fun t -> t.IsTrackingAccount)) entry partner
                        }
                    else
                        async.Return None
                match lockReason with
                | Some reason -> return Error reason
                | None ->
                    let baseline = amountBaseline entry entry.Amount
                    let! writeBack = pushAmount now push entry baseline entry.Amount
                    // Ein ganzer Übertrag: YNAB hat die Gegenbuchung jetzt mitgezogen (ledger-t4rk8).
                    if writeBack = AmountSent then
                        do! followTransferCounterpart now entry entry.Amount |> Async.Ignore
                    return Ok writeBack
            | Some entry ->
                match tools with
                | None -> return Ok AmountNotSent
                | Some tools ->
                    let baseline = categoryBaseline entry (entry.Category, entry.Splits)
                    let! writeBack =
                        pushSplitState
                            now
                            tools
                            entry
                            baseline
                            entry.CategorizationWriteBackFailure.IsSome
                            None
                            (openAmountWrite entry)
                            amountPushSubject
                            arrived
                    return Ok (amountWriteBackOf writeBack)
        }
      ))

// ============================================
// Lena fragen für eine ganze Auswahl, ein Sammel-PATCH (ledger-y54gr)
// ============================================

/// Der Sammel-Push des Flags, injiziert wie `CategoryBatchPush`: bekommt je geänderter,
/// verknüpfter Buchung YNAB-Id und Ziel-Farbe und liefert die Ids, die YNAB nicht als
/// gespeichert nennt. Ein `Error` trifft den ganzen Stapel (`Ynab.updateFlagBatch`).
type FlagBatchPush = Ynab.FlagBatchItem list -> Async<YnabResult<string list>>

/// Der Grund für eine Buchung, die YNAB in der Antwort des Sammel-PATCH nicht nennt.
let flagNotSavedReason = "YNAB hat die Buchung im Sammelaufruf nicht gespeichert"

/// Gemeinsamer Ablauf für `setLenaFlagBatch` und `restoreFlagBatch`: prüft jede Buchung wie
/// `changeFlag` (unbekannt oder in YNAB gelöscht: gescheitert, ohne Ereignis; Ziel gleich
/// Ist: unverändert, ohne Ereignis), schreibt für jede geänderte Buchung ein eigenes
/// `EntryFlagChangedInBb` und sendet danach EINEN Sammel-PATCH mit den verknüpften. Eine
/// nicht verknüpfte Buchung bekommt `EntryFlagWriteBackFailed` (Grund `flagNotLinkedReason`),
/// scheitert der PATCH, trägt jede Buchung darin einen Fehlschlag mit der Baseline aus
/// `flagBaseline`; nennt die Antwort einzelne nicht gespeicherte Ids, gelten nur diese als
/// gescheitert. Erfolg bei offenem früheren Fehlschlag schreibt `EntryFlagWrittenBackToYnab`.
/// Ohne geänderte Buchung geht kein PATCH hinaus. Läuft unter der Schreib-Sperre.
let private changeFlagBatch
    (now: DateTime)
    (push: FlagBatchPush option)
    (targets: (EntryId * (Entry -> (string option * string option) option)) list)
    : Async<Result<FlagBatchOutcome, string>> =
    WriteGuard.exclusive (
        async {
            let candidates = ResizeArray<Entry * (string option * string option)>()
            let mutable unchanged = 0
            let mutable failed = 0
            let mutable held = 0
            let! entries = Ledger.Persistence.loadEntries (targets |> List.map fst)

            for entryId, resolveTarget in targets do
                match Map.tryFind entryId entries with
                | None -> failed <- failed + 1
                | Some entry when isHeldAsPossibleDuplicate entry -> held <- held + 1
                | Some (Removed _) -> failed <- failed + 1
                | Some entry ->
                    match resolveTarget entry with
                    | None -> unchanged <- unchanged + 1
                    | Some target when target = flagPairOf entry -> unchanged <- unchanged + 1
                    | Some target -> candidates.Add((entry, target))

            let changed = candidates |> Seq.toList

            if List.isEmpty changed then
                return Ok { Changed = []; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
            else
                do!
                    Ledger.Persistence.appendAndApply [
                        for entry, (newColor, newName) in changed ->
                            reviewMarkEvent entry.Id now UserInBb (
                                EntryFlagChangedInBb {
                                    OldFlagColor = entry.FlagColor
                                    OldFlagName = entry.FlagName
                                    NewFlagColor = newColor
                                    NewFlagName = newName
                                }
                            )
                    ]

                // Ohne YNAB-Ziel nur die Ereignisse, kein Aufruf und kein Fehlvermerk (ADR 0112 Punkt 3).
                match push with
                | None ->
                    let outcomes : FlagBatchChange list =
                        [ for entry, _ in changed ->
                            let (EntryId id) = entry.Id
                            { EntryId = id; Previous = flagStateOf entry; WriteBack = FlagNotSent } ]

                    return Ok { Changed = outcomes; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
                | Some push ->
                    let linked = ResizeArray<Entry * string option * string>()
                    let! links = Ledger.Persistence.linksForEntries [ for entry, _ in changed -> entry.Id ]

                    for entry, (newColor, _) in changed do
                        match ynabTransactionIdIn links entry.Id with
                        | Some ynabId -> linked.Add((entry, newColor, ynabId))
                        | None -> ()

                    let linked = linked |> Seq.toList

                    let! pushed =
                        if List.isEmpty linked then
                            async { return Ok [] }
                        else
                            push [ for _, color, ynabId in linked -> ({ YnabTransactionId = ynabId; FlagColor = color }: Ynab.FlagBatchItem) ]

                    let reasonOfLinked (ynabId: string) : string option =
                        match pushed with
                        | Ok notSaved when notSaved |> List.contains ynabId -> Some flagNotSavedReason
                        | Ok _ -> None
                        | Error err -> Some (describeFlagPushError err)

                    let results : (Entry * string option) list =
                        [ for entry, _ in changed ->
                            match linked |> List.tryFind (fun (e, _, _) -> e.Id = entry.Id) with
                            | Some (_, _, ynabId) -> entry, reasonOfLinked ynabId
                            | None -> entry, Some flagNotLinkedReason ]

                    do!
                        Ledger.Persistence.appendAndApply [
                            for entry, reason in results do
                                match reason with
                                | Some r ->
                                    let baselineColor, baselineName = flagBaseline entry (flagPairOf entry)
                                    reviewMarkEvent entry.Id now UserInBb (
                                        EntryFlagWriteBackFailed {
                                            Reason = r
                                            BaselineFlagColor = baselineColor
                                            BaselineFlagName = baselineName
                                        }
                                    )
                                | None ->
                                    if entry.FlagWriteBackFailure.IsSome then
                                        reviewMarkEvent entry.Id now UserInBb EntryFlagWrittenBackToYnab
                        ]

                    let outcomes : FlagBatchChange list =
                        [ for entry, reason in results ->
                            let (EntryId id) = entry.Id
                            { EntryId = id
                              Previous = flagStateOf entry
                              WriteBack =
                                (match reason with
                                 | Some r -> FlagSendFailed r
                                 | None -> FlagSent) } ]

                    return Ok { Changed = outcomes; UnchangedCount = unchanged; FailedCount = failed; HeldCount = held }
        }
    )

/// "Lena fragen" bzw. "Rückfrage zurücknehmen" für die ganze Auswahl (ledger-y54gr). Je
/// Buchung gilt die Regel von `setLenaFlag` (`lenaFlagTargetOf`). `AssignLena` ohne gültige
/// Farbe lehnt den ganzen Befehl ab (Fehler, kein Ereignis). `lenaColor` ist die Einstellung
/// `lena_flag_color`.
let setLenaFlagBatch
    (now: DateTime)
    (push: FlagBatchPush option)
    (lenaColor: string option)
    (selection: ReviewMarkBatchSelection)
    (target: LenaFlagTarget)
    : Async<Result<FlagBatchOutcome, string>> =
    async {
        match target, lenaColor with
        | AssignLena, Some color when not (List.contains color ynabFlagColors) -> return Error lenaColorMissingReason
        | AssignLena, None -> return Error lenaColorMissingReason
        | _ ->
            let! ids = resolveReviewMarkBatchSelection selection
            let resolve (entry: Entry) =
                match lenaFlagTargetOf lenaColor target entry with
                | Ok t -> t
                | Error _ -> None
            return! changeFlagBatch now push [ for id in ids -> id, resolve ]
    }

/// Ein "Rückgängig" für den ganzen Stapel: stellt für jede genannte Buchung Farbe und Name
/// des Vorzustands wieder her (Logik von `restoreFlag`), je ein Ereignis und ein Sammel-PATCH.
/// Buchungen, die schon im Vorzustand stehen, bleiben unangetastet.
let restoreFlagBatch
    (now: DateTime)
    (push: FlagBatchPush option)
    (items: FlagRestoreItem list)
    : Async<Result<FlagBatchOutcome, string>> =
    changeFlagBatch now push [
        for item in items -> EntryId item.EntryId, (fun _ -> Some (item.Previous.Color, item.Previous.Name))
    ]

// ============================================
// Einstellung "Lena fragen": die Flag-Farbe (ADR 0056, Punkt 1)
// ============================================

/// Schlüssel der Einstellung: die YNAB-Flag-Farbe, die Roman "Lena" genannt hat.
let lenaFlagColorSettingKey = "lena_flag_color"

/// Speichert die Farbe für "Lena fragen". `None` löscht die Einstellung. Nur die sechs
/// YNAB-Flag-Farben sind erlaubt (`Server.Validation.validateLenaFlagColor`).
let saveLenaFlagColor (color: string option) : Async<Result<unit, string>> =
    async {
        match Server.Validation.validateLenaFlagColor color with
        | Error message -> return Error message
        | Ok None ->
            do! Core.Settings.deleteSetting lenaFlagColorSettingKey
            return Ok ()
        | Ok (Some valid) ->
            do! Core.Settings.setSetting lenaFlagColorSettingKey valid false
            return Ok ()
    }

// ============================================
// BankstandBeobachten (ADR 0114)
// ============================================

/// BankstandBeobachten (ADR 0114 Punkt 2): legt den Saldo, den die Bank beim Abruf meldet, als Bankstand des
/// Kassenbuch-Kontos ab, mit dem Zeitpunkt des Abrufs. Zustand, kein Ereignis (ADR 0083); ein neuer Stand ersetzt den
/// alten. Aufrufer ist der Abruf (`Server.BankImport.fetchAndBook`).
let recordBankBalance (accountId: LedgerAccountId) (balance: BankBalance) : Async<unit> =
    Ledger.Persistence.saveBankBalance accountId balance
