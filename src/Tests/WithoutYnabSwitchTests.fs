module WithoutYnabSwitchTests

// Schalter „ohne YNAB“ (ynab-sync-t62zr, Etappe 4 Punkt 7, ADR 0112 Nachtrag): je Stelle, die YNAB ruft oder das
// YNAB-Ziel liest, ein Test mit Token und Budget UND dem Schalter. Jeder YNAB-Port wirft; jede Stelle verhält sich wie
// ohne YNAB-Ziel oder antwortet mit „BB läuft ohne YNAB.“. Ohne den Schalter bleibt jede Stelle, wie sie war: das
// belegen die bestehenden Tests mit Token und Budget.
//
// Stellen, die den Live-Port anschließen (Test-Doktrin Punkt 3), und ihr Beleg:
// - Token speichern, Verbindung testen und die Budget-Liste der Einstellungen gibt es seit ynab-sync-km6rx nicht mehr,
//   „Erneut senden“ im Kassenbuch seit ledger-cmd1j nicht mehr. Budget-Seite, Seite Kategorien, Übernahme, Referenz
//   und Anker lesen seit budgeting-tehy1 kein YNAB-Ziel mehr.
// - Import-Ziel (`importTargetOfAccountWith`) und Bob (`BotApi`, `YnabTarget.readWith deps.Setting`) lesen
//   `YnabTarget.readWith` und folgen ohne eigene Änderung; Import und Quick-Add-Konto hier, Bob in BotApiTests. Die
//   Schreibwege des Kassenbuchs haben seit ledger-cmd1j kein YNAB-Ziel mehr.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Shared.Budgeting
open Server

let private configured = [ YnabTarget.TokenSettingKey, "token-kuenstlich"; YnabTarget.BudgetSettingKey, "budget-kuenstlich" ]
let private switched = configured @ [ YnabTarget.WithoutYnabSettingKey, "2027-01-20T08:00:00Z" ]

let private settingsFrom (pairs: (string * string) list) : string -> Async<string option> =
    let map = Map.ofList pairs
    fun key -> async.Return (Map.tryFind key map)

let private run (work: Async<'a>) : 'a = Async.RunSynchronously work

/// Legt ein mit YNAB verknüpftes Kassenbuch-Konto an (wie nach einem Spiegel-Lauf).
let private mirroredAccount () : Ledger.Domain.LedgerAccount * Guid =
    let ynabId = Guid.NewGuid()
    let account : Ledger.Domain.LedgerAccount =
        { Id = Ledger.Events.LedgerAccountId (Guid.NewGuid())
          Name = $"Konto-{Guid.NewGuid()}"
          Kind = Ledger.Domain.CashAccount
          BudgetAxis = Ledger.Domain.InBudget
          Link = Ledger.Domain.YnabMirrored (YnabAccountId ynabId)
          Closed = false }
    Ledger.Persistence.saveAccount account |> run
    account, ynabId

[<Tests>]
let databaseTests =
    // Geteilt: die In-Memory-DB (Konten und Einstellungen der Anwendung). Die DB-Listen laufen nacheinander in dieser
    // Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ohne YNAB: Stellen mit Datenbank" [
        testCase "das Import-Ziel löst ohne YNAB das Kassenbuch-Konto über ledger_accounts auf, ohne YNAB-Ziel" <| fun () ->
            // Die Schemata, die der Fall liest (Kassenbuch, Budget, Einstellungen).
            Ledger.Persistence.initializeLedgerSchema ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            Persistence.initializeDatabase ()
            let account, ynabId = mirroredAccount ()
            match Api.importTargetOfAccountWith (settingsFrom switched) (Some (ynabId.ToString())) |> run with
            | Ok (target, ynabAccount, ledgerAccount) ->
                Expect.isNone target "kein YNAB-Ziel, der Abruf pusht nicht"
                Expect.equal (ynabAccount, ledgerAccount.Id) (YnabAccountId ynabId, account.Id) "Konto aus ledger_accounts"
            | Error reason -> failtest $"Ziel erwartet, war: {reason}"

        testCase "das Quick-Add-Konto von Bob löst sich ohne YNAB über ledger_accounts auf" <| fun () ->
            // Die Schemata, die der Fall liest (Kassenbuch, Budget, Einstellungen).
            Ledger.Persistence.initializeLedgerSchema ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            Persistence.initializeDatabase ()
            let account, ynabId = mirroredAccount ()
            let setting = settingsFrom (switched @ [ Ledger.QueryHandlers.quickAddAccountSettingKey, ynabId.ToString() ])
            Expect.equal
                (Ledger.QueryHandlers.resolveQuickAddAccountWith setting |> run)
                (Ok { LedgerAccountId = account.Id; YnabAccountId = YnabAccountId ynabId; AccountName = account.Name })
                "aufgelöst"
    ]
