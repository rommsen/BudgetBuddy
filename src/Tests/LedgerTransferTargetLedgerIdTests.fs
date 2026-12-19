/// Übertragsziel ist die Kassenbuch-Konto-Id (ADR 0118, ledger-bvrw9): die Decoder lösen das YNAB-Ziel alter
/// Schema-Versionen über die Abbildung auf, und die einmalige Umschlüsselung beim Start bringt den Zustand auf dieselbe
/// Form, samt Platzhalter-Konten für verwaiste YNAB-Ziele. Alle Daten sind erfunden.
module LedgerTransferTargetLedgerIdTests

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence

let private at = DateTime(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc)
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private guid (n: int) = Guid.Parse $"0195c000-0000-7000-8000-0000000b7{n:D3}"

let private catA : CategoryRef = { CategoryId = YnabCategoryId (guid 900); CategoryName = "Haushalt bvrw9" }

// ============================================
// Decoder: alte Schema-Versionen mit YNAB-Ziel
// ============================================

/// Das YNAB-Konto im alten JSON und sein Kassenbuch-Konto.
let private ynab = YnabAccountId (guid 1)
let private ledger = LedgerAccountId (guid 2)
/// So stand das Ziel im alten JSON: die Guid des YNAB-Kontos.
let private asStored = LedgerAccountId (guid 1)
let private resolve (account: YnabAccountId) = if account = ynab then Some ledger else None

/// Das JSON einer alten Version: dieselbe Form, das Konto der Partnerseite hieß `partnerYnabAccountId`.
let private oldJson (body: LedgerEventBody) =
    (encodePayload body).Replace("\"partnerAccountId\"", "\"partnerYnabAccountId\"")

let private observedWith (target: LedgerAccountId) : EntryObservedInYnabPayload =
    { AccountId = LedgerAccountId (guid 10); YnabTransactionId = "ynab-bvrw9-alt"; ImportId = None; Date = day
      Amount = eur -40m; Payee = Some "Transfer : Tagesgeld"; Memo = None; Category = None; Splits = []
      Cleared = Cleared; TransferAccountId = Some target; TransferYnabTransactionId = None
      // Version 1 kennt Prüfvermerk und Flag nicht und liest sich als genehmigt, ohne Flag.
      Approved = true; FlagColor = None; FlagName = None }

let private failedWith (target: LedgerAccountId) : EntryCategorizationWriteBackFailedPayload =
    { Reason = "Zeitüberschreitung"; BaselineCategory = None; BaselineSplits = []; YnabDeletedTransactionId = None
      BaselineTransferAccountId = Some target }

let private targetSetWith (target: LedgerAccountId) : EntryTransferTargetSetInBbPayload =
    { OldCategory = Some catA; OldPayee = Some "Automat"; OldTransferAccountId = Some target
      NewTransferAccountId = target; NewTransferAccountName = "Tagesgeld"
      // Version 1 trug die Übertrags-Payee immer und kannte keine andere Seite in BB.
      TransferPayeeId = Some "payee-tagesgeld"; NewPayee = Some "Transfer : Tagesgeld"; CounterpartEntryId = None }

let private addedWith (target: LedgerAccountId) : TransferCounterpartAddedInBbPayload =
    { AccountId = LedgerAccountId (guid 11); PartnerEntryId = EntryId (guid 12); PartnerAccountId = Some target
      PartnerAccountName = "Giro"; Date = day; Amount = eur 40m; Payee = Some "Transfer : Giro"; Memo = None
      Cleared = Uncleared; Approved = true }

let private tookOverWith (target: LedgerAccountId) : EntryTookOverTransferCounterpartOnImportPayload =
    { PartnerEntryId = EntryId (guid 12); PartnerAccountId = Some target; PartnerAccountName = "Giro"
      ReplacedCounterpartEntryId = EntryId (guid 13); ReplacedCounterpartDate = day }

