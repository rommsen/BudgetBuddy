/// ING-Abruf mit Buchen je Konto (banking-import-pf5n2, ADR 0102 Punkte 4, 6 und 7): je Importkonto ein Aufruf von
/// `POST /v1/statements` über den FinTS-Dienst, also ein Anmeldeversuch; die CAMT-Teile gehen auf einmal durch
/// `Camt052.readParts`, die Schlüssel bildet `IngImportKey`, der Stichtag fällt danach, gebucht wird über
/// `BankImport.bookFetched` wie bei Comdirect, mit dem ING-Schema und dem Ziel des Kontos.
///
/// Noch ohne Anschluss an „Abrufen“ und den automatischen Abruf (banking-import-t7adz): `runIngFetchWith` rufen nur
/// Tests und die Live-Sonde auf.
module Server.Ing.IngImport

open System
open Shared.Domain
open Ledger.Domain
open Server.BankPort
open Server.BankImport
open Server.Ing.FintsSidecarClient
open Server.Ing.IngSettings

// ============================================
// Abruffenster und Stichtag (rein)
// ============================================

/// Abruffenster in Tagen (ADR 0102 Punkt 7): Girokonto höchstens 89, Extra-Konto höchstens 365. Unabhängig von
/// `DaysToFetch` der Comdirect.
let windowDaysOf (kind: IngAccountKind) : int =
    match kind with
    | IngGiro -> 89
    | IngExtra -> 365

/// Von und Bis der Anfrage an den Dienst: heute minus Fenster bis heute, als Berliner Kalendertage.
let fetchWindowOf (today: DateTime) (kind: IngAccountKind) : DateTime * DateTime =
    today.Date.AddDays(float -(windowDaysOf kind)), today.Date

/// Teilt am Stichtag: Umsätze ab dem Stichtag bleiben, ältere werden nur gezählt. Rein.
let fromStartDate (startDate: DateTime) (transactions: BankTransaction list) : BankTransaction list * int =
    let kept, before = transactions |> List.partition (fun tx -> tx.BookingDate.Date >= startDate.Date)
    kept, before.Length

/// Name der Kontoart für Logzeilen, ohne IBAN.
let private kindName (kind: IngAccountKind) =
    match kind with
    | IngGiro -> "Girokonto"
    | IngExtra -> "Extra-Konto"

// ============================================
// Importschema der ING
// ============================================

/// Das Schema der ING (ADR 0102 Punkt 4 und 7): Die `TransactionId` ist schon der Schlüssel (`ING:` plus 28 Hex) und
/// damit die `import_id`. Die ING liefert keine Referenz, also kein Abgleich übers Memo. Das Memo an YNAB ist der
/// Verwendungszweck ohne `, Ref:`, auf die YNAB-Grenze gekürzt (`MemoFormatting.memoLimit`); es gehört nicht zum
/// Schlüssel.
let ingScheme : ImportScheme = {
    ImportIdOf = fun (TransactionId key) -> key
    MemoOf = fun tx -> Server.MemoFormatting.truncateSplitMemo tx.Memo
    ReferenceOf = fun _ -> None
    OriginOf = fun _ -> FromIng
}

// ============================================
// Ports und Ergebnis
// ============================================

/// Was der ING-Abruf braucht: die Ports des Abrufs mit Buchen (Gate, Regeln, Buchen, Uhr, Berliner Tag), die Ports
/// der ING-Einstellungen (Zugangsdaten, Sperre, Dienst, Anmelde-Gate, Log) und das Ziel je Importkonto.
type IngImportPorts = {
    Import: ImportPorts
    Settings: IngSettingsPorts
    /// Das Ziel eines Importkontos: seine YNAB-Buchungen und, danach gefragt, Kassenbuch-Konto, YNAB-Konto und Push.
    TargetOf: IngImportAccount -> ImportTarget
}

/// Das Ergebnis eines Kontos in einem Lauf.
type IngAccountOutcome =
    | IngAccountBooked of FetchCounts
    | IngAccountFailed of message: string
    /// Nicht angefragt, weil ein früheres Konto im selben Lauf abgelehnt wurde oder ohne Antwort blieb.
    | IngAccountNotAsked

