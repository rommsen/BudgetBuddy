/// Gemeinsamer Test-Helfer für den Schalter „ohne YNAB“ (ynab-sync-hvgyk): setzt ihn in der geteilten In-Memory-DB für
/// die Dauer eines Testkörpers. Nur in Listen der Gruppe `TestGroups.InMemoryDb` benutzen.
module WithoutYnabFixture

/// Setzt den Schalter „ohne YNAB“ in der geteilten In-Memory-DB für die Dauer von `body` und stellt danach den vorigen
/// Stand her.
let withWithoutYnab (body: unit -> unit) =
    let run work = Async.RunSynchronously work
    let key = Server.YnabTarget.WithoutYnabSettingKey
    let previous = global.Persistence.Settings.getSetting key |> run
    global.Persistence.Settings.setSetting key "2027-02-02T08:00:00.0000000Z" false |> run
    try
        body ()
    finally
        match previous with
        | Some value -> global.Persistence.Settings.setSetting key value false |> run
        | None -> global.Persistence.Settings.deleteSetting key |> run