let private unlinkedWith (target: LedgerAccountId) : TransferCounterpartUnlinkedInBbPayload =
    { PartnerEntryId = EntryId (guid 12); PartnerAccountName = "Giro"; OldTransferAccountId = Some target
      OldPayee = Some "Transfer : Giro"; NewPayee = Some "Bank"; NewCategory = None }

let private linkedWith (target: LedgerAccountId) : TransferCounterpartLinkedInBbPayload =
    { PartnerEntryId = EntryId (guid 12); PartnerAccountId = Some target; PartnerAccountName = "Giro"
      PreviousCategory = Some catA }

let private clearedWith (target: LedgerAccountId) : EntryTransferTargetClearedInBbPayload =
    { OldTransferAccountId = target; NewCategory = Some catA; OldPayee = Some "Transfer : Tagesgeld"; NewPayee = Some "Automat" }

let private deletedWith (target: LedgerAccountId) : EntryDeletedInBbPayload =
    { YnabTransactionId = Some "ynab-bvrw9-geloescht"; Date = day; Amount = eur -40m; Payee = Some "Transfer : Tagesgeld"
      Memo = None; Category = None; Splits = []; TransferAccountId = Some target; FlagColor = None; Cleared = Cleared
      Approved = true; ImportId = None }

/// Je betroffenem Typ (ADR 0118 Context, im Code geprüft): die alten Versionen und der Körper mit einem Ziel.
let private affected : (string * int list * (LedgerAccountId -> LedgerEventBody)) list = [
    "EntryObservedInYnab", [ 1; 2 ], observedWith >> EntryObservedInYnab
    "EntryCategorizationWriteBackFailed", [ 1 ], failedWith >> EntryCategorizationWriteBackFailed
    "EntryTransferTargetSetInBb", [ 1; 2 ], targetSetWith >> EntryTransferTargetSetInBb
    "TransferCounterpartAddedInBb", [ 1 ], addedWith >> TransferCounterpartAddedInBb
    "EntryTookOverTransferCounterpartOnImport", [ 1 ], tookOverWith >> EntryTookOverTransferCounterpartOnImport
    "TransferCounterpartUnlinkedInBb", [ 1 ], unlinkedWith >> TransferCounterpartUnlinkedInBb
    "TransferCounterpartLinkedInBb", [ 1 ], linkedWith >> TransferCounterpartLinkedInBb
    "EntryTransferTargetClearedInBb", [ 1 ], clearedWith >> EntryTransferTargetClearedInBb
    "EntryDeletedInBb", [ 1; 2 ], deletedWith >> EntryDeletedInBb
]

[<Tests>]
let decoderTests =
    testList "Übertragsziel als Kassenbuch-Konto: Decoder (ledger-bvrw9, ADR 0118)" [
        for eventType, oldVersions, bodyWith in affected do
            for version in oldVersions do
                testCase $"{eventType} Version {version}: mit Abbildung das Kassenbuch-Konto, ohne Abbildung Error" <| fun () ->
                    let json = oldJson (bodyWith asStored)
                    Expect.equal (decodePayload resolve eventType version json) (Ok (bodyWith ledger)) "aufgelöst"
                    Expect.isError (decodePayload noYnabAccountResolution eventType version json) "ohne Abbildung laut"

            testCase $"{eventType}: die neue Version trägt das Kassenbuch-Konto und liest sich ohne Abbildung" <| fun () ->
                let body = bodyWith ledger
                Expect.equal (schemaVersion body) (List.max oldVersions + 1) "neue Version"
                Expect.equal (decodePayload noYnabAccountResolution eventType (schemaVersion body) (encodePayload body)) (Ok body) "Rundreise"

        testCase "die Meldung ohne Abbildung nennt das YNAB-Konto" <| fun () ->
            match decodePayload noYnabAccountResolution "EntryObservedInYnab" 2 (oldJson (EntryObservedInYnab (observedWith asStored))) with
            | Error message -> Expect.stringContains message (guid 1 |> string) "YNAB-Konto in der Meldung"
            | Ok _ -> failtest "Error erwartet"
    ]