/// Das Ergebnis eines Laufs über alle Importkonten.
type IngFetchRun =
    /// Kein Dienst, keine Zugangsdaten oder keine Importkonten: kein Aufruf.
    | IngFetchNotConfigured of message: string
    /// Ein anderer Abruf hält `ImportPorts.Gate` (nur automatisch) oder ein anderer Anmeldeversuch das `IngLoginGate`.
    | IngFetchBusy
    /// Eine Sperre nach Anmeldeablehnung verhindert den Aufruf. Die Meldung kommt aus `ingLoginRejectedText`.
    | IngFetchBlocked of IngLoginBlock
    /// Je Importkonto sein Ergebnis, in der Reihenfolge der Einstellungen.
    | IngFetchRan of (IngImportAccount * IngAccountOutcome) list

let ingNotConfiguredText = "ING-Zugangsdaten oder Importkonten fehlen."

// ============================================
// Abruf eines Kontos
// ============================================

/// Warum der Abruf eines Kontos scheiterte, bevor gebucht wurde.
type IngFetchError =
    | SidecarFailed of SidecarError
    | StatementsUnreadable of Camt052.CamtReadError

/// Holt die Umsätze eines Importkontos über den Dienst: ein Aufruf, ein Anmeldeversuch. Alle Teile gehen auf einmal
/// durch `readParts` und `bankTransactionsOf` (die laufende Nummer gilt je Abruf eines Kontos), erst danach fällt der
/// Stichtag. Liefert die Buchungen ab dem Stichtag und die Zahl der älteren.
let fetchIngWith
    (endpoint: SidecarEndpoint)
    (userId: string)
    (pin: string)
    (today: DateTime)
    (account: IngImportAccount)
    : Async<Result<BankTransaction list * int, IngFetchError>> =
    async {
        let fromDay, toDay = fetchWindowOf today account.Kind
        match! fetchStatementsWith endpoint userId pin account.Iban fromDay toDay with
        | Error error -> return Error (SidecarFailed error)
        | Ok parts ->
            match Camt052.readParts parts with
            | Error error -> return Error (StatementsUnreadable error)
            | Ok entries -> return Ok (fromStartDate account.StartDate (IngImportKey.bankTransactionsOf entries))
    }

/// Ob der Lauf nach einem Konto weitergeht. Nach einer Ablehnung oder ohne Antwort (Anmeldung vielleicht angekommen)
/// ruft BB im selben Lauf kein weiteres Konto an.
type private Continuation =
    | Continue
    | StopRun

/// Ruft ein Konto ab und bucht es in sein Ziel.
let private fetchAndBookAccount
    (ports: IngImportPorts)
    (endpoint: SidecarEndpoint)
    (access: string)
    (userId: string)
    (pin: string)
    (account: IngImportAccount)
    : Async<IngAccountOutcome * Continuation> =
    async {
        let log = ports.Settings.Log
        let name = kindName account.Kind
        let today = ports.Import.Today ()
        match! fetchIngWith endpoint userId pin today account with
        | Error (SidecarFailed (LoginRejectedAtDialog codes)) ->
            let! block = recordLoginRejectionWith ports.Settings access "/v1/statements" codes
            return IngAccountFailed (ingLoginRejectedText block), StopRun
        | Error (SidecarFailed IngTimeout) ->
            log $"ING-Abruf {name}: keine Antwort der ING, weitere Konten in diesem Lauf nicht angefragt"
            return IngAccountFailed (sidecarErrorText IngTimeout), StopRun
        | Error (SidecarFailed error) ->
            sidecarErrorLogLine "/v1/statements" error |> Option.iter log
            return IngAccountFailed (sidecarErrorText error), Continue
        | Error (StatementsUnreadable error) ->
            let message = Camt052.describeError error
            log $"ING-Abruf {name}: {message}"
            return IngAccountFailed message, Continue
        | Ok (transactions, beforeStartDate) ->
            if beforeStartDate > 0 then log $"ING-Abruf {name}: {beforeStartDate} vor dem Stichtag"
            let request = {
                AccountId = account.Iban
                DaysToFetch = windowDaysOf account.Kind
                Now = ports.Import.Clock ()
                Today = today
            }
            try
                match! bookFetched ports.Import ingScheme (ports.TargetOf account) request (fun () -> true) transactions with
                | Some (Ok counts) -> return IngAccountBooked counts, Continue
                | Some (Error failure) ->
                    let message = fetchFailureMessage failure
                    log $"ING-Abruf {name} gescheitert: {message}"
                    return IngAccountFailed message, Continue
                | None -> return IngAccountFailed "Abruf ohne Ergebnis beendet", Continue
            with ex ->
                // Nur der Typ: der Text der Ausnahme könnte Bankdaten zitieren.
                log $"ING-Abruf {name} abgebrochen ({ex.GetType().Name})"
                return IngAccountFailed $"Abruf abgebrochen ({ex.GetType().Name})", Continue
    }

