module Api

open Fable.Remoting.Client
open Shared.Api

/// Hängt die Id des Nutzers dieses Geräts als Header an jede Anfrage des Proxys. Ohne gemerkten Nutzer fehlt der Header,
/// Schreibbefehle lehnt der Server dann ab (ADR 0121 Punkt 5).
let private withDeviceUser (options: RemoteBuilderOptions) =
    match DeviceUser.read () with
    | Some (Shared.Domain.UserId id) -> options |> Remoting.withCustomHeader [ UserHeader, string id ]
    | None -> options

/// Fable.Remoting proxy for Settings API
let settings : SettingsApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> Remoting.buildProxy<SettingsApi>

/// Fable.Remoting-Proxy für Kategorien der Picker und die Konto-Einstellungen (ynab-sync-km6rx)
let bookingSettings : BookingSettingsApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> Remoting.buildProxy<BookingSettingsApi>

/// Fable.Remoting proxy for Rules API
let rules : RulesApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> Remoting.buildProxy<RulesApi>

/// Fable.Remoting proxy for Sync API
let sync : SyncApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> Remoting.buildProxy<SyncApi>

/// Fable.Remoting proxy for Ledger API (Kassenbuch)
let ledger : LedgerApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> withDeviceUser
    |> Remoting.buildProxy<LedgerApi>

/// Fable.Remoting proxy for Budget API (Budget-Seite)
let budget : BudgetApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> withDeviceUser
    |> Remoting.buildProxy<BudgetApi>

/// Fable.Remoting proxy for Category API (Kategorien verwalten, budgeting-pscgb)
let categories : CategoryApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> withDeviceUser
    |> Remoting.buildProxy<CategoryApi>

/// Fable.Remoting-Proxy für die Version des Servers (design-system-bf7ry)
let serverInfo : ServerInfoApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> Remoting.buildProxy<ServerInfoApi>

/// Fable.Remoting proxy for Factsheet API (Steckbriefe und Personen, factsheets-pqk6h)
let factsheets : FactsheetApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> Remoting.buildProxy<FactsheetApi>

/// Fable.Remoting-Proxy für die Nutzer („Wer bist du?“, Karte „Nutzer“, infrastructure-hndrc)
let users : UsersApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> Remoting.buildProxy<UsersApi>

/// Fable.Remoting-Proxy für die Nachrichten über ntfy, mit dem Nutzer dieses Geräts (ledger-g47hp)
let notifications : NotificationsApi =
    Remoting.createApi()
    |> Remoting.withRouteBuilder (fun typeName methodName -> $"/api/{typeName}/{methodName}")
    |> withDeviceUser
    |> Remoting.buildProxy<NotificationsApi>