// ============================================
// Einmalige Umschlüsselung beim Start
// ============================================

/// Eine eigene In-Memory-Datenbank mit dem Kassenbuch-Schema; die Marke ist danach gesetzt (leeres Kassenbuch).
let private isolated () : SqliteConnection =
    let conn = new SqliteConnection("Data Source=:memory:")
    conn.Open()
    createLedgerSchemaOn conn
    conn

let private insertAccount (conn: SqliteConnection) (id: Guid) (ynabId: Guid) (name: string) =
    conn.Execute(
        """INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed, on_budget)
           VALUES (@id, @name, 'BankAccount', 'YnabMirrored', @ynab, 0, 1)""",
        {| id = id.ToString(); name = name; ynab = ynabId.ToString() |}
    )
    |> ignore

let private on (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

/// Die Konten der Probe: Giro und Tagesgeld mit Kassenbuch-Konto, zwei YNAB-Ziele ohne (eines mit Namen im Log).
type private Probe = {
    Giro: Guid
    GiroYnab: Guid
    Tagesgeld: Guid
    TagesgeldYnab: Guid
    NamedOrphan: Guid
    UnnamedOrphan: Guid
}

let private probe : Probe =
    { Giro = guid 101; GiroYnab = guid 201; Tagesgeld = guid 102; TagesgeldYnab = guid 202
      NamedOrphan = guid 301; UnnamedOrphan = guid 302 }

/// Schreibt das Kassenbuch so, wie es vor ADR 0118 stand: die Übertragsziele als YNAB-Konto-Ids, in Ereignissen der
/// alten Versionen und im Zustand. Geschrieben wird über `appendAndApplyOn` mit der Guid des YNAB-Kontos als Ziel (so
/// trägt der Zustand die alte Form), danach bekommen die Ereignisse ihre alte Version und ihren alten Feldnamen, und die
/// Marke fällt weg.
let private seedBeforeMigration (conn: SqliteConnection) : EntryId list =
    insertAccount conn probe.Giro probe.GiroYnab "Giro bvrw9"
    insertAccount conn probe.Tagesgeld probe.TagesgeldYnab "Tagesgeld bvrw9"
    let old (id: Guid) = LedgerAccountId id
    let giro = LedgerAccountId probe.Giro
    let tagesgeld = LedgerAccountId probe.Tagesgeld
    let observed, cash, counterpart, unnamed, failed, deleted =
        EntryId (guid 401), EntryId (guid 402), EntryId (guid 403), EntryId (guid 404), EntryId (guid 405), EntryId (guid 406)
    let observedPayload (account: LedgerAccountId) (ynabId: string) (target: Guid) : EntryObservedInYnabPayload =
        { observedWith (old target) with AccountId = account; YnabTransactionId = ynabId }
    appendAndApplyOn conn [
        // Ein gespiegelter Übertrag Giro -> Tagesgeld.
        on observed YnabMirror (EntryObservedInYnab (observedPayload giro "ynab-bvrw9-1" probe.TagesgeldYnab))
        // In BB erfasst und zum Übertrag auf ein YNAB-Konto ohne Kassenbuch-Konto gemacht, mit Gegenbuchung im Giro.
        on cash UserInBb (
            CashExpenseAdded {
                AccountId = tagesgeld; Date = day; Amount = eur -25m; Payee = Some "Automat"; Memo = None
                Category = Some catA; Cleared = Uncleared; Approved = true; ImportId = None })
        on cash UserInBb (
            EntryTransferTargetSetInBb {
                OldCategory = Some catA; OldPayee = Some "Automat"; OldTransferAccountId = None
                NewTransferAccountId = old probe.NamedOrphan; NewTransferAccountName = "Altes Sparkonto bvrw9"
                TransferPayeeId = None; NewPayee = Some "Transfer : Altes Sparkonto bvrw9"; CounterpartEntryId = Some counterpart })
        on counterpart UserInBb (
            TransferCounterpartAddedInBb {
                AccountId = giro; PartnerEntryId = cash; PartnerAccountId = Some (old probe.TagesgeldYnab)
                PartnerAccountName = "Tagesgeld bvrw9"; Date = day; Amount = eur 25m; Payee = Some "Transfer : Tagesgeld bvrw9"
                Memo = None; Cleared = Uncleared; Approved = true })
        // Ein gespiegelter Übertrag auf ein YNAB-Konto, das kein Ereignis benennt.
        on unnamed YnabMirror (EntryObservedInYnab (observedPayload tagesgeld "ynab-bvrw9-2" probe.UnnamedOrphan))
        // Ein offener Kategorie-Fehlschlag eines Zielwechsels: die Baseline trägt das alte Ziel.
        on failed YnabMirror (EntryObservedInYnab (observedPayload giro "ynab-bvrw9-3" probe.TagesgeldYnab))
        on failed UserInBb (EntryCategorizationWriteBackFailed (failedWith (old probe.TagesgeldYnab)))
        // Ein gelöschter Übertrag.
        on deleted YnabMirror (EntryObservedInYnab (observedPayload giro "ynab-bvrw9-4" probe.GiroYnab))
        on deleted UserInBb (EntryDeletedInBb (deletedWith (old probe.GiroYnab)))
    ]
    // Nur in dieser eigenen Datenbank: das Log wird hier zum Log von vor ADR 0118 gemacht, dafür fällt die Sperre gegen
    // Änderungen kurz weg und kommt danach über `createSchemaOn` wieder (`CREATE TRIGGER IF NOT EXISTS`).
    conn.Execute("DROP TRIGGER events_no_update") |> ignore
    for eventType, version in
        [ "EntryObservedInYnab", 2; "EntryTransferTargetSetInBb", 2; "TransferCounterpartAddedInBb", 1
          "EntryCategorizationWriteBackFailed", 1; "EntryDeletedInBb", 2 ] do
        conn.Execute(
            """UPDATE events
               SET schema_version = @version, payload = REPLACE(payload, '"partnerAccountId"', '"partnerYnabAccountId"')
               WHERE context = 'ledger' AND event_type = @eventType""",
            {| version = version; eventType = eventType |}
        )
        |> ignore
    EventStore.createSchemaOn conn
    conn.Execute("DELETE FROM ledger_migrations") |> ignore
    [ observed; cash; counterpart; unnamed; failed; deleted ]

[<CLIMutable>]
type private MappingRow = { ynab_account_id: string; id: string }

[<CLIMutable>]
type private AccountNameRow = { id: string; name: string }

[<CLIMutable>]
type private PlaceholderRow = { name: string; kind: string; link_kind: string; closed: int64; on_budget: int64 }

/// Die YNAB-Konto-Id je Kassenbuch-Konto als Abbildung YNAB-Guid -> Kassenbuch-Guid.
let private mappingOn (conn: SqliteConnection) : Map<Guid, Guid> =
    conn.Query<MappingRow>("SELECT ynab_account_id, id FROM ledger_accounts WHERE ynab_account_id IS NOT NULL")
    |> Seq.map (fun r -> Guid.Parse r.ynab_account_id, Guid.Parse r.id)
    |> Map.ofSeq

/// Der fachliche Zustand vor der Umschlüsselung mit den Zielen übersetzt: so muss er danach aussehen.
let private rekeyed (mapping: Map<Guid, Guid>) (entry: Entry) : Entry =
    let toLedger (LedgerAccountId g) = LedgerAccountId (Map.find g mapping)
    { entry with
        TransferAccountId = entry.TransferAccountId |> Option.map toLedger
        CategorizationWriteBackFailure =
            entry.CategorizationWriteBackFailure
            |> Option.map (fun f -> { f with BaselineTransferAccountId = f.BaselineTransferAccountId |> Option.map toLedger }) }

[<Tests>]
let migrationTests =
    testList "Übertragsziel als Kassenbuch-Konto: Umschlüsselung beim Start (ledger-bvrw9, ADR 0118)" [
        testCase "der Zustand trägt danach die Kassenbuch-Konten, sonst unverändert, und das Replay ergibt ihn" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn |> ignore
            let before = loadAllEntriesOn conn
            Expect.equal (migrateTransferTargetsOn conn) 2 "zwei Platzhalter-Konten"
            let mapping = mappingOn conn
            let after = loadAllEntriesOn conn
            Expect.equal after (before |> List.map (rekeyed mapping)) "derselbe fachliche Zustand, Ziele umgeschlüsselt"
            Expect.equal (replayAllOn conn) after "Replay aus den alten Ereignissen gleich dem Zustand"
            let targets = after |> List.choose (fun e -> e.TransferAccountId) |> List.map (fun (LedgerAccountId g) -> g)
            Expect.isNonEmpty targets "Überträge im Zustand"
            Expect.all targets (fun g -> mapping |> Map.exists (fun _ l -> l = g)) "jedes Ziel ist ein Kassenbuch-Konto"
            let failure = after |> List.pick (fun e -> e.CategorizationWriteBackFailure)
            Expect.equal failure.BaselineTransferAccountId (Some (LedgerAccountId probe.Tagesgeld)) "Baseline des Fehlschlags"

        testCase "ein verwaistes YNAB-Ziel bekommt ein geschlossenes gespiegeltes Platzhalter-Konto, Name aus dem Log oder unbekannt" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn |> ignore
            migrateTransferTargetsOn conn |> ignore
            let accountOf (ynabId: Guid) =
                let r =
                    conn.QuerySingle<PlaceholderRow>(
                        "SELECT name, kind, link_kind, closed, on_budget FROM ledger_accounts WHERE ynab_account_id = @y",
                        {| y = ynabId.ToString() |}
                    )
                r.name, r.kind, r.link_kind, r.closed, r.on_budget
            Expect.equal (accountOf probe.NamedOrphan) ("Altes Sparkonto bvrw9", "BankAccount", "YnabMirrored", 1L, 1L) "Name aus dem Log"
            Expect.equal (accountOf probe.UnnamedOrphan) (unknownYnabAccountName, "BankAccount", "YnabMirrored", 1L, 1L) "ohne Namen im Log"
            Expect.equal (accountOf probe.TagesgeldYnab) ("Tagesgeld bvrw9", "BankAccount", "YnabMirrored", 0L, 1L) "bestehendes Konto unverändert"

        testCase "ein zweiter Lauf ändert nichts, mit und ohne Marke" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn |> ignore
            migrateTransferTargetsOn conn |> ignore
            let accounts () =
                conn.Query<AccountNameRow>("SELECT id, name FROM ledger_accounts ORDER BY id")
                |> Seq.map (fun r -> r.id, r.name)
                |> Seq.toList
            let accountsAfterFirst, entriesAfterFirst = accounts (), loadAllEntriesOn conn
            Expect.equal (migrateTransferTargetsOn conn) 0 "hinter der Marke kein Lauf"
            Expect.equal (accounts (), loadAllEntriesOn conn) (accountsAfterFirst, entriesAfterFirst) "unverändert"
            conn.Execute("DELETE FROM ledger_migrations") |> ignore
            Expect.equal (migrateTransferTargetsOn conn) 0 "auch ohne Marke kein neues Platzhalter-Konto"
            Expect.equal (accounts (), loadAllEntriesOn conn) (accountsAfterFirst, entriesAfterFirst) "auch ohne Marke unverändert"

        testCase "ein frisches Kassenbuch setzt nur die Marke" <| fun () ->
            use conn = isolated ()
            Expect.equal
                (conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_migrations WHERE name = @n", {| n = transferTargetMigrationName |}))
                1L
                "Marke gesetzt"
            Expect.equal (conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_accounts")) 0L "kein Konto angelegt"
    ]