/// Geht die Importkonten der Reihe nach durch. Nach `StopRun` bleiben die übrigen `IngAccountNotAsked`.
let rec private fetchAccounts
    (fetchOne: IngImportAccount -> Async<IngAccountOutcome * Continuation>)
    (finished: (IngImportAccount * IngAccountOutcome) list)
    (remaining: IngImportAccount list)
    : Async<(IngImportAccount * IngAccountOutcome) list> =
    async {
        match remaining with
        | [] -> return List.rev finished
        | account :: rest ->
            match! fetchOne account with
            | outcome, Continue -> return! fetchAccounts fetchOne ((account, outcome) :: finished) rest
            | outcome, StopRun ->
                return List.rev ((account, outcome) :: finished) @ (rest |> List.map (fun a -> a, IngAccountNotAsked))
    }

/// Ein Lauf hinter dem `IngLoginGate`: Einstellungen und Sperre lesen, dann Konto für Konto.
let private attemptFetch (ports: IngImportPorts) (endpoint: SidecarEndpoint) (trigger: SyncTrigger) (access: string) : Async<IngFetchRun> =
    async {
        let settingsPorts = ports.Settings
        let! settings = loadIngSettings settingsPorts.Log settingsPorts.GetSetting
        match settings.UserId, settings.Pin, settings.Accounts with
        | Some userId, Some pin, (_ :: _ as accounts) ->
            match effectiveLoginBlock settings.LoginBlock (settingsPorts.LoginGate.RememberedRejection access), trigger with
            // Passwort falsch: nur „Zugangsdaten speichern“ hebt die Sperre auf, auch „Abrufen“ von Hand ruft nicht an.
            | Some ({ Kind = IngWrongPassword } as block), _ -> return IngFetchBlocked block
            // Jede andere Ablehnung: ohne Handlung von Roman kein Aufruf.
            | Some block, Scheduled -> return IngFetchBlocked block
            | block, _ ->
                // „Abrufen“ von Hand hebt eine Sperre ohne 9942 vor dem Aufruf auf.
                if block.IsSome then do! liftLoginBlockWith settingsPorts access
                let! outcomes = fetchAccounts (fetchAndBookAccount ports endpoint access userId pin) [] accounts
                return IngFetchRan outcomes
        | _ -> return IngFetchNotConfigured ingNotConfiguredText
    }

/// Ein ING-Abruf über alle Importkonten (vorläufiger Einstieg bis banking-import-t7adz).
/// - Ohne Dienst kein Aufruf.
/// - Unter `ImportPorts.Gate` wie Comdirect: von Hand wartet der Lauf, automatisch überspringt er bei gehaltenem Gate.
/// - Hinter dem `IngLoginGate` des Zugangs: läuft schon ein Anmeldeversuch, kein Aufruf. Die Sperre wird erst dort
///   gelesen (gespeichert, unlesbar heißt Passwort falsch, oder im Gate gemerkt).
/// - Je Konto ein Aufruf. Nach einer Ablehnung setzt BB die Sperre und fragt kein weiteres Konto an.
let runIngFetchWith (ports: IngImportPorts) (trigger: SyncTrigger) : Async<IngFetchRun> =
    async {
        match ports.Settings.Sidecar with
        | None -> return IngFetchNotConfigured sidecarNotConfiguredText
        | Some endpoint ->
            let gate = ports.Import.Gate
            let! entered = async {
                match trigger with
                | Scheduled -> return gate.Wait 0
                | Manual ->
                    do! gate.WaitAsync() |> Async.AwaitTask
                    return true
            }
            if not entered then
                return IngFetchBusy
            else
                try
                    let! access = loginAccessWith ports.Settings.GetSetting
                    return! ports.Settings.LoginGate.TryRun(access, IngFetchBusy, attemptFetch ports endpoint trigger access)
                finally
                    gate.Release() |> ignore
    }
