/// Baustein für Tests der Steckbriefe (factsheets-bzan0): eine eigene In-Memory-Datenbank wie
/// `CategoryLayoutFixture.isolated` (`events`, Deaktivieren, BBs Kategorienliste, Kassenbuch) plus die Tabellen von
/// `factsheets`, getrennt von der gemeinsamen Testdatenbank.
module FactsheetFixture

open System
open Microsoft.Data.Sqlite

let isolated () : SqliteConnection * (unit -> SqliteConnection) =
    let anchor, connect = CategoryLayoutFixture.isolated ()
    Server.Factsheets.Persistence.createSchemaOn anchor
    anchor, connect

/// Der Testtag 15.12.2026, 10 Uhr in Berlin.
let now = DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc)

let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"

/// Die Steckbriefe auf `connect` zur Uhr `clock`.
let apiAt (connect: unit -> SqliteConnection) (clock: unit -> DateTime) : Shared.Api.FactsheetApi =
    Server.Api.factsheetApiWith connect Guid.NewGuid clock berlin

/// Die Steckbriefe auf `connect` am Testtag.
let api (connect: unit -> SqliteConnection) : Shared.Api.FactsheetApi = apiAt connect (fun () -> now)
